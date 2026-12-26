using System;
using System.Collections.Generic;
using System.Linq;

// The Fighting Pit is strictly local. The rating, placement and chest pacing
// are original SoloStone approximations, not a copy of a retail reward table.
public sealed class LocalMercenariesFightingPit
{
    public int Rating;
    public int Peak;
    public int Wins, Losses, Draws, Concedes, ChestWins, Chests;
    public LocalMercenariesPitPending Pending;
    public List<LocalMercenariesPitResult> History = new List<LocalMercenariesPitResult>();

    public bool ShouldSerializePending() => Pending != null;
    internal void ClearPending() => Pending = null;
    internal LocalMercenariesFightingPit Copy() => new LocalMercenariesFightingPit {
        Rating = Rating, Peak = Peak, Wins = Wins, Losses = Losses, Draws = Draws,
        Concedes = Concedes, ChestWins = ChestWins, Chests = Chests, Pending = Pending?.Copy(),
        History = History.Select(h => h.Copy()).ToList()
    };
    internal void Validate()
    {
        void Require(bool ok) { if (!ok) throw new InvalidOperationException("Invalid Mercenaries Fighting Pit state."); }
        Require(Rating >= 0 && Peak >= Rating && Wins >= 0 && Losses >= 0 && Draws >= 0 && Concedes >= 0
            && ChestWins >= 0 && ChestWins < 5 && Chests >= 0);
        Require(History != null && History.Count <= 60 && History.All(h => h != null && Id(h.MatchId)
            && h.OpponentId > 0 && h.OpponentRating >= 0 && h.Before >= 0 && h.After >= 0 && h.Turns >= 0
            && Enum.IsDefined(typeof(MercenariesPitOutcome), h.Outcome) && h.Outcome != MercenariesPitOutcome.Interrupted));
        Require(History.Select(h => h.MatchId).Distinct().Count() == History.Count);
        Require(Pending == null || Id(Pending.MatchId) && Pending.OpponentId > 0 && Pending.OpponentRating >= 0
            && Party(Pending.Party) && Party(Pending.OpponentParty));
    }
    internal static bool Party(IReadOnlyList<int> ids) => ids != null && ids.Count == 6 && ids.All(i => i > 0) && ids.Distinct().Count() == ids.Count;
    private static bool Id(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 64;
}

public sealed class LocalMercenariesPitPending
{
    public string MatchId;
    public int OpponentId, OpponentRating;
    public bool DebugTainted;
    public List<int> Party = new List<int>();
    public List<int> OpponentParty = new List<int>();
    internal LocalMercenariesPitPending Copy() => new LocalMercenariesPitPending {
        MatchId = MatchId, OpponentId = OpponentId, OpponentRating = OpponentRating, DebugTainted = DebugTainted,
        Party = Party.ToList(), OpponentParty = OpponentParty.ToList()
    };
}

public sealed class LocalMercenariesPitResult
{
    public string MatchId;
    public int OpponentId, OpponentRating, Before, After, Turns;
    public MercenariesPitOutcome Outcome;
    internal LocalMercenariesPitResult Copy() => (LocalMercenariesPitResult)MemberwiseClone();
}

// Public enum for XML serialization, independent of the internal bounty result.
public enum MercenariesPitOutcome { Won, Lost, Conceded, Tied, Interrupted }

internal sealed class MercenariesPitOpponent
{
    internal int Id, Rating;
    internal IReadOnlyList<int> Party;
}

internal sealed class MercenariesPitToken
{
    internal readonly LocalProfile Owner;
    internal readonly string MatchId;
    internal MercenariesPitToken(LocalProfile owner, string matchId) { Owner = owner; MatchId = matchId; }
}

internal sealed class MercenariesPitSettlement
{
    internal bool Rated, ChestEarned;
    internal int Before, After;
}

internal static class MercenariesPitRules
{
    // Original offline Elo approximation: an even-rated non-placement game
    // moves 100 points; placement doubles the step, bounded at zero.
    internal static int Rating(int current, int opponent, MercenariesPitOutcome outcome, bool placement)
    {
        double score = outcome == MercenariesPitOutcome.Won ? 1 : outcome == MercenariesPitOutcome.Tied ? .5 : 0;
        double expected = 1 / (1 + Math.Pow(10, (opponent - (double)current) / 2000));
        int change = (int)Math.Round((placement ? 400 : 200) * (score - expected), MidpointRounding.AwayFromZero);
        if (score == 1) change = Math.Max(5, change);
        return (int)Math.Max(0, Math.Min(int.MaxValue, (long)current + change));
    }

    // Avoid recently faced teams when alternatives exist. Choose nearest rating
    // first, with deterministic seed-based tie breaks instead of network search.
    internal static MercenariesPitOpponent Pick(int rating, IReadOnlyList<LocalMercenariesPitResult> history,
        IReadOnlyList<MercenariesPitOpponent> pool, int seed)
    {
        if (pool == null || pool.Count == 0 || pool.Any(o => o == null || o.Id <= 0 || o.Rating < 0
            || !LocalMercenariesFightingPit.Party(o.Party)) || pool.Select(o => o.Id).Distinct().Count() != pool.Count)
            throw new ArgumentException("Invalid local Fighting Pit opponent pool.");
        var recent = new HashSet<int>(history.Reverse().Take(6).Select(h => h.OpponentId));
        var available = pool.Where(o => !recent.Contains(o.Id)).ToArray();
        if (available.Length == 0) available = pool.ToArray();
        return available.OrderBy(o => Math.Abs((long)o.Rating - rating))
            .ThenBy(o => unchecked((uint)(o.Id * 1103515245 + seed) * 2654435761u)).ThenBy(o => o.Id).First();
    }
}

public sealed partial class LocalProfile
{
    internal MercenariesPitToken BeginMercenariesPit(IReadOnlyList<int> party, IReadOnlyList<MercenariesPitOpponent> opponents,
        int seed, bool debug = false) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        if (!LocalMercenariesFightingPit.Party(party) || party.Any(id => !mercs.Collection.Any(m => m.Id == id && m.Owned)))
            throw new ArgumentException("Fighting Pit requires six distinct owned mercenaries.");
        var pit = mercs.FightingPit ?? (mercs.FightingPit = new LocalMercenariesFightingPit());
        var opponent = MercenariesPitRules.Pick(pit.Rating, pit.History, opponents, seed);
        pit.Pending = new LocalMercenariesPitPending {
            MatchId = Guid.NewGuid().ToString("N"), OpponentId = opponent.Id, OpponentRating = opponent.Rating,
            Party = party.ToList(), OpponentParty = opponent.Party.ToList(), DebugTainted = debug || IsSandbox
        };
        return new MercenariesPitToken(this, pit.Pending.MatchId);
    });

    internal void MarkMercenariesPitDebug(MercenariesPitToken token) => CommitChange(next => {
        MatchingPit(next, token).Pending.DebugTainted = true;
        return 0;
    });

    // Match receipt, rating, chest pacing, XP and coin deltas share one atomic
    // profile commit. Recovery clears only a pending marker. No standard ladder
    // results, seasonal retail reward tables, pack grants or external services.
    internal MercenariesPitSettlement ResolveMercenariesPit(MercenariesPitToken token, MercenariesPitOutcome outcome,
        int turns, IReadOnlyList<MercenariesRewardDelta> rewards = null) => CommitChange(next =>
    {
        if (!Enum.IsDefined(typeof(MercenariesPitOutcome), outcome) || turns < 0) throw new ArgumentException("Invalid Fighting Pit result.");
        var pit = MatchingPit(next, token);
        var pending = pit.Pending;
        var result = new MercenariesPitSettlement { Before = pit.Rating, After = pit.Rating };
        pit.ClearPending();
        if (outcome == MercenariesPitOutcome.Interrupted || pending.DebugTainted) return result;
        bool placement = (long)pit.Wins + pit.Losses + pit.Draws + pit.Concedes < 5;
        pit.Rating = MercenariesPitRules.Rating(pit.Rating, pending.OpponentRating, outcome, placement);
        pit.Peak = Math.Max(pit.Peak, pit.Rating);
        result.Rated = true;
        result.After = pit.Rating;
        if (outcome == MercenariesPitOutcome.Won)
        {
            pit.Wins = checked(pit.Wins + 1);
            pit.ChestWins++;
            if (pit.ChestWins == 5) { pit.ChestWins = 0; pit.Chests = checked(pit.Chests + 1); result.ChestEarned = true; }
        }
        else if (outcome == MercenariesPitOutcome.Lost) pit.Losses = checked(pit.Losses + 1);
        else if (outcome == MercenariesPitOutcome.Tied) pit.Draws = checked(pit.Draws + 1);
        else pit.Concedes = checked(pit.Concedes + 1);
        var rewarded = new HashSet<int>();
        foreach (var reward in rewards ?? Array.Empty<MercenariesRewardDelta>())
        {
            if (reward == null || reward.MercenaryId <= 0 || reward.Experience < 0 || reward.Coins < 0 || !rewarded.Add(reward.MercenaryId)
                || (reward.Experience > 0 && outcome != MercenariesPitOutcome.Won) || (reward.Coins > 0 && !result.ChestEarned))
                throw new ArgumentException("Invalid Fighting Pit reward.");
            if (reward.Experience == 0 && reward.Coins == 0) continue;
            var member = next.Mercenaries.Collection.FirstOrDefault(m => m.Id == reward.MercenaryId);
            if (reward.Experience > 0 && (member?.Owned != true || !pending.Party.Contains(reward.MercenaryId)))
                throw new ArgumentException("Fighting Pit XP belongs to an owned party member.");
            if (member == null) next.Mercenaries.Collection.Add(member = new LocalMercenaryProgress { Id = reward.MercenaryId });
            member.Experience = checked(member.Experience + reward.Experience);
            member.Coins = checked(member.Coins + reward.Coins);
        }
        pit.History.Add(new LocalMercenariesPitResult { MatchId = pending.MatchId, OpponentId = pending.OpponentId,
            OpponentRating = pending.OpponentRating, Before = result.Before, After = result.After, Turns = turns, Outcome = outcome });
        if (pit.History.Count > 60) pit.History.RemoveAt(0);
        return result;
    });

    private LocalMercenariesFightingPit MatchingPit(LocalProfileData profile, MercenariesPitToken token)
    {
        if (token == null || !ReferenceEquals(token.Owner, this)) throw new InvalidOperationException("Wrong Fighting Pit profile.");
        var pit = RequireMercenaries(profile).FightingPit;
        if (pit?.Pending == null || pit.Pending.MatchId != token.MatchId) throw new InvalidOperationException("No matching pending Fighting Pit match.");
        return pit;
    }
}
