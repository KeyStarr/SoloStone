#if ENGINE_SOURCE
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using EngineGame = SabberStoneCore.Model.Game;

// The opponent's search in its own program (tools/ai-helper), so its garbage is never collected by the game's runtime.
// The game stays the referee: the helper only answers with a move, which is resolved against the live legal options as before.
// Whatever goes wrong here (no helper, an opponent or position that cannot be sent, a crash), the in-game AI takes the decision.
internal static class NpcHelper
{
    internal static Func<ProcessStartInfo> Launch;     // null: no helper
    internal static Action<string> Log;
    private static readonly object gate = new object();
    private static HelperClient client;
    private static IGoldenPilot sentPilot;
    private static bool sentOk;
    private static int failures;
    internal const int MaxFailures = 3;

    // Starts the helper ahead of the first decision; it loads the cards and warms up on its own.
    internal static void Warm()
    {
        if (Launch == null) return;
        ThreadPool.QueueUserWorkItem(_ => { try { Client(); } catch (Exception error) { Say("start failed: " + error.Message); } });
    }
    private static void Say(string line) { try { Log?.Invoke("AI_HELPER " + line); } catch (Exception) { } }

    private static HelperClient Client()
    {
        lock (gate)
        {
            if (client != null && !client.Dead) return client;
            if (client != null) { failures++; Say("lost: " + client.DeadReason); client.Dispose(); client = null; }
            if (failures >= MaxFailures) return null;
            sentPilot = null;
            try { return client = new HelperClient(Launch(), Say); }
            catch (Exception error) { failures = MaxFailures; Say("could not start: " + error.GetType().Name + ": " + error.Message); return null; }
        }
    }

    // Main thread. Null: this decision belongs to the in-game AI.
    internal static IGoldenDecisionJob TryBegin(IGoldenPilot pilot, EngineGame game, int owner, DeckStyle style, GoldenContext context,
        Func<IGoldenDecisionJob> local, Action<string> faults)
    {
        if (Launch == null || failures >= MaxFailures) return null;
        try
        {
            HelperClient active;
            // Never wait for a helper that is still starting.
            if (!Monitor.TryEnter(gate)) return null;
            try { active = client; } finally { Monitor.Exit(gate); }
            if (active == null || active.Dead) { Warm(); return null; }
            if (!active.Ready) return null;
            if (!ReferenceEquals(sentPilot, pilot))
            {
                sentPilot = pilot; sentOk = false;
                var spec = HelperPilotSpec.From(pilot, context.NpcProfile); active.SendMatch(spec); sentOk = true;
            }
            if (!sentOk) return null;
            return new RemoteDecisionJob(active, game, owner, style, context, local, faults, Say);
        }
        catch (Exception error) when (!(error is OutOfMemoryException)) { Say("not used: " + error.GetType().Name + ": " + error.Message); return null; }
    }

    internal static void Stop() { lock (gate) { client?.Dispose(); client = null; } }
}

internal sealed class HelperClient : IDisposable
{
    private readonly Process process;
    private readonly Stream input, output;
    private readonly BlockingCollection<Func<byte[]>> outbox = new BlockingCollection<Func<byte[]>>();
    private readonly Action<string> log;
    private volatile bool ready;
    private volatile string dead;
    private int commands, decisions;
    private volatile RemoteDecisionJob current;
    internal bool Ready => ready;
    internal bool Dead => dead != null;
    internal string DeadReason => dead;

    internal HelperClient(ProcessStartInfo start, Action<string> log)
    {
        this.log = log;
        start.UseShellExecute = false; start.CreateNoWindow = true;
        start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
        var clock = Stopwatch.StartNew();
        process = Process.Start(start);
        input = process.StandardInput.BaseStream; output = process.StandardOutput.BaseStream;
        Run("AI helper reader", () =>
        {
            string hello = Encoding.UTF8.GetString(HelperPipe.Receive(output) ?? throw new EndOfStreamException("helper closed before it was ready"));
            string expected = HelperPipe.Hello + " " + typeof(EngineGame).Module.ModuleVersionId.ToString("N");
            if (!hello.StartsWith(expected, StringComparison.Ordinal)) throw new InvalidDataException("different engine: " + hello);
            ready = true; log("ready in " + clock.ElapsedMilliseconds + " ms; " + hello.Substring(expected.Length).Trim());
            while (true)
            {
                var frame = HelperPipe.Receive(output) ?? throw new EndOfStreamException("helper closed");
                current?.Receive(HelperGraph.Read<HelperState>(frame));
            }
        });
        Run("AI helper writer", () =>
        {
            foreach (var make in outbox.GetConsumingEnumerable()) { var frame = make(); if (frame != null) HelperPipe.Send(input, frame, frame.Length); }
        });
        Run("AI helper log", () => { string line; while ((line = process.StandardError.ReadLine()) != null) log("says: " + line); }, false);
    }

    private void Run(string name, Action body, bool fatal = true) => new Thread(() =>
    {
        try { body(); }
        catch (Exception error) { if (fatal) Fail(error.GetType().Name + ": " + error.Message); }
    }) { IsBackground = true, Name = name }.Start();

    internal void KillForTest() { process.Kill(); }
    internal void Fail(string reason)
    {
        if (dead == null) dead = reason;
        ready = false;
        try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
        current?.Wake();
    }

    internal static byte[] Frame(HelperCommand command, int id, Action<BinaryWriter> body = null)
    {
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream, Encoding.UTF8)) { w.Write((byte)command); w.Write(id); body?.Invoke(w); w.Flush(); return stream.ToArray(); }
    }
    // Commands leave in order from one thread, so the game never waits on the pipe. A null frame sends nothing.
    internal int Post(HelperCommand command, Action<BinaryWriter> body = null)
    {
        int id = Interlocked.Increment(ref commands);
        outbox.Add(() => Frame(command, id, body));
        return id;
    }
    // The spec is read here, on the game's thread; only the sending is deferred.
    internal void SendMatch(HelperPilotSpec spec) { var data = HelperGraph.Write(spec); Post(HelperCommand.Match, w => w.Write(data)); }
    internal int Attach(RemoteDecisionJob job) { current = job; return ++decisions; }
    public void Dispose() { Fail("stopped"); outbox.CompleteAdding(); }
}

// One decision in the helper, behind the interface the turn runner already uses for its background worker.
internal sealed class RemoteDecisionJob : IGoldenDecisionJob, INpcThinkingCandidates, INpcSearchContinuation, INpcPassValidation,
    INpcPlanNodeCap, INpcOffloadSearch, INpcSearchDepth, INpcLethalBound
{
    private const int ReplyMilliseconds = 3000;
    private static readonly BotAction[] NoActions = new BotAction[0];
    private readonly HelperClient client;
    private readonly Func<IGoldenDecisionJob> makeLocal;
    private readonly Action<string> faults, log;
    private readonly int decision, beginId;
    private readonly object signal = new object();
    private readonly Queue<string> pendingFaults = new Queue<string>();
    private readonly double began;
    private volatile string beginFault;
    private volatile HelperState state = new HelperState();
    private double finishedAt = -1, copyMs, saveMs;
    private int startId, savedBytes;
    private bool logged;
    private Func<double> clock = Now;
    private int ownerBudget = int.MaxValue, lethalBudget = int.MaxValue;
    private Func<int> planCap;
    // Set once if the helper cannot finish this decision: from then on every call goes to the in-game AI.
    private IGoldenDecisionJob local;
    private INpcOffloadSearch LocalOffload => local as INpcOffloadSearch;

    private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    internal RemoteDecisionJob(HelperClient client, EngineGame game, int owner, DeckStyle style, GoldenContext context,
        Func<IGoldenDecisionJob> makeLocal, Action<string> faults, Action<string> log)
    {
        this.client = client; this.makeLocal = makeLocal; this.faults = faults; this.log = log;
        began = Now();
        // The copy is made here, at the decision; writing it out happens on the sending thread. An exact copy starts an empty
        // packet log, and the AI's memory of public cards reads that log, so the (append-only) entries go along.
        var copy = game.CloneExact(history: true);
        if (game.PowerHistory != null && copy.PowerHistory != null) { copy.PowerHistory.Full.Clear(); copy.PowerHistory.Full.AddRange(game.PowerHistory.Full); }
        copyMs = Now() - began;
        decision = client.Attach(this);
        beginId = client.Post(HelperCommand.Begin, w =>
        {
            byte[] data;
            double start = Now();
            try { data = copy.SaveSnapshot(); }
            catch (Exception error) when (!(error is OutOfMemoryException)) { data = new byte[0]; beginFault = "save " + error.GetType().Name + ": " + error.Message; Wake(); }
            saveMs = Now() - start; savedBytes = data.Length;
            w.Write(decision); w.Write(owner); w.Write((int)style); w.Write(context.Turn); w.Write(context.DecisionIndex); w.Write(context.ArtificialSeed);
            w.Write(data.Length); w.Write(data);
        });
        startId = beginId;
    }

    internal void Wake() { lock (signal) Monitor.PulseAll(signal); }
    // Reader thread.
    internal void Receive(HelperState next)
    {
        if (next.Decision != decision) return;
        lock (signal)
        {
            finishedAt = next.FinishedAgo < 0 ? -1 : clock() - next.FinishedAgo;
            if (next.Faults != null) foreach (var line in next.Faults) pendingFaults.Enqueue(line);
            if (next.BeginFault != null) beginFault = next.BeginFault;
            state = next;
            Monitor.PulseAll(signal);
        }
    }
    private void DrainFaults()
    {
        while (true)
        {
            string line;
            lock (signal) { if (pendingFaults.Count == 0) return; line = pendingFaults.Dequeue(); }
            faults?.Invoke(line);
        }
    }
    // Main thread only: it reads the live game.
    private bool UseLocal()
    {
        if (local != null) return true;
        string reason = beginFault ?? (client.Dead ? client.DeadReason : null);
        if (reason == null || IsRemoteDone) return false;
        log("decision " + decision + " taken by the in-game AI: " + reason);
        local = makeLocal();
        LocalOffload?.ConfigureOffload(clock, ownerBudget, lethalBudget);
        if (planCap != null) (local as INpcPlanNodeCap)?.CapPlanNodes(planCap);
        return true;
    }
    private bool IsRemoteDone => state.Done && state.Result != null;
    private void LogOnce()
    {
        if (logged) return;
        logged = true;
        var s = state;
        log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "decision={0} copyMs={1:F2} saveMs={2:F1} bytes={3} loadMs={4:F1} beginMs={5:F1} totalMs={6:F0} nodes={7} helperMB={8:F0}",
            decision, copyMs, saveMs, savedBytes, s.LoadMs, s.BeginMs, Now() - began, s.OwnerNodes + s.LethalNodes + s.BackgroundNodes, s.MemoryMB));
    }

    public bool IsDone => local != null ? local.IsDone : IsRemoteDone;
    public GoldenDecision Result { get { if (local != null) return local.Result; DrainFaults(); LogOnce(); return state.Result; } }
    public string LethalResult => local != null ? local.LethalResult : state.LethalResult;
    public bool PlanReused => local != null ? local.PlanReused : state.PlanReused;
    public void StepNode()
    {
        if (local != null) { local.StepNode(); return; }
        if (!IsDone && !OffloadRunning) StartOffload(NpcTurnRunner.TurnSearchMilliseconds, Validating, double.PositiveInfinity);
    }
    public IReadOnlyList<BotAction> Candidates => local != null ? (local as INpcThinkingCandidates)?.Candidates ?? NoActions : state.Candidates ?? NoActions;
    public int Deepest => local != null ? (local as INpcSearchDepth)?.Deepest ?? 0 : state.Deepest;
    // Asked before the helper has read the position. It only unlocks the reserve for a win found after the 45 s search window.
    public bool LethalPlausible => local != null ? (local as INpcLethalBound)?.LethalPlausible == true : state.LethalPlausible;

    public void CapPlanNodes(Func<int> cap) { planCap = cap; if (local != null) (local as INpcPlanNodeCap)?.CapPlanNodes(cap); }
    public void ConfigureOffload(Func<double> clock, int ownerBudget, int lethalBudget)
    {
        this.clock = clock ?? Now; this.ownerBudget = ownerBudget; this.lethalBudget = lethalBudget;
        if (local != null) LocalOffload?.ConfigureOffload(clock, ownerBudget, lethalBudget);
        else startId = client.Post(HelperCommand.Configure, w => { w.Write(ownerBudget); w.Write(lethalBudget); });
    }
    // Until the helper has answered the last command, the decision counts as running, so the runner just waits for the next frame.
    private bool Answered => state.Ack >= startId;
    public bool OffloadRunning
    {
        get
        {
            if (local != null) return LocalOffload?.OffloadRunning == true;
            if (beginFault != null || client.Dead || IsRemoteDone) return false;
            return !Answered || state.Running;
        }
    }
    public bool HasInnerBackground => local != null ? LocalOffload?.HasInnerBackground == true : state.HasInnerBackground;
    public bool InnerBackgroundActive => local != null ? LocalOffload?.InnerBackgroundActive == true : !client.Dead && state.InnerBackgroundActive;
    public bool HasInnerLethalSearch => local != null ? LocalOffload?.HasInnerLethalSearch == true : state.HasInnerLethal;
    public bool LethalActive => local != null ? LocalOffload?.LethalActive == true : state.LethalActive;
    public bool NeedsPlanCap => local != null ? LocalOffload?.NeedsPlanCap == true : Answered && state.NeedsPlanCap;
    public bool OwnerBudgetExhausted => local != null ? LocalOffload?.OwnerBudgetExhausted == true : Answered && state.OwnerExhausted;
    public bool UsedLatePool => local != null ? LocalOffload?.UsedLatePool == true : state.UsedLatePool;
    public bool LastStopCutWork => local != null ? LocalOffload?.LastStopCutWork == true : state.StopCutWork;
    public int WorkerOwnerNodes => local != null ? LocalOffload?.WorkerOwnerNodes ?? 0 : state.OwnerNodes;
    public int WorkerLethalNodes => local != null ? LocalOffload?.WorkerLethalNodes ?? 0 : state.LethalNodes;
    public int WorkerValidationNodes => local != null ? LocalOffload?.WorkerValidationNodes ?? 0 : state.ValidationNodes;
    public int InnerBackgroundNodes => local != null ? LocalOffload?.InnerBackgroundNodes ?? 0 : state.BackgroundNodes;
    public double WorkerFinishedAt { get { if (local != null) return LocalOffload?.WorkerFinishedAt ?? -1; lock (signal) return finishedAt; } }
    public void ProvidePlanCap(int cap)
    {
        if (local != null) LocalOffload?.ProvidePlanCap(cap);
        else startId = client.Post(HelperCommand.PlanCap, w => w.Write(cap));
    }
    public void StartOffload(double windowMilliseconds, bool validationMode, double nominalWindowMilliseconds)
    {
        if (UseLocal()) { LocalOffload?.StartOffload(windowMilliseconds, validationMode, nominalWindowMilliseconds); return; }
        if (IsDone || OffloadRunning && Answered) return;
        startId = client.Post(HelperCommand.Start, w => { w.Write(windowMilliseconds); w.Write(validationMode); w.Write(nominalWindowMilliseconds); });
    }
    public void PollOffload()
    {
        if (UseLocal()) { LocalOffload?.PollOffload(); return; }
        DrainFaults();
        if (state.Fault != null && !IsRemoteDone) throw new InvalidOperationException(state.Fault);
    }
    public void StopOffload()
    {
        if (local != null) { LocalOffload?.StopOffload(); return; }
        if (!IsDone && !client.Dead) client.Post(HelperCommand.StopOffload);
        DrainFaults();
    }

    public bool Validating => local != null ? (local as INpcPassValidation)?.Validating == true : Answered && state.Validating && !IsRemoteDone;
    public GoldenDecision StopSearch(SearchStop stop) => local != null ? (local as INpcSearchContinuation)?.StopSearch(stop)
        : Ask(HelperCommand.StopSearch, w => w.Write((int)stop), () => (local as INpcSearchContinuation)?.StopSearch(stop));
    public GoldenDecision StopValidation() => local != null ? (local as INpcPassValidation)?.StopValidation()
        : Ask(HelperCommand.StopValidation, null, () => (local as INpcPassValidation)?.StopValidation());
    // The one place the game waits: the search time is over and its best line is needed now (the in-game worker is joined here too).
    private GoldenDecision Ask(HelperCommand command, Action<BinaryWriter> body, Func<GoldenDecision> instead)
    {
        if (IsRemoteDone) return Result;
        if (UseLocal()) return instead();
        int id = startId = client.Post(command, body);
        var wait = Stopwatch.StartNew();
        lock (signal)
            while (state.Ack < id && beginFault == null && !client.Dead)
            {
                int left = ReplyMilliseconds - (int)wait.ElapsedMilliseconds;
                if (left <= 0) break;
                Monitor.Wait(signal, left);
            }
        if (state.Ack < id && beginFault == null && !client.Dead) client.Fail("no answer in " + ReplyMilliseconds + " ms");
        if (UseLocal()) return instead();
        DrainFaults();
        if (state.Fault != null && !IsRemoteDone) throw new InvalidOperationException(state.Fault);
        LogOnce();
        return IsRemoteDone ? state.Result : state.Reply;
    }
}
#endif
