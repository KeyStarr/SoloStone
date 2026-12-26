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
        Console.WriteLine($"PASS Mercenaries Fighting Pit ({checks} checks)");
    }
}
