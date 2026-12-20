internal static class MonsterHuntFeatChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(string root)
    {
        const string relative = "data/runs/gil-v1.json";
        var definition = RunDefinition.Parse(File.ReadAllText(Path.Combine(RepoRoot.Find(relative), relative)));
        var engine = new RunEngine(RunAdmission.Evaluate(definition, _ => true, _ => true));
        Check(definition.Classes.Select(hunter => hunter.Class).ToHashSet().SetEquals(
            MonsterHuntAchievements.Hunters.Select(hunter => hunter.Class)), "Monster Hunt feats cover the shipped hunters");
        string path = Path.Combine(root, "monster-hunt-feats.xml");

        void Clear(LocalProfile profile, string cls, bool debug = false, bool tie = false)
        {
            string hero = definition.Classes.Single(hunter => hunter.Class == cls).Hero;
            var state = profile.StartRun(engine, cls, hero, 171);
            if (debug || tie)
            {
                var first = profile.BeginRunFight(engine);
                state = profile.ResolveRunFight(engine, first.Id, tie ? RunFightResult.Tied : RunFightResult.Won,
                    out _, debugFight: debug);
            }
            while (state.Status == RunStatus.Active)
                state = state.Offer != null ? profile.ChooseRunReward(engine, 0)
                    : profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            Check(state.Status == RunStatus.Won, "test run clears the adventure");
        }

        static HashSet<string> Earned(LocalProfile profile) =>
            profile.FeatsSnapshot().MonsterHuntFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);

        string shaw = MonsterHuntAchievements.HunterFeat("HUNTER");
        using (var profile = new LocalProfile(path))
        {
            Clear(profile, "HUNTER", debug: true);
            Check(Earned(profile).Count == 0 && profile.PendingNonMatchAchievementNoticeId == null
                && !profile.OwnsHeroSkin("GILA_400h"), "Debug runs earn no feats or hero skins");
            Clear(profile, "HUNTER", tie: true);
            Check(Earned(profile).SetEquals(new[] { shaw, MonsterHuntAchievements.AfterTie }), "A clean clear after a tie grants both feats");
            Check(profile.OwnsHeroSkin("GILA_400h") && profile.FavoriteHeroes("HERO_05").Contains("GILA_400h"),
                "Clearing Monster Hunt as Shaw grants and adopts GILA_400h for Hunter");
            Check(profile.PendingNonMatchAchievementNoticeId == shaw && profile.AcknowledgeNonMatchAchievementNotice(shaw) &&
                profile.PendingNonMatchAchievementNoticeId == MonsterHuntAchievements.AfterTie &&
                !profile.AcknowledgeNonMatchAchievementNotice(shaw), "The durable toast queue acknowledges one feat at a time");
            Clear(profile, "HUNTER");
            Check(!Earned(profile).Contains(MonsterHuntAchievements.ThreeClears), "Debug clears do not count toward three");
            Clear(profile, "HUNTER");
            Check(Earned(profile).Contains(MonsterHuntAchievements.ThreeClears), "Three clean clears grant Back for More");
            foreach (var hunter in MonsterHuntAchievements.Hunters.Where(hunter => hunter.Class != "HUNTER"))
                Clear(profile, hunter.Class);
            Check(Earned(profile).Contains(MonsterHuntAchievements.AllHeroes), "One clean clear per hunter grants All Hunters");
            Check(MonsterHuntAchievements.Hunters.All(hunter => profile.OwnsHeroSkin(hunter.HeroSkin)),
                "Clearing Monster Hunt with all four hunters grants all four hero skins");
            var debugBonus = profile.BeginBonusFight(engine);
            profile.ResolveBonusFight(engine, debugBonus.Id, RunFightResult.Won, debugFight: true);
            Check(!Earned(profile).Contains(MonsterHuntAchievements.Hagatha) && !profile.OwnsHeroSkin("TB_EVILBRM_HagathaH"),
                "A debug Final Challenge earns no feat or Hagatha skin");
            var realBonus = profile.BeginBonusFight(engine);
            profile.ResolveBonusFight(engine, realBonus.Id, RunFightResult.Won);
            Check(Earned(profile).SetEquals(MonsterHuntAchievements.Feats().Select(feat => feat.Id))
                && profile.OwnsHeroSkin("TB_EVILBRM_HagathaH"),
                "A clean Final Challenge after a debug win earns the eighth feat and Hagatha skin");
        }

        using (var reopened = new LocalProfile(path))
        {
            int points = MonsterHuntAchievements.Feats().Sum(feat => feat.Points);
            var feats = LocalAchievementFeats.Create(reopened.Achievements, reopened.FeatsSnapshot());
            Check(feats.Stats.Unclaimed == 8 && reopened.ClaimFeat(shaw) && reopened.UnclaimedFeatCount == 7
                && reopened.PendingNonMatchAchievementNoticeId == MonsterHuntAchievements.AfterTie,
                "Claiming a Monster Hunt feat must leave other notices intact.");
            Check(feats.Categories.Count == 5 && feats.Categories.Select(category => category.RetailIcon).Distinct().Count() == 5,
                "Each feat category has its own slot in the native Journal");
            Check(Earned(reopened).Count == 8 && reopened.PendingNonMatchAchievementNoticeId == MonsterHuntAchievements.AfterTie &&
                MonsterHuntAchievements.Hunters.All(hunter => reopened.OwnsHeroSkin(hunter.HeroSkin)) &&
                reopened.OwnsHeroSkin("TB_EVILBRM_HagathaH") &&
                feats.All.Where(feat => feat.CategoryId == "modes" && feat.SubcategoryId == "monster-hunt" && feat.Earned)
                    .Sum(feat => feat.Points) == points, "The Modes section, hunter skins and unacknowledged toasts survive reload");
        }

        // Legacy save migration: a save that already unlocked monster-hunt-clear-* before skins were attached backfills cleanly.
        string migratedPath = Path.Combine(root, "monster-hunt-skins-backfill.xml");
        File.WriteAllText(migratedPath, File.ReadAllText(path)
            .Replace("<string>GILA_400h</string>", "")
            .Replace("<HeroCardId>GILA_400h</HeroCardId>", "<HeroCardId>HERO_05</HeroCardId>"));
        using (var migrated = new LocalProfile(migratedPath))
            Check(migrated.OwnsHeroSkin("GILA_400h"), "Pre-existing Monster Hunt clear feat backfills its hero skin on load");

        string old = Path.Combine(root, "monster-hunt-feats-legacy.xml");
        using (var prior = new LocalProfile(old))
            prior.StartRun(engine, "HUNTER", definition.Classes.Single(hunter => hunter.Class == "HUNTER").Hero, 171);
        Check(!File.ReadAllText(old).Contains("MonsterHuntFeatUnlocks", StringComparison.Ordinal), "Empty saves omit the optional feat ledger");
        byte[] before = File.ReadAllBytes(old);
        using (var prior = new LocalProfile(old))
            Check(Earned(prior).Count == 0 && File.ReadAllBytes(old).SequenceEqual(before),
                "A save without the Monster Hunt ledger opens without a rewrite");

        Console.WriteLine("PASS Monster Hunt feats: eight awards, debug exclusions, optional ledger and persisted toasts");
    }
}
