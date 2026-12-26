using System;
using System.Collections.Generic;
using System.Linq;
using SoloStone.Mercenaries.Bounty;

// Original daily visitor rules. The local calendar, reward pace and admitted
// accessible bounty list are supplied by the mode host, not derived from client tables.
public enum MercenariesDailyQuestStatus { Offered, Accepted, Complete, Claimed, Declined }

public sealed class LocalMercenariesDailyQuest
{
    public string QuestId;
    public int DayKey, Slot, VisitorId, RequiredMercenaryId, BountyId;
    public long RewardCoins;
    public MercenariesDailyQuestStatus Status;
    public string CompletionFightId;
    public bool ShouldSerializeCompletionFightId() => CompletionFightId != null;
    internal LocalMercenariesDailyQuest Copy() => (LocalMercenariesDailyQuest)MemberwiseClone();
    internal bool Valid() => !string.IsNullOrWhiteSpace(QuestId) && QuestId.Length <= 64
        && LocalMercenariesDaily.ValidDay(DayKey) && Slot >= 0 && Slot < 20 && VisitorId > 0
        && RequiredMercenaryId > 0 && VisitorId != RequiredMercenaryId && BountyId > 0 && RewardCoins >= 0
        && Enum.IsDefined(typeof(MercenariesDailyQuestStatus), Status)
        && ((Status == MercenariesDailyQuestStatus.Complete || Status == MercenariesDailyQuestStatus.Claimed)
            ? !string.IsNullOrWhiteSpace(CompletionFightId) && CompletionFightId.Length <= 64
            : CompletionFightId == null);
}

public sealed class LocalMercenariesDaily
{
    public int DayKey;
    public List<LocalMercenariesDailyQuest> Quests = new List<LocalMercenariesDailyQuest>();
    internal LocalMercenariesDaily Copy() => new LocalMercenariesDaily { DayKey = DayKey, Quests = Quests.Select(q => q.Copy()).ToList() };
    internal static int Day(DateTime date) => date.Year * 10000 + date.Month * 100 + date.Day;
    internal static bool ValidDay(int day)
    {
        try { var date = new DateTime(day / 10000, day / 100 % 100, day % 100); return Day(date) == day; }
        catch (ArgumentOutOfRangeException) { return false; }
    }
    internal void Validate()
    {
        if (!ValidDay(DayKey) || Quests == null || Quests.Count > 120 || Quests.Any(q => q == null || !q.Valid() || q.DayKey > DayKey)
            || Quests.Select(q => q.QuestId).Distinct(StringComparer.Ordinal).Count() != Quests.Count
            || Quests.Select(q => (q.DayKey, q.Slot)).Distinct().Count() != Quests.Count
            || Quests.Select(q => (q.DayKey, q.VisitorId)).Distinct().Count() != Quests.Count
            || Quests.Any(q => q.DayKey < DayKey && q.Status == MercenariesDailyQuestStatus.Offered))
            throw new InvalidOperationException("Invalid local Mercenaries daily visitor state.");
    }
}

internal sealed class MercenariesDailyRules
{
    internal int Slots { get; }
    internal long RewardCoins { get; }
    internal int ActiveLimit { get; }
    internal MercenariesDailyRules(int slots, long rewardCoins, int activeLimit)
    {
        if (slots < 0 || slots > 20 || rewardCoins < 0 || activeLimit < 1 || activeLimit > 100)
            throw new ArgumentException("Invalid local daily visitor rules.");
        Slots = slots; RewardCoins = rewardCoins; ActiveLimit = activeLimit;
    }
}

public sealed partial class LocalProfile
{
    // Idempotent for an already generated day, even if the host's pool changes.
    // Accepted and completed visits survive midnight; stale unaccepted offers do not.
    internal LocalMercenariesDaily RefreshMercenariesDaily(DateTime localDate, int profileSeed,
        MercenariesDailyRules rules, IReadOnlyList<int> accessibleBounties, IReadOnlyList<int> admittedOwnedMercenaries = null)
    {
        if (rules == null || accessibleBounties == null) throw new ArgumentNullException();
        int day = LocalMercenariesDaily.Day(localDate);
        var existing = RequireMercenaries(data).Daily;
        if (existing?.DayKey == day) return existing.Copy();
        if (existing != null && day < existing.DayKey) throw new InvalidOperationException("The local date moved backwards.");
        return CommitChange(next =>
        {
            RequireMercenariesIdle(next);
            var mercs = RequireMercenaries(next);
            var daily = mercs.Daily ?? (mercs.Daily = new LocalMercenariesDaily());
            daily.Quests.RemoveAll(q => q.Status == MercenariesDailyQuestStatus.Offered
                || q.Status == MercenariesDailyQuestStatus.Claimed || q.Status == MercenariesDailyQuestStatus.Declined);
            daily.DayKey = day;
            int available = Math.Min(rules.Slots, Math.Min(120 - daily.Quests.Count, Math.Max(0, rules.ActiveLimit - daily.Quests.Count)));
            var owned = mercs.Collection.Where(m => m.Owned).Select(m => m.Id).ToArray();
            var pool = admittedOwnedMercenaries ?? owned;
            if (pool.Any(id => !owned.Contains(id))) throw new ArgumentException("Daily visitor pool contains an unowned mercenary.");
            var arrivals = DailyCampfire.Generate(localDate, profileSeed, available, pool, accessibleBounties);
            foreach (var q in arrivals)
                daily.Quests.Add(new LocalMercenariesDailyQuest { QuestId = Guid.NewGuid().ToString("N"), DayKey = day,
                    Slot = q.Slot, VisitorId = q.VisitorMercenaryId, RequiredMercenaryId = q.RequiredMercenaryId,
                    BountyId = q.BountyId, RewardCoins = rules.RewardCoins, Status = MercenariesDailyQuestStatus.Offered });
            return daily.Copy();
        });
    }

    private static LocalMercenariesDailyQuest DailyQuest(LocalMercenariesState state, string questId) =>
        state.Daily?.Quests.SingleOrDefault(q => q.QuestId == questId) ?? throw new InvalidOperationException("Daily visitor no longer exists.");

    internal void AcceptMercenariesDaily(string questId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        var q = DailyQuest(mercs, questId);
        if (q.DayKey != mercs.Daily.DayKey || q.Status != MercenariesDailyQuestStatus.Offered
            || !mercs.Collection.Any(m => m.Id == q.RequiredMercenaryId && m.Owned)
            || !mercs.Collection.Any(m => m.Id == q.VisitorId && m.Owned))
            throw new InvalidOperationException("Daily visitor cannot be accepted.");
        q.Status = MercenariesDailyQuestStatus.Accepted;
        return 0;
    });

    internal void DeclineMercenariesDaily(string questId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var q = DailyQuest(RequireMercenaries(next), questId);
        if (q.Status != MercenariesDailyQuestStatus.Offered && q.Status != MercenariesDailyQuestStatus.Accepted)
            throw new InvalidOperationException("Completed daily visitor cannot be declined.");
        q.Status = MercenariesDailyQuestStatus.Declined;
        return 0;
    });

    internal long ClaimMercenariesDaily(string questId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        var q = DailyQuest(mercs, questId);
        if (q.Status != MercenariesDailyQuestStatus.Complete) throw new InvalidOperationException("Daily bounty not completed.");
        var member = mercs.Collection.SingleOrDefault(m => m.Id == q.VisitorId && m.Owned)
            ?? throw new InvalidOperationException("Daily visitor is no longer in the collection.");
        member.Coins = checked(member.Coins + q.RewardCoins);
        q.Status = MercenariesDailyQuestStatus.Claimed;
        return q.RewardCoins;
    });

    // Called only from the existing successful, non-debug boss transaction.
    private static void ApplyMercenariesDailyClear(LocalMercenariesState state, LocalMercenariesRun run, string fightId)
    {
        if (run.DebugTainted || state.Daily == null) return;
        foreach (var q in state.Daily.Quests.Where(q => q.Status == MercenariesDailyQuestStatus.Accepted
            && q.BountyId == run.BountyId && run.Party.Contains(q.RequiredMercenaryId)))
        {
            q.Status = MercenariesDailyQuestStatus.Complete;
            q.CompletionFightId = fightId;
        }
    }
}
