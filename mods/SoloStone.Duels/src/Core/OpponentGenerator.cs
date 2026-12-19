using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// Offline opponents. The original mode matched players with the same record; offline, each opponent is a simulated
    /// Duels run at the player's record: a coherent 15-card start, one bucket per round already played, the same maximum
    /// health, and — when the class has a playable Duels hero — that hero with a playable power and treasure. Classes
    /// without one use the class's base hero (documented adaptation until more heroes are scripted). Its simulated run
    /// also takes Passive and Active Treasures on the player's schedule. Seeded per match.
    /// </summary>
    public sealed class OpponentGenerator
    {
        private readonly DuelsCatalog catalog;
        private readonly CardPool pool;
        private readonly DuelsRules rules;
        private readonly IDuelsContent content;
        private readonly RewardGenerator rewards;
        private readonly Func<string, IList<string>> heroClasses;

        public OpponentGenerator(DuelsCatalog catalog, CardPool pool, DuelsRules rules, IDuelsContent content,
            Func<string, IList<string>> heroClasses)
        {
            this.catalog = catalog; this.pool = pool; this.rules = rules; this.content = content; this.heroClasses = heroClasses;
            rewards = new RewardGenerator(pool, rules, content);
        }

        public static readonly string[] Classes = { "DEATHKNIGHT", "DEMONHUNTER", "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE",
            "SHAMAN", "WARLOCK", "WARRIOR" };

        // ---- 0.25 virtual opponents -----------------------------------------------------------------------------------
        /// <summary>Settings and data of the virtual-opponent system (set by the plugin and the tests). Null settings, disabled
        /// settings or missing archetype data = the legacy generator below, unchanged.</summary>
        public static Opponents.OpponentSettings VirtualSettings;
        public static string VirtualArchetypesTsv, VirtualNamesText;
        /// <summary>0.33: data\opponents\profiles-22.json (null or empty = the 269 research archetypes only) and, tests only, unverified candidates.</summary>
        public static string VirtualProfilesJson;
        public static bool IncludeUnverifiedProfiles;
        /// <summary>0.35: data\opponents\profiles-reno.json (hero-bound profiles; null = none).</summary>
        public static string VirtualHeroProfilesJson;
        public Opponents.ArchetypeProfileCatalog HeroProfiles;
        public Opponents.ArchetypeProfileCatalog Profiles;
        public readonly List<string> Log = new List<string>();
        /// <summary>0.30: the build-compatibility model of this generator's virtual opponents (null when unavailable).</summary>
        public Opponents.BuildSynergy BuildModel;
        /// <summary>0.30: the Build Synergy Inspector text of the last opponent (Debug Mode).</summary>
        public static string LastBuildReport;
        private Opponents.VirtualMatchmaker matchmaker;
        public Opponents.VirtualMatchmaker Matchmaker { get { return EnsureMatchmaker(); } }

        public Opponents.VirtualMatchmaker EnsureMatchmaker()
        {
            if (matchmaker != null) return matchmaker;
            if (VirtualSettings == null || !VirtualSettings.Enabled || string.IsNullOrEmpty(VirtualArchetypesTsv)) return null;
            var archetypes = Opponents.OpponentArchetype.Parse(VirtualArchetypesTsv);
            if (archetypes.Count == 0) return null;
            Profiles = Opponents.ArchetypeProfileCatalog.Parse(VirtualProfilesJson);
            var taken = new HashSet<string>(archetypes.Select(a => a.Id), StringComparer.Ordinal);
            foreach (var p in Profiles.Usable(pool, content.IsPlayable, IncludeUnverifiedProfiles))
                if (taken.Add(p.Id)) archetypes.Add(p); else Log.Add("profile " + p.Id + " not used: the id belongs to another archetype");
            foreach (var line in Profiles.Problems) Log.Add("profiles 2.2: " + line);
            // 0.35: hero-bound profiles (Reno Jackson), separate file and ids
            HeroProfiles = Opponents.ArchetypeProfileCatalog.Parse(VirtualHeroProfilesJson);
            foreach (var p in HeroProfiles.Usable(pool, content.IsPlayable, IncludeUnverifiedProfiles))
                if (taken.Add(p.Id)) archetypes.Add(p); else Log.Add("hero profile " + p.Id + " not used: the id belongs to another archetype");
            foreach (var line in HeroProfiles.Problems) Log.Add("hero profiles: " + line);
            Func<string, string> text = RewardGenerator.TreasureText;
            var analyzer = new Opponents.DeckAnalyzer(pool, () => rewards.Hybrid == null ? null : rewards.Hybrid.Data, text);
            var builder = new Opponents.VirtualDeckBuilder(catalog, pool, rules, content, heroClasses, archetypes, analyzer, text);
            var simulator = new Opponents.VirtualRunSimulator(pool, rules, rewards, analyzer, text) { Archetypes = archetypes };
            // 0.30: Hero Power and Signature Treasure are deck-building inputs (needs the Hybrid Bucket classifier)
            if (rewards.Hybrid != null && VirtualSettings.BuildSynergy)
            {
                var synergy = new Opponents.BuildSynergy(rewards.Hybrid, text);
                builder.Synergy = synergy; simulator.Synergy = synergy;
                BuildModel = synergy;
            }
            var population = Opponents.VirtualPopulation.Generate(VirtualSettings.PopulationSize, VirtualSettings.PopulationSeed, VirtualNamesText);
            matchmaker = new Opponents.VirtualMatchmaker(VirtualSettings, population, builder, simulator, analyzer, rules);
            return matchmaker;
        }

        public OpponentSetup Generate(RunState run, int matchNumber)
        {
            Opponents.VirtualMatchmaker mm = null;
            try { mm = EnsureMatchmaker(); } catch (Exception e) { Log.Add("virtual opponents unavailable: " + e.GetBaseException().Message); }
            if (mm != null)
            {
                try { return FromVirtual(run, mm.Choose(run, matchNumber), mm); }
                catch (Exception e) { Log.Add("virtual opponent failed, legacy opponent used: " + e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message); }
                finally { Log.AddRange(mm.Log); mm.Log.Clear(); }
            }
            return Legacy(run, matchNumber);
        }

        private OpponentSetup FromVirtual(RunState run, Opponents.VirtualRun vr, Opponents.VirtualMatchmaker mm)
        {
            var p = vr.Player;
            var mode = mm.Settings.Mode;
            // the AI skill tier inside the mode's range follows the virtual player's own rating
            double frac = (p.SkillRating - mode.SkillRatingMin) / (double)Math.Max(1, mode.SkillRatingMax - mode.SkillRatingMin);
            int tier = mode.SkillTiers.Count == 0 ? -1 : Math.Max(0, Math.Min(mode.SkillTiers.Count - 1, (int)Math.Floor(frac * mode.SkillTiers.Count)));
            var setup = new OpponentSetup
            {
                Class = vr.Class, HeroCardId = vr.HeroCardId, HeroPowerId = vr.HeroPowerId, SignatureTreasure = vr.SignatureTreasure,
                Name = p.DisplayName, HeroName = vr.HeroName, Health = run.MaxHealth, Difficulty = vr.Wins,
                VirtualPlayerId = p.Id, Playstyle = p.Playstyle, SkillRating = p.SkillRating, RiskTolerance = p.RiskTolerance, Aggression = p.Aggression,
                ComboPreference = p.ComboPreference, ResourceConservation = p.ResourceConservation,
                ArchetypeId = vr.Archetype == null ? null : vr.Archetype.Id, ArchetypeName = vr.Archetype == null ? null : vr.Archetype.Name,
                ArchetypeCategory = vr.Archetype == null ? null : vr.Archetype.Category, WinCondition = vr.Archetype == null ? null : vr.Archetype.WinCondition,
                Style = vr.PrimaryStyle, SecondaryPackage = vr.SecondaryPackage, DifficultyMode = mode.Name, AiSkillTier = tier < 0 ? null : mode.SkillTiers[tier],
                SimWins = vr.Wins, SimLosses = vr.Losses, Power = vr.Power == null ? 0 : Math.Round(vr.Power.Score, 1),
                PowerConfidence = vr.Power == null ? 0 : vr.Power.Confidence, PowerExplain = vr.Power == null ? null : vr.Power.Explain(),
                MatchExplain = mm.LastChoice == null ? null : mm.LastChoice.Explain(),
                ImbuePreference = vr.ImbuePreference, Mulligan = new List<string>(vr.Mulligan),
                AiPolicy = vr.Archetype == null ? null : vr.Archetype.Policy
            };
            if (vr.Build != null)
            {
                setup.BuildSynergy = Opponents.BuildSynergy.Render(vr, vr.Build);
                setup.CompatibilityScore = Math.Round(vr.Build.Score, 2);
                setup.Compatibility = Opponents.BuildSynergy.LevelOf(vr.Build.Score);
                setup.MainPackage = string.Join("+", vr.Build.MainPackage.ToArray());
                LastBuildReport = setup.BuildSynergy;
                Log.Add("build synergy " + p.DisplayName + ": " + setup.Compatibility + " " + setup.CompatibilityScore.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " package " + setup.MainPackage + " | " + setup.BuildSynergy.Replace("\r", "").Replace("\n", " | "));
            }
            setup.StartingDeck.AddRange(vr.StartingDeck);
            setup.RewardLog.AddRange(vr.RewardLog);
            setup.Deck = new List<string>(vr.Deck);
            if (setup.SignatureTreasure != null) setup.Deck.Add(setup.SignatureTreasure);
            setup.Passives = new List<string>(vr.Passives);
            setup.ActiveTreasures = new List<string>(vr.Actives);
            setup.Deck.AddRange(vr.Actives);
            Log.Add("virtual opponent " + p.Describe() + " | " + (vr.Archetype == null ? "-" : vr.Archetype.Name + " (" + vr.Archetype.Category + ")")
                + " " + vr.Wins + "-" + vr.Losses + " style " + setup.Style + " AI tier " + setup.AiSkillTier + " | " + setup.PowerExplain + " | " + setup.MatchExplain);
            return setup;
        }

        /// <summary>The pre-0.25 generator (kept as the fallback and for Opponents.VirtualPlayers = false).</summary>
        public OpponentSetup Legacy(RunState run, int matchNumber)
        {
            var rng = DuelsRandom.For(run.Seed, "opponent", matchNumber);
            var classes = Classes.Where(c => pool.ClassHeroes.ContainsKey(c) && pool.Eligible(new[] { c }).Count >= 40).ToList();
            if (classes.Count == 0) throw new InvalidOperationException("No class has enough Duels-eligible cards for an opponent.");
            string cls = classes[rng.Next(classes.Count)];

            // 0.35: the legacy generator keeps single-class heroes (Reno is played through his own profiles only)
            var duelsHeroes = catalog.Heroes.Where(h => content.IsPlayable(h.HeroCardId) && heroClasses(h.HeroCardId).Count == 1 && heroClasses(h.HeroCardId).Contains(cls)
                && h.Powers.Any(content.IsPlayable) && h.Treasures.Any(content.IsPlayable)).ToList();
            var setup = new OpponentSetup
            {
                Class = cls,
                Health = run.MaxHealth,
                Difficulty = run.Wins
            };
            IList<string> deckClasses = new[] { cls };
            if (duelsHeroes.Count > 0)
            {
                var hero = duelsHeroes[rng.Next(duelsHeroes.Count)];
                var powers = hero.Powers.Where(content.IsPlayable).ToList();
                var treasures = hero.Treasures.Where(content.IsPlayable).ToList();
                setup.HeroCardId = hero.HeroCardId;
                setup.Name = hero.Name;
                setup.HeroPowerId = powers[rng.Next(powers.Count)];
                setup.SignatureTreasure = treasures[rng.Next(treasures.Count)];
                deckClasses = heroClasses(hero.HeroCardId);
            }
            else
            {
                setup.HeroCardId = pool.ClassHeroes[cls];
                setup.Name = RewardGenerator.ThemeTitle("CLASS:" + cls).Replace(" Specials", "") + " Duelist";
            }

            // Simulated run: start deck from two themes, then one bucket per round the player has played.
            var sim = new RunState { Seed = rng.Next(int.MaxValue), HeroClasses = new List<string>(deckClasses) };
            sim.Deck = StartingDeck(deckClasses, rng, run.Wins);
            for (int round = 1; round <= run.RoundsPlayed; round++)
            {
                var offer = rewards.Buckets(sim, round, sim.Seed + round);
                if (offer.Buckets.Count == 0) break;
                // Higher difficulty takes the bucket with most synergy instead of a random one.
                var pick = run.Wins >= 3 ? offer.Buckets.OrderByDescending(b => Synergy(sim, b)).First() : offer.Buckets[rng.Next(offer.Buckets.Count)];
                sim.Deck.AddRange(pick.Cards);
                sim.RecentThemes.Add(pick.Theme);
            }
            // Treasures on the player's schedule (passive after rounds 1 and 3, actives on the active rounds), from the
            // same verified pools the player is offered. Own random stream: the deck above stays exactly as before.
            var treasureRng = DuelsRandom.For(run.Seed, "opponent-treasures", matchNumber);
            for (int round = 1; round <= run.RoundsPlayed; round++)
            {
                foreach (var kind in new[] { "Passive", "Active" })
                {
                    if (!(kind == "Passive" ? rules.PassiveRounds : rules.ActiveRounds).Contains(round)) continue;
                    var offer = rewards.Treasures(sim, kind, round, sim.Seed + 100 * round + (kind == "Passive" ? 1 : 2));
                    if (offer == null || offer.Treasures.Count == 0) continue;
                    string pick = offer.Treasures[treasureRng.Next(offer.Treasures.Count)];
                    if (kind == "Passive") sim.PassiveTreasures.Add(pick); else sim.ActiveTreasures.Add(pick);
                    QuelDelar.Assemble(sim.ActiveTreasures);   // 0.20: as for the player
                }
            }
            setup.Deck = new List<string>(sim.Deck);
            if (setup.SignatureTreasure != null) setup.Deck.Add(setup.SignatureTreasure);
            setup.Passives = new List<string>(sim.PassiveTreasures);
            setup.ActiveTreasures = new List<string>(sim.ActiveTreasures);
            setup.Deck.AddRange(sim.ActiveTreasures);
            return setup;
        }

        private List<string> StartingDeck(IList<string> classes, DuelsRandom rng, int difficulty)
        {
            var eligible = pool.EligibleSingles(classes);   // 0.19: no Fabled cards in generated decks
            eligible = eligible.Where(c => !DeckConditions.StartCards.Contains(c.Id)).ToList();   // 0.31: a random deck never meets their condition
            if (CardPool.UsesRunes(classes))
            {
                // 0.16: never an illegal rune deck: one of the ten three-rune sets, then only cards that fit it
                var sets = CardPool.AllRuneSets();
                var set = sets[rng.Next(sets.Count)];
                eligible = eligible.Where(c => pool.FitsRuneSet(c.Id, set)).ToList();
            }
            var themes = eligible.SelectMany(RewardGenerator.ThemesOf).GroupBy(t => t).Where(g => g.Count() >= 6)
                .Select(g => g.Key).OrderBy(t => t, StringComparer.Ordinal).ToList();
            var picked = rng.WeightedDistinct(themes, t => t.StartsWith("CLASS:") ? 2.0 : 1.0, 2);
            var chosen = new List<string>();
            Func<PoolCard, double> weight = c =>
            {
                double w = c.Cost <= 3 ? 1.4 : c.Cost <= 5 ? 1.0 : 0.6;               // keep a playable curve
                if (picked.Any(t => RewardGenerator.ThemesOf(c).Contains(t))) w *= 2.5;
                if (c.IsLegendary) w *= difficulty >= 4 ? 1.0 : 0.4;
                return w;
            };
            foreach (var c in rng.WeightedDistinct(eligible, weight, rules.StartingDeckSize)) chosen.Add(c.Id);
            return chosen;
        }

        private int Synergy(RunState sim, Bucket b)
        {
            var themes = new HashSet<string>(sim.Deck.Select(pool.Get).Where(c => c != null).SelectMany(RewardGenerator.ThemesOf));
            return b.Cards.Select(pool.Get).Where(c => c != null).Sum(c => RewardGenerator.ThemesOf(c).Count(themes.Contains));
        }
    }
}
