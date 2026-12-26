using System;
using System.Collections.Generic;
using System.Linq;
using SoloStone.Mercenaries.Bounty;

public sealed class LocalMercenaryTraining
{
    public string SessionId;
    public long StartedUtcTicks;
    public int XpPerHour, XpPool;
    internal LocalMercenaryTraining Copy() => (LocalMercenaryTraining)MemberwiseClone();
    internal bool Valid() => !string.IsNullOrWhiteSpace(SessionId) && SessionId.Length <= 64 &&
        StartedUtcTicks > 0 && StartedUtcTicks <= DateTime.MaxValue.Ticks && XpPerHour > 0 && XpPool > 0;
}

public sealed class LocalMercenaryTaskProgress
{
    public int TaskId, Progress;
    public bool Claimed;
    public List<string> Receipts = new List<string>();
    internal LocalMercenaryTaskProgress Copy() => new LocalMercenaryTaskProgress
        { TaskId = TaskId, Progress = Progress, Claimed = Claimed, Receipts = Receipts.ToList() };
    internal CampfireProgress ToRuleProgress() => new CampfireProgress(TaskId, Progress, Claimed, Receipts);
    internal void Adopt(CampfireProgress progress)
    { Progress = progress.Progress; Claimed = progress.Claimed; Receipts = progress.Receipts.ToList(); }
    internal bool Valid() => TaskId > 0 && Progress >= 0 && Receipts != null && Receipts.Count <= Progress &&
        Receipts.All(id => !string.IsNullOrWhiteSpace(id) && id.Length <= 128) && Receipts.Distinct(StringComparer.Ordinal).Count() == Receipts.Count;
}

public sealed partial class LocalMercenaryProgress
{
    public LocalMercenaryTraining Training;
    public List<LocalMercenaryTaskProgress> Tasks = new List<LocalMercenaryTaskProgress>();
    public bool ShouldSerializeTraining() => Training != null;
    public bool ShouldSerializeTasks() => Tasks.Count != 0;
    internal bool ValidActivities() => (Training == null || Training.Valid()) && Tasks != null &&
        Tasks.All(t => t != null && t.Valid()) && Tasks.Select(t => t.TaskId).Distinct().Count() == Tasks.Count;
}

internal sealed class MercenariesTrainingRules
{
    internal readonly int Slots, XpPerHour, XpPool;
    internal MercenariesTrainingRules(int slots, int xpPerHour, int xpPool)
    {
        if (slots < 0 || xpPerHour <= 0 || xpPool <= 0) throw new ArgumentException("Invalid training rules.");
        Slots = slots; XpPerHour = xpPerHour; XpPool = xpPool;
    }
}

internal sealed class MercenaryPersonalTaskDefinition
{
    internal readonly int MercenaryId;
    internal readonly CampfireTask Task;
    internal readonly long CoinReward;
    internal readonly int PrerequisiteTaskId;
    internal MercenaryPersonalTaskDefinition(int mercenaryId, CampfireTask task, long coinReward, int prerequisiteTaskId = 0)
    {
        if (mercenaryId <= 0 || task == null || task.RequiredPartyMember != mercenaryId || coinReward < 0 || prerequisiteTaskId < 0 || prerequisiteTaskId == task.Id)
            throw new ArgumentException("Invalid personal Mercenaries task.");
        MercenaryId = mercenaryId; Task = task; CoinReward = coinReward; PrerequisiteTaskId = prerequisiteTaskId;
    }
}

internal sealed class MercenariesTaskCatalog
{
    private readonly Dictionary<int, MercenaryPersonalTaskDefinition> tasks;
    internal MercenariesTaskCatalog(IEnumerable<MercenaryPersonalTaskDefinition> definitions)
    {
        var rows = definitions?.ToArray() ?? throw new ArgumentNullException(nameof(definitions));
        if (rows.Any(r => r == null) || rows.Select(r => r.Task.Id).Distinct().Count() != rows.Length)
            throw new ArgumentException("Invalid personal task catalog.");
        tasks = rows.ToDictionary(r => r.Task.Id);
        foreach (var row in rows) {
            var seen = new HashSet<int> { row.Task.Id };
            var current = row;
            while (current.PrerequisiteTaskId != 0) {
                if (!seen.Add(current.PrerequisiteTaskId) || !tasks.TryGetValue(current.PrerequisiteTaskId, out var previous)
                    || previous.MercenaryId != row.MercenaryId) throw new ArgumentException("Invalid Mercenaries task chain.");
                current = previous;
            }
        }
    }
    internal MercenaryPersonalTaskDefinition Find(int owner, int taskId) =>
        tasks.TryGetValue(taskId, out var def) && def.MercenaryId == owner ? def : null;
    internal MercenaryPersonalTaskDefinition Require(int owner, int taskId) => Find(owner, taskId)
        ?? throw new ArgumentException("Task was not admitted for this Mercenary.");
}

// The trusted encounter adapter supplies task definitions, optional action
// events, and the original local bounty training bonus. Win/clear evidence is
// generated from the profile's own run and fight id, not a UI result request.
internal sealed class MercenariesSettlementProgression
{
    internal readonly MercenariesTaskCatalog Tasks;
    internal readonly long NowUtcTicks, TrainingBonusTicks;
    internal readonly IReadOnlyList<CampfireEvent> ActionEvents;
    internal MercenariesSettlementProgression(MercenariesTaskCatalog tasks, long nowUtcTicks = 0,
        long trainingBonusTicks = 0, IEnumerable<CampfireEvent> actionEvents = null)
    {
        if (nowUtcTicks < 0 || nowUtcTicks > DateTime.MaxValue.Ticks || trainingBonusTicks < 0 ||
            (trainingBonusTicks > 0 && nowUtcTicks == 0))
            throw new ArgumentException("Invalid Mercenaries settlement clock.");
        var events = (actionEvents ?? Enumerable.Empty<CampfireEvent>()).ToArray();
        if (events.Any(e => e == null)) throw new ArgumentException("Null combat event.");
        Tasks = tasks; NowUtcTicks = nowUtcTicks; TrainingBonusTicks = trainingBonusTicks;
        ActionEvents = Array.AsReadOnly(events);
    }
}

internal sealed class MercenariesTrainingClaim
{
    internal long XpGranted, TotalExperience;
    internal string NextSessionId;
}

public sealed partial class LocalProfile
{
    private static void CheckTrainingClock(long now)
    {
        if (now <= 0 || now > DateTime.MaxValue.Ticks) throw new ArgumentOutOfRangeException(nameof(now));
    }

    private static LocalMercenaryTraining NewTraining(MercenariesTrainingRules rules, long now) =>
        new LocalMercenaryTraining { SessionId = Guid.NewGuid().ToString("N"), StartedUtcTicks = now,
            XpPerHour = rules.XpPerHour, XpPool = rules.XpPool };

    internal string StartMercenaryTraining(MercenariesProgressionCatalog catalog, MercenariesTrainingRules rules,
        int mercId, long nowUtcTicks) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        CheckTrainingClock(nowUtcTicks);
        catalog.Require(mercId);
        var state = RequireMercenaries(next);
        var row = RequireOwnedMercenary(state, mercId);
        if (row.Training != null || row.Experience >= catalog.MaximumExperience ||
            state.Collection.Count(m => m.Owned && m.Training != null) >= rules.Slots)
            throw new InvalidOperationException("Mercenary cannot enter the Training Grounds.");
        row.Training = NewTraining(rules, nowUtcTicks);
        return row.Training.SessionId;
    });

    private static LocalMercenaryTraining MatchingTraining(LocalMercenaryProgress row, string session)
    {
        if (row.Training == null || row.Training.SessionId != session)
            throw new InvalidOperationException("Training session no longer exists.");
        return row.Training;
    }

    internal void StopMercenaryTraining(int mercId, string sessionId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
        MatchingTraining(row, sessionId);
        row.Training = null;
        return 0;
    });

    // The historical session rate/pool remain fixed until collection. The next
    // session uses current admitted rules; stale UI clicks cannot collect twice.
    internal MercenariesTrainingClaim CollectMercenaryTraining(MercenariesProgressionCatalog catalog,
        MercenariesTrainingRules rules, int mercId, string sessionId, long nowUtcTicks) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        CheckTrainingClock(nowUtcTicks);
        catalog.Require(mercId);
        var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
        var session = MatchingTraining(row, sessionId);
        if (nowUtcTicks < session.StartedUtcTicks) throw new InvalidOperationException("Training clock moved backwards.");
        long remaining = Math.Max(0, catalog.MaximumExperience - row.Experience);
        long earned = Math.Min(remaining, TrainingGrounds.AccruedXp(session.StartedUtcTicks, nowUtcTicks, session.XpPerHour, session.XpPool));
        if (remaining > 0 && earned == 0) throw new InvalidOperationException("Training has not earned any XP yet.");
        row.Experience += earned;
        row.Training = row.Experience >= catalog.MaximumExperience || rules.Slots == 0 ? null : NewTraining(rules, nowUtcTicks);
        return new MercenariesTrainingClaim { XpGranted = earned, TotalExperience = row.Experience, NextSessionId = row.Training?.SessionId };
    });

    internal void AcceptMercenaryTask(MercenariesTaskCatalog catalog, int mercId, int taskId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var def = catalog.Require(mercId, taskId);
        var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
        if (def.PrerequisiteTaskId != 0 && !row.Tasks.Any(t => t.TaskId == def.PrerequisiteTaskId && t.Claimed))
            throw new InvalidOperationException("Previous personal task must be claimed.");
        if (row.Tasks.Any(t => t.TaskId == taskId)) throw new InvalidOperationException("Task is already accepted or claimed.");
        row.Tasks.Add(new LocalMercenaryTaskProgress { TaskId = taskId });
        return 0;
    });

    internal long ClaimMercenaryTask(MercenariesTaskCatalog catalog, int mercId, int taskId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var def = catalog.Require(mercId, taskId);
        var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
        var task = row.Tasks.FirstOrDefault(t => t.TaskId == taskId) ?? throw new InvalidOperationException("Task was not accepted.");
        task.Adopt(CampfireTasks.Claim(def.Task, task.ToRuleProgress()));
        row.Coins = checked(row.Coins + def.CoinReward);
        return row.Coins;
    });

    private static void ApplyMercenariesSettlementProgression(LocalMercenariesState state, LocalMercenariesRun run,
        string fightId, bool bountyCleared, MercenariesSettlementProgression progression)
    {
        if (progression == null || run.DebugTainted) return;
        if (bountyCleared && progression.TrainingBonusTicks > 0)
            foreach (var row in state.Collection.Where(m => m.Owned && m.Training != null))
            {
                var t = row.Training;
                t.StartedUtcTicks = TrainingGrounds.Accelerate(t.StartedUtcTicks, progression.NowUtcTicks,
                    t.XpPerHour, t.XpPool, progression.TrainingBonusTicks, false);
            }
        if (progression.Tasks == null) return;
        var events = new List<CampfireEvent> {
            new CampfireEvent(fightId + ":win", CampfireObjective.CombatWin, 1, run.BountyId, run.Party) };
        if (bountyCleared) events.Add(new CampfireEvent(fightId + ":clear", CampfireObjective.BountyClear, 1, run.BountyId, run.Party));
        foreach (var e in progression.ActionEvents)
        {
            if (e.Objective == CampfireObjective.CombatWin || e.Objective == CampfireObjective.BountyClear ||
                e.BountyId != run.BountyId || !e.Party.SequenceEqual(run.Party) ||
                !e.ReceiptId.StartsWith(fightId + ":action:", StringComparison.Ordinal))
                throw new ArgumentException("Combat task event does not belong to the settling encounter.");
            events.Add(e);
        }
        if (events.Select(e => e.ReceiptId).Distinct(StringComparer.Ordinal).Count() != events.Count)
            throw new ArgumentException("Duplicate event receipts in the settling encounter.");
        foreach (var merc in state.Collection.Where(m => m.Owned))
            foreach (var task in merc.Tasks.Where(t => !t.Claimed))
            {
                var def = progression.Tasks.Find(merc.Id, task.TaskId);
                if (def == null) continue; // A withheld/changed catalog entry never grants progress.
                var record = task.ToRuleProgress();
                foreach (var e in events) record = CampfireTasks.Apply(def.Task, record, e);
                task.Adopt(record);
            }
    }
}
