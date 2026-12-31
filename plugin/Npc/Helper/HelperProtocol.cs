using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal enum HelperCommand : byte { Match = 1, Begin, Configure, Start, PlanCap, StopOffload, StopSearch, StopValidation }

// What it takes to build this match's opponent again in the helper: the same inputs the game built it from.
internal sealed class HelperPilotSpec
{
    public NpcProfile Profile;                 // the match's profile (GoldenContext)
    public NpcProfile[] Variants;              // each search variant's own tuned profile, by SkilledVariant; [0] is the plain pilot
    public DeckPlan Plan;
    public SkillProfile Skill;                 // null: a plain golden pilot
    public int MatchSeed;
    public string RollId;
    public bool Guarded, ParallelLethal;
    public PopulationDeck[] Population, ClassicPopulation, ArenaPopulation;

    private static readonly SkilledVariant[] All = { SkilledVariant.None, SkilledVariant.NoReply, SkilledVariant.NoLethal, SkilledVariant.NoReply | SkilledVariant.NoLethal };

    internal static HelperPilotSpec From(IGoldenPilot pilot, NpcProfile profile)
    {
        var guard = pilot as GuardedSkilledPilot;
        if (guard != null) pilot = guard.Disabled ? guard.Plain : guard.Skilled;
        var spec = new HelperPilotSpec { Profile = profile, Variants = new NpcProfile[All.Length], Guarded = guard != null && !guard.Disabled, ParallelLethal = GoldenPilot.ParallelLethalEnabled,
            Population = NpcWorldHooks.Population?.Invoke()?.ToArray(), ClassicPopulation = NpcWorldHooks.ClassicPopulation?.Invoke()?.ToArray(),
            ArenaPopulation = NpcWorldHooks.ArenaPopulation?.Invoke()?.ToArray() };
        if (pilot is GoldenPilot golden) { spec.Variants[0] = golden.Profile; spec.Plan = golden.Plan; return spec; }
        if (!(pilot is SkilledPilot skilled)) throw new NotSupportedException("AI helper cannot run pilot " + pilot?.GetType().Name);
        for (int i = 0; i < All.Length; i++) spec.Variants[i] = (skilled.Variant(All[i]) as GoldenPilot)?.Profile;
        if (spec.Variants[0] == null) throw new NotSupportedException("AI helper needs a golden pilot.");
        spec.Plan = skilled.Plan; spec.Skill = skilled.Skill; spec.MatchSeed = skilled.MatchSeed;
        spec.RollId = skilled.Profile.SkillRollId ?? skilled.Profile.Id;
        return spec;
    }

    internal IFrameSlicedGoldenPilot Build(Action<string> log)
    {
        if (Skill == null) return new GoldenPilot(Variants[0], Plan);
        var skilled = new SkilledPilot(Skill, MatchSeed, Plan, v => new GoldenPilot(Variants[Array.IndexOf(All, v)], Plan), RollId);
        return Guarded ? (IFrameSlicedGoldenPilot)new GuardedSkilledPilot(Profile.Id, skilled, skilled.Inner, log) : skilled;
    }
}

// Everything the turn runner reads from a decision job, as one immutable message.
internal sealed class HelperState
{
    public int Decision, Ack;                  // the decision, and the last command the helper had finished when it sent this
    public string BeginFault, Fault;           // BeginFault: this decision never started here, use the in-game AI
    public bool Done, Running, HasInnerBackground, InnerBackgroundActive, HasInnerLethal, LethalActive, NeedsPlanCap, OwnerExhausted,
        UsedLatePool, StopCutWork, PlanReused, Validating, LethalPlausible;
    public int OwnerNodes, LethalNodes, ValidationNodes, BackgroundNodes, Deepest;
    public double FinishedAgo = -1;            // milliseconds since the worker stopped, -1 if it has not
    public string LethalResult = "unavailable";
    public BotAction[] Candidates;
    public GoldenDecision Result, Reply;       // Reply: what StopSearch or StopValidation returned
    public string[] Faults;
    public double LoadMs, BeginMs, MemoryMB;
}

internal static class HelperPipe
{
    internal const string Hello = "SoloStone AI helper 1";
    private const int MaxFrame = 128 * 1024 * 1024;
    internal static void Send(Stream stream, byte[] data, int length)
    {
        var head = BitConverter.GetBytes(length);
        lock (stream) { stream.Write(head, 0, 4); stream.Write(data, 0, length); stream.Flush(); }
    }
    internal static byte[] Receive(Stream stream)
    {
        var head = Exactly(stream, 4); if (head == null) return null;
        int length = BitConverter.ToInt32(head, 0);
        if (length < 0 || length > MaxFrame) throw new InvalidDataException("AI helper frame " + length);
        return Exactly(stream, length) ?? throw new EndOfStreamException();
    }
    private static byte[] Exactly(Stream stream, int length)
    {
        var data = new byte[length]; int at = 0;
        while (at < length)
        {
            int n = stream.Read(data, at, length - at);
            if (n <= 0) { if (at == 0) return null; throw new EndOfStreamException(); }
            at += n;
        }
        return data;
    }
}
