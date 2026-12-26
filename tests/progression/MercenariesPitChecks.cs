internal static class MercenariesPitChecks
{
    private static int checks;
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException || e is OverflowException)
        { checks++; return; }
        throw new Exception("Expected Fighting Pit rejection.");
    }

    internal static void Run(string root)
    {
        checks = 0;
        string path = Path.Combine(root, "mercenaries-pit.xml");
        int[] party = { 101, 102, 103, 104, 105, 106 };
        var pool = new[] {
            new MercenariesPitOpponent { Id = 1, Rating = 0, Party = new[] { 21, 22, 23, 24, 25, 26 } },
            new MercenariesPitOpponent { Id = 2, Rating = 300, Party = new[] { 31, 32, 33, 34, 35, 36 } } };
        MercenariesPitToken stale;
        int rating, gold, historyCount;
        using (var profile = new LocalProfile(path))
        using (var other = new LocalProfile(Path.Combine(root, "mercenaries-pit-other.xml")))
        {
            profile.InitializeMercenaries(party);
            other.InitializeMercenaries(party);
            Check(profile.MercenariesSnapshot().FightingPit == null, "Fighting Pit opt-in");
            Reject(() => profile.BeginMercenariesPit(party.Take(5).ToArray(), pool, 1));
            Reject(() => profile.BeginMercenariesPit(party, new[] { pool[0], pool[0] }, 1));
            gold = profile.Gold;
            historyCount = profile.History.Count;
            var token = profile.BeginMercenariesPit(party, pool, 1);
            Check(profile.MercenariesSnapshot().FightingPit.Pending.OpponentId == 1, "nearest rated opponent");
            Reject(() => profile.BeginMercenariesPit(party, pool, 1));
            Reject(() => profile.Begin("deck", "npc", 1));
            Reject(() => other.ResolveMercenariesPit(token, MercenariesPitOutcome.Won, 1));
            var pendingBytes = File.ReadAllBytes(path);
            var coinTooEarly = new[] { new MercenariesRewardDelta { MercenaryId = 101, Coins = 1 } };
            Reject(() => profile.ResolveMercenariesPit(token, MercenariesPitOutcome.Won, 1, coinTooEarly));
            Check(File.ReadAllBytes(path).SequenceEqual(pendingBytes), "invalid chest reward no mutation");
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected replace failure"); };
            try { Reject(() => profile.ResolveMercenariesPit(token, MercenariesPitOutcome.Won, 1)); }
            finally { profile.CommitFailure = null; }
            Check(File.ReadAllBytes(path).SequenceEqual(pendingBytes) && profile.MercenariesSnapshot().FightingPit.Pending.MatchId == token.MatchId,
                "atomic failure leaves pending and exact XML");
            var first = profile.ResolveMercenariesPit(token, MercenariesPitOutcome.Won, 2,
                new[] { new MercenariesRewardDelta { MercenaryId = 101, Experience = 50 } });
            Check(first.Rated && first.After == 200 && !first.ChestEarned, "first placement win");
            Check(profile.MercenariesSnapshot().Collection.Single(m => m.Id == 101).Experience == 50, "party XP");
            Reject(() => profile.ResolveMercenariesPit(token, MercenariesPitOutcome.Won, 2));
            var second = profile.BeginMercenariesPit(party, pool, 1);
            Check(profile.MercenariesSnapshot().FightingPit.Pending.OpponentId == 2, "avoids recent rival");
            profile.MarkMercenariesPitDebug(second);
            var debug = profile.ResolveMercenariesPit(second, MercenariesPitOutcome.Won, 1,
                new[] { new MercenariesRewardDelta { MercenaryId = 101, Experience = 1000 } });
            Check(!debug.Rated && profile.MercenariesSnapshot().FightingPit.Wins == 1, "debug result not rated");
            Check(profile.MercenariesSnapshot().Collection.Single(m => m.Id == 101).Experience == 50, "debug XP suppressed");
            for (int win = 2; win <= 5; win++)
            {
                var match = profile.BeginMercenariesPit(party, pool, win);
                var settle = profile.ResolveMercenariesPit(match, MercenariesPitOutcome.Won, 3,
                    win == 5 ? new[] { new MercenariesRewardDelta { MercenaryId = 102, Coins = 25 } } : null);
                Check(settle.ChestEarned == (win == 5), "five-win chest exactly once");
            }
            var pit = profile.MercenariesSnapshot().FightingPit;
            Check(pit.Wins == 5 && pit.Chests == 1 && pit.ChestWins == 0 && pit.History.Count == 5, "pit counters and history");
            Check(profile.MercenariesSnapshot().Collection.Single(m => m.Id == 102).Coins == 25, "chest credit persisted");
            Check(profile.Gold == gold && profile.History.Count == historyCount, "ordinary economy/ladder untouched");
            stale = profile.BeginMercenariesPit(party, pool, 99);
            profile.MarkMercenariesPitDebug(stale);
            rating = profile.MercenariesSnapshot().FightingPit.Rating;
        }
        using (var profile = new LocalProfile(path))
        {
            Check(profile.MercenariesSnapshot().FightingPit.Pending?.DebugTainted == true, "taint survives reopen");
            profile.RecoverInterrupted();
            Check(profile.MercenariesSnapshot().FightingPit.Pending == null && profile.MercenariesSnapshot().FightingPit.Rating == rating, "recover no loss");
            Reject(() => profile.ResolveMercenariesPit(stale, MercenariesPitOutcome.Won, 1));
            var tie = profile.BeginMercenariesPit(party, pool, 9);
            byte[] reopenedBytes = File.ReadAllBytes(path);
            Reject(() => stale.Owner.ResolveMercenariesPit(stale, MercenariesPitOutcome.Won, 99,
                new[] { new MercenariesRewardDelta { MercenaryId = 101, Experience = 999 } }));
            stale.Owner.Dispose();
            Check(File.ReadAllBytes(path).SequenceEqual(reopenedBytes) && profile.MercenariesSnapshot().FightingPit.Pending.MatchId == tie.MatchId
                && profile.MercenariesSnapshot().FightingPit.Rating == rating, "Late disposed-owner result cannot clobber reopened Pit save");
            Reject(() => profile.ResolveMercenariesPit(tie, MercenariesPitOutcome.Tied, 1,
                new[] { new MercenariesRewardDelta { MercenaryId = 101, Experience = 50 } }));
            profile.ResolveMercenariesPit(tie, MercenariesPitOutcome.Tied, 1);
            Check(profile.MercenariesSnapshot().FightingPit.Draws == 1, "tie recorded");
            var loss = profile.BeginMercenariesPit(party, pool, 10);
            profile.ResolveMercenariesPit(loss, MercenariesPitOutcome.Conceded, 1);
            Check(profile.MercenariesSnapshot().FightingPit.Concedes == 1, "concede recorded");
            Check(profile.Gold == gold && profile.History.Count == historyCount, "ordinary progress still untouched");
        }
        Check(MercenariesPitRules.Rating(0, 10000, MercenariesPitOutcome.Lost, false) == 0, "rating floor");
        RankedProgression(root, party);
        Console.WriteLine($"PASS Mercenaries Fighting Pit ({checks} checks)");
    }
    private static void RankedProgression(string root, int[] party)
    {
        var power = new MercenariesPitPower(new[] { 1, 7, 30, 3, 19, 10 }, 3, 2);
        var up = MercenariesPitRules.Progression(0, 1200, power);
        Check(up.Levels.SequenceEqual(new[] {30,20,11,8,4,2}) && up.AbilityRank == 4 && up.EquipmentRank == 3,
            "six sorted levels mirror a mixed party; high rating shifts one rank");
        var down = MercenariesPitRules.Progression(1200, 0, power);
        Check(down.Levels.SequenceEqual(new[] {29,18,9,6,2,1}) && down.AbilityRank == 2 && down.EquipmentRank == 1,
            "weaker opponents mirror every member and floor correctly");
        var capped = MercenariesPitRules.Progression(0, 1000, new MercenariesPitPower(Enumerable.Repeat(2,6),5,4,2));
        Check(capped.Levels.All(l => l == 2) && capped.AbilityRank == 5 && capped.EquipmentRank == 4, "admitted level and rank caps");
        Check(MercenariesPitRules.AttackAtLevel(2,7) == 4 && MercenariesPitRules.HealthAtLevel(9,7) == 21
            && MercenariesPitRules.AttackAtLevel(100000,30) == 100000, "bounded original stat curve");
        Reject(() => new MercenariesPitPower(new[] {1}, 1, 1));
        var peers = new[] {
            new MercenariesPitOpponent { Id=10, Rating=10, PreferredLevel=1, Tier=1, Archetype="alpha", Party=party },
            new MercenariesPitOpponent { Id=11, Rating=0, PreferredLevel=30, Tier=5, Archetype="alpha", Party=party },
            new MercenariesPitOpponent { Id=12, Rating=80, PreferredLevel=2, Tier=2, Archetype="beta", Party=party }
        };
        var simulated = new LocalMercenariesFightingPit();
        Check(MercenariesPitRules.Pick(simulated, peers, 1, 2).Id == 10, "prefer suitable level over top-tier mismatch");
        Check(MercenariesPitRules.Pick(simulated, peers, 1, 30).Id == 11, "advanced party sees advanced opponent");
        simulated.History.Add(new LocalMercenariesPitResult { OpponentId=10, OpponentArchetype="alpha" });
        Check(MercenariesPitRules.Pick(simulated, peers, 1, 30).Id == 12, "recent rival archetype avoided when alternatives exist");
        simulated.History.Clear();
        simulated.OpponentRatings.Add(new LocalMercenariesPitOpponentRating { Id=10, Rating=4000, Games=8 });
        Check(MercenariesPitRules.Pick(simulated, peers, 1, 2).Id == 12, "persisted learned opponent rating matters");

        string path = Path.Combine(root, "mercenaries-pit-ranked.xml");
        var now = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rules = new MercenariesPitSeasonRules(7, 50, 2, new[] { new MercenariesPitSeasonTier(100, 30) });
        int oldPeak;
        using (var profile = new LocalProfile(path))
        {
            profile.InitializeMercenaries(party);
            var opponents = new[] { peers[0] };
            var first = profile.BeginMercenariesPit(party, opponents, 1, power: power, utcNow: now);
            var snap = profile.MercenariesSnapshot().FightingPit;
            Check(snap.Pending.OpponentLevels.SequenceEqual(power.Levels) && snap.Pending.OpponentAbilityRank == 3
                && snap.Pending.OpponentEquipmentRank == 2 && snap.Season.Id == 1, "exact progression saved alongside pending token");
            Reject(() => profile.AdvanceMercenariesPitSeason(1, rules, now.AddDays(8), new[] {party[0]}));
            profile.ResolveMercenariesPit(first, MercenariesPitOutcome.Lost, 4);
            var learned = profile.MercenariesSnapshot().FightingPit.OpponentRatings.Single();
            Check(learned.Games == 1 && learned.Rating > 10, "winning opponent learns reciprocal rating");
            var second = profile.BeginMercenariesPit(party, opponents, 2, power: power, utcNow: now.AddDays(1));
            Check(profile.MercenariesSnapshot().FightingPit.Pending.OpponentRating == learned.Rating, "actual pending match uses learned rating");
            profile.ResolveMercenariesPit(second, MercenariesPitOutcome.Won, 3,
                new[] { new MercenariesRewardDelta { MercenaryId = party[0], Experience = 75 } });
            var catalog = new MercenariesProgressionCatalog(new long[] { 0, 50, 75 }, party.Select(id =>
                new MercenaryProgressionDefinition(id, 0,
                    new[] { new MercenaryAbilityProgression(id + 1000, 1, 0), new MercenaryAbilityProgression(id + 2000, 3, 0) },
                    new[] { new MercenaryEquipmentProgression(id + 3000, 1, MercenariesEquipmentUnlockKind.Level, 1, 0) })));
            foreach (int id in party)
            {
                profile.UpgradeMercenaryAbility(catalog, id, id + 1000, 1);
                profile.EquipMercenary(catalog, id, id + 3000);
            }
            var actualPower = MercenariesPitPower.From(profile.MercenariesSnapshot(), party, catalog);
            Check(actualPower.Levels.SequenceEqual(new[] {3,1,1,1,1,1}) && actualPower.MaximumLevel == 3
                && actualPower.AbilityRank == 2 && actualPower.EquipmentRank == 1, "derive mixed progression from actual persisted levels, unlocked skill ranks and equipped gear");
            snap = profile.MercenariesSnapshot().FightingPit;
            Check(snap.Season.Wins == 1 && snap.Season.Losses == 1 && snap.OpponentRatings.Single().Games == 2
                && snap.History.All(h => h.SeasonId == 1), "season counters and per-opponent history");
            oldPeak = snap.Season.Peak;
            var debug = profile.BeginMercenariesPit(party, opponents, 3, debug: true, utcNow: now.AddDays(2));
            profile.ResolveMercenariesPit(debug, MercenariesPitOutcome.Won, 2);
            Check(profile.MercenariesSnapshot().FightingPit.Season.Wins == 1 && profile.MercenariesSnapshot().FightingPit.OpponentRatings.Single().Games == 2,
                "debug match never updates opponent rating or season");
            Reject(() => profile.AdvanceMercenariesPitSeason(1, rules, now.AddDays(6), new[] {party[0]}));
            Reject(() => profile.AdvanceMercenariesPitSeason(1, rules, now.AddDays(7), new[] {999}));
            var bytes = File.ReadAllBytes(path);
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected replace failure"); };
            try { Reject(() => profile.AdvanceMercenariesPitSeason(1, rules, now.AddDays(7), new[] {party[0]})); }
            finally { profile.CommitFailure = null; }
            Check(File.ReadAllBytes(path).SequenceEqual(bytes) && profile.MercenariesSnapshot().FightingPit.Season.Id == 1,
                "season payout rolls back atomically on failure");
        }
        using (var reopened = new LocalProfile(path))
        {
            var receipt = reopened.AdvanceMercenariesPitSeason(1, rules, now.AddDays(7), new[] {party[0]});
            var state = reopened.MercenariesSnapshot();
            Check(receipt.Id == 1 && receipt.Peak == oldPeak && receipt.Coins.Single().Coins == 30
                && state.Collection.Single(m => m.Id == party[0]).Coins == 30, "injected local season reward paid once");
            Check(state.FightingPit.Rating == 50 && state.FightingPit.Peak >= oldPeak && state.FightingPit.Season.Id == 2
                && state.FightingPit.Season.Played == 0 && state.FightingPit.Wins == 1 && state.FightingPit.Losses == 1,
                "rating reset and season placement restart preserve lifetime history");
            Check(state.FightingPit.ChestWins == 0 && state.FightingPit.OpponentRatings.Single().Games == 2,
                "season rollover resets chest but preserves local learned teams");
            Reject(() => reopened.AdvanceMercenariesPitSeason(1, rules, now.AddDays(14), new[] {party[0]}));
            var emptySeason = reopened.AdvanceMercenariesPitSeason(2, rules, now.AddDays(14), new[] {party[0]});
            Check(emptySeason.Coins.Count == 0 && reopened.MercenariesSnapshot().Collection.Single(m => m.Id == party[0]).Coins == 30,
                "no rating-based free loot without season games");
        }
        using (var reopened = new LocalProfile(path))
        {
            var pit = reopened.MercenariesSnapshot().FightingPit;
            Check(pit.Seasons.Count == 2 && pit.Season.Id == 3 && pit.Seasons[0].Coins.Single().Coins == 30,
                "season receipts persist after reopening");
            var token = reopened.BeginMercenariesPit(party, new[] {peers[0]}, 4, power: power, utcNow: now.AddDays(14));
            var pending = reopened.MercenariesSnapshot().FightingPit.Pending;
            int expectedPlacement = MercenariesPitRules.Rating(pit.Rating, pending.OpponentRating, MercenariesPitOutcome.Won, true);
            var placement = reopened.ResolveMercenariesPit(token, MercenariesPitOutcome.Won, 1);
            Check(placement.After == expectedPlacement && reopened.MercenariesSnapshot().FightingPit.Season.Wins == 1,
                "first rated game of new season uses placement multiplier");
            Reject(() => new MercenariesPitSeasonRules(7, 50, 0, Array.Empty<MercenariesPitSeasonTier>()));
        }
    }

}
