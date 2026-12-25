using System.Xml.Serialization;

internal static class AdventureFeatChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(string root)
    {
        RewardTextChecks();
        DalaranHeistChecks(root);
        TombsOfTerrorChecks(root);
        CoopChecks(root);
        Console.WriteLine("PASS Adventure & Co-op feats: Dalaran Heist (20), Tombs of Terror (16), Couch Co-op (2), rewards, skins, backs, debug exclusions, and paused hiding");
    }

    private static void RewardTextChecks()
    {
        Check(LocalAchievementPresentation.SavedRewardText(LocalAchievementGrantReceipt.FromCatalog("dalaran-heist-clear-mage"))
            .Contains("1 Rise of Shadows pack", StringComparison.Ordinal), "Dalaran pack text");
        Check(LocalAchievementPresentation.SavedRewardText(LocalAchievementGrantReceipt.FromCatalog("tombs-of-terror-finale-tekahn"))
            .Contains("3 Saviors of Uldum packs", StringComparison.Ordinal), "Tombs pack text");
        Check(LocalAchievementPresentation.SavedRewardText(LocalAchievementGrantReceipt.FromCatalog("dungeon-run-all-classes"))
            .Contains("5 Kobolds & Catacombs packs", StringComparison.Ordinal), "Dungeon Run pack text");
        Check(LocalAchievementPresentation.SavedRewardText(LocalAchievementGrantReceipt.FromCatalog("monster-hunt-all-heroes"))
            .Contains("4 The Witchwood packs", StringComparison.Ordinal), "Monster Hunt pack text");
        Check(LocalAchievementPresentation.SavedRewardText(LocalAchievementGrantReceipt.FromCatalog("coop-nefarian-rises"))
            .Contains("2 Wild packs", StringComparison.Ordinal), "Co-op pack text");
    }

    private static void DalaranHeistChecks(string root)
    {
        string path = Path.Combine(root, "dalaran-heist-feats.xml");
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        void Write(LocalProfileData data) { using var stream = File.Create(path); serializer.Serialize(stream, data); }
        LocalProfileData Read() { using var stream = File.OpenRead(path); return (LocalProfileData)serializer.Deserialize(stream)!; }
        LocalAchievementFeats Feats(LocalProfile profile) => LocalAchievementFeats.Create(profile.Achievements, profile.FeatsSnapshot());

        LocalProfileData debugData;
        using (var profile = new LocalProfile(path))
        {
            Check(profile.FeatsSnapshot().DalaranHeistFeatUnlocks.Count == 0, "Fresh profile has no Dalaran feats");
            debugData = profile.FeatsSnapshot();
        }
        debugData.Runs.Add(new LocalRunSlot {
            Definition = DalaranHeistAchievements.Mode,
            Difficulty = RunDifficulty.Normal,
            Wins = new() { new LocalRunClassWins { Class = "MAGE", Runs = 1, DebugRuns = 1, Bosses = 8 } },
            ChapterProgress = new() { new LocalRunChapterProgress { ChapterId = "dalaran-bank", Cleared = true } },
            Run = new LocalRunRecord {
                DefinitionVersion = 1, Status = "Won",
                Class = "MAGE", Hero = "DALA_Rakanishu", ChapterId = "dalaran-bank", DebugRun = true,
                BossesDefeated = 8,
                BossesFought = Enumerable.Range(1, 8).Select(i => "b" + i).Append("b8").ToList(),
                Defeated = Enumerable.Range(1, 8).Select(i => "b" + i).ToList()
            }
        });
        Write(debugData);
        using (var profile = new LocalProfile(path))
            Check(profile.FeatsSnapshot().DalaranHeistFeatUnlocks.Count == 0 && !profile.OwnsHeroSkin("DALA_Rakanishu"),
                "Debug Dalaran Heist clear earns no feats or skins");

        // One clean Normal Kirin Tor Citadel clear (12 rounds!) with a tie as Mage + all 9 heroes + all 5 chapters on Normal + Heroic.
        var normalSlot = new LocalRunSlot {
            Definition = DalaranHeistAchievements.Mode,
            Difficulty = RunDifficulty.Normal,
            Wins = DalaranHeistAchievements.Heroes.Select(h => new LocalRunClassWins {
                Class = h.Class, Runs = h.Class == "MAGE" ? 3 : 1, Bosses = h.Class == "MAGE" ? 28 : 8
            }).ToList(),
            ChapterProgress = DalaranHeistAchievements.Chapters.Select(c => new LocalRunChapterProgress {
                ChapterId = c.Id, Cleared = true
            }).ToList(),
            Run = new LocalRunRecord {
                DefinitionVersion = 1, Status = "Won",
                Class = "MAGE", Hero = "DALA_Rakanishu", ChapterId = "kirin-tor-citadel", DebugRun = false,
                BossesDefeated = 12,
                BossesFought = Enumerable.Range(1, 12).Select(i => "b" + i).Append("b12").ToList(),
                Defeated = Enumerable.Range(1, 12).Select(i => "b" + i).ToList()
            }
        };
        var heroicSlot = new LocalRunSlot {
            Definition = DalaranHeistAchievements.Mode,
            Difficulty = RunDifficulty.Heroic,
            Wins = new() { new LocalRunClassWins { Class = "ROGUE", Runs = 5, Bosses = 44 } },
            ChapterProgress = DalaranHeistAchievements.Chapters.Select(c => new LocalRunChapterProgress {
                ChapterId = c.Id, Cleared = true
            }).ToList()
        };
        var fullData = Read();
        fullData.Runs = new() { normalSlot, heroicSlot };
        Write(fullData);

        using (var profile = new LocalProfile(path))
        {
            var earned = profile.FeatsSnapshot().DalaranHeistFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
            Check(earned.SetEquals(DalaranHeistAchievements.Feats().Select(f => f.Id)),
                "All 20 Dalaran Heist feats unlock across Normal/Heroic clears, including 12-round tie");
            Check(profile.OwnsCardBack(168) && profile.OwnsCardBack(169), "Dalaran Heist unlocks card backs 168 and 169");
            Check(DalaranHeistAchievements.Heroes.All(h => profile.OwnsHeroSkin(h.HeroSkin)),
                "All 9 Dalaran Heist henchmen hero skins unlocked");
            Check(new[] { "TB_EVILBRM_LazulH", "TB_EVILBRM_BoomH", "TB_EVILBRM_RafaamH", "DALA_BOSS_60h" }.All(profile.OwnsHeroSkin),
                "All 3 E.V.I.L. villains and Archmage Khadgar hero skins unlocked");
            Check(profile.PackInventory.Where(p => p.PackType == "DALARAN").Sum(p => p.Count) == 29,
                "Dalaran Heist feats grant expected total Rise of Shadows packs");
            var feats = Feats(profile);
            Check(feats.Categories.Single(c => c.Id == "modes").Subcategories.Any(s => s.Id == "dalaran-heist"),
                "Journal exposes Dalaran Heist subcategory under Modes");
            Check(profile.ClaimFeat(DalaranHeistAchievements.AllChapters) && !profile.ClaimFeat(DalaranHeistAchievements.AllChapters),
                "Dalaran Heist feat claims once");
        }

        // Paused Dalaran Heist hides its feats without losing rows.
        DungeonRunFeatChecks.WhilePaused(DalaranHeistAchievements.Mode, () =>
        {
            using var profile = new LocalProfile(path);
            var feats = Feats(profile);
            Check(feats.All.All(f => !DalaranHeistAchievements.IsFeat(f.Id))
                && profile.FeatsSnapshot().DalaranHeistFeatUnlocks.Count == 20,
                "Paused Dalaran Heist hides feats while retaining saved rows");
        });
    }

    private static void TombsOfTerrorChecks(string root)
    {
        string path = Path.Combine(root, "tombs-feats.xml");
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        void Write(LocalProfileData data) { using var stream = File.Create(path); serializer.Serialize(stream, data); }
        LocalProfileData Read() { using var stream = File.OpenRead(path); return (LocalProfileData)serializer.Deserialize(stream)!; }

        LocalProfileData finaleOnly;
        using (var profile = new LocalProfile(path))
        {
            Check(profile.FeatsSnapshot().TombsOfTerrorFeatUnlocks.Count == 0, "Fresh profile has no Tombs feats");
            finaleOnly = profile.FeatsSnapshot();
        }

        // Regression guard: clearing Sanctum of the Sun (FixedClass=MAGE, Hero=ULDA_Explorers) MUST unlock Tekahn
        // and NOT falsely award Reno Jackson's Mage Explorer clear feat.
        finaleOnly.Runs.Add(new LocalRunSlot {
            Definition = TombsOfTerrorAchievements.Mode,
            Difficulty = RunDifficulty.Normal,
            Wins = new() { new LocalRunClassWins { Class = "MAGE", Runs = 1, Bosses = 1 } },
            ChapterProgress = new() {
                new LocalRunChapterProgress {
                    ChapterId = TombsOfTerrorAchievements.FinaleChapter, Cleared = true,
                    ClearLoadouts = new() { new LocalRunClearLoadout { HeroId = "ULDA_Explorers" } }
                }
            },
            Run = new LocalRunRecord {
                DefinitionVersion = 1, Status = "Won",
                Class = "MAGE", Hero = "ULDA_Explorers", ChapterId = TombsOfTerrorAchievements.FinaleChapter, DebugRun = false,
                BossesDefeated = 1,
                BossesFought = new() { "ulda-boss-67h" }, Defeated = new() { "ulda-boss-67h" }
            }
        });
        Write(finaleOnly);
        using (var profile = new LocalProfile(path))
        {
            var earned = profile.FeatsSnapshot().TombsOfTerrorFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
            Check(earned.Contains("tombs-of-terror-finale-tekahn") && profile.OwnsHeroSkin("ULDA_BOSS_67h"),
                "Clearing Finale unlocks Tekahn Plague Lord feat and skin");
            Check(!earned.Contains(TombsOfTerrorAchievements.ExplorerFeat("MAGE")) && !profile.OwnsHeroSkin("ULDA_Reno"),
                "Clearing Finale as ULDA_Explorers (FixedClass=MAGE) must NOT unlock Reno Jackson's Mage feat or skin");
        }

        // Full Normal + Heroic completion across all 4 Explorers and all 5 Plague Lords.
        var full = Read();
        full.Runs = new() {
            new LocalRunSlot {
                Definition = TombsOfTerrorAchievements.Mode,
                Difficulty = RunDifficulty.Normal,
                Wins = TombsOfTerrorAchievements.Explorers.Select(e => new LocalRunClassWins {
                    Class = e.Class, Runs = e.Class == "MAGE" ? 3 : 1, Bosses = e.Class == "MAGE" ? 17 : 8
                }).ToList(),
                Counters = TombsOfTerrorAchievements.Explorers.Select(e => new LocalRunCounter {
                    HeroId = e.HeroId, CounterId = "chapter-clears", Value = e.Class == "DRUID" ? 3 : 1
                }).ToList(),
                ChapterProgress = TombsOfTerrorAchievements.PlagueLords.Select(lord => new LocalRunChapterProgress {
                    ChapterId = lord.ChapterId, Cleared = true,
                    ClearLoadouts = lord.ChapterId == TombsOfTerrorAchievements.FinaleChapter
                        ? new() { new LocalRunClearLoadout { HeroId = "ULDA_Explorers" } }
                        : TombsOfTerrorAchievements.Explorers.Select(e => new LocalRunClearLoadout { HeroId = e.HeroId }).ToList()
                }).ToList(),
                Run = new LocalRunRecord {
                    DefinitionVersion = 1, Status = "Won",
                    Class = "DRUID", Hero = "ULDA_Elise", ChapterId = "lost-city", DebugRun = false,
                    BossesDefeated = 8,
                    BossesFought = Enumerable.Range(1, 8).Select(i => "b" + i).Append("b8").ToList(),
                    Defeated = Enumerable.Range(1, 8).Select(i => "b" + i).ToList()
                }
            },
            new LocalRunSlot {
                Definition = TombsOfTerrorAchievements.Mode,
                Difficulty = RunDifficulty.Heroic,
                Wins = new() { new LocalRunClassWins { Class = "MAGE", Runs = 5, Bosses = 33 } },
                ChapterProgress = TombsOfTerrorAchievements.PlagueLords.Select(lord => new LocalRunChapterProgress {
                    ChapterId = lord.ChapterId, Cleared = true
                }).ToList()
            }
        };
        Write(full);
        using (var profile = new LocalProfile(path))
        {
            var earned = profile.FeatsSnapshot().TombsOfTerrorFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
            Check(earned.SetEquals(TombsOfTerrorAchievements.Feats().Select(f => f.Id)),
                "All 16 Tombs of Terror feats unlock across Normal/Heroic clears");
            Check(profile.OwnsCardBack(178) && profile.OwnsCardBack(179), "Tombs of Terror unlocks card backs 178 and 179");
            Check(TombsOfTerrorAchievements.Explorers.All(e => profile.OwnsHeroSkin(e.HeroId)),
                "All 4 Explorer hero skins unlocked");
            Check(TombsOfTerrorAchievements.PlagueLords.All(l => profile.OwnsHeroSkin(l.HeroSkin)),
                "All 5 Plague Lord hero skins unlocked");
            var feats = LocalAchievementFeats.Create(profile.Achievements, profile.FeatsSnapshot());
            Check(feats.Categories.Single(c => c.Id == "modes").Subcategories.Any(s => s.Id == "tombs-of-terror"),
                "Journal exposes Tombs of Terror subcategory under Modes");
        }
    }

    private static void CoopChecks(string root)
    {
        string path = Path.Combine(root, "coop-feats.xml");
        using (var profile = new LocalProfile(path))
        {
            profile.RecordCoopWin(CoopAchievements.NefarianMode, debug: true);
            Check(profile.FeatsSnapshot().CoopFeatUnlocks.Count == 0 && !profile.OwnsHeroSkin(CoopAchievements.NefarianHeroSkin),
                "Debug co-op win earns no feats or Nefarian skin");
            profile.RecordCoopWin(CoopAchievements.NefarianMode);
            Check(profile.FeatsSnapshot().CoopFeatUnlocks.Select(r => r.Id).SequenceEqual(new[] { CoopAchievements.NefarianRises })
                && profile.OwnsHeroSkin(CoopAchievements.NefarianHeroSkin)
                && profile.PackInventory.Where(p => p.PackType == "WILD").Sum(p => p.Count) == 2,
                "First clean Nefarian Rises win grants feat, Nefarian skin, and 2 Wild packs");
            profile.RecordCoopWin(CoopAchievements.NefarianMode);
            Check(profile.FeatsSnapshot().CoopFeatUnlocks.Count == 1
                && profile.PackInventory.Where(p => p.PackType == "WILD").Sum(p => p.Count) == 2,
                "Second clean Nefarian Rises win does not duplicate feat or grant extra packs");
            Check(profile.ClaimFeat(CoopAchievements.NefarianRises) && !profile.ClaimFeat(CoopAchievements.NefarianRises),
                "Co-op feat claims once");
        }
        using (var reloaded = new LocalProfile(path))
        {
            Check(reloaded.OwnsHeroSkin(CoopAchievements.NefarianHeroSkin)
                && reloaded.FeatsSnapshot().CoopFeatUnlocks.Count == 1
                && LocalAchievementFeats.Create(reloaded.Achievements, reloaded.FeatsSnapshot())
                    .Categories.Single(c => c.Id == "modes").Subcategories.Any(s => s.Id == "couch-coop"),
                "Co-op feat, stats, skin, and Modes subcategory survive reload");
        }
    }
}
