using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Model;

internal static class BossBrawlChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("BossBrawlChecks FAIL: " + message);
    }

    internal static void Run(string root)
    {
        NpcWorldJson.Parser = MiniJSON.Json.Deserialize;
        var all = BossBrawlCatalog.All;
        Check(all.Count >= 1, "At least one boss brawl definition must be embedded");
        var dw = all.Single(d => d.Id == "dark-wanderer");
        Check(dw.Adventure == 1890500 && dw.ChooserArtCard == "TB_SPT_DPromo_Hero", "Dark Wanderer adventure metadata");
        var v2017 = dw.VariantForMode(1);
        Check(v2017 != null && v2017.Id == "2017-classic" && v2017.Scenario == 2127 && v2017.Board == 12
            && v2017.BossCardBack == 65 && v2017.RewardCardBack == 65
            && v2017.PlayerStartingMana == 2 && v2017.BossStartingMana == 2
            && v2017.Phase1.Deck.Count == 30 && v2017.Phase2.Deck.Count == 45
            && v2017.Phase1.StartingSecrets.Count == 10 && v2017.Phase1.StartingSecretCount == 3,
            "Dark Wanderer 2017 variant metadata and deck counts");

        // Every card referenced by 2017 Dark Wanderer must exist in the engine facts.
        foreach (string id in v2017.AllCards())
        {
            var card = Cards.FromId(id);
            Check(card != null, "Dark Wanderer card missing in engine: " + id);
        }

        // Banned card list must include all anti-secret tech cards.
        foreach (string banned in new[] { "EX1_544", "EX1_186", "GVG_074", "OG_254", "GIL_648", "BAR_430", "MAW_032" })
            Check(v2017.BannedCards.Contains(banned), "Missing banned anti-secret card: " + banned);

        // Save, feat unlock, cosmetic grants, debug isolation, and reload.
        string path = Path.Combine(root, "boss-brawl-profile.xml");
        using (var profile = new LocalProfile(path))
        {
            // Debug wins record stats but must NOT unlock feats or cosmetics.
            profile.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2017Variant, secretLevel: true, debug: true);
            Check(!profile.OwnsCardBack(65) && !profile.OwnsHeroSkin("TB_SPT_DPromo_Hero2"),
                "Debug boss brawl win must not unlock card back or hero skin");

            // Normal Phase 1 win unlocks Dark Wanderer feat + Secret Level card back (65), NOT Cow King skin.
            profile.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2017Variant, secretLevel: false, debug: false);
            Check(profile.OwnsCardBack(65), "2017 clear must unlock Secret Level card back 65");
            Check(!profile.OwnsHeroSkin("TB_SPT_DPromo_Hero2"), "Non-secret-level clear must not unlock Cow King skin");
            Check(profile.ClaimFeat(BossBrawlAchievements.DarkWanderer2017), "Dark Wanderer feat must be claimable");
            Check(!profile.ClaimFeat(BossBrawlAchievements.DarkWanderer2017), "Dark Wanderer feat claim must be idempotent");

            // Secret Cow Level win unlocks Cow King feat + TB_SPT_DPromo_Hero2 skin + 2 Wild packs.
            int packsBefore = profile.UnopenedPacks;
            profile.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2017Variant, secretLevel: true, debug: false);
            Check(profile.OwnsHeroSkin("TB_SPT_DPromo_Hero2"), "Secret Cow Level clear must unlock Cow King skin");
            Check(profile.UnopenedPacks == packsBefore + 2, "Cow King feat must grant 2 Wild packs");
            Check(profile.ClaimFeat(BossBrawlAchievements.CowKing2017), "Cow King feat must be claimable");
        }

        // Reload and verify durable persistence + Feats projection.
        using (var reloaded = new LocalProfile(path))
        {
            Check(reloaded.OwnsCardBack(65) && reloaded.OwnsHeroSkin("TB_SPT_DPromo_Hero2"),
                "Reloaded profile must retain Secret Level card back and Cow King skin");
            var feats = LocalAchievementFeats.Create(reloaded.Achievements, reloaded.FeatsSnapshot());
            var dwFeat = feats.Find(BossBrawlAchievements.DarkWanderer2017);
            var cowFeat = feats.Find(BossBrawlAchievements.CowKing2017);
            Check(dwFeat != null && dwFeat.Earned && !dwFeat.Unclaimed
                && cowFeat != null && cowFeat.Earned && !cowFeat.Unclaimed,
                "Feats view must project both earned and claimed Boss Brawl feats");
        }

        Console.WriteLine("PASS BossBrawlChecks (catalog, banlist, feats, Card Back 65, Cow King skin, reload)");
    }
}
