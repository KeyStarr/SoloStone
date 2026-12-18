using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// #608 Cash in rank (lean v1): claim the end-of-season chest for the current rank (LadderRules.SeasonCashInReward) and
// reset that format's ladder to Bronze 10 for a fresh climb. One atomic Snapshot -> Commit -> Backup("season") per
// cash-in; first-time rank milestones (FloorsRewarded) are never reset, so a season cannot be farmed through them.
public sealed partial class LocalProfile
{
    // The ladder season per format; saves that never cashed in read as season 1 (no schema migration).
    public int LadderSeason(string format = StandardFormat) => SeasonOf(data, format);
    public IReadOnlyList<LocalSeasonCashIn> SeasonCashIns => data.SeasonCashIns.Select(SeasonCopy).ToArray();
    public LocalSeasonCashIn LastSeasonCashIn(string format = StandardFormat) =>
        data.SeasonCashIns.LastOrDefault(receipt => receipt.Format == format) is LocalSeasonCashIn last ? SeasonCopy(last) : null;

    private static int SeasonOf(LocalProfileData profile, string format) =>
        Math.Max(1, format == ClassicFormat ? profile.ClassicSeason : format == WildFormat ? profile.WildSeason : profile.StandardSeason);

    // Display-adjusted star index matching the native 3/3 boundary display (ShowsFullPreviousRank), used uniformly for
    // cash-in eligibility, chest preview, confirm rank text, and receipt recording so Bronze 10 3/3 never cashes in.
    internal static int DisplayStarIndex(int stars, bool arrivedByWin) =>
        LadderRules.ShowsFullPreviousRank(stars, arrivedByWin) ? stars - 1 : stars;
    internal static int DisplayStarIndex(LocalProfileData profile, string format) =>
        DisplayStarIndex(FormatLadder(profile, format).StarIndex, ArrivedByWin(profile, format));

    // Cheap rank reads for the native confirm popup (Stars/Rank are Standard-only). LadderRank applies the same 3/3
    // boundary display (ShowsFullPreviousRank) that the in-game medal and results screen show.
    public int LadderStars(string format = StandardFormat) => FormatLadder(data, format).StarIndex;
    public string LadderRank(string format = StandardFormat) => LadderRules.RankName(DisplayStarIndex(data, format));

    private static LocalSeasonCashIn SeasonCopy(LocalSeasonCashIn r) => r == null ? null : new LocalSeasonCashIn {
        Season = r.Season, Format = r.Format, RankLabel = r.RankLabel, Stars = r.Stars, ResetMatchCount = r.ResetMatchCount,
        Gold = r.Gold, Dust = r.Dust, PackType = r.PackType, PackCount = r.PackCount, Utc = r.Utc
    };

    // True when the active profile state supports a cash-in: a settled ladder (rule version 2, no pending match) above
    // Bronze 10. Legacy-seeded saves (rule version 0, including the Legend One creation cheat) refuse: their replay has
    // no stored position to reset from.
    public bool CanCashInRank(string format = StandardFormat) => CashInBlock(data, format) == null;

    internal static string CashInBlock(LocalProfileData profile, string format)
    {
        if (profile == null || format != ClassicFormat && format != WildFormat && format != StandardFormat)
            return "Unknown format.";
        if (profile.Pending != null) return "Finish the pending match first.";
        if (RunFightUnderway(profile)) return "Finish the run fight first.";
        int version = format == ClassicFormat ? profile.ClassicLadderRuleVersion : format == WildFormat ? profile.WildLadderRuleVersion : profile.LadderRuleVersion;
        if (version != LadderRules.RuleVersion) return "Cash in needs a settled ladder season.";
        // Bronze 10 keeps display indices 0-2 (including 3/3 on a win arrival): nothing below Bronze 9 has a chest to pay.
        if (DisplayStarIndex(profile, format) < 3) return "Climb above Bronze 10 to cash in.";
        return null;
    }

    // The chest pack follows the format cashed in: Classic packs in Classic; Wild packs in Wild when that pool is
    // loaded (else the newest set); Standard cash-ins pay the newest set.
    internal static string SeasonChestPackType(string format) =>
        format == ClassicFormat ? FairPackRules.Classic
        : format == WildFormat && FairPackRules.IsKnown(FairPackRules.Wild) ? FairPackRules.Wild
        : FairPackRules.NewestSet;

    // The one shared chest computation for the confirm popup, the test-control status and the cash-in itself, so the
    // popup and the receipt can never diverge. The chest is null at Bronze 10.
    public (LadderRules.SeasonChest Chest, string PackType) SeasonCashInPreview(string format = StandardFormat)
    {
        var before = FormatLadder(data, format);
        return (LadderRules.SeasonCashInReward(DisplayStarIndex(data, format), before.LegendReached), SeasonChestPackType(format));
    }

    // The exact reason this save cannot cash in now, or null when it can; the native confirm shows it instead of
    // letting CashInRank throw.
    public string CashInBlockReason(string format = StandardFormat) => CashInBlock(data, format);

    public LocalSeasonCashIn CashInRank(string format = StandardFormat)
    {
        string blocked = CashInBlock(data, format);
        if (blocked != null) throw new InvalidOperationException(blocked);
        var (chest, packType) = SeasonCashInPreview(format);
        int displayStars = DisplayStarIndex(data, format);
        if (chest == null) throw new InvalidOperationException("Climb above Bronze 10 to cash in.");
        var next = Snapshot();
        var state = format == ClassicFormat ? next.ClassicLadderState : format == WildFormat ? next.WildLadderState : next.LadderState;
        int season = SeasonOf(next, format) + 1;
        var fresh = LadderRules.Fresh();
        // Reset only this format's climb progress. Milestone claims (FloorsRewarded) and every other save area stay.
        state.StarIndex = 0; state.BestStarIndex = 0; state.StreakWins = 0; state.LegendReached = false;
        state.PlacementGames = fresh.PlacementGames; state.Multiplier = fresh.Multiplier; state.HiddenRating = fresh.Rating;
        int resetMatch = RankedMatches(next, format).Count;
        if (format == ClassicFormat) { next.ClassicSeason = season; next.ClassicSeasonResetMatch = resetMatch; }
        else if (format == WildFormat) { next.WildSeason = season; next.WildSeasonResetMatch = resetMatch; }
        else { next.StandardSeason = season; next.StandardSeasonResetMatch = resetMatch; }
        next.GoldBalance = checked(next.GoldBalance + chest.Gold);
        next.DustBalance = checked(next.DustBalance + chest.Dust);
        AddPacks(next, packType, chest.Packs);
        var receipt = new LocalSeasonCashIn {
            Season = season, Format = format, RankLabel = LadderRules.RankName(displayStars), Stars = displayStars, ResetMatchCount = resetMatch,
            Gold = chest.Gold, Dust = chest.Dust, PackType = packType, PackCount = chest.Packs,
            Utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
        };
        next.SeasonCashIns.Add(receipt);
        Commit(next);
        Backup("season");
        return SeasonCopy(receipt);
    }
}
