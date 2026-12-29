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

        // Every card referenced by 2017 Dark Wanderer must exist and be implemented in the engine facts.
        foreach (string id in v2017.AllCards())
        {
            var card = Cards.FromId(id);
            Check(card != null && (card.Implemented || card.Type == SabberStoneCore.Enums.CardType.HERO),
                "Dark Wanderer 2017 card missing or unimplemented in engine: " + id);
        }

        // 2023 Diablo IV variant metadata, deck counts, and engine card admission.
        var v2023 = dw.VariantForMode(3);
        Check(v2023 != null && v2023.Id == "2023-diablo4" && v2023.Scenario == 1890502 && v2023.Board == 126
            && v2023.BossCardBack == 379 && v2023.RewardCardBack == 379 && v2023.RewardHeroSkin == "PVPDR_Hero_Diablo"
            && v2023.PersistentBossHealth && v2023.PlayerStartingMana == 2 && v2023.BossStartingMana == 2
            && v2023.Phase1.Health == 50 && v2023.Phase1.Deck.Count == 40 && v2023.Phase1.StartingSecrets.Count == 3
            && v2023.Phase2 != null && v2023.Phase2.Health == 150 && v2023.Phase2.Deck.Count == 40
            && v2023.Phase2.StartingSecrets.SequenceEqual(new[] { "TB_Diablo4_Promo_Card4" }),
            "Dark Wanderer 2023 variant metadata and deck counts");
        foreach (string id in v2023.AllCards())
        {
            var card = Cards.FromId(id);
            Check(card != null && (card.Implemented || card.Type == SabberStoneCore.Enums.CardType.HERO),
                "Dark Wanderer 2023 card missing or unimplemented in engine: " + id);
        }

        // Banned card list must include all anti-secret tech cards on both variants.
        foreach (string banned in new[] { "EX1_544", "EX1_186", "GVG_074", "OG_254", "GIL_648", "BAR_430", "MAW_032" })
            Check(v2017.BannedCards.Contains(banned) && v2023.BannedCards.Contains(banned),
                "Missing banned anti-secret card: " + banned);

        // Save, feat unlock, cosmetic grants, debug isolation, 2023 checkpoints, and reload.
        string path = Path.Combine(root, "boss-brawl-profile.xml");
        using (var profile = new LocalProfile(path))
        {
            // Debug wins record stats but must NOT unlock feats or cosmetics.
            profile.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2017Variant, secretLevel: true, debug: true);
            profile.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2023Variant, debug: true);
            Check(!profile.OwnsCardBack(65) && !profile.OwnsHeroSkin("TB_SPT_DPromo_Hero2")
                && !profile.OwnsCardBack(379) && !profile.OwnsHeroSkin("PVPDR_Hero_Diablo"),
                "Debug boss brawl win must not unlock card backs or hero skins");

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

            // 2023 Diablo checkpoint save + clear.
            profile.SaveBossBrawlCheckpoint(BossBrawlAchievements.DarkWanderer2023Variant, 87, "TB_Diablo4_Promo_Card4_1");
            var cp = profile.GetBossBrawlCheckpoint(BossBrawlAchievements.DarkWanderer2023Variant);
            Check(cp.Health == 87 && cp.Soulstone == "TB_Diablo4_Promo_Card4_1", "2023 checkpoint must save health and soulstone");
        }

        // Reload with active 2023 checkpoint, verify persistence, then win 2023 to clear checkpoint & unlock rewards.
        using (var reloaded = new LocalProfile(path))
        {
            var cp = reloaded.GetBossBrawlCheckpoint(BossBrawlAchievements.DarkWanderer2023Variant);
            Check(cp.Health == 87 && cp.Soulstone == "TB_Diablo4_Promo_Card4_1",
                "Reloaded profile must retain 2023 Diablo checkpoint");
            int packsBefore2023 = reloaded.UnopenedPacks;
            reloaded.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2023Variant, debug: false);
            Check(reloaded.GetBossBrawlCheckpoint(BossBrawlAchievements.DarkWanderer2023Variant).Health == 0,
                "2023 win must clear active Diablo checkpoint");
            Check(reloaded.OwnsCardBack(379) && reloaded.OwnsHeroSkin("PVPDR_Hero_Diablo")
                && reloaded.UnopenedPacks == packsBefore2023 + 2,
                "2023 clear must unlock Card Back 379, Diablo skin, and 2 Wild packs");
            Check(reloaded.ClaimFeat(BossBrawlAchievements.DarkWanderer2023)
                && reloaded.ClaimFeat(BossBrawlAchievements.LordOfTerror2023),
                "2023 feats must be claimable");
        }

        // Reload again and verify durable persistence + Feats projection for all 4 Boss Brawl feats.
        using (var finalProfile = new LocalProfile(path))
        {
            Check(finalProfile.OwnsCardBack(65) && finalProfile.OwnsHeroSkin("TB_SPT_DPromo_Hero2")
                && finalProfile.OwnsCardBack(379) && finalProfile.OwnsHeroSkin("PVPDR_Hero_Diablo"),
                "Reloaded profile must retain all Boss Brawl card backs and hero skins");
            var feats = LocalAchievementFeats.Create(finalProfile.Achievements, finalProfile.FeatsSnapshot());
            foreach (string featId in new[] {
                BossBrawlAchievements.DarkWanderer2017, BossBrawlAchievements.CowKing2017,
                BossBrawlAchievements.DarkWanderer2023, BossBrawlAchievements.LordOfTerror2023 })
            {
                var feat = feats.Find(featId);
                Check(feat != null && feat.Earned && !feat.Unclaimed, "Feats view must project claimed feat: " + featId);
            }
        }

        // V35 -> V36 upgrade compatibility check.
        Check(LocalProfile.IsSupportedVersion(35) && LocalProfile.SaveVersion >= 36,
            "V35 saves must remain supported for upgrade to V36");
        string v35Path = Path.Combine(root, "boss-brawl-v35.xml");
        using (var seeded = new LocalProfile(v35Path))
            seeded.RecordBossBrawlWin(BossBrawlAchievements.DarkWanderer2017Variant, secretLevel: false, debug: false);
        var v35Doc = System.Xml.Linq.XDocument.Load(v35Path);
        v35Doc.Root.Element("Version").Value = "35";
        v35Doc.Save(v35Path);
        using (var upgraded = new LocalProfile(v35Path))
            Check(upgraded.OwnsCardBack(65), "V35 profile must upgrade cleanly to V36 without losing Card Back 65");
        Check(File.Exists(v35Path + ".v35.bak")
            && System.Xml.Linq.XDocument.Load(v35Path).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString(),
            "V35 upgrade must write .v35.bak backup and persist current schema version");

        Console.WriteLine("PASS BossBrawlChecks (2017 & 2023 catalog, banlist, checkpoints, feats, Card Backs 65/379, Cow King & Diablo skins, reload)");
    }
}
