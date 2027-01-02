using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

// Every opponent decision is taken twice, by the in-game AI path and by the helper program, and must come out the same.
// Then the helper is killed in the middle of decisions, and the in-game AI must answer each of them.
// args: none for the suite, or "same|same-parallel|kill FIRST COUNT SECONDS" for a longer run of one part
internal static class Program
{
    private static string Line(GoldenDecision d, IGoldenDecisionJob j) => d == null ? "null" : d.Action + " v=" + d.Value.ToString("R") + (GoldenPilot.ParallelLethalEnabled ? "" : " n=" + d.Nodes) + " d=" + d.Depth + " " + d.Stop + " fb=" + d.FallbackReason
        + " mistake=" + d.SearchInfo.Mistake + " replan=" + d.SearchInfo.Replan + " lethal=" + j.LethalResult + " reuse=" + j.PlanReused + " c=" + string.Join(";", d.Candidates.Select(c => c.Key + "=" + c.Value.ToString("R")));

    // What NpcTurnRunner does with an off-thread job, without clocks: only node budgets end a search.
    private static GoldenDecision Drive(IGoldenDecisionJob job, int ownerBudget, int lethal, out int nodes)
    {
        var o = (INpcOffloadSearch)job;
        o.ConfigureOffload(null, ownerBudget, lethal); (job as INpcPlanNodeCap)?.CapPlanNodes(() => -1);
        try
        {
            var watch = Stopwatch.StartNew(); bool told = false;
            while (true)
            {
                if (!told && watch.ElapsedMilliseconds > 30000) { told = true; Console.WriteLine("SLOW " + job.GetType().Name + " running=" + o.OffloadRunning + " validating=" + ((INpcPassValidation)job).Validating + " plancap=" + o.NeedsPlanCap + " exhausted=" + o.OwnerBudgetExhausted + " inner=" + o.InnerBackgroundActive + " owner=" + o.WorkerOwnerNodes + "/" + ownerBudget + " lethal=" + o.WorkerLethalNodes + " bg=" + o.InnerBackgroundNodes); }
                if (watch.ElapsedMilliseconds > 90000) throw new TimeoutException("stuck");
                o.PollOffload();
                if (job.IsDone) return job.Result;
                if (o.OffloadRunning) { Thread.Yield(); continue; }
                if (((INpcPassValidation)job).Validating) { o.StartOffload(30000, true, 30000); continue; }
                if (o.NeedsPlanCap) { o.ProvidePlanCap(-1); o.StartOffload(30000, false, 30000); continue; }
                if (o.OwnerBudgetExhausted) { var d = ((INpcSearchContinuation)job).StopSearch(SearchStop.Nodes); if (d != null || !((INpcPassValidation)job).Validating) return d; continue; }
                o.StartOffload(30000, false, 30000);
            }
        }
        finally { nodes = o.WorkerOwnerNodes; }
    }

    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--serve")
        {
            var input = Console.OpenStandardInput(); var output = Console.OpenStandardOutput(); Console.SetOut(TextWriter.Null);
            foreach (var card in Cards.All) { }
            new HelperServer(input, output).Run("test"); return 0;
        }
        if (args.Length == 4) return Part(args[0], int.Parse(args[1]), int.Parse(args[2]), double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
        return Part("same", 0, 400, 25) | Part("same-parallel", 400, 400, 20) | Part("kill", 800, 400, 15);
    }

    private static ProcessStartInfo Self()
    {
        string host = Environment.ProcessPath, dll = typeof(Program).Assembly.Location;
        bool dotnet = Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        return new ProcessStartInfo(host) { Arguments = (dotnet ? "\"" + dll + "\" " : "") + "--serve" };
    }
    private static string Data()
    {
        for (var folder = new DirectoryInfo(Environment.CurrentDirectory); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "data", "npc"))) return Path.Combine(folder.FullName, "data", "npc");
        throw new DirectoryNotFoundException("Run from inside the repository: data/npc not found.");
    }

    private static int Part(string part, int first, int count, double seconds)
    {
        bool kill = part == "kill"; GoldenPilot.ParallelLethalEnabled = part == "same-parallel";
        NpcWorldJson.Parser = MiniJSON.Json.Deserialize;
        string data = Data(); Console.WriteLine("-- " + part);
        var libraries = new[] { "decks-v1.json", "wild-decks-v1.json" }.Select(f => NpcDeckLibrary.Parse(File.ReadAllText(Path.Combine(data, f)))).ToArray();
        var decks = libraries.SelectMany(l => l.Decks).Where(d => d.Admitted).ToArray();
        var population = libraries[0].Population(); NpcWorldHooks.Population = () => population;
        var skills = SkillCatalog.Parse(File.ReadAllText(Path.Combine(data, "skills-v1.json"))).Tiers.Where(t => t.Id != "elite").ToArray();
        NpcHelper.Log = line => { if (!line.Contains(" decision=")) Console.WriteLine(line); };
        NpcHelper.Launch = Self;
        HelperClient client = new HelperClient(NpcHelper.Launch(), NpcHelper.Log);
        for (int i = 0; i < 600 && !client.Ready && !client.Dead; i++) Thread.Sleep(50);
        if (!client.Ready) { Console.WriteLine("NO HELPER " + client.DeadReason); return 2; }
        int killed = 0, survived = 0;
        int same = 0, different = 0, fellBack = 0, games = 0, faults = 0; double inGame = 0, remote = 0, mainRemote = 0, mainLocal = 0; long nodesTotal = 0;
        var clock = Stopwatch.StartNew(); int shown = 0; var remoteLog = new List<string>();
        for (int k = first; k < first + count && clock.Elapsed.TotalSeconds < seconds; k++)
        {
            var rnd = new Random(k); var mine = decks[k * 37 % decks.Length]; var other = decks[rnd.Next(decks.Length)];
            LocalDeck bot, human; try { bot = NpcDeckLibrary.ToLocalDeck(mine, "bot"); human = NpcDeckLibrary.ToLocalDeck(other, "human"); } catch (Exception e) { Console.WriteLine("skip " + e.Message); continue; }
            var skill = skills[k % skills.Length]; var plan = AutoDeckPlan.Derive(mine); var b = NpcCatalog.All[k % NpcCatalog.All.Count];
            var profile = new NpcProfile("npc.t." + k, 1, "T", mine.Id, null, 0, b.Personality, skill.Budget, plan.Id);
            Func<IGoldenPilot> make = () => { var plain = new GoldenPilot(profile, plan); return skill.Mistakes.Count == 0 && skill.Temperature <= 0 ? plain
                : (IGoldenPilot)new GuardedSkilledPilot(profile.Id, new SkilledPilot(plain, null, skill, k), plain); };
            IGoldenPilot a = make(), c = make(), spare = make(); client.SendMatch(HelperPilotSpec.From(c, profile));
            Game g; try { g = new Game(new GameConfig { Player1HeroClass = Cards.FromId(human.Hero).Class, Player2HeroClass = Cards.FromId(bot.Hero).Class, Player1Deck = human.Build(), Player2Deck = bot.Build(), Player1Sideboards = human.Sideboards, Player2Sideboards = bot.Sideboards,
                StartPlayer = 1 + k % 2, Shuffle = true, SkipMulligan = true, History = true, Logging = false, RandomSeed = k, EnableCorpses = true, FormatType = FormatType.FT_WILD }); g.StartGame(); }
            catch (Exception e) { Console.WriteLine("skip game " + e.Message); continue; }
            games++; int index = 0, turn = -1, leftA = 0, leftB = 0;
            for (int step = 0; step < 600 && g.State != State.COMPLETE && g.Turn < 40 && clock.Elapsed.TotalSeconds < seconds; step++)
            {
                var pending = g.GetPendingDecisions().FirstOrDefault(); var owner = pending == null ? g.CurrentPlayer : g.ControllerById(pending.ControllerId);
                PlayerTask task;
                if (owner == g.Player1) task = LocalBot.Choose(g.Player1.Options());
                else
                {
                    var tasks = LocalBot.FilterTargets(g.Player2.Options()); var forced = BotDriver.Forced(g, tasks, out _, ((IGoldenPilotHost)a).Options);
                    if (forced != null) task = forced;
                    else
                    {
                        if (turn != g.Turn) { turn = g.Turn; leftA = leftB = profile.Budget.TurnNodes; }
                        var context = new GoldenContext(g.Turn, ++index, unchecked(997 * g.Turn + index * 31), profile);
                        GoldenDecision da = null, db = null; string la, lb; int na = 0, nb = 0; int lethalBudget = profile.Budget.LethalNodes + GoldenDecisionJob.LethalExtraNodes;
                        var w = Stopwatch.StartNew(); string log = null;
                        if (kill)
                        {
                            // The helper dies at a random moment of this decision: a legal answer must still come, from the in-game AI.
                            var doomed = client; int after = rnd.Next(0, 120); bool usedLocal = false;
                            Func<IGoldenDecisionJob> local = () => { usedLocal = true; var h = (IGoldenPilotHost)spare; var v = h.Options.FairViewFactory(g, 2, context.ArtificialSeed, bot.Style); v.FaultReporter = _ => { };
                                return new BackgroundDecisionJob(((IFrameSlicedGoldenPilot)spare).Begin(v, new GoldenContext(context.Turn, context.DecisionIndex, context.ArtificialSeed, profile, h.PublicInputs)), x => v.FaultReporter = x, _ => { }); };
                            var killer = new Thread(() => { Thread.Sleep(after); try { doomed.KillForTest(); } catch (Exception) { } }); killer.Start();
                            var job2 = new RemoteDecisionJob(client, g, 2, bot.Style, context, local, _ => { }, _ => { }); var answer = Drive(job2, 20000, lethalBudget, out _);
                            killer.Join(); killed++; if (answer != null && answer.Action.Resolve(tasks) != null) survived++;
                            if (usedLocal) fellBack++;
                            for (int i = 0; i < 100 && !client.Dead; i++) Thread.Sleep(10);
                            client.Dispose(); client = new HelperClient(NpcHelper.Launch(), _ => { }); for (int i = 0; i < 600 && !client.Ready; i++) Thread.Sleep(20); client.SendMatch(HelperPilotSpec.From(c, profile));
                            task = answer.Action.Resolve(tasks); g.Process(task); continue;
                        }
                        try { var job = new RemoteDecisionJob(client, g, 2, bot.Style, context, () => throw new InvalidOperationException("LOCAL"), _ => faults++, s => log = s); mainRemote += w.Elapsed.TotalMilliseconds; db = Drive(job, leftB, lethalBudget, out nb); lb = Line(db, job); }
                        catch (Exception e) { lb = "threw " + e.GetType().Name + ": " + e.Message; if (e.Message == "LOCAL") { fellBack++; lb += " " + log; } }
                        remote += w.Elapsed.TotalMilliseconds; if (log != null) remoteLog.Add(log);
                        w.Restart();
                        try { var host = (IGoldenPilotHost)a; var view = host.Options.FairViewFactory(g, 2, context.ArtificialSeed, bot.Style); view.FaultReporter = _ => { };
                            var inner = ((IFrameSlicedGoldenPilot)a).Begin(view, new GoldenContext(context.Turn, context.DecisionIndex, context.ArtificialSeed, profile, host.PublicInputs));
                            var job = new BackgroundDecisionJob(inner, r => view.FaultReporter = r, _ => { }); mainLocal += w.Elapsed.TotalMilliseconds; da = Drive(job, leftA, lethalBudget, out na); la = Line(da, job); }
                        catch (Exception e) { la = "threw " + e.GetType().Name + ": " + e.Message; }
                        inGame += w.Elapsed.TotalMilliseconds; leftA = Math.Max(0, leftA - na); leftB = Math.Max(0, leftB - nb); nodesTotal += na;
                        if (la == lb && na == nb) same++;
                        else { different++; if (shown++ < 6) { int at = 0; while (at < la.Length && at < lb.Length && la[at] == lb[at]) at++; at = Math.Max(0, at - 60);
                            Console.WriteLine("DIFF game " + k + " " + mine.Id + " " + skill.Id + " turn " + g.Turn + " nodes " + na + "/" + nb + "\n  game:   " + la.Substring(0, Math.Min(150, la.Length)) + " ..." + la.Substring(at, Math.Min(200, la.Length - at)) + "\n  helper: " + lb.Substring(0, Math.Min(150, lb.Length)) + " ..." + lb.Substring(at, Math.Min(200, lb.Length - at))); } }
                        task = da != null ? da.Action.Resolve(tasks) : tasks.FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.END_TURN) ?? LocalBot.Choose(tasks);
                    }
                }
                try
                {
                    if (task is ChooseTask choice) { var d = g.GetPendingDecisions().First(x => x.ControllerId == owner.Id); if (!g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, choice.Choices), out _)) g.Process(task); }
                    else if (!g.Process(task)) break;
                }
                catch (Exception e) { Console.WriteLine("engine stopped game " + k + ": " + e.GetType().Name + " " + e.Message); break; }
            }
        }
        double Avg(string key) => remoteLog.Count == 0 ? 0 : remoteLog.Select(l => System.Text.RegularExpressions.Regex.Match(l, key + "=([0-9.]+)")).Where(m => m.Success).Select(m => double.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Average();
        if (kill) { Console.WriteLine("KILL killed " + killed + " answered " + survived + " by the in-game AI " + fellBack); client.Dispose(); return killed > 0 && killed == survived ? 0 : 1; }
        int decisions = same + different;
        Console.WriteLine("RESULT games " + games + " decisions " + decisions + " same " + same + " different " + different + " fellBack " + fellBack + " nodes " + nodesTotal
            + " | ms/decision in-process " + (inGame / Math.Max(1, decisions)).ToString("F0") + " helper " + (remote / Math.Max(1, decisions)).ToString("F0")
            + " | caller's thread ms in-process " + (mainLocal / Math.Max(1, decisions)).ToString("F2") + " helper " + (mainRemote / Math.Max(1, decisions)).ToString("F2")
            + " | save " + Avg("saveMs").ToString("F1") + " load " + Avg("loadMs").ToString("F1") + " begin " + Avg("beginMs").ToString("F1") + " KB " + (Avg("bytes") / 1024).ToString("F0") + " helperMB " + Avg("helperMB").ToString("F0"));
        client.Dispose();
        return different == 0 && decisions > 0 ? 0 : 1;
    }
}
