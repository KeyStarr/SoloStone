internal static class RumbleRunFeatChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(string root)
    {
        var definition = ShippedRuns.Enabled("rumble-run");
        var engine = new RunEngine(RunAdmission.Evaluate(definition, _ => true, _ => true));
        Check(definition.Shrines.Count == RumbleRunAchievements.ShrineCount,
            "Rumble Run ships all 27 Shrines");
        Check(definition.Classes.Select(c => c.Class).ToHashSet().SetEquals(
            RumbleRunAchievements.Teams.Select(team => team.Class)),
            "Rumble Run feats cover all 9 classes");

        string path = Path.Combine(root, "rumble-run-feats.xml");

        void ClearShrine(LocalProfile profile, string shrineId, long seed = 501, bool debug = false, bool tie = false)
        {
            var state = profile.StartShrineRun(engine, shrineId, seed);
            if (debug || tie)
            {
                var first = profile.BeginRunFight(engine);
                state = profile.ResolveRunFight(engine, first.Id, tie ? RunFightResult.Tied : RunFightResult.Won,
                    out _, debugFight: debug);
            }
            while (state.Status == RunStatus.Active)
                state = state.Offer != null ? profile.ChooseRunReward(engine, 0)
                    : profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            Check(state.Status == RunStatus.Won, "Rumble Run clears with shrine " + shrineId);
        }

        static HashSet<string> Earned(LocalProfile profile) =>
            profile.FeatsSnapshot().RumbleRunFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);

        string druidShrine1 = definition.Shrines.First(s => s.Class == "DRUID").Id;
        string druidFeat = RumbleRunAchievements.ClassFeat("DRUID");

        using (var profile = new LocalProfile(path))
        {
            // 1. Loss memory: losing records LastPlayedShrineId & LastLostToShrineId, offering both next run
            var lostRun = profile.StartShrineRun(engine, druidShrine1, 41);
            string killerBossId = lostRun.NextBoss;
            string killerShrine = definition.Boss(killerBossId).ShrineId;
            Check(!string.IsNullOrEmpty(killerShrine), "Rumble Run boss has an opposing Shrine");
            var lossFight = profile.BeginRunFight(engine);
            profile.ResolveRunFight(engine, lossFight.Id, RunFightResult.Lost);
            var (lastPlayed, lastLostTo) = profile.RunShrineMemory(definition);
            Check(lastPlayed == druidShrine1 && lastLostTo == killerShrine,
                "Loss records both played Shrine and killer boss Shrine");
            var nextOffer = engine.OfferShrines(99, lastPlayed, lastLostTo);
            Check(nextOffer.Count == 3 && nextOffer.Contains(druidShrine1) && nextOffer.Contains(killerShrine)
                && nextOffer.Select(id => definition.Shrine(id).Class).Distinct().Count() == 3,
                "Post-loss Shrine offer includes previous Shrine, killer boss Shrine, and a 3rd distinct class");

            // 2. Debug run earns zero feats, zero cleared shrines, and zero Rikkar/Champion skins
            ClearShrine(profile, druidShrine1, 101, debug: true);
            Check(Earned(profile).Count == 0 && profile.ClearedRunShrines(definition).Count == 0
                && !profile.OwnsHeroSkin("TRLA_209h_Druid") && !profile.OwnsHeroSkin("TRLA_205h"),
                "Debug Rumble Run earns no feats, cleared shrines, or hero skins");

            // 3. First clean clear as Druid (with a tie) unlocks Card Back 153, Rikkar Druid skin, defeated opposing Champions, and AfterTie
            ClearShrine(profile, druidShrine1, 102, tie: true);
            Check(profile.OwnedCardBacks.Contains(153), "First clean clear grants Rumble Runner card back (153)");
            Check(profile.OwnsHeroSkin("TRLA_209h_Druid") && !profile.OwnsHeroSkin("TRLA_205h"),
                "First Druid clear unlocks Rikkar Druid (TRLA_209h_Druid) and does not fight Wardruid Loti (TRLA_205h)");
            Check(RumbleRunAchievements.Teams.Count(t => t.Class != "DRUID" && profile.OwnsHeroSkin(t.ChampionSkin)) >= 7,
                "First Druid clear unlocks defeated opposing Troll Champions");
            Check(Earned(profile).Contains(druidFeat)
                && !Earned(profile).Contains(RumbleRunAchievements.ChampionFeat("wardruid-loti"))
                && Earned(profile).Contains(RumbleRunAchievements.AfterTie),
                "First Druid clear with tie grants class, defeated champions, and AfterTie feats");
            Check(profile.ClearedRunShrines(definition).Contains(druidShrine1),
                "ClearedShrines records cleared Shrine id");

            // 4. Victory clears loss memory
            var memAfterWin = profile.RunShrineMemory(definition);
            Check(memAfterWin.LastPlayed == null && memAfterWin.LastLostTo == null,
                "Victory resets Shrine loss memory");

            // 5. Three clears with Druid earns ThreeClears
            ClearShrine(profile, druidShrine1, 103);
            Check(!Earned(profile).Contains(RumbleRunAchievements.ThreeClears), "Two clean clears not enough for ThreeClears");
            ClearShrine(profile, druidShrine1, 104);
            Check(Earned(profile).Contains(RumbleRunAchievements.ThreeClears), "Three clean clears earn ThreeClears feat");

            // 6. Clear remaining 26 Shrines across all 9 classes -> unlocks all 23 feats and all 18 skins!
            int seed = 200;
            foreach (var shrine in definition.Shrines.Where(s => s.Id != druidShrine1))
                ClearShrine(profile, shrine.Id, seed++);

            Check(Earned(profile).SetEquals(RumbleRunAchievements.Feats().Select(f => f.Id)),
                "Clearing all 27 Shrines unlocks all 23 Rumble Run feats");
            Check(RumbleRunAchievements.Teams.All(t => profile.OwnsHeroSkin(t.RikkarSkin) && profile.OwnsHeroSkin(t.ChampionSkin)),
                "All 18 Rikkar and Troll Champion hero skins are owned");
            Check(profile.ClearedRunShrines(definition).Count == 27,
                "All 27 Shrines persisted in ClearedShrines");
        }

        // 7. Reload persistence & Journal projection
        using (var reopened = new LocalProfile(path))
        {
            var feats = LocalAchievementFeats.Create(reopened.Achievements, reopened.FeatsSnapshot());
            var rumbleFeats = feats.All.Where(f => f.CategoryId == "modes" && f.SubcategoryId == "rumble-run").ToArray();
            Check(rumbleFeats.Length == 23 && rumbleFeats.All(f => f.Earned),
                "All 23 Rumble Run feats persist and appear in Modes > Rumble Run");
            Check(reopened.OwnedCardBacks.Contains(153) && reopened.ClearedRunShrines(definition).Count == 27,
                "Card back 153 and 27 ClearedShrines survive reload");
            Check(RumbleRunAchievements.Teams.All(t => reopened.OwnsHeroSkin(t.RikkarSkin) && reopened.OwnsHeroSkin(t.ChampionSkin)),
                "All 18 Rumble Run hero skins survive reload");
        }

        Console.WriteLine("PASS Rumble Run feats, 18 Rikkar/Champion skins, card back 153, and Shrine persistence");
    }
}
