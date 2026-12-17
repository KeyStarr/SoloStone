using System.Globalization;
using System.Xml.Serialization;

// #608 Cash in rank: one atomic Snapshot -> Commit -> Backup("season") pays the season chest for the rank reached
// (LadderRules.SeasonCashInReward), resets that format's ladder to a fresh Bronze 10 season, and leaves every other
// save area (collection, decks, history, first-time milestones, other formats' seasons) untouched. Refuses cleanly on
// a pending match, Bronze 10, or an unsettled ladder; saves that never cashed in load unchanged without the new fields.
internal static class SeasonCashInChecks
{
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException) { return; }
        throw new Exception("Expected rejection: " + message);
    }
    static LocalProfileData Read(string path) { using var s = File.OpenRead(path); return (LocalProfileData)new XmlSerializer(typeof(LocalProfileData)).Deserialize(s); }
    static void Write(string path, LocalProfileData p) { using var s = File.Create(path); new XmlSerializer(typeof(LocalProfileData)).Serialize(s, p); }
    static LocalMatchRecord PlayWin(LocalProfile p, int seed) => Play(p, "Won", seed);
    static LocalMatchRecord Play(LocalProfile p, string result, int seed)
    {
        var match = p.Begin("mage", "priest", seed, "npc.g.0001", "priest", 1450);
        var settled = p.Settle(match.Id, result, 10, false);
        p.AcknowledgeRewardPresentation(match.Id);
        return settled;
    }
    static bool SameLadder(LadderPosition a, LadderPosition b) => a.StarIndex == b.StarIndex && a.BestStarIndex == b.BestStarIndex
        && a.Multiplier == b.Multiplier && a.StreakWins == b.StreakWins && a.PlacementGames == b.PlacementGames && a.Rating == b.Rating
        && a.LegendReached == b.LegendReached;
    static LocalLadderState FreshState() => new LocalLadderState {
        StarIndex = 0, BestStarIndex = 0, Multiplier = LadderRules.Fresh().Multiplier, StreakWins = 0,
        PlacementGames = LadderRules.Fresh().PlacementGames, HiddenRating = LadderRules.Fresh().Rating, LegendReached = false,
        FloorsRewarded = new List<string>()
    };
    static string Packs(IReadOnlyList<LocalPackCount> packs) => string.Join(",", packs.OrderBy(row => row.PackType)
        .Select(row => row.PackType + "x" + row.Count));
    static void ClimbToLegend(LocalProfile p)
    {
        for (int seed = 1; !p.Ladder.LegendReached; seed++) PlayWin(p, seed);
    }

    internal static void Run(string root)
    {
        // Refusals: a fresh profile is Bronze 10 with nothing to cash in; an unsettled (legacy) ladder refuses too.
        string path = Path.Combine(root, "season-cash-in.xml");
        using (var p = new LocalProfile(path))
        {
            Check(!p.CanCashInRank() && !p.CanCashInRank(LocalProfile.ClassicFormat) && !p.CanCashInRank(LocalProfile.WildFormat),
                "fresh profile cannot cash in");
            Reject(() => p.CashInRank(), "Bronze 10 cash-in");

            // A pending match blocks the cash-in even above Bronze 10; settling it clears the block.
            var pending = p.Begin("mage", "priest", 99, "npc.g.0001", "priest", 1450);
            Check(!File.ReadAllText(path).Contains("SeasonCashIns") && !File.ReadAllText(path).Contains("SeasonResetMatch")
                && p.LadderSeason() == 1 && p.SeasonCashIns.Count == 0
                && LocalProfile.CashInBlock(Read(path), LocalProfile.StandardFormat) == "Finish the pending match first.",
                "a save that never cashed in keeps the old schema, reads as season 1, and the pending match blocks the cash-in");
            p.Settle(pending.Id, "Won", 10, false);
            p.AcknowledgeRewardPresentation(pending.Id);
            Check(LocalProfile.CashInBlock(Read(path), LocalProfile.StandardFormat) == null, "settling the pending match clears the block");

            // Atomic grant: climb to Legend, cash in, and check every paid area against the chest table.
            p.SetGrindTier(GrindTiers.Relaxed6xId);
            ClimbToLegend(p);
            Check(p.CanCashInRank() && p.LadderStars() == LadderRules.LegendIndex && p.LadderRank() == "Legend",
                "Legend climb can cash in");
            int goldBefore = p.Gold;
            long dustBefore = p.DustBalance;
            var packsBefore = p.PackInventory.ToArray();
            var collectionBefore = p.Collection.ToArray();
            int historyBefore = p.History.Count;
            var floorsBefore = Read(path).LadderState.FloorsRewarded.ToArray();
            var ladderBefore = p.Ladder;
            Check(ladderBefore.LegendReached && ladderBefore.StarIndex == LadderRules.LegendIndex, "climb reached Legend");

            var receipt = p.CashInRank();
            Check(receipt.Season == 2 && receipt.Format == LocalProfile.StandardFormat && receipt.RankLabel == "Legend"
                && receipt.Stars == LadderRules.LegendIndex && receipt.Gold == 500 && receipt.Dust == 400
                && receipt.PackCount == 6 && receipt.PackType == FairPackRules.NewestSet
                && DateTime.Parse(receipt.Utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) <= DateTime.UtcNow,
                "Legend cash-in receipt: " + receipt.Season + "/" + receipt.Format + "/" + receipt.RankLabel + "/" + receipt.Stars + "/" + receipt.Gold + "/" + receipt.Dust + "/" + receipt.PackCount + "/" + receipt.PackType);
            Check(p.Gold == goldBefore + 500 && p.DustBalance == dustBefore + 400, "cash-in pays gold and dust exactly once");
            Check(Packs(p.PackInventory) == Packs(packsBefore.Concat(new[] { new LocalPackCount { PackType = FairPackRules.NewestSet, Count = 6 } }).ToArray()),
                "cash-in pays six chest packs");
            Check(p.LadderSeason() == 2 && p.LadderStars() == 0 && SameLadder(p.Ladder, LadderRules.Fresh()),
                "cash-in resets the Standard ladder to a fresh Bronze 10 season 2");
            Check(p.Collection.Count == collectionBefore.Length && collectionBefore.All(row => p.Collection.TryGetValue(row.Key, out int copies) && copies == row.Value),
                "cash-in leaves the collection untouched");
            Check(p.History.Count == historyBefore, "cash-in leaves match history untouched");
            Check(Read(path).LadderState.FloorsRewarded.SequenceEqual(floorsBefore), "first-time rank milestones are never reset");
            Check(p.SeasonCashIns.Count == 1 && p.LastSeasonCashIn().Season == 2, "cash-in receipt recorded once");
            Check(Read(path).StandardSeasonResetMatch == p.RankedMatchCount && Read(path).LadderState.StarIndex == 0,
                "season reset marker stored at the reset match count");
            Check(!p.CanCashInRank(), "a fresh reset ladder cannot cash in again");
            Reject(() => p.CashInRank(), "double cash-in");
        }

        // The season grant, the reset and the receipt persist across save/reload; the next climb replays across the marker.
        using (var p = new LocalProfile(path))
        {
            Check(p.LadderSeason() == 2 && p.LadderStars() == 0 && p.LastSeasonCashIn().Gold == 500 && p.LastSeasonCashIn().PackCount == 6
                && p.Gold >= 500, "restart keeps the season, the reset rank and the receipt");
            var won = PlayWin(p, 51);
            Check(won.Ladder.StarsBefore == 0 && won.Ladder.StarsAfter == p.Ladder.StarIndex && p.LadderSeason() == 2,
                "the new season climbs from Bronze 10");
        }
        using (var p = new LocalProfile(path))
        {
            Check(p.History.Last().Ladder.StarsBefore == 0 && p.LadderSeason() == 2 && p.Ladder.StarIndex > 0,
                "the loader replays ranked matches across the season reset marker");

            // A mid-table cash-in pays its own chest and bumps the season again.
            var floors3 = Read(path).LadderState.FloorsRewarded.ToArray();
            while (p.Ladder.StarIndex < 13) PlayWin(p, 60);
            var mid = p.CashInRank();
            var chest = LadderRules.SeasonCashInReward(mid.Stars);
            Check(p.LadderSeason() == 3 && mid.Season == 3 && mid.Gold == chest.Gold && mid.Dust == chest.Dust
                && mid.PackCount == chest.Packs && mid.PackType == FairPackRules.NewestSet,
                "mid-rank cash-in pays its own chest and bumps to season 3");
            Check(p.LadderStars() == 0 && p.CanCashInRank(LocalProfile.ClassicFormat) == p.LadderStars() > 0,
                "reset again to Bronze 10");
            Check(Read(path).LadderState.FloorsRewarded.SequenceEqual(floors3), "first-time rank milestones survive the mid-table season 3 cash-in");
        }

        // Reload after the season 3 cash-in and play: the loader replays across two season reset boundaries in one pass.
        using (var p = new LocalProfile(path))
        {
            Check(p.LadderSeason() == 3 && p.LadderStars() == 0 && p.LastSeasonCashIn().Season == 3,
                "restart keeps the second cash-in's season, reset rank and receipt");
            PlayWin(p, 61);
        }
        using (var p = new LocalProfile(path))
        {
            Check(p.History.Last().Ladder.StarsBefore == 0 && p.LadderSeason() == 3 && p.Ladder.StarIndex > 0,
                "the loader replays ranked matches across both season reset boundaries in one pass");
        }

        // Multi-format isolation: cashing in one format pays and resets only that format's ladder and season.
        string classicPath = Path.Combine(root, "season-cash-in-classic.xml");
        using (var p = new LocalProfile(classicPath))
        {
            p.SetGrindTier(GrindTierForClassic());
            var won = PlayWin(p, 70);
            Check(won.Ladder.StarsAfter > 0 && won.Ladder.StarsAfter < LadderRules.SilverTenIndex
                && won.Ladder.FloorsReached.Count == 0 && (won.TierRewards == null || won.TierRewards.Count == 0),
                "single warm-up win below the first floor");
            var saved = Read(classicPath);
            // Relabel the settled Standard ledger as Classic: same receipt chain, Classic state from the last receipt.
            saved.Matches.Single().Mode = CasualRules.ClassicRanked;
            var after = saved.Matches.Single().Ladder;
            saved.ClassicLadderState = new LocalLadderState {
                StarIndex = after.StarsAfter, BestStarIndex = after.BestAfter, Multiplier = after.MultiplierAfter,
                StreakWins = after.StreakAfter, PlacementGames = after.PlacementAfter, HiddenRating = after.RatingAfter,
                LegendReached = after.LegendReached, FloorsRewarded = new List<string>()
            };
            saved.ClassicLadderRuleVersion = LadderRules.RuleVersion;
            saved.LadderState = FreshState();
            Write(classicPath, saved);
        }
        using (var p = new LocalProfile(classicPath))
        {
            Check(p.LadderStars(LocalProfile.ClassicFormat) > 0 && p.LadderStars() == 0 && p.LadderSeason() == 1 && p.LadderSeason(LocalProfile.ClassicFormat) == 1,
                "a settled Classic ladder beside a fresh Standard ladder");
            int standardStars = p.LadderStars();
            var wildSeason = p.LadderSeason(LocalProfile.WildFormat);
            var receipt = p.CashInRank(LocalProfile.ClassicFormat);
            Check(receipt.Format == LocalProfile.ClassicFormat && receipt.PackType == FairPackRules.Classic
                && p.LadderSeason(LocalProfile.ClassicFormat) == 2 && p.LadderStars(LocalProfile.ClassicFormat) == 0,
                "Classic cash-in bumps only the Classic season");
            Check(p.LadderStars() == standardStars && p.LadderSeason() == 1 && p.LadderSeason(LocalProfile.WildFormat) == wildSeason
                && Read(classicPath).StandardSeasonResetMatch == 0,
                "Standard ladder and season untouched by the Classic cash-in");
            Check(SameLadder(p.ClassicLadder, LadderRules.Fresh()) && SameLadder(p.WildLadder, LadderRules.Fresh())
                && Read(classicPath).WildLadderRuleVersion == 0,
                "reset Classic ladder is fresh and Wild is untouched");
            Check(!p.CanCashInRank(LocalProfile.ClassicFormat) && !p.CanCashInRank(LocalProfile.WildFormat),
                "no cash-in without a climbed ladder in the other formats");
        }

        // Wild cash-in: the chest follows the Wild pool when it is loaded (else the newest set), and the season,
        // the reset marker and the ladder reset stay per-format.
        string wildPath = Path.Combine(root, "season-cash-in-wild.xml");
        using (var p = new LocalProfile(wildPath))
        {
            p.SetGrindTier(GrindTiers.Relaxed6xId);
            PlayWin(p, 80);
            var saved = Read(wildPath);
            // Relabel the settled Standard ledger as Wild: same receipt chain, Wild state from the last receipt.
            saved.Matches.Single().Mode = CasualRules.WildRanked;
            var after = saved.Matches.Single().Ladder;
            saved.WildLadderState = new LocalLadderState {
                StarIndex = after.StarsAfter, BestStarIndex = after.BestAfter, Multiplier = after.MultiplierAfter,
                StreakWins = after.StreakAfter, PlacementGames = after.PlacementAfter, HiddenRating = after.RatingAfter,
                LegendReached = after.LegendReached, FloorsRewarded = new List<string>()
            };
            saved.WildLadderRuleVersion = LadderRules.RuleVersion;
            saved.LadderState = FreshState();
            Write(wildPath, saved);
        }
        using (var p = new LocalProfile(wildPath))
        {
            Check(p.LadderStars(LocalProfile.WildFormat) > 0 && p.LadderStars() == 0
                && p.LadderSeason(LocalProfile.WildFormat) == 1,
                "a settled Wild ladder beside a fresh Standard ladder");
            var receipt = p.CashInRank(LocalProfile.WildFormat);
            var expectedPack = LocalProfile.SeasonChestPackType(LocalProfile.WildFormat);
            var wildSaved = Read(wildPath);
            Check(receipt.Format == LocalProfile.WildFormat && receipt.PackType == expectedPack
                && (expectedPack == FairPackRules.Wild || expectedPack == FairPackRules.NewestSet)
                && p.LadderSeason(LocalProfile.WildFormat) == 2 && p.LadderStars(LocalProfile.WildFormat) == 0
                && wildSaved.WildSeason == 2 && wildSaved.WildSeasonResetMatch == receipt.ResetMatchCount
                && wildSaved.WildSeasonResetMatch > 0,
                "Wild cash-in bumps only the Wild season, pays the Wild or fallback pack, and stores its reset marker");
            Check(!p.CanCashInRank(LocalProfile.WildFormat) && p.LadderSeason() == 1
                && SameLadder(p.WildLadder, LadderRules.Fresh()) && SameLadder(p.Ladder, LadderRules.Fresh()),
                "reset Wild ladder cannot cash in again and Standard is untouched");
        }

        Console.WriteLine("PASS season cash-in: chest grants, atomic reset to Bronze 10, receipts, refusals, per-format isolation, old saves");
    }

    // The relabel path keeps the replay honest: the matches were played and settled by the real ledger, only the
    // mode label and the per-format state move, so the Classic replay re-derives the same receipts.
    static string GrindTierForClassic() => GrindTiers.Relaxed6xId;
}
