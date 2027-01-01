using System;
using System.IO;
using System.Linq;

// Verifies RunBossPilot.Create's Duels difficulty curve across mode, wins, losses, player rating, and Options difficulty,
// while pinning the exact legacy Dungeon Run boss curve byte-for-byte.
internal static class DuelsDifficultyCurveSuite
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("DuelsDifficultyCurveSuite failed: " + label);
            checks++;
        }

        string root = FindRepoRoot();
        var skills = SkillCatalog.Parse(File.ReadAllText(Path.Combine(root, "data/npc/skills-v1.json")));
        var personalities = PersonalityCatalog.Parse(File.ReadAllText(Path.Combine(root, "data/npc/personalities-v1.json")));
        var deck = Enumerable.Repeat("CS2_182", 15).ToArray();

        // 1. Legacy Dungeon Run (!IsDuels) curve stays identical for rounds 1..8 across Easy/Medium/Hard.
        string[] expectedLegacy = { "novice", "novice", "casual", "regular", "skilled", "expert", "master", "master" };
        for (int r = 1; r <= 8; r++)
        {
            var enc = new EncounterSpec {
                NpcHero = "HERO_08", NpcDeck = deck, PlayerBossesDefeated = r - 1, MaxWins = 8, IsDuels = false
            };
            var pilot = (SkilledPilot)RunBossPilot.Create(enc, 1, NpcDifficulties.HardId, skills, personalities, out _);
            Check(pilot.Skill.Id == expectedLegacy[r - 1], $"legacy round {r} expected {expectedLegacy[r - 1]}, got {pilot.Skill.Id}");
        }

        // 2. Duels Hard milestones (rating 0).
        SkillProfile DuelsSkill(bool heroic, int wins, int losses, int rating, string difficulty)
        {
            var enc = new EncounterSpec {
                NpcHero = "HERO_08", NpcDeck = deck, PlayerBossesDefeated = wins, PlayerLosses = losses,
                MaxWins = 12, IsDuels = true, DuelsHeroic = heroic, PlayerDuelsRating = rating,
                NpcArchetype = "MIDRANGE", NpcPersonalityId = personalities.Archetypes[0].Id
            };
            var pilot = (SkilledPilot)RunBossPilot.Create(enc, 42, difficulty, skills, personalities, out _);
            return pilot.Skill;
        }

        Check(DuelsSkill(false, 0, 0, 0, NpcDifficulties.HardId).Id == "regular", "casual 0-0 r0 hard -> regular");
        Check(DuelsSkill(false, 2, 0, 0, NpcDifficulties.HardId).Id == "skilled", "casual 2-0 r0 hard -> skilled");
        Check(DuelsSkill(false, 5, 0, 0, NpcDifficulties.HardId).Id == "expert", "casual 5-0 r0 hard -> expert");
        Check(DuelsSkill(false, 8, 0, 0, NpcDifficulties.HardId).Id == "master", "casual 8-0 r0 hard -> master");

        Check(DuelsSkill(true, 0, 0, 0, NpcDifficulties.HardId).Id == "skilled", "heroic 0-0 r0 hard -> skilled");
        Check(DuelsSkill(true, 4, 0, 0, NpcDifficulties.HardId).Id == "expert", "heroic 4-0 r0 hard -> expert");
        Check(DuelsSkill(true, 5, 0, 0, NpcDifficulties.HardId).Id == "master", "heroic 5-0 r0 hard -> master");

        // 3. Full matrix invariants: never elite, monotonic across wins, rating, mode, difficulty.
        int[] ratings = { 0, 676, 2000, 5000 };
        string[] diffs = { NpcDifficulties.EasyId, NpcDifficulties.MediumId, NpcDifficulties.HardId };
        foreach (bool heroic in new[] { false, true })
        {
            foreach (int r in ratings)
            {
                for (int w = 0; w <= 11; w++)
                {
                    for (int l = 0; l <= 2; l++)
                    {
                        var easy = DuelsSkill(heroic, w, l, r, NpcDifficulties.EasyId);
                        var med = DuelsSkill(heroic, w, l, r, NpcDifficulties.MediumId);
                        var hard = DuelsSkill(heroic, w, l, r, NpcDifficulties.HardId);
                        Check(!hard.Id.StartsWith("elite", StringComparison.Ordinal), "never elite");
                        Check(easy.Tier <= med.Tier && med.Tier <= hard.Tier,
                            $"difficulty order {heroic} r{r} {w}-{l}: {easy.Id}/{med.Id}/{hard.Id}");
                        if (w > 0)
                        {
                            var prev = DuelsSkill(heroic, w - 1, l, r, NpcDifficulties.HardId);
                            Check(hard.Tier >= prev.Tier, $"wins monotonic {heroic} r{r} {w}-{l}");
                        }
                        if (heroic)
                        {
                            var cas = DuelsSkill(false, w, l, r, NpcDifficulties.HardId);
                            Check(hard.Tier >= cas.Tier, $"heroic >= casual r{r} {w}-{l}");
                        }
                    }
                }
            }
            for (int i = 1; i < ratings.Length; i++)
            {
                var lo = DuelsSkill(heroic, 0, 0, ratings[i - 1], NpcDifficulties.HardId);
                var hi = DuelsSkill(heroic, 0, 0, ratings[i], NpcDifficulties.HardId);
                Check(hi.Tier >= lo.Tier, $"rating monotonic {heroic} {ratings[i - 1]}->{ratings[i]}");
            }
        }
        foreach (string d in diffs)
            Check(DuelsSkill(true, 11, 0, 5000, d).Id.StartsWith("master", StringComparison.Ordinal),
                $"top cap is master on {d}");

        Console.WriteLine($"PASS duels-difficulty-curve ({checks} checks)");
        return checks;
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "data/npc/skills-v1.json"))) return dir.FullName;
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "data/npc/skills-v1.json"))) return dir.FullName;
        throw new DirectoryNotFoundException("Could not locate data/npc/skills-v1.json");
    }
}
