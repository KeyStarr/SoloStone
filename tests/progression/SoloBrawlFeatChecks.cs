internal static class SoloBrawlFeatChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(string root)
    {
        const string relative = "data/runs/loe-revival-v1.json";
        var definition = RunDefinition.Parse(File.ReadAllText(Path.Combine(RepoRoot.Find(relative), relative)));
        var engine = new RunEngine(RunAdmission.Evaluate(definition, _ => true, _ => true));
        string path = Path.Combine(root, "solo-brawl-feats.xml");

        void Clear(LocalProfile profile, bool debug = false, bool tie = false)
        {
            string hero = definition.Classes.Single().Hero;
            var state = profile.StartRun(engine, "DRUID", hero, 171);
            if (debug || tie)
            {
                var first = profile.BeginRunFight(engine);
                state = profile.ResolveRunFight(engine, first.Id, tie ? RunFightResult.Tied : RunFightResult.Won,
                    out _, debugFight: debug);
            }
            while (state.Status == RunStatus.Active)
                state = state.Offer != null ? profile.ChooseRunReward(engine, 0)
                    : profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            Check(state.Status == RunStatus.Won, "solo brawl test run clears the adventure");
        }

        static HashSet<string> Earned(LocalProfile profile) =>
            profile.FeatsSnapshot().SoloBrawlFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);

        using (var profile = new LocalProfile(path))
        {
            Clear(profile, debug: true);
            Check(Earned(profile).Count == 0 && profile.PendingNonMatchAchievementNoticeId == null
                && !profile.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise"), "Debug solo brawl runs earn no feats or hero skins");
            Clear(profile, tie: true);
            Check(Earned(profile).SetEquals(new[] { SoloBrawlAchievements.LeagueRevived, SoloBrawlAchievements.AfterTie }),
                "A clean clear after a tie grants League Revived and Second Chance");
            Check(profile.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise") && profile.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise",
                "Clearing League Revived grants and adopts TB_LEAGUE_REVIVAL_Elise for Druid");
            Check(profile.PendingNonMatchAchievementNoticeId == SoloBrawlAchievements.LeagueRevived
                && profile.AcknowledgeNonMatchAchievementNotice(SoloBrawlAchievements.LeagueRevived)
                && profile.PendingNonMatchAchievementNoticeId == SoloBrawlAchievements.AfterTie
                && !profile.AcknowledgeNonMatchAchievementNotice(SoloBrawlAchievements.LeagueRevived),
                "Solo Brawl toast queue acknowledges one feat at a time");
            Clear(profile);
            Check(!Earned(profile).Contains(SoloBrawlAchievements.ThreeClears), "Debug clears do not count toward three");
            Clear(profile);
            Check(Earned(profile).SetEquals(SoloBrawlAchievements.Feats().Select(feat => feat.Id)),
                "Three clean clears grant Back for More");
        }

        using (var reopened = new LocalProfile(path))
        {
            int points = SoloBrawlAchievements.Feats().Sum(feat => feat.Points);
            var feats = LocalAchievementFeats.Create(reopened.Achievements, reopened.FeatsSnapshot());
            Check(feats.Stats.Unclaimed == 3 && reopened.ClaimFeat(SoloBrawlAchievements.LeagueRevived) && reopened.UnclaimedFeatCount == 2
                && reopened.PendingNonMatchAchievementNoticeId == SoloBrawlAchievements.AfterTie,
                "Claiming a Solo Brawl feat leaves other notices intact");
            Check(Earned(reopened).Count == 3
                && reopened.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise")
                && feats.All.Where(feat => feat.CategoryId == "modes" && feat.SubcategoryId == "solo-brawls" && feat.Earned)
                    .Sum(feat => feat.Points) == points,
                "Modes -> Solo Brawls subcategory, Elise skin and points survive reload");
        }

        // Legacy save migration: a save that already unlocked solo-brawls-league-revived before Elise was attached backfills cleanly.
        string migratedPath = Path.Combine(root, "solo-brawl-elise-backfill.xml");
        File.WriteAllText(migratedPath, File.ReadAllText(path)
            .Replace("<string>TB_LEAGUE_REVIVAL_Elise</string>", "")
            .Replace("<HeroCardId>TB_LEAGUE_REVIVAL_Elise</HeroCardId>", "<HeroCardId>HERO_06</HeroCardId>"));
        using (var migrated = new LocalProfile(migratedPath))
            Check(migrated.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise"),
                "Pre-existing League Revived feat backfills TB_LEAGUE_REVIVAL_Elise on load");

        // V24 -> V25: main's V24 build rejects TB_LEAGUE_REVIVAL_Elise ownership ("Ownership differs from purchase
        // receipts."), so the feature ships as V25 and every V24 save upgrades seamlessly with a byte-exact .v24.bak.
        string v24Path = Path.Combine(root, "solo-brawl-feats-v24.xml");
        File.WriteAllText(v24Path, File.ReadAllText(path).Replace("<Version>25</Version>", "<Version>24</Version>"));
        byte[] v24Bytes = File.ReadAllBytes(v24Path);
        using (var upgraded = new LocalProfile(v24Path))
            Check(upgraded.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise")
                && upgraded.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise"
                && File.ReadAllText(v24Path).Contains("<Version>25</Version>", StringComparison.Ordinal),
                "a V24 save with the feat, the skin and the favourite upgrades cleanly to V25");
        Check(File.ReadAllBytes(v24Path + ".v24.bak").SequenceEqual(v24Bytes), "the V24 upgrade writes a byte-exact .v24.bak");

        // A pre-grant V24 save (the feat without the skin or a Druid favourite row) backfills the skin and Druid favourite on V25 load.
        string v24BackfillPath = Path.Combine(root, "solo-brawl-feats-v24-backfill.xml");
        File.WriteAllText(v24BackfillPath, System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(v24Path + ".v24.bak").Replace("<string>TB_LEAGUE_REVIVAL_Elise</string>", ""),
            @"<LocalHeroFavorite>\s*<Class>HERO_06</Class>\s*<HeroCardId>TB_LEAGUE_REVIVAL_Elise</HeroCardId>\s*</LocalHeroFavorite>", ""));
        using (var backfilled = new LocalProfile(v24BackfillPath))
        {
            Check(backfilled.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise")
                && backfilled.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise",
                "a V24 save with only the feat backfills TB_LEAGUE_REVIVAL_Elise on V25 load");
            // #612 multi-favourite Druid portraits: Elise stars beside a purchased skin and round-trips through V25.
            backfilled.CommitChange(next => { next.GoldBalance = 2000; return true; });
            backfilled.Purchase("heroskin-HERO_06a", 1, backfilled.PurchasePrice("heroskin-HERO_06a"), "v25-elise-druid-second-skin");
            backfilled.ToggleFavoriteHeroSkin("HERO_06", "HERO_06a", true);
            Check(backfilled.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "TB_LEAGUE_REVIVAL_Elise", "HERO_06a" }),
                "Elise and a second Druid portrait stay favourites together");
        }
        using (var reloaded = new LocalProfile(v24BackfillPath))
        {
            Check(reloaded.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "TB_LEAGUE_REVIVAL_Elise", "HERO_06a" })
                && reloaded.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise") && reloaded.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise",
                "the V25 multi-favourite Druid set round-trips through save and reload");
            reloaded.ToggleFavoriteHeroSkin("HERO_06", "TB_LEAGUE_REVIVAL_Elise", false);
            Check(reloaded.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "HERO_06a" }) && reloaded.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise"),
                "unfavouriting Elise keeps her owned and the other Druid portrait the favourite");
            reloaded.ToggleFavoriteHeroSkin("HERO_06", "TB_LEAGUE_REVIVAL_Elise", true);
        }
        using (var restored = new LocalProfile(v24BackfillPath))
            Check(restored.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "HERO_06a", "TB_LEAGUE_REVIVAL_Elise" }),
                "re-starring Elise appends her after the primary and persists");

        string old = Path.Combine(root, "solo-brawl-feats-legacy.xml");
        using (var prior = new LocalProfile(old))
            prior.StartRun(engine, "DRUID", definition.Classes.Single().Hero, 171);
        Check(!File.ReadAllText(old).Contains("SoloBrawlFeatUnlocks", StringComparison.Ordinal),
            "Empty saves omit the optional Solo Brawl feat ledger");
        byte[] before = File.ReadAllBytes(old);
        using (var prior = new LocalProfile(old))
            Check(Earned(prior).Count == 0 && File.ReadAllBytes(old).SequenceEqual(before),
                "A save without the Solo Brawl ledger opens without a rewrite");

        Console.WriteLine("PASS Solo Brawl feats: three awards, debug exclusions, optional ledger, persisted toasts and the V24 to V25 Elise upgrade");
    }
}
