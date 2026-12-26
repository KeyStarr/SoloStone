using System;
using System.Collections.Generic;
using System.Linq;

// A returned token is bound to this open profile instance as well as the
// persisted map, node and fight id. It cannot settle a different save slot.
internal sealed class MercenariesFightToken
{
    internal readonly LocalProfile Owner;
    internal readonly string MapId, FightId;
    internal readonly int NodeId;
    internal MercenariesFightToken(LocalProfile owner, string mapId, string fightId, int nodeId)
    { Owner = owner; MapId = mapId; FightId = fightId; NodeId = nodeId; }
}

internal enum MercenariesFightOutcome { Won, Lost, Conceded, Tied, Interrupted }

// Only a future authoritative encounter/reward resolver supplies these deltas.
// This foundation contains no game-data tables or invented reward amounts.
internal sealed class MercenariesRewardDelta
{
    internal int MercenaryId;
    internal long Experience, Coins;
}

internal sealed class MercenariesSettlement
{
    internal bool BountyCleared, RewardsGranted, DebugRun;
}

public sealed partial class LocalProfile
{
    internal LocalMercenariesState MercenariesSnapshot() => data.Mercenaries?.Copy();

    // Called by the future catalog/bootstrap adapter, not on save opening.
    // Initial ownership is explicit and mode-local; no automatic grants here.
    internal void InitializeMercenaries(IReadOnlyList<int> starterIds) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        if (next.Mercenaries != null) throw new InvalidOperationException("Mercenaries is already initialized.");
        if (starterIds == null || starterIds.Any(id => id <= 0) || starterIds.Distinct().Count() != starterIds.Count)
            throw new ArgumentException("Invalid starter identities.", nameof(starterIds));
        next.Mercenaries = new LocalMercenariesState {
            Collection = starterIds.Select(id => new LocalMercenaryProgress { Id = id, Owned = true }).ToList() };
        return 0;
    });

    internal string StartMercenariesBounty(int bountyId, IReadOnlyList<int> party,
        IReadOnlyList<LocalMercenariesNode> map, bool debugRun = false) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        if (mercs.Run?.Active == true) throw new InvalidOperationException("A Mercenaries bounty is active.");
        if (bountyId <= 0 || party == null || party.Count == 0 || party.Count > 6 || party.Distinct().Count() != party.Count
            || party.Any(id => !mercs.Collection.Any(row => row.Id == id && row.Owned)))
            throw new ArgumentException("Invalid Mercenaries party or bounty.");
        if (map == null || map.Count == 0 || map.Any(n => n == null || n.Children == null))
            throw new ArgumentException("Invalid Mercenaries map.");
        var run = new LocalMercenariesRun {
            MapId = Guid.NewGuid().ToString("N"), BountyId = bountyId, Active = true, DebugTainted = debugRun || IsSandbox,
            Party = party.ToList(), Nodes = map.Select(n => n.Copy()).ToList() };
        int first = run.Nodes.Min(n => n.Row);
        foreach (var node in run.Nodes)
            node.State = node.Row == first ? MercenariesNodeState.Unlocked : MercenariesNodeState.Locked;
        mercs.Run = run;
        mercs.Validate();
        // Every node belongs to the supplied forward map. A disconnected node
        // cannot later be activated by a stale UI or malformed definition.
        var reachable = new HashSet<int>(run.Nodes.Where(n => n.Row == first).Select(n => n.Id));
        foreach (var node in run.Nodes.OrderBy(n => n.Row))
            if (reachable.Contains(node.Id)) foreach (int child in node.Children) reachable.Add(child);
        if (reachable.Count != run.Nodes.Count) throw new ArgumentException("Disconnected Mercenaries map.");
        return run.MapId;
    });

    internal MercenariesFightToken BeginMercenariesFight(string mapId, int nodeId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var run = CurrentMercenariesRun(next, mapId);
        if (run.PendingTreasure != null) throw new InvalidOperationException("Resolve the pending treasure first.");
        if (run.Party.Any(id => !next.Mercenaries.Collection.Any(row => row.Id == id && row.Owned)))
            throw new InvalidOperationException("The Mercenaries party is no longer available.");
        var node = run.Nodes.FirstOrDefault(n => n.Id == nodeId);
        if (node?.State != MercenariesNodeState.Unlocked) throw new InvalidOperationException("No unlocked Mercenaries combat node.");
        run.FightId = Guid.NewGuid().ToString("N");
        run.FightNodeId = nodeId;
        return new MercenariesFightToken(this, mapId, run.FightId, nodeId);
    });

    // Persist taint before allowing a debug edit. Turning off debug or interrupting
    // and reopening the run cannot turn it into a reward-eligible run.
    internal void MarkMercenariesDebugFight(MercenariesFightToken token) => CommitChange(next =>
    {
        MatchingMercenariesFight(next, token).DebugTainted = true;
        return 0;
    });

    internal void RetireMercenariesBounty(string mapId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var run = CurrentMercenariesRun(next, mapId);
        run.Active = false;
        run.PendingTreasure = null;
        return 0;
    });

    // One native commit contains the combat marker, map, collection and clear.
    // No card-match receipt/currency, class XP, Arena or adventure counter changes.
    internal MercenariesSettlement ResolveMercenariesFight(MercenariesFightToken token,
        MercenariesFightOutcome outcome, int turns, IReadOnlyList<MercenariesRewardDelta> rewards = null,
        bool debugFight = false, MercenariesSettlementProgression progression = null, MercenariesTreasureOfferSpec treasure = null, MercenariesVillageCatalog villageRules = null) => CommitChange(next =>
    {
        if (!Enum.IsDefined(typeof(MercenariesFightOutcome), outcome) || turns < 0)
            throw new ArgumentException("Invalid Mercenaries outcome.");
        var run = MatchingMercenariesFight(next, token);
        if (debugFight) run.DebugTainted = true;
        run.ClearFight();
        var receipt = new MercenariesSettlement { DebugRun = run.DebugTainted };
        if (outcome == MercenariesFightOutcome.Tied || outcome == MercenariesFightOutcome.Interrupted) return receipt;
        run.Turns = checked(run.Turns + turns);
        if (outcome != MercenariesFightOutcome.Won) { run.Active = false; return receipt; }
        var mercs = next.Mercenaries;
        var node = run.Nodes.Single(n => n.Id == token.NodeId);
        node.State = MercenariesNodeState.Completed;
        foreach (var sibling in run.Nodes.Where(n => n.Row == node.Row && n.State == MercenariesNodeState.Unlocked))
            sibling.State = MercenariesNodeState.Blocked;
        if (node.Kind == MercenariesNodeKind.Boss)
        {
            if (treasure != null) throw new ArgumentException("Final boss does not produce a run treasure offer.");
            run.Active = false;
            receipt.BountyCleared = true;
        }
        else
        {
            foreach (var candidate in run.Nodes.Where(n => node.Children.Contains(n.Id) && n.State == MercenariesNodeState.Locked))
                candidate.State = MercenariesNodeState.Unlocked;
            // An untaken branch must not leave an unlocked node from an earlier
            // row available after progressing past it.
            foreach (var earlier in run.Nodes.Where(n => n.Row < node.Row && n.State == MercenariesNodeState.Unlocked))
                earlier.State = MercenariesNodeState.Blocked;
        }
        if (treasure != null) run.OfferTreasure(treasure, node.Kind == MercenariesNodeKind.Elite);
        if (run.DebugTainted) return receipt;
        var ids = new HashSet<int>();
        foreach (var reward in rewards ?? Array.Empty<MercenariesRewardDelta>())
        {
            if (reward == null || reward.MercenaryId <= 0 || reward.Experience < 0 || reward.Coins < 0 || !ids.Add(reward.MercenaryId))
                throw new ArgumentException("Invalid Mercenaries reward delta.");
            var row = mercs.Collection.FirstOrDefault(m => m.Id == reward.MercenaryId);
            if (reward.Experience > 0 && (row?.Owned != true || !run.Party.Contains(row.Id)))
                throw new ArgumentException("Combat XP belongs to an owned party member.");
            if (reward.Experience == 0 && reward.Coins == 0) continue;
            if (row == null) mercs.Collection.Add(row = new LocalMercenaryProgress { Id = reward.MercenaryId });
            row.Experience = checked(row.Experience + reward.Experience);
            row.Coins = checked(row.Coins + reward.Coins);
            receipt.RewardsGranted = true;
        }
        if (receipt.BountyCleared)
        {
            var clear = mercs.Clears.FirstOrDefault(c => c.BountyId == run.BountyId);
            if (clear == null) mercs.Clears.Add(clear = new LocalMercenariesClear { BountyId = run.BountyId });
            clear.Count = checked(clear.Count + 1);
            ApplyMercenariesDailyClear(mercs, run, token.FightId);
            foreach (int id in run.Party)
            {
                var member = mercs.Collection.Single(m => m.Id == id);
                if (!member.ClearedBountyIds.Contains(run.BountyId)) member.ClearedBountyIds.Add(run.BountyId);
            }
            ApplyMercenariesVillageBountyReward(mercs, run.BountyId, villageRules);
        }
        ApplyMercenariesSettlementProgression(mercs, run, token.FightId, receipt.BountyCleared, progression);
        return receipt;
    });

    private static LocalMercenariesState RequireMercenaries(LocalProfileData profile) => profile.Mercenaries
        ?? throw new InvalidOperationException("Mercenaries has not been initialized.");

    private static void RequireMercenariesIdle(LocalProfileData profile)
    {
        if (profile.Pending != null || RunFightUnderway(profile)) throw new InvalidOperationException("A local fight is already pending.");
    }

    private static LocalMercenariesRun CurrentMercenariesRun(LocalProfileData profile, string mapId)
    {
        var run = RequireMercenaries(profile).Run;
        if (run?.Active != true || run.MapId != mapId) throw new InvalidOperationException("No matching active Mercenaries bounty.");
        return run;
    }

    private LocalMercenariesRun MatchingMercenariesFight(LocalProfileData profile, MercenariesFightToken token)
    {
        if (token == null || !ReferenceEquals(token.Owner, this)) throw new InvalidOperationException("Wrong Mercenaries profile.");
        var run = CurrentMercenariesRun(profile, token.MapId);
        if (run.FightId == null || run.FightId != token.FightId || run.FightNodeId != token.NodeId
            || run.Nodes.FirstOrDefault(n => n.Id == token.NodeId)?.State != MercenariesNodeState.Unlocked)
            throw new InvalidOperationException("No matching Mercenaries fight.");
        return run;
    }
}
