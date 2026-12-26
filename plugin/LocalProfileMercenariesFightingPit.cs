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
    public List<LocalMercenariesPitOpponentRating> OpponentRatings = new List<LocalMercenariesPitOpponentRating>();
    public LocalMercenariesPitSeason Season;
    public List<LocalMercenariesPitSeasonReceipt> Seasons = new List<LocalMercenariesPitSeasonReceipt>();

    public bool ShouldSerializeOpponentRatings() => OpponentRatings.Count != 0;
    public bool ShouldSerializeSeason() => Season != null;
    public bool ShouldSerializeSeasons() => Seasons.Count != 0;

    public bool ShouldSerializePending() => Pending != null;
    internal void ClearPending() => Pending = null;
    internal LocalMercenariesFightingPit Copy() => new LocalMercenariesFightingPit {
        Rating = Rating, Peak = Peak, Wins = Wins, Losses = Losses, Draws = Draws,
        Concedes = Concedes, ChestWins = ChestWins, Chests = Chests, Pending = Pending?.Copy(),
        History = History.Select(h => h.Copy()).ToList(),
        OpponentRatings = OpponentRatings.Select(r => r.Copy()).ToList(),
        Season = Season?.Copy(), Seasons = Seasons.Select(r => r.Copy()).ToList()
    };
    internal void Validate()
    {
        void Require(bool ok) { if (!ok) throw new InvalidOperationException("Invalid Mercenaries Fighting Pit state."); }
        Require(Rating >= 0 && Peak >= Rating && Wins >= 0 && Losses >= 0 && Draws >= 0 && Concedes >= 0
            && ChestWins >= 0 && ChestWins < 5 && Chests >= 0);
        Require(History != null && History.Count <= 60 && History.All(h => h != null && Id(h.MatchId)
            && h.OpponentId > 0 && h.OpponentRating >= 0 && h.OpponentRatingAfter >= 0 && h.SeasonId >= 0
            && h.Before >= 0 && h.After >= 0 && h.Turns >= 0 && MercenariesPitRules.ValidArchetype(h.OpponentArchetype)
            && Enum.IsDefined(typeof(MercenariesPitOutcome), h.Outcome) && h.Outcome != MercenariesPitOutcome.Interrupted));
        Require(History.Select(h => h.MatchId).Distinct().Count() == History.Count);
        Require(OpponentRatings != null && OpponentRatings.All(r => r != null && r.Id > 0 && r.Rating >= 0 && r.Games > 0)
            && OpponentRatings.Select(r => r.Id).Distinct().Count() == OpponentRatings.Count);
        Require(Season == null || Season.Valid(Rating));
        Require(Seasons != null && Seasons.Count <= 60 && Seasons.All(r => r != null && r.Valid())
            && Seasons.Select(r => r.Id).Distinct().Count() == Seasons.Count
            && (Season == null ? Seasons.Count == 0 : Seasons.All(r => r.Id < Season.Id)));
        Require(Pending == null || Id(Pending.MatchId) && Pending.OpponentId > 0 && Pending.OpponentRating >= 0
            && Party(Pending.Party) && Party(Pending.OpponentParty)
            && Pending.OpponentLevels != null && (Pending.OpponentLevels.Count == 0 || Pending.OpponentLevels.Count == 6)
            && Pending.OpponentLevels.All(level => level >= 1 && level <= 30)
            && Pending.OpponentAbilityRank >= 0 && Pending.OpponentAbilityRank <= 5
            && Pending.OpponentEquipmentRank >= 0 && Pending.OpponentEquipmentRank <= 4
            && MercenariesPitRules.ValidArchetype(Pending.OpponentArchetype));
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
    public List<int> OpponentLevels = new List<int>();
    public int OpponentAbilityRank, OpponentEquipmentRank;
    public string OpponentArchetype;
    public bool ShouldSerializeOpponentLevels() => OpponentLevels.Count != 0;
    public bool ShouldSerializeOpponentAbilityRank() => OpponentAbilityRank != 0;
    public bool ShouldSerializeOpponentEquipmentRank() => OpponentEquipmentRank != 0;
    public bool ShouldSerializeOpponentArchetype() => !string.IsNullOrEmpty(OpponentArchetype);
    internal LocalMercenariesPitPending Copy() => new LocalMercenariesPitPending {
        MatchId = MatchId, OpponentId = OpponentId, OpponentRating = OpponentRating, DebugTainted = DebugTainted,
        Party = Party.ToList(), OpponentParty = OpponentParty.ToList(), OpponentLevels = OpponentLevels.ToList(),
        OpponentAbilityRank = OpponentAbilityRank, OpponentEquipmentRank = OpponentEquipmentRank,
        OpponentArchetype = OpponentArchetype
    };
}

public sealed class LocalMercenariesPitResult
{
    public string MatchId;
    public int OpponentId, OpponentRating, Before, After, Turns;
    public int OpponentRatingAfter, SeasonId;
    public string OpponentArchetype;
    public bool ShouldSerializeOpponentRatingAfter() => OpponentRatingAfter != 0;
    public bool ShouldSerializeSeasonId() => SeasonId != 0;
    public bool ShouldSerializeOpponentArchetype() => !string.IsNullOrEmpty(OpponentArchetype);
    public MercenariesPitOutcome Outcome;
    internal LocalMercenariesPitResult Copy() => (LocalMercenariesPitResult)MemberwiseClone();
}

// Public enum for XML serialization, independent of the internal bounty result.
public enum MercenariesPitOutcome { Won, Lost, Conceded, Tied, Interrupted }

internal sealed class MercenariesPitOpponent
{
    internal int Id, Rating, Tier, PreferredLevel;
    internal string Archetype;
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

public sealed class LocalMercenariesPitOpponentRating
{
    public int Id, Rating, Games;
    internal LocalMercenariesPitOpponentRating Copy() => (LocalMercenariesPitOpponentRating)MemberwiseClone();
}

public sealed class LocalMercenariesPitSeason
{
    public int Id = 1, Peak, Wins, Losses, Draws, Concedes;
    public long StartedUtcTicks;
    internal long Played => (long)Wins + Losses + Draws + Concedes;
    internal LocalMercenariesPitSeason Copy() => (LocalMercenariesPitSeason)MemberwiseClone();
    internal bool Valid(int rating) => Id > 0 && Peak >= rating && Wins >= 0 && Losses >= 0 && Draws >= 0 && Concedes >= 0
        && StartedUtcTicks >= DateTime.MinValue.Ticks && StartedUtcTicks <= DateTime.MaxValue.Ticks;
}

public sealed class LocalMercenariesPitSeasonReceipt
{
    public int Id, Peak, Wins, Losses, Draws, Concedes;
    public long EndedUtcTicks;
    public List<LocalMercenariesPitSeasonCoin> Coins = new List<LocalMercenariesPitSeasonCoin>();
    internal LocalMercenariesPitSeasonReceipt Copy() => new LocalMercenariesPitSeasonReceipt {
        Id = Id, Peak = Peak, Wins = Wins, Losses = Losses, Draws = Draws, Concedes = Concedes, EndedUtcTicks = EndedUtcTicks,
        Coins = Coins.Select(c => c.Copy()).ToList()
    };
    internal bool Valid() => Id > 0 && Peak >= 0 && Wins >= 0 && Losses >= 0 && Draws >= 0 && Concedes >= 0
        && EndedUtcTicks >= DateTime.MinValue.Ticks && EndedUtcTicks <= DateTime.MaxValue.Ticks && Coins != null
        && Coins.All(c => c != null && c.MercenaryId > 0 && c.Coins > 0) && Coins.Select(c => c.MercenaryId).Distinct().Count() == Coins.Count;
}

public sealed class LocalMercenariesPitSeasonCoin
{
    public int MercenaryId;
    public long Coins;
    internal LocalMercenariesPitSeasonCoin Copy() => (LocalMercenariesPitSeasonCoin)MemberwiseClone();
}

// These season rules are explicitly local and injected by the mode host. They
// do not embed retail rank thresholds or rewards. No automatic rollover occurs
// inside a fight; callers may request it at a safe, idle boundary.
internal sealed class MercenariesPitSeasonTier
{
    internal readonly int MinimumPeak;
    internal readonly long CoinsPerMercenary;
    internal MercenariesPitSeasonTier(int minimumPeak, long coinsPerMercenary)
    {
        if (minimumPeak < 0 || coinsPerMercenary < 0) throw new ArgumentException("Invalid local Fighting Pit season tier.");
        MinimumPeak = minimumPeak; CoinsPerMercenary = coinsPerMercenary;
    }
}
internal sealed class MercenariesPitSeasonRules
{
    internal readonly int LengthDays, StartingRating, MinimumGames;
    internal readonly IReadOnlyList<MercenariesPitSeasonTier> Tiers;
    internal MercenariesPitSeasonRules(int lengthDays, int startingRating, int minimumGames, IEnumerable<MercenariesPitSeasonTier> tiers)
    {
        if (lengthDays < 1 || lengthDays > 365 || startingRating < 0 || minimumGames < 1) throw new ArgumentException("Invalid local Fighting Pit season rules.");
        var rows = tiers?.ToArray() ?? throw new ArgumentNullException(nameof(tiers));
        if (rows.Any(t => t == null) || rows.Select(t => t.MinimumPeak).Distinct().Count() != rows.Length)
            throw new ArgumentException("Invalid local Fighting Pit season tiers.");
        LengthDays = lengthDays; StartingRating = startingRating; MinimumGames = minimumGames;
        Tiers = Array.AsReadOnly(rows.OrderBy(t => t.MinimumPeak).ToArray());
    }
    internal long CoinsFor(int peak) => Tiers.LastOrDefault(t => peak >= t.MinimumPeak)?.CoinsPerMercenary ?? 0;
}

internal sealed class MercenariesPitPower
{
    internal readonly IReadOnlyList<int> Levels;
    internal readonly int AbilityRank, EquipmentRank, MaximumLevel;
    internal double AverageLevel => Levels.Average();
    internal MercenariesPitPower(IEnumerable<int> levels, int abilityRank, int equipmentRank, int maximumLevel = 30)
    {
        var values = levels?.ToArray() ?? throw new ArgumentNullException(nameof(levels));
        if (maximumLevel < 1 || maximumLevel > 30 || values.Length != 6 || values.Any(l => l < 1 || l > maximumLevel)
            || abilityRank < 1 || abilityRank > 5 || equipmentRank < 0 || equipmentRank > 4)
            throw new ArgumentException("Invalid Fighting Pit party progression.");
        Levels = Array.AsReadOnly(values.OrderByDescending(l => l).ToArray());
        AbilityRank = abilityRank; EquipmentRank = equipmentRank; MaximumLevel = maximumLevel;
    }
    internal static MercenariesPitPower From(LocalMercenariesState state, IReadOnlyList<int> party, MercenariesProgressionCatalog catalog)
    {
        if (state == null || !LocalMercenariesFightingPit.Party(party) || catalog == null)
            throw new ArgumentException("Invalid Fighting Pit party.");
        var members = party.Select(id => state.Collection.SingleOrDefault(m => m.Id == id && m.Owned)
            ?? throw new ArgumentException("Fighting Pit requires owned mercenaries.")).ToArray();
        var abilityRanks = members.SelectMany(m => catalog.Require(m.Id).Abilities.Keys.Select(a => LocalProfile.MercenaryAbilityRank(catalog, m, a)))
            .Where(rank => rank > 0).ToArray();
        var equipmentRanks = members.Select(m => m.EquippedEquipmentId == 0 ? 0 : LocalProfile.MercenaryEquipmentRank(catalog, m, m.EquippedEquipmentId));
        return new MercenariesPitPower(members.Select(m => catalog.Level(m.Experience)),
            abilityRanks.Length == 0 ? 1 : (int)Math.Round(abilityRanks.Average(), MidpointRounding.AwayFromZero),
            (int)Math.Round(equipmentRanks.Average(), MidpointRounding.AwayFromZero), catalog.Level(catalog.MaximumExperience));
    }
}

internal sealed class MercenariesPitProgression
{
    internal readonly IReadOnlyList<int> Levels;
    internal readonly int AbilityRank, EquipmentRank;
    internal MercenariesPitProgression(IEnumerable<int> levels, int abilityRank, int equipmentRank)
    { Levels = Array.AsReadOnly(levels.ToArray()); AbilityRank = abilityRank; EquipmentRank = equipmentRank; }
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

    internal static bool ValidArchetype(string archetype) => archetype == null || archetype.Length <= 64;
    private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));

    // Match all six member levels (not only the average or the three starting
    // members). Rank movement is at most one step in either direction.
    internal static MercenariesPitProgression Progression(int playerRating, int opponentRating, MercenariesPitPower power)
    {
        if (power == null || playerRating < 0 || opponentRating < 0) throw new ArgumentException("Invalid Fighting Pit progression.");
        long gap = (long)opponentRating - playerRating;
        int shift = gap > 600 ? 1 : gap < -600 ? -1 : 0;
        return new MercenariesPitProgression(power.Levels.Select(level => Clamp(level + shift, 1, power.MaximumLevel)),
            Clamp(power.AbilityRank + shift, 1, 5), Clamp(power.EquipmentRank + shift, 0, 4));
    }

    // Local, transparent stat growth for rank-independent manifest base stats.
    // Only used if the host explicitly opts into this approximation; it is not
    // a substitute for independently reviewed historical level stat tables.
    internal static int AttackAtLevel(int baseAttack, int level)
    {
        if (baseAttack < 0 || baseAttack > 100000 || level < 1 || level > 30) throw new ArgumentOutOfRangeException();
        return (int)Math.Min(100000, (long)baseAttack + (level - 1) / 3);
    }
    internal static int HealthAtLevel(int baseHealth, int level)
    {
        if (baseHealth < 1 || baseHealth > 100000 || level < 1 || level > 30) throw new ArgumentOutOfRangeException();
        return (int)Math.Min(100000, (long)baseHealth + 2 * (level - 1));
    }

    // Avoid recently faced teams/archetypes when alternatives exist. Compare
    // effective learned rating, preferred party level, and documented local
    // tier bias. Unknown levels/tier/archetypes carry no invented metadata.
    internal static MercenariesPitOpponent Pick(LocalMercenariesFightingPit pit,
        IReadOnlyList<MercenariesPitOpponent> pool, int seed, double partyLevel = 1)
    {
        if (partyLevel < 1 || partyLevel > 30 || double.IsNaN(partyLevel)) throw new ArgumentException("Invalid Fighting Pit party level.");
        if (pool == null || pool.Count == 0 || pool.Any(o => o == null || o.Id <= 0 || o.Rating < 0
            || o.Tier < 0 || o.Tier > 5 || o.PreferredLevel < 0 || o.PreferredLevel > 30 || !ValidArchetype(o.Archetype)
            || !LocalMercenariesFightingPit.Party(o.Party)) || pool.Select(o => o.Id).Distinct().Count() != pool.Count)
            throw new ArgumentException("Invalid local Fighting Pit opponent pool.");
        int rating = pit?.Rating ?? 0;
        var history = pit?.History ?? new List<LocalMercenariesPitResult>();
        var recent = new HashSet<int>(history.AsEnumerable().Reverse().Take(6).Select(h => h.OpponentId));
        var recentArchetypes = new HashSet<string>(history.AsEnumerable().Reverse().Take(2)
            .Select(h => h.OpponentArchetype).Where(a => !string.IsNullOrEmpty(a)), StringComparer.OrdinalIgnoreCase);
        var candidates = pool.Where(o => !recent.Contains(o.Id) && (string.IsNullOrEmpty(o.Archetype) || !recentArchetypes.Contains(o.Archetype))).ToArray();
        if (candidates.Length == 0) candidates = pool.Where(o => !recent.Contains(o.Id)).ToArray();
        if (candidates.Length == 0) candidates = pool.ToArray();
        int Effective(MercenariesPitOpponent o) => pit?.OpponentRatings.FirstOrDefault(r => r.Id == o.Id)?.Rating ?? o.Rating;
        var chosen = candidates.OrderBy(o => Math.Abs((long)Effective(o) - rating)
                + (o.PreferredLevel == 0 ? 0 : Math.Abs(o.PreferredLevel - partyLevel) * 50)
                + (o.Tier >= 4 && partyLevel < 20 ? 200 : 0))
            .ThenBy(o => unchecked((uint)(o.Id * 1103515245 + seed) * 2654435761u)).ThenBy(o => o.Id).First();
        return new MercenariesPitOpponent { Id = chosen.Id, Rating = Effective(chosen), Party = chosen.Party.ToArray(),
            Tier = chosen.Tier, PreferredLevel = chosen.PreferredLevel, Archetype = chosen.Archetype };
    }

    internal static MercenariesPitOutcome Reverse(MercenariesPitOutcome outcome) => outcome == MercenariesPitOutcome.Won
        ? MercenariesPitOutcome.Lost : outcome == MercenariesPitOutcome.Tied ? MercenariesPitOutcome.Tied : MercenariesPitOutcome.Won;
}

public sealed partial class LocalProfile
{
    internal MercenariesPitToken BeginMercenariesPit(IReadOnlyList<int> party, IReadOnlyList<MercenariesPitOpponent> opponents,
        int seed, bool debug = false, MercenariesPitPower power = null, DateTime? utcNow = null) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        if (!LocalMercenariesFightingPit.Party(party) || party.Any(id => !mercs.Collection.Any(m => m.Id == id && m.Owned)))
            throw new ArgumentException("Fighting Pit requires six distinct owned mercenaries.");
        var pit = mercs.FightingPit ?? (mercs.FightingPit = new LocalMercenariesFightingPit());
        if (pit.Season == null && !(debug || IsSandbox))
            pit.Season = NewPitSeason(pit, utcNow ?? DateTime.UtcNow);
        power = power ?? new MercenariesPitPower(Enumerable.Repeat(1, 6), 1, 0);
        var opponent = MercenariesPitRules.Pick(pit, opponents, seed, power.AverageLevel);
        var plan = MercenariesPitRules.Progression(pit.Rating, opponent.Rating, power);
        pit.Pending = new LocalMercenariesPitPending {
            MatchId = Guid.NewGuid().ToString("N"), OpponentId = opponent.Id, OpponentRating = opponent.Rating,
            Party = party.ToList(), OpponentParty = opponent.Party.ToList(), DebugTainted = debug || IsSandbox,
            OpponentLevels = plan.Levels.ToList(), OpponentAbilityRank = plan.AbilityRank,
            OpponentEquipmentRank = plan.EquipmentRank, OpponentArchetype = opponent.Archetype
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
        if (pit.Season == null) pit.Season = NewPitSeason(pit, DateTime.UtcNow);
        bool placement = pit.Season.Played < 5;
        pit.Rating = MercenariesPitRules.Rating(pit.Rating, pending.OpponentRating, outcome, placement);
        pit.Peak = Math.Max(pit.Peak, pit.Rating);
        pit.Season.Peak = Math.Max(pit.Season.Peak, pit.Rating);
        var learned = pit.OpponentRatings.FirstOrDefault(r => r.Id == pending.OpponentId);
        if (learned == null) pit.OpponentRatings.Add(learned = new LocalMercenariesPitOpponentRating { Id = pending.OpponentId });
        learned.Rating = MercenariesPitRules.Rating(pending.OpponentRating, result.Before, MercenariesPitRules.Reverse(outcome), false);
        learned.Games = checked(learned.Games + 1);
        result.Rated = true;
        result.After = pit.Rating;
        if (outcome == MercenariesPitOutcome.Won)
        {
            pit.Wins = checked(pit.Wins + 1); pit.Season.Wins = checked(pit.Season.Wins + 1);
            pit.ChestWins++;
            if (pit.ChestWins == 5) { pit.ChestWins = 0; pit.Chests = checked(pit.Chests + 1); result.ChestEarned = true; }
        }
        else if (outcome == MercenariesPitOutcome.Lost) { pit.Losses = checked(pit.Losses + 1); pit.Season.Losses = checked(pit.Season.Losses + 1); }
        else if (outcome == MercenariesPitOutcome.Tied) { pit.Draws = checked(pit.Draws + 1); pit.Season.Draws = checked(pit.Season.Draws + 1); }
        else { pit.Concedes = checked(pit.Concedes + 1); pit.Season.Concedes = checked(pit.Season.Concedes + 1); }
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
            OpponentRating = pending.OpponentRating, OpponentRatingAfter = learned.Rating, SeasonId = pit.Season.Id,
            OpponentArchetype = pending.OpponentArchetype, Before = result.Before, After = result.After, Turns = turns, Outcome = outcome });
        if (pit.History.Count > 60) pit.History.RemoveAt(0);
        return result;
    });

    private static LocalMercenariesPitSeason NewPitSeason(LocalMercenariesFightingPit pit, DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc) throw new ArgumentException("Fighting Pit season clock must be UTC.");
        // Legacy Pit profiles had lifetime counters but no season state: keep
        // their results in the first local season when the player next enters.
        return new LocalMercenariesPitSeason { Peak = pit.Peak, Wins = pit.Wins, Losses = pit.Losses,
            Draws = pit.Draws, Concedes = pit.Concedes, StartedUtcTicks = utcNow.Ticks };
    }

    internal LocalMercenariesPitSeasonReceipt AdvanceMercenariesPitSeason(int expectedSeasonId,
        MercenariesPitSeasonRules rules, DateTime utcNow, IReadOnlyList<int> rewardMercenaryIds) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        if (IsSandbox || rules == null || utcNow.Kind != DateTimeKind.Utc || rewardMercenaryIds == null
            || rewardMercenaryIds.Any(id => id <= 0) || rewardMercenaryIds.Distinct().Count() != rewardMercenaryIds.Count)
            throw new ArgumentException("Invalid local Fighting Pit season advancement.");
        var state = RequireMercenaries(next);
        var pit = state.FightingPit;
        var season = pit?.Season;
        if (season == null || season.Id != expectedSeasonId || utcNow.Ticks - season.StartedUtcTicks < TimeSpan.FromDays(rules.LengthDays).Ticks)
            throw new InvalidOperationException("Local Fighting Pit season is not due.");
        // Award only to owned mercenaries supplied by the admitted host.
        if (rewardMercenaryIds.Any(id => !state.Collection.Any(m => m.Id == id && m.Owned)))
            throw new ArgumentException("Fighting Pit season rewards require owned mercenaries.");
        var receipt = new LocalMercenariesPitSeasonReceipt { Id = season.Id, Peak = season.Peak, Wins = season.Wins,
            Losses = season.Losses, Draws = season.Draws, Concedes = season.Concedes, EndedUtcTicks = utcNow.Ticks };
        long coins = season.Played >= rules.MinimumGames ? rules.CoinsFor(season.Peak) : 0;
        if (coins > 0)
            foreach (int id in rewardMercenaryIds)
            {
                var mercenary = state.Collection.Single(m => m.Id == id && m.Owned);
                mercenary.Coins = checked(mercenary.Coins + coins);
                receipt.Coins.Add(new LocalMercenariesPitSeasonCoin { MercenaryId = id, Coins = coins });
            }
        pit.Seasons.Add(receipt);
        if (pit.Seasons.Count > 60) pit.Seasons.RemoveAt(0);
        pit.Rating = rules.StartingRating;
        pit.Peak = Math.Max(pit.Peak, pit.Rating);
        pit.Season = new LocalMercenariesPitSeason { Id = checked(season.Id + 1), Peak = pit.Rating, StartedUtcTicks = utcNow.Ticks };
        pit.ChestWins = 0;
        return receipt.Copy();
    });

    private LocalMercenariesFightingPit MatchingPit(LocalProfileData profile, MercenariesPitToken token)
    {
        if (token == null || !ReferenceEquals(token.Owner, this)) throw new InvalidOperationException("Wrong Fighting Pit profile.");
        var pit = RequireMercenaries(profile).FightingPit;
        if (pit?.Pending == null || pit.Pending.MatchId != token.MatchId) throw new InvalidOperationException("No matching pending Fighting Pit match.");
        return pit;
    }
}
