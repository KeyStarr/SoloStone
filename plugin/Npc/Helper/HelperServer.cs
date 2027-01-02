#if ENGINE_SOURCE
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using EngineGame = SabberStoneCore.Model.Game;

// The helper's side: one opponent, one decision at a time, run by the same BackgroundDecisionJob the game uses.
// It sees what the in-game AI sees: the position is turned into the opponent's fair view here, by the same factory, before any search.
internal sealed class HelperServer
{
    private readonly Stream input, output;
    private readonly BlockingCollection<byte[]> inbox = new BlockingCollection<byte[]>();
    private static readonly byte[] WorkerStopped = new byte[0];
    private readonly List<string> faults = new List<string>();
    private IFrameSlicedGoldenPilot pilot;
    private HelperPilotSpec spec;
    private BackgroundDecisionJob job;
    private int decision, ack;
    private string beginFault, fault;
    private double loadMs, beginMs;

    internal HelperServer(Stream input, Stream output) { this.input = input; this.output = output; }
    private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    private void Fault(string line) { lock (faults) faults.Add(line); }

    // The first decision pays for everything the runtime sets up on first use (seconds). Pay it before saying ready, while the match loads:
    // a few turns of a practice game, through the same save, load, view and search as a real one.
    internal static string Practice(double milliseconds)
    {
        double start = Now(); int decisions = 0;
        try
        {
            var npc = NpcCatalog.All[0]; var deck = LocalDecks.All.Concat(LocalDecks.NpcDecks).FirstOrDefault(d => d.Id == npc.DeckId) ?? LocalDecks.NpcDecks[0]; var plan = DeckPlans.ForId(npc.PlanId);
            var skill = new SkillProfile("practice", 1, 0, 0, npc.Budget, 0.5, 3, 1, null);
            IFrameSlicedGoldenPilot pilot = new SkilledPilot(new GoldenPilot(npc, plan), null, skill, 1);
            var hero = SabberStoneCore.Model.Cards.FromId(deck.Hero);
            var game = new EngineGame(new SabberStoneCore.Config.GameConfig { Player1HeroClass = hero.Class, Player2HeroClass = hero.Class, Player1Deck = deck.Build(), Player2Deck = deck.Build(),
                StartPlayer = 1, Shuffle = true, SkipMulligan = true, History = true, Logging = false, RandomSeed = 7, EnableCorpses = true, FormatType = SabberStoneCore.Enums.FormatType.FT_WILD });
            game.StartGame();
            for (int step = 0; step < 200 && Now() - start < milliseconds && game.State != SabberStoneCore.Enums.State.COMPLETE; step++)
            {
                var player = game.GetPendingDecisions().Select(d => game.ControllerById(d.ControllerId)).FirstOrDefault() ?? game.CurrentPlayer;
                var tasks = LocalBot.FilterTargets(player.Options());
                SabberStoneCore.Tasks.PlayerTasks.PlayerTask task = null;
                if (player == game.Player2 && BotDriver.Forced(game, tasks, out _, ((IGoldenPilotHost)pilot).Options) == null)
                {
                    var host = (IGoldenPilotHost)pilot; var loaded = EngineGame.LoadSnapshot(game.SaveSnapshot());
                    Golden(pilot).RebaseObservations(loaded);
                    var view = host.Options.FairViewFactory(loaded, 2, step, deck.Style); view.FaultReporter = _ => { };
                    var job = new BackgroundDecisionJob(pilot.Begin(view, new GoldenContext(game.Turn, step, step, npc, host.PublicInputs)), report => view.FaultReporter = report, _ => { });
                    job.ConfigureOffload(null, 1500, 1500); job.CapPlanNodes(() => -1); decisions++;
                    double until = Now() + 800;
                    while (!job.IsDone && Now() < until)
                    {
                        job.PollOffload();
                        if (!job.OffloadRunning && !job.IsDone)
                        {
                            if (job.OwnerBudgetExhausted) break;
                            if (job.NeedsPlanCap) job.ProvidePlanCap(1000);
                            job.StartOffload(800, job.Validating, 800);
                        }
                        Thread.Sleep(1);
                    }
                    var best = job.IsDone ? job.Result : job.StopSearch(SearchStop.Nodes);
                    job.StopOffload(); task = best?.Action.Resolve(tasks);
                }
                if (!game.Process(task ?? LocalBot.Choose(tasks))) break;
            }
        }
        catch (Exception error) when (!(error is OutOfMemoryException)) { return "practice stopped: " + error.GetType().Name + ": " + error.Message; }
        return "practice=" + decisions + " practiceMs=" + (int)(Now() - start);
    }

    internal void Run(string about)
    {
        var hello = Encoding.UTF8.GetBytes(HelperPipe.Hello + " " + typeof(EngineGame).Module.ModuleVersionId.ToString("N") + " " + about);
        HelperPipe.Send(output, hello, hello.Length);
        new Thread(() =>
        {
            try { byte[] frame; while ((frame = HelperPipe.Receive(input)) != null) inbox.Add(frame); }
            catch (Exception) { }
            inbox.CompleteAdding();      // the game is gone: so are we
        }) { IsBackground = true, Name = "commands" }.Start();
        while (true)
        {
            byte[] frame;
            // While a search runs, report its progress now and then for the opponent's card-hover.
            if (!inbox.TryTake(out frame, job != null && job.OffloadRunning ? 60 : Timeout.Infinite)) { if (inbox.IsCompleted) return; Report(null); continue; }
            if (ReferenceEquals(frame, WorkerStopped)) { if (job != null) { Poll(); Report(null); } continue; }
            using (var r = new BinaryReader(new MemoryStream(frame, false), Encoding.UTF8))
            {
                var command = (HelperCommand)r.ReadByte(); int id = r.ReadInt32();
                GoldenDecision reply = null;
                try { reply = Do(command, r); }
                catch (Exception error) when (!(error is OutOfMemoryException))
                {
                    var cause = error is SimulationFailureException wrapped && wrapped.InnerException != null ? wrapped.InnerException : error;
                    string text = cause.GetType().Name + ": " + cause.Message;
                    if (command == HelperCommand.Match) { pilot = null; Console.Error.WriteLine("match: " + error); }
                    else if (command == HelperCommand.Begin) beginFault = text;
                    else fault = text;
                }
                ack = id;
                if (command != HelperCommand.Match) Report(reply);
            }
        }
    }

    private void Poll()
    {
        try { job.PollOffload(); }
        catch (Exception error) when (!(error is OutOfMemoryException)) { fault = error.GetType().Name + ": " + error.Message; }
    }

    private GoldenDecision Do(HelperCommand command, BinaryReader r)
    {
        switch (command)
        {
            case HelperCommand.Match:
                Drop(); pilot = null;
                spec = HelperGraph.Read<HelperPilotSpec>(r);
                GoldenPilot.ParallelLethalEnabled = spec.ParallelLethal;
                var population = spec.Population; var classic = spec.ClassicPopulation; var arena = spec.ArenaPopulation;
                NpcWorldHooks.Population = population == null ? null : (Func<IReadOnlyList<PopulationDeck>>)(() => population);
                NpcWorldHooks.ClassicPopulation = classic == null ? null : (Func<IReadOnlyList<PopulationDeck>>)(() => classic);
                NpcWorldHooks.ArenaPopulation = arena == null ? null : (Func<IReadOnlyList<PopulationDeck>>)(() => arena);
                pilot = spec.Build(Fault);
                return null;
            case HelperCommand.Begin: Begin(r); return null;
            case HelperCommand.Configure: job?.ConfigureOffload(null, r.ReadInt32(), r.ReadInt32()); job?.CapPlanNodes(() => -1); return null;
            case HelperCommand.Start: job?.StartOffload(r.ReadDouble(), r.ReadBoolean(), r.ReadDouble()); return null;
            case HelperCommand.PlanCap: job?.ProvidePlanCap(r.ReadInt32()); return null;
            case HelperCommand.StopOffload: job?.StopOffload(); return null;
            case HelperCommand.StopSearch: return job?.StopSearch((SearchStop)r.ReadInt32());
            case HelperCommand.StopValidation: return job?.StopValidation();
        }
        throw new InvalidDataException("command " + command);
    }

    private void Drop() { var old = job; job = null; old?.StopOffload(); }

    private void Begin(BinaryReader r)
    {
        Drop(); beginFault = fault = null; lock (faults) faults.Clear();
        decision = r.ReadInt32(); int owner = r.ReadInt32(); var style = (DeckStyle)r.ReadInt32();
        int turn = r.ReadInt32(), index = r.ReadInt32(), seed = r.ReadInt32(); var data = r.ReadBytes(r.ReadInt32());
        if (data.Length == 0) throw new InvalidDataException("position not saved");
        if (pilot == null) throw new InvalidOperationException("no opponent");
        double start = Now();
        var game = EngineGame.LoadSnapshot(data);
        loadMs = Now() - start; start = Now();
        var host = (IGoldenPilotHost)pilot;
        Golden(pilot).RebaseObservations(game);
        var view = host.Options.FairViewFactory(game, owner, seed, style);
        view.FaultReporter = Fault;
        var begun = pilot.Begin(view, new GoldenContext(turn, index, seed, spec.Profile, host.PublicInputs));
        job = new BackgroundDecisionJob(begun, report => view.FaultReporter = report, Fault) { WorkerStopped = () => { try { inbox.Add(WorkerStopped); } catch (InvalidOperationException) { } } };
        beginMs = Now() - start;
    }
    private static GoldenPilot Golden(IGoldenPilot pilot) => pilot as GoldenPilot ?? (pilot is GuardedSkilledPilot guard ? Golden(guard.Disabled ? guard.Plain : guard.Skilled) : (GoldenPilot)((SkilledPilot)pilot).Inner);

    private void Report(GoldenDecision reply)
    {
        var state = new HelperState { Decision = decision, Ack = ack, BeginFault = beginFault, Fault = fault, Reply = reply, LoadMs = loadMs, BeginMs = beginMs };
        var j = job;
        if (j != null)
        {
            // Running first: everything read after it is at least as new.
            state.Running = j.OffloadRunning;
            state.Done = j.IsDone; if (state.Done) state.Result = j.Result;
            state.HasInnerBackground = j.HasInnerBackground; state.InnerBackgroundActive = j.InnerBackgroundActive; state.HasInnerLethal = j.HasInnerLethalSearch;
            state.LethalActive = j.LethalActive; state.NeedsPlanCap = j.NeedsPlanCap; state.OwnerExhausted = j.OwnerBudgetExhausted; state.UsedLatePool = j.UsedLatePool;
            state.StopCutWork = j.LastStopCutWork; state.PlanReused = j.PlanReused; state.Validating = j.Validating; state.LethalPlausible = j.LethalPlausible;
            state.OwnerNodes = j.WorkerOwnerNodes; state.LethalNodes = j.WorkerLethalNodes; state.ValidationNodes = j.WorkerValidationNodes; state.BackgroundNodes = j.InnerBackgroundNodes;
            state.Deepest = j.Deepest; state.LethalResult = j.LethalResult; state.Candidates = j.Candidates.ToArray();
            double finished = state.Running ? -1 : j.WorkerFinishedAt; state.FinishedAgo = finished < 0 ? -1 : Math.Max(0, Now() - finished);
            if (state.Done) state.MemoryMB = Environment.WorkingSet / 1048576.0;
        }
        lock (faults) if (faults.Count != 0) { state.Faults = faults.ToArray(); faults.Clear(); }
        var data = HelperGraph.Write(state);
        HelperPipe.Send(output, data, data.Length);
    }
}
#endif
