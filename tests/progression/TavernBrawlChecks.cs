using System;
using System.IO;
using System.Linq;

internal static class TavernBrawlChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("tavern-brawl: " + message);
    }

    internal static void Run(string root)
    {
        string path = Path.Combine(root, "tavern-brawl-profile.xml");
        var profile = new LocalProfile(path);
        int goldBefore = profile.Gold;
        long dustBefore = profile.FeatsSnapshot().DustBalance;

        // Debug win pays nothing, grants no class XP, and never advances feat progress.
        int druidXpBefore = profile.ClassXp[LocalCoreProgression.HeroForClass("DRUID")];
        var debugReward = profile.RecordTavernBrawlMatch(
            TavernBrawlAchievements.CavalcadeMode, "DRUID", "Won", 6, false,
            new LocalRewardFacts { ActiveTurns = 5, PlayMilliseconds = 60_000 }, 111, out TavernBrawlMatchXp debugXp, debug: true);
        Check(debugReward.Gold == 0 && debugReward.Dust == 0, "debug match pays nothing");
        Check(debugXp.ClassXpAfter == debugXp.ClassXpBefore && profile.ClassXp[LocalCoreProgression.HeroForClass("DRUID")] == druidXpBefore,
            "debug match grants no class XP");
        Check(profile.Gold == goldBefore && profile.FeatsSnapshot().DustBalance == dustBefore, "debug match leaves balances unchanged");
        Check(TavernBrawlAchievements.CompletedCavalcadeClasses(profile.FeatsSnapshot()) == 0, "debug win does not count toward feat");

        // Early concede with fewer than 2 active turns pays nothing under V7 participation rules.
        var concedeReward = profile.RecordTavernBrawlMatch(
            TavernBrawlAchievements.CavalcadeMode, "HUNTER", "Lost", 2, true,
            new LocalRewardFacts { ActiveTurns = 1, PlayMilliseconds = 10_000 }, 222);
        Check(concedeReward.Gold == 0 && concedeReward.Dust == 0, "early conceded loss pays nothing");

        // Non-conceded eligible loss pays partial V7 loss reward.
        var lossReward = profile.RecordTavernBrawlMatch(
            TavernBrawlAchievements.CavalcadeMode, "HUNTER", "Lost", 6, false,
            new LocalRewardFacts { ActiveTurns = 5, PlayMilliseconds = 540_000 }, 333);
        Check(lossReward.Gold > 0 && lossReward.Dust > 0, "completed non-conceded loss pays normal match V7 loss payout");
        Check(profile.Gold == goldBefore + lossReward.Gold && profile.FeatsSnapshot().DustBalance == dustBefore + lossReward.Dust,
            "loss payout credited to profile balances");

        // Win with each of the 8 Cavalcade classes: each eligible win pays normal match payout + class XP; 8th class unlocks feat.
        int expectedGold = profile.Gold;
        long expectedDust = profile.FeatsSnapshot().DustBalance;
        for (int i = 0; i < TavernBrawlAchievements.CavalcadeClasses.Length; i++)
        {
            string cls = TavernBrawlAchievements.CavalcadeClasses[i];
            string hero = LocalCoreProgression.HeroForClass(cls);
            int xpBefore = profile.ClassXp[hero];
            var winReward = profile.RecordTavernBrawlMatch(
                TavernBrawlAchievements.CavalcadeMode, cls, "Won", 6, false,
                new LocalRewardFacts { ActiveTurns = 5, PlayMilliseconds = 120_000 }, 1000 + i, out TavernBrawlMatchXp winXp);
            Check(winReward.Gold >= 40 && winReward.Dust >= 10, cls + " win pays normal V7 gold and dust");
            Check(winXp.Hero == hero && winXp.ClassXpBefore == xpBefore && winXp.ClassXpAfter > xpBefore
                && profile.ClassXp[hero] == winXp.ClassXpAfter, cls + " win awards normal match class XP");
            expectedGold += winReward.Gold;
            expectedDust += winReward.Dust;
            if (i < 7)
            {
                Check(profile.FeatsSnapshot().TavernBrawlFeatUnlocks.Count == 0,
                    "feat must not unlock before all 8 classes win (at " + (i + 1) + ")");
                var featsPartial = LocalAchievementFeats.Create(profile.Achievements, profile.FeatsSnapshot());
                var row = featsPartial.Find(TavernBrawlAchievements.CavalcadeAllClasses);
                Check(row != null && row.Quota == 8 && row.Progress == i + 1 && !row.Earned,
                    "feat progress tracks " + (i + 1) + "/8");
            }
            else
            {
                expectedDust += 400; // Feat reward: 400 dust + 3 Wild packs.
            }
        }

        Check(profile.Gold == expectedGold && profile.FeatsSnapshot().DustBalance == expectedDust,
            "all 8 win payouts plus 400 feat dust credited cleanly");
        Check(profile.FeatsSnapshot().TavernBrawlFeatUnlocks.Select(r => r.Id)
            .SequenceEqual(new[] { TavernBrawlAchievements.CavalcadeAllClasses }),
            "8th distinct class unlocks cavalcade-all-classes feat");
        Check(profile.PendingNonMatchAchievementNoticeId == TavernBrawlAchievements.CavalcadeAllClasses,
            "unlocked feat queues non-match achievement notice");
        Check(profile.AcknowledgeNonMatchAchievementNotice(TavernBrawlAchievements.CavalcadeAllClasses),
            "non-match achievement notice acknowledges cleanly");
        Check(profile.ClaimFeat(TavernBrawlAchievements.CavalcadeAllClasses)
            && !profile.ClaimFeat(TavernBrawlAchievements.CavalcadeAllClasses),
            "feat claims once cleanly");

        // Save/reload round-trip preserves TavernBrawlStats and TavernBrawlFeatUnlocks.
        profile.Dispose();
        using var reloaded = new LocalProfile(path);
        Check(reloaded.Gold == expectedGold && reloaded.FeatsSnapshot().DustBalance == expectedDust, "reloaded balances match");
        Check(TavernBrawlAchievements.CompletedCavalcadeClasses(reloaded.FeatsSnapshot()) == 8, "reloaded class wins = 8");
        var reloadedFeat = LocalAchievementFeats.Create(reloaded.Achievements, reloaded.FeatsSnapshot()).Find(TavernBrawlAchievements.CavalcadeAllClasses);
        Check(reloadedFeat != null && reloadedFeat.Earned && !reloadedFeat.Unclaimed && reloadedFeat.Progress == 8,
            "reloaded feat shows earned and claimed");
        Console.WriteLine("PASS Tavern Brawl payout & Cavalcade all-8-classes feat");
    }
}
