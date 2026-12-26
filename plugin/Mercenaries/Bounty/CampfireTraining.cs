using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace SoloStone.Mercenaries.Bounty
{
    // Only supported observed events can advance these local tasks. This is not
    // a parser for arbitrary original task text or a shipped historical chain.
    public enum CampfireObjective { BountyClear, CombatWin, AbilityUse, DamageDealt, HealingDone }

    public sealed class CampfireTask
    {
        public int Id { get; }
        public CampfireObjective Objective { get; }
        public int Quota { get; }
        public int BountyId { get; }
        public int RequiredPartyMember { get; }
        public int ActorId { get; }
        public int AbilityId { get; }

        public CampfireTask(int id, CampfireObjective objective, int quota, int bountyId = 0,
            int requiredPartyMember = 0, int actorId = 0, int abilityId = 0)
        {
            if (id <= 0 || quota <= 0 || !Enum.IsDefined(typeof(CampfireObjective), objective)
                || bountyId < 0 || requiredPartyMember < 0 || actorId < 0 || abilityId < 0)
                throw new ArgumentException("Unsupported local Campfire task.");
            bool actorEvent = objective == CampfireObjective.AbilityUse || objective == CampfireObjective.DamageDealt
                || objective == CampfireObjective.HealingDone;
            if ((!actorEvent && actorId != 0) || (objective != CampfireObjective.AbilityUse && abilityId != 0))
                throw new ArgumentException("Task filter has no supported event.");
            Id = id; Objective = objective; Quota = quota; BountyId = bountyId;
            RequiredPartyMember = requiredPartyMember; ActorId = actorId; AbilityId = abilityId;
        }
    }

    public sealed class CampfireEvent
    {
        public string ReceiptId { get; }
        public CampfireObjective Objective { get; }
        public int Amount { get; }
        public int BountyId { get; }
        public IReadOnlyList<int> Party { get; }
        public int ActorId { get; }
        public int AbilityId { get; }
        public bool DebugTainted { get; }

        public CampfireEvent(string receiptId, CampfireObjective objective, int amount, int bountyId,
            IEnumerable<int> party, int actorId = 0, int abilityId = 0, bool debugTainted = false)
        {
            if (string.IsNullOrWhiteSpace(receiptId) || receiptId.Length > 128 || !Enum.IsDefined(typeof(CampfireObjective), objective)
                || amount <= 0 || bountyId <= 0 || party == null || actorId < 0 || abilityId < 0)
                throw new ArgumentException("Unsupported Campfire event.");
            var roster = party.ToArray();
            if (roster.Length == 0 || roster.Length > 6 || roster.Any(i => i <= 0) || roster.Distinct().Count() != roster.Length)
                throw new ArgumentException("Invalid event party.");
            bool actorEvent = objective == CampfireObjective.AbilityUse || objective == CampfireObjective.DamageDealt
                || objective == CampfireObjective.HealingDone;
            if (actorEvent ? !roster.Contains(actorId) : actorId != 0 || amount != 1)
                throw new ArgumentException("Event does not identify an eligible player actor or a single win.");
            if (objective == CampfireObjective.AbilityUse ? abilityId <= 0 || amount != 1 : abilityId != 0)
                throw new ArgumentException("Event does not identify a single supported ability use.");
            ReceiptId = receiptId; Objective = objective; Amount = amount; BountyId = bountyId;
            Party = Array.AsReadOnly(roster); ActorId = actorId; AbilityId = abilityId; DebugTainted = debugTainted;
        }
    }

    public sealed class CampfireProgress
    {
        public int TaskId { get; }
        public int Progress { get; }
        public bool Claimed { get; }
        public IReadOnlyList<string> Receipts { get; }

        public CampfireProgress(int taskId, int progress, bool claimed, IEnumerable<string> receipts)
        {
            if (taskId <= 0 || progress < 0 || receipts == null)
                throw new ArgumentException("Invalid Campfire progress.");
            var ids = receipts.ToArray();
            if (ids.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 128) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                throw new ArgumentException("Malformed Campfire event history.");
            TaskId = taskId; Progress = progress; Claimed = claimed; Receipts = Array.AsReadOnly(ids);
        }

        public static CampfireProgress Start(CampfireTask task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            return new CampfireProgress(task.Id, 0, false, new string[0]);
        }
    }

    public static class CampfireTasks
    {
        public static CampfireProgress Apply(CampfireTask task, CampfireProgress progress, CampfireEvent entry)
        {
            Validate(task, progress);
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (progress.Claimed || progress.Progress == task.Quota || entry.DebugTainted
                || task.Objective != entry.Objective || (task.BountyId != 0 && entry.BountyId != task.BountyId)
                || (task.RequiredPartyMember != 0 && !entry.Party.Contains(task.RequiredPartyMember))
                || (task.ActorId != 0 && task.ActorId != entry.ActorId)
                || (task.AbilityId != 0 && task.AbilityId != entry.AbilityId)
                || progress.Receipts.Contains(entry.ReceiptId, StringComparer.Ordinal))
                return progress;

            int value = (int)Math.Min(task.Quota, (long)progress.Progress + entry.Amount);
            // Each increment is positive, so at most Quota receipt identities
            // accumulate. Do not discard old receipts while a task is active.
            return new CampfireProgress(task.Id, value, false, progress.Receipts.Concat(new[] { entry.ReceiptId }));
        }

        // The reward adapter grants the configured payout and stores the
        // returned claimed state in the same profile transaction.
        public static CampfireProgress Claim(CampfireTask task, CampfireProgress progress)
        {
            Validate(task, progress);
            if (progress.Claimed || progress.Progress != task.Quota)
                throw new InvalidOperationException("Task is not ready to claim.");
            return new CampfireProgress(task.Id, progress.Progress, true, progress.Receipts);
        }

        private static void Validate(CampfireTask task, CampfireProgress progress)
        {
            if (task == null || progress == null || progress.TaskId != task.Id || progress.Progress > task.Quota
                || (progress.Claimed && progress.Progress != task.Quota) || progress.Receipts.Count > progress.Progress)
                throw new ArgumentException("Task progress does not match its definition.");
        }
    }

    public static class TrainingGrounds
    {
        // Rate and pool must be supplied by independently admitted local rules.
        // No retail tier table or client extraction is shipped.
        public static int AccruedXp(long startUtcTicks, long nowUtcTicks, int xpPerHour, int xpPool)
        {
            Validate(startUtcTicks, nowUtcTicks, xpPerHour, xpPool);
            if (startUtcTicks == 0 || nowUtcTicks <= startUtcTicks) return 0;
            decimal accrued = (decimal)(nowUtcTicks - startUtcTicks) * xpPerHour / TimeSpan.TicksPerHour;
            return (int)Math.Min(xpPool, decimal.Floor(accrued));
        }

        // For a successfully settled, non-debug bounty, move an active
        // trainee's start earlier by the configured bonus, never beyond one
        // full session. The caller commits this with bounty settlement exactly
        // once and grants XP only when the training session is collected.
        public static long Accelerate(long startUtcTicks, long nowUtcTicks, int xpPerHour, int xpPool,
            long bonusTicks, bool debugTainted)
        {
            Validate(startUtcTicks, nowUtcTicks, xpPerHour, xpPool);
            if (bonusTicks < 0) throw new ArgumentOutOfRangeException(nameof(bonusTicks));
            if (debugTainted || bonusTicks == 0 || startUtcTicks == 0 || nowUtcTicks < startUtcTicks)
                return startUtcTicks;
            decimal capTicks = decimal.Ceiling((decimal)xpPool * TimeSpan.TicksPerHour / xpPerHour);
            long earliest = (long)Math.Max(1m, nowUtcTicks - capTicks);
            if (startUtcTicks <= earliest) return startUtcTicks;
            return Math.Max(earliest, startUtcTicks - bonusTicks);
        }

        private static void Validate(long start, long now, int rate, int pool)
        {
            if (start < 0 || start > DateTime.MaxValue.Ticks || now < 0 || now > DateTime.MaxValue.Ticks || rate <= 0 || pool <= 0)
                throw new ArgumentException("Invalid local Training Grounds session.");
        }
    }
}

namespace SoloStone.Mercenaries.Bounty
{
    public sealed class DailyCampfireVisitor
    {
        public int Slot { get; }
        public int VisitorMercenaryId { get; }
        public int RequiredMercenaryId { get; }
        public int BountyId { get; }
        public int DayKey { get; }

        internal DailyCampfireVisitor(int slot, int day, int visitor, int required, int bounty)
        { Slot = slot; DayKey = day; VisitorMercenaryId = visitor; RequiredMercenaryId = required; BountyId = bounty; }
    }

    public static class DailyCampfire
    {
        // A local-day key is supplied by the profile host. Generate only from
        // admitted owned units and accessible bounties; never pick a duplicate
        // visitor or require an unowned mercenary. Persist arrivals and progress
        // in the caller; restoring yesterday's accepted quest must not reroll it.
        public static IReadOnlyList<DailyCampfireVisitor> Generate(DateTime localDate, int profileSeed, int slots,
            IReadOnlyList<int> ownedMercenaries, IReadOnlyList<int> accessibleBounties)
        {
            if (slots < 0 || slots > 20 || ownedMercenaries == null || accessibleBounties == null ||
                ownedMercenaries.Any(id => id <= 0) || accessibleBounties.Any(id => id <= 0) ||
                ownedMercenaries.Distinct().Count() != ownedMercenaries.Count ||
                accessibleBounties.Distinct().Count() != accessibleBounties.Count)
                throw new ArgumentException("Invalid local daily Campfire pool.");

            var result = new List<DailyCampfireVisitor>();
            if (ownedMercenaries.Count < 2 || accessibleBounties.Count == 0)
                return new ReadOnlyCollection<DailyCampfireVisitor>(result);
            int day = localDate.Year * 10000 + localDate.Month * 100 + localDate.Day;
            var random = new BountyRandom(unchecked(profileSeed * 397 ^ day));
            var mercenaries = ownedMercenaries.OrderBy(id => id).ToArray();
            var visitors = mercenaries.ToList();
            var bounties = accessibleBounties.OrderBy(id => id).ToArray();
            for (int slot = 0; slot < slots && visitors.Count > 0; slot++)
            {
                int index = random.Next(visitors.Count);
                int visitor = visitors[index]; visitors.RemoveAt(index);
                var party = mercenaries.Where(id => id != visitor).ToArray();
                result.Add(new DailyCampfireVisitor(slot, day, visitor, party[random.Next(party.Length)],
                    bounties[random.Next(bounties.Length)]));
            }
            return new ReadOnlyCollection<DailyCampfireVisitor>(result);
        }
    }
}
