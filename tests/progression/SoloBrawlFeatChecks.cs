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
            Check(Earned(profile).SetEquals(new[] { SoloBrawlAchievements.LeagueRevived, SoloBrawlAchievements.AfterTie, SoloBrawlAchievements.ThreeClears }),
                "Three clean clears grant Back for More");
        }

        using (var reopened = new LocalProfile(path))
        {
            int points = new[] { SoloBrawlAchievements.LeagueRevived, SoloBrawlAchievements.AfterTie, SoloBrawlAchievements.ThreeClears }
                .Sum(id => SoloBrawlAchievements.Feats().Single(feat => feat.Id == id).Points);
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

        // V25 cannot read TB_LEAGUE_REVIVAL_Elise ownership. Upgrading to the current schema keeps the skin and a byte-exact .v25.bak.
        string currentVersionTag = "<Version>" + LocalProfile.SaveVersion + "</Version>";
        string v25Path = Path.Combine(root, "solo-brawl-feats-v25.xml");
        var legacy = System.Xml.Linq.XDocument.Load(path);
        RunProfileChecks.UseLegacyRunLayout(legacy, 25);
        legacy.Save(v25Path);
        byte[] v25Bytes = File.ReadAllBytes(v25Path);
        using (var upgraded = new LocalProfile(v25Path))
            Check(upgraded.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise")
                && upgraded.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise"
                && File.ReadAllText(v25Path).Contains(currentVersionTag, StringComparison.Ordinal),
                "a V25 save with the feat, the skin and the favourite upgrades cleanly to the current schema");
        Check(File.ReadAllBytes(v25Path + ".v25.bak").SequenceEqual(v25Bytes), "the V25 upgrade writes a byte-exact .v25.bak");

        // A pre-grant V25 save (the feat without the skin or a Druid favourite row) backfills both on load.
        string v25BackfillPath = Path.Combine(root, "solo-brawl-feats-v25-backfill.xml");
        File.WriteAllText(v25BackfillPath, System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(v25Path + ".v25.bak").Replace("<string>TB_LEAGUE_REVIVAL_Elise</string>", ""),
            @"<LocalHeroFavorite>\s*<Class>HERO_06</Class>\s*<HeroCardId>TB_LEAGUE_REVIVAL_Elise</HeroCardId>\s*</LocalHeroFavorite>", ""));
        DungeonRunFeatChecks.WhilePaused(definition.Id, () =>
        {
            using var paused = new LocalProfile(v25BackfillPath);
            Check(!paused.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise") && LocalProfile.ReadFile(v25BackfillPath).Version == LocalProfile.SaveVersion,
                "Paused League Revival upgrades a V25 save with the feat and defers the Elise skin backfill");
        });
        using (var backfilled = new LocalProfile(v25BackfillPath))
        {
            Check(backfilled.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise")
                && backfilled.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise",
                "a V25 save with only the feat backfills TB_LEAGUE_REVIVAL_Elise");
            // #612 multi-favourite Druid portraits: Elise stars beside a purchased skin.
            backfilled.CommitChange(next => { next.GoldBalance = 2000; return true; });
            backfilled.Purchase("heroskin-HERO_06a", 1, backfilled.PurchasePrice("heroskin-HERO_06a"), "v26-elise-druid-second-skin");
            backfilled.ToggleFavoriteHeroSkin("HERO_06", "HERO_06a", true);
            Check(backfilled.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "TB_LEAGUE_REVIVAL_Elise", "HERO_06a" }),
                "Elise and a second Druid portrait stay favourites together");
        }
        using (var reloaded = new LocalProfile(v25BackfillPath))
        {
            Check(reloaded.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "TB_LEAGUE_REVIVAL_Elise", "HERO_06a" })
                && reloaded.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise") && reloaded.FavoriteHero("HERO_06") == "TB_LEAGUE_REVIVAL_Elise",
                "the multi-favourite Druid set round-trips through save and reload");
            reloaded.ToggleFavoriteHeroSkin("HERO_06", "TB_LEAGUE_REVIVAL_Elise", false);
            Check(reloaded.FavoriteHeroes("HERO_06").SequenceEqual(new[] { "HERO_06a" }) && reloaded.OwnsHeroSkin("TB_LEAGUE_REVIVAL_Elise"),
                "unfavouriting Elise keeps her owned and the other Druid portrait the favourite");
            reloaded.ToggleFavoriteHeroSkin("HERO_06", "TB_LEAGUE_REVIVAL_Elise", true);
        }
        using (var restored = new LocalProfile(v25BackfillPath))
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

        // Blackrock Crash feats, timed speedrun objectives, and Ragnaros card back (19) on first clear.
        const string brcRelative = "data/runs/blackrock-crash-v1.json";
        var brcDef = RunDefinition.Parse(File.ReadAllText(Path.Combine(RepoRoot.Find(brcRelative), brcRelative)));
        var brcEngine = new RunEngine(RunAdmission.Evaluate(brcDef, _ => true, _ => true));
        string brcPath = Path.Combine(root, "blackrock-crash-feats.xml");
        var savedClock = LocalProfile.RunClock;
        try
        {
            foreach (bool alreadyOwned in new[] { false, true })
            {
                if (alreadyOwned)
                {
                    brcPath = Path.Combine(root, "blackrock-bonus.xml");
                    using (var seed = new LocalProfile(brcPath))
                    {
                        var match = BonusRewardChecks.FindDrop(seed, 1);
                        seed.Settle(match.Id, "Won", 12, false);
                    }
                    var data = LocalProfile.ReadFile(brcPath);
                    data.Version = 32;
                    var receipt = data.Matches.Single();
                    // Keep the valid bonus roll and substitute the historical Ragnaros drop.
                    data.OwnedCardBacks.Remove(receipt.BonusCardBackId);
                    receipt.BonusCardBackId = 19;
                    data.OwnedCardBacks.Add(19);
                    using var output = File.Create(brcPath);
                    new System.Xml.Serialization.XmlSerializer(typeof(LocalProfileData)).Serialize(output, data);
                }
                var start = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
                LocalProfile.RunClock = () => start;
                using (var brcProfile = new LocalProfile(brcPath))
                {
                    var state = brcProfile.StartRun(brcEngine, "WARLOCK", "TB_EVILBRM_RafaamH", 55);
                    LocalProfile.RunClock = () => start.AddMinutes(35);
                    while (state.Status == RunStatus.Active)
                        state = state.Offer != null ? brcProfile.ChooseRunReward(brcEngine, 0)
                            : brcProfile.ResolveRunFight(brcEngine, brcProfile.BeginRunFight(brcEngine).Id, RunFightResult.Won);
                    Check(state.Status == RunStatus.Won && state.CompletedSeconds == 35 * 60,
                        "Blackrock Crash records run completion duration");
                    Check(brcProfile.OwnsCardBack(19), "First clear of Blackrock Crash grants Ragnaros card back (19)");
                    Check(Earned(brcProfile).SetEquals(new[] {
                        SoloBrawlAchievements.BlackrockCrash,
                        SoloBrawlAchievements.BlackrockRafaam,
                        SoloBrawlAchievements.BlackrockUnder60,
                        SoloBrawlAchievements.BlackrockUnder40 }),
                        "35-minute Rafaam clear grants Blackrock Crash, Rafaam, 60-min, and 40-min feats");
                }
                var saved = LocalProfile.ReadFile(brcPath);
                Check(saved.Version == LocalProfile.SaveVersion && saved.Runs.Single(r => r.Definition == brcDef.Id).CardBacks.Contains(19) == !alreadyOwned,
                    "Only a newly earned Ragnaros back belongs to the run");
                if (alreadyOwned)
                    Check(saved.Matches.Single().BonusCardBackId == 19 && File.Exists(brcPath + ".v32.bak"),
                        "V32 upgrade preserves the bonus receipt and creates a backup");
            }
        }
        finally { LocalProfile.RunClock = savedClock; }

        Console.WriteLine("PASS Solo Brawl feats: League Revived, Blackrock Crash, timed runs, card back 19 and V25->V27 Elise upgrade");
    }
}
