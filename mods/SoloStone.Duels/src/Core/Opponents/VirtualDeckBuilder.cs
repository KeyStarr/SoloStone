using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>
    /// Starting decks for virtual players, built like a player would: class (preferences) -> archetype (research archetypes of
    /// the class with enough Duels-legal key cards; weak and experimental ones included) -> Duels hero, Hero Power and
    /// Signature Treasure that fit it (TreasureFit on the archetype's cards) -> core cards -> validated-link enablers/payoffs ->
    /// draw/removal the style needs -> curve. Exactly the player's rules: StartingDeckSize unique cards, class/neutral,
    /// Duels pool (EligibleSingles: no Fabled), Death Knight rune sets. Imperfection comes from the player's deck-building
    /// skill (wider, softer picks) and experimental slots, never from deliberately useless cards.
    /// </summary>
    public sealed class VirtualDeckBuilder
    {
        private readonly DuelsCatalog catalog;
        private readonly CardPool pool;
        private readonly DuelsRules rules;
        private readonly IDuelsContent content;
        private readonly Func<string, IList<string>> heroClasses;
        private readonly List<OpponentArchetype> archetypes;
        private readonly DeckAnalyzer analyzer;
        private readonly Func<string, string> cardText;
        public readonly List<string> Log = new List<string>();

        public VirtualDeckBuilder(DuelsCatalog catalog, CardPool pool, DuelsRules rules, IDuelsContent content, Func<string, IList<string>> heroClasses,
            List<OpponentArchetype> archetypes, DeckAnalyzer analyzer, Func<string, string> cardText)
        {
            this.catalog = catalog; this.pool = pool; this.rules = rules; this.content = content; this.heroClasses = heroClasses;
            this.archetypes = archetypes; this.analyzer = analyzer; this.cardText = cardText;
        }

        public List<OpponentArchetype> Archetypes { get { return archetypes; } }
        /// <summary>0.30: build-aware generation (null = the 0.25 path: archetype from the class, power/treasure weakly fitted).</summary>
        public BuildSynergy Synergy;
        /// <summary>0.30: how sharply the joint (power, treasure, archetype) choice favours compatibility (lower = sharper).</summary>
        public double ComboTemperature = 0.10;

        /// <summary>Classes a virtual player can build for (enough eligible cards and a base or Duels hero).</summary>
        public List<string> PlayableClasses()
        {
            return VirtualPopulation.Classes.Where(c => pool.ClassHeroes.ContainsKey(c) && pool.Eligible(new[] { c }).Count >= 40).ToList();
        }

        public VirtualRun Build(VirtualPlayer player, DifficultyProfile mode, DuelsRandom rng, string forcedClass, string forcedArchetype)
        {
            double skill = VirtualPopulation.Clamp(player.DeckBuildingSkill + mode.DeckSkillShift, 0.05, 1);
            var classes = PlayableClasses();
            if (classes.Count == 0) throw new InvalidOperationException("No class has enough Duels-eligible cards for an opponent.");
            string cls = forcedClass;
            if (cls == null)
                cls = rng.WeightedDistinct(classes, c => (player.PreferredClasses.Contains(c) ? 4.0 : 1.0) * (archetypes.Any(a => a.Class == c) ? 1.0 : 0.3), 1)[0];

            // ---- 0.35: hero-bound archetypes (Reno Jackson, Mage + Rogue): the hero is one more hero of the class, drawn as uniformly
            // as the class's own heroes; when drawn, the deck is the profile's explicit starter (BuildBound) ---------------------
            var bound = archetypes.Where(a => a.HeroBound && a.DeckClasses.Contains(cls) && (forcedArchetype == null || a.Id == forcedArchetype)
                && content.IsPlayable(a.HeroCardId)).ToList();
            if (bound.Count > 0)
            {
                bool forced = forcedArchetype != null;
                int ownHeroes = catalog.Heroes.Count(h => content.IsPlayable(h.HeroCardId) && heroClasses(h.HeroCardId).Count == 1 && heroClasses(h.HeroCardId).Contains(cls)
                    && h.Powers.Any(content.IsPlayable) && h.Treasures.Any(content.IsPlayable));
                int heroCount = bound.Select(a => a.HeroCardId).Distinct().Count();
                if (forced || rng.Next(ownHeroes + heroCount) >= ownHeroes) return BuildBound(player, mode, rng, cls, bound, skill);
            }
            // ---- archetype ------------------------------------------------------------------------------------------
            var options = archetypes.Where(a => !a.HeroBound && a.Class == cls && (forcedArchetype == null || a.Id == forcedArchetype)).ToList();
            var single = pool.EligibleSingles(new[] { cls });
            var eligibleIds = new HashSet<string>(single.Select(c => c.Id), StringComparer.Ordinal);
            options = options.Where(a => a.KeyCards.Count(eligibleIds.Contains) >= (a.Profile ? 2 : 3)).ToList();
            // 0.33: a profile needs one of its own Hero Powers on a playable hero of the class
            options = options.Where(a => !a.Profile || catalog.Heroes.Any(h => content.IsPlayable(h.HeroCardId) && heroClasses(h.HeroCardId).Contains(cls) && a.HeroPowers.Any(p => h.Powers.Contains(p) && content.IsPlayable(p)))).ToList();
            // ---- 0.25: hero, then Hero Power, then an archetype that fits them, then the Signature Treasure ------------
            // (two opponents of one class can differ in hero, Hero Power, archetype and treasures; nothing forces it)
            var run = new VirtualRun { Player = player, Class = cls, RunSeed = rng.Next(int.MaxValue), MaxHealth = rules.CapHealth(rules.StartingHealth) };
            Func<OpponentArchetype, List<string>> keysOf = a => a.KeyCards.Where(eligibleIds.Contains).ToList();
            var hero = ChooseHero(run, options.Select(keysOf).ToList(), mode, rng);
            OpponentArchetype arch = null;
            if (options.Count > 0)
                arch = rng.WeightedDistinct(options, a => ArchetypeWeight(player, mode, a, eligibleIds) * (0.5 + PowerFit(run.HeroPowerId, cls, keysOf(a))), 1).FirstOrDefault() ?? options[0];
            run.Archetype = arch;
            var keyIds = arch == null ? new List<string>() : keysOf(arch);
            if (hero != null)
                run.SignatureTreasure = Softmax(FitPlan(hero.Treasures.Where(content.IsPlayable).ToList(), PlanOf(arch, keyIds)), id => PowerFit(id, cls, keyIds), mode.PickTemperature, rng);
            // ---- 0.30: Hero Power, Signature Treasure and archetype chosen TOGETHER (compatibility-scored, weighted random) -----
            BuildCombo combo = null; BuildReport selection = null;
            if (Synergy != null && hero != null)
            {
                selection = new BuildReport();
                combo = ChooseBuild(run, hero, options, keysOf, player, mode, eligibleIds, skill, rng, selection);
                if (combo != null)
                {
                    run.HeroPowerId = combo.HeroPowerId;
                    run.SignatureTreasure = combo.SignatureId;
                    arch = combo.Archetype;
                    run.Archetype = arch;
                    keyIds = arch == null ? new List<string>() : keysOf(arch);
                }
            }
            // ---- 0.31: Chef Neth'rek, Hamuul and Mug'Zee are a plan the whole deck keeps, or they are left out ----------------
            var plan = PlanOf(arch, keyIds);
            if (run.SignatureTreasure != null && !plan.AllowsTreasure(run.SignatureTreasure, pool))
            {
                foreach (var k in plan.Conditions) plan.Avoid.Add(k.CardId);   // no treasure of this hero fits: play without the card
                plan.Conditions.Clear();
            }
            keyIds = keyIds.Where(k => plan.Allows(pool.Get(k))).ToList();
            var minimums = arch == null ? new List<ProfileConstraint>() : arch.Constraints.Where(k => k.Condition == null).ToList();   // 0.33
            if (plan.Conditions.Count > 0) run.RewardLog.Add("deck plan: " + DeckConditions.Describe(plan.Conditions));
            run.LegalKeys = new List<string>(keyIds);
            run.Package = Synergy == null ? null : Synergy.Package(run, keyIds);
            IList<string> deckClasses = run.HeroClasses;

            // ---- legal card set (runes) ------------------------------------------------------------------------------
            var eligible = pool.EligibleSingles(deckClasses).Where(c => plan.Allows(c)).ToList();
            if (CardPool.UsesRunes(deckClasses))
            {
                var sets = CardPool.AllRuneSets();
                // 0.33: among the sets that hold the key cards, one that can reach the profile's minimums (and its optional cards)
                Func<int[], double> reach = s => minimums.Count == 0 || Synergy == null ? 0 : minimums.Sum(m => Math.Min(m.Min, eligible.Count(c => pool.FitsRuneSet(c.Id, s) && m.Helps(c, new List<string>(), pool, Synergy.MechanicsOf))) / (double)Math.Max(1, m.Min)) * 0.6
                    + arch.OptionalCards.Count(k => pool.FitsRuneSet(k, s)) * 0.1;
                var best = sets.OrderByDescending(s => keyIds.Count(k => pool.FitsRuneSet(k, s)) + reach(s) + rng.NextDouble() * (minimums.Count == 0 ? 0.5 : 0.2)).First();
                eligible = eligible.Where(c => pool.FitsRuneSet(c.Id, best)).ToList();
            }
            var legal = new HashSet<string>(eligible.Select(c => c.Id), StringComparer.Ordinal);
            string style = arch == null ? StyleFor(player) : arch.Style;
            if (arch == null) run.StyleWithoutArchetype = style;
            var deck = new List<string>();

            // ---- 1. core cards: the archetype's key cards (a skilled builder takes more of them) ---------------------
            // a Quest is deck-defining: it always goes in first (a human building "Quest X" starts from the quest)
            foreach (var id in keyIds.Where(k => legal.Contains(k) && pool.Get(k) != null && pool.Get(k).IsQuest)) deck.Add(id);
            foreach (var id in keyIds.Where(k => legal.Contains(k) && !deck.Contains(k)))
            {
                if (deck.Count >= 8) break;
                if (deck.Count < 3 || rng.NextDouble() < 0.55 + 0.45 * skill) deck.Add(id);
            }
            if (arch != null && arch.Profile)
            {
                // 0.33: the profile's own cards are its plan: all of them, then its optional cards as far as they fit
                foreach (var id in keyIds.Where(k => legal.Contains(k) && !deck.Contains(k))) if (deck.Count < 10) deck.Add(id);
                foreach (var id in arch.OptionalCards.Where(k => legal.Contains(k) && !deck.Contains(k) && plan.Allows(pool.Get(k)))) if (deck.Count < 11 && rng.NextDouble() < 0.6 + 0.3 * skill) deck.Add(id);
            }
            // ---- 2..4. enablers/payoffs, functions, curve ------------------------------------------------------------
            int size = rules.StartingDeckSize;
            bool experimentalSlotUsed = false;
            while (deck.Count < size)
            {
                var left = eligible.Where(c => !deck.Contains(c.Id)).ToList();
                if (left.Count == 0) break;
                if (!experimentalSlotUsed && deck.Count >= size - 4 && rng.NextDouble() < player.Experimental * 0.5)
                {
                    experimentalSlotUsed = true;
                    // an experimental inclusion: a playable card of decent quality outside the main plan (never a conflicting one)
                    var exp = left.Where(c => analyzer.Quality(c.Id) >= 0.55 && analyzer.AntiWith(c.Id, deck) == 0).ToList();
                    if (exp.Count > 0) { var pick = exp[rng.Next(exp.Count)]; deck.Add(pick.Id); run.RewardLog.Add("start: experimental slot " + pick.Id); continue; }
                }
                // 0.33: the profile's minimums (Excavate sources, Elementals, spell schools ...) are filled before anything else
                var open = minimums.FirstOrDefault(n => Synergy != null && n.Missing(deck, pool, Synergy.MechanicsOf) > 0 && left.Any(c => n.Helps(c, deck, pool, Synergy.MechanicsOf)));
                if (open != null) left = left.Where(c => open.Helps(c, deck, pool, Synergy.MechanicsOf)).ToList();
                var ctx = Context(deck);
                var scored = left.Select(c => new KeyValuePair<PoolCard, double>(c, CardScore(c, ctx, style, arch, player)
                    + (Synergy == null ? 0 : Synergy.CardBonus(c.Id, run.Package, deck)))).OrderByDescending(kv => kv.Value).ToList();
                int k = 1 + (int)Math.Round((1 - skill) * 6);
                var top = scored.Take(Math.Max(1, k)).ToList();
                double maxScore = top[0].Value;
                var chosen = rng.WeightedDistinct(top, kv => Math.Exp((kv.Value - maxScore) / Math.Max(0.05, 0.35 + (1 - skill) * 0.6)), 1)[0];
                deck.Add(chosen.Key.Id);
            }
            run.StartingDeck.AddRange(deck);
            run.Deck.AddRange(deck);
            if (Synergy != null)
            {
                var report = Synergy.Validate(run, combo, keyIds, analyzer);
                if (selection != null) { report.Combos = selection.Combos; report.Considered = selection.Considered; report.Rejected = selection.Rejected; }
                run.Build = report;
            }
            if (CardPool.UsesRunes(deckClasses)) run.DeckRunes = CardPool.Describe(pool.Runes(run.Deck));
            run.RewardLog.Insert(0, "start: " + (arch == null ? "no archetype (" + style + ")" : arch.Name + " [" + arch.Category + ", " + arch.Style + "]")
                + " hero " + run.HeroCardId + " power " + run.HeroPowerId + (run.SignatureTreasure != null ? " signature " + run.SignatureTreasure : "")
                + "; keys " + keyIds.Count(deck.Contains) + "/" + keyIds.Count + ", draw " + analyzer.Count(deck, CardFunction.Draw | CardFunction.Tutor)
                + ", removal " + analyzer.Count(deck, CardFunction.Removal | CardFunction.Aoe));
            return run;
        }

        /// <summary>0.35: a hero-bound profile's opponent: its hero, Hero Power, Signature Treasure and explicit 15-card starter (legal for the
        /// hero's whole class set, checked by ArchetypeProfileCatalog.Usable). The archetype is a weighted pick among the bound profiles.</summary>
        private VirtualRun BuildBound(VirtualPlayer player, DifficultyProfile mode, DuelsRandom rng, string cls, List<OpponentArchetype> bound, double skill)
        {
            var arch = bound.Count == 1 ? bound[0] : rng.WeightedDistinct(bound, a => ArchetypeWeight(player, mode, a, new HashSet<string>(a.KeyCards, StringComparer.Ordinal)), 1)[0];
            var hero = catalog.Hero(arch.HeroCardId);
            var run = new VirtualRun { Player = player, Class = cls, RunSeed = rng.Next(int.MaxValue), MaxHealth = rules.CapHealth(rules.StartingHealth) };
            run.HeroCardId = arch.HeroCardId;
            run.HeroName = hero == null ? arch.HeroCardId : hero.Name;
            run.HeroClasses.AddRange(heroClasses(arch.HeroCardId));
            run.HeroPowerId = arch.HeroPowers.FirstOrDefault(content.IsPlayable);
            run.SignatureTreasure = arch.Treasure != null && content.IsPlayable(arch.Treasure) ? arch.Treasure
                : (hero == null ? null : hero.Treasures.FirstOrDefault(content.IsPlayable));
            run.Archetype = arch;
            run.ImbuePreference = arch.ImbuePreference;
            run.Mulligan.AddRange(arch.Mulligan);
            var keyIds = arch.KeyCards.Where(k => pool.Ineligible(k, run.HeroClasses) == null).ToList();
            run.LegalKeys = new List<string>(keyIds);
            run.Package = Synergy == null ? null : Synergy.Package(run, keyIds);
            var deck = arch.Starter.Where(k => pool.Ineligible(k, run.HeroClasses) == null).Distinct().Take(rules.StartingDeckSize).ToList();
            run.StartingDeck.AddRange(deck);
            run.Deck.AddRange(deck);
            if (Synergy != null)
            {
                try { run.Build = Synergy.Validate(run, null, keyIds, analyzer); } catch (Exception e) { run.RewardLog.Add("build report unavailable: " + e.GetBaseException().Message); }
            }
            run.RewardLog.Insert(0, "start: " + arch.Name + " [" + arch.Category + ", " + arch.Style + "] hero " + run.HeroCardId + " power " + run.HeroPowerId
                + (run.SignatureTreasure != null ? " signature " + run.SignatureTreasure : "") + " imbue " + (arch.ImbuePreference ?? "deck") + "; explicit starter " + deck.Count
                + ", draw " + analyzer.Count(deck, CardFunction.Draw | CardFunction.Tutor) + ", removal " + analyzer.Count(deck, CardFunction.Removal | CardFunction.Aoe));
            return run;
        }

        /// <summary>0.33: the Start of Game plan of the key cards plus the conditions a profile states (no duplicates, no neutral cards).
        /// Cards that ask for a condition the profile does not state are left out of its decks.</summary>
        public DeckConditions.Plan PlanOf(OpponentArchetype arch, IList<string> keyIds)
        {
            var plan = DeckConditions.PlanFor(keyIds, pool);
            if (arch == null || !arch.Profile) return plan;
            foreach (var id in keyIds)
                foreach (var k in DeckConditions.Of(pool.Get(id)))
                    if (arch.Constraints.Any(c => c.Condition == k.Id) && !plan.Conditions.Any(x => x.Id == k.Id) && !plan.Avoid.Contains(id)) plan.Conditions.Add(k);
            return plan;
        }

        /// <summary>0.33: what a profile's deck still lacks (empty = its rules hold). Deck conditions count the treasures too.</summary>
        public List<string> ConstraintProblems(OpponentArchetype arch, IList<string> deck, IEnumerable<string> treasures)
        {
            var bad = new List<string>();
            if (arch == null) return bad;
            foreach (var k in arch.Constraints)
            {
                if (k.Condition == null) { int n = Synergy == null ? 0 : k.Missing(deck, pool, Synergy.MechanicsOf); if (n > 0) bad.Add(k + " (missing " + n + ")"); continue; }
                var ask = arch.KeyCards.Where(deck.Contains).SelectMany(id => DeckConditions.Of(pool.Get(id))).FirstOrDefault(c => c.Id == k.Condition);
                if (ask == null) bad.Add(k.Id + ": the card that needs it is not in the deck");
                else if (!DeckConditions.IsMet(ask, deck, treasures, pool)) bad.Add(k.Id + " not met");
            }
            return bad;
        }

        public static string StyleFor(VirtualPlayer p)
        {
            return p.PreferredStyles.Count > 0 ? p.PreferredStyles[0] : "MIDRANGE";
        }

        public double ArchetypeWeight(VirtualPlayer player, DifficultyProfile mode, OpponentArchetype a, HashSet<string> eligibleIds)
        {
            double w = Playstyle.StyleAffinity(player.Playstyle, a.Style);
            if (player.PreferredStyles.Contains(a.Style)) w *= 1.3;
            if (!a.Competitive) w *= mode.ExperimentalWeight * (0.6 + player.Experimental);
            if (mode.StrengthExponent > 0) w *= Math.Pow(Math.Max(0.1, a.Strength), mode.StrengthExponent);
            if (a.IsQuest) w *= 0.6 + player.ComboPreference;
            int keys = a.KeyCards.Count(eligibleIds.Contains);
            if (keys < 4) w *= 0.6;
            return Math.Max(0.01, w);
        }

        /// <summary>What a pick needs to know about the deck so far (computed once per pick, not per candidate).</summary>
        public sealed class PickContext
        {
            public IList<string> Deck; public HashSet<string> Set; public int Draw, Removal, Aoe; public int[] Curve = new int[4];
            public List<string> Quests = new List<string>();
        }

        public PickContext Context(IList<string> deck)
        {
            var x = new PickContext { Deck = deck, Set = new HashSet<string>(deck, StringComparer.Ordinal) };
            x.Draw = analyzer.Count(deck, CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate);
            x.Removal = analyzer.Count(deck, CardFunction.Removal | CardFunction.Aoe);
            x.Aoe = analyzer.Count(deck, CardFunction.Aoe);
            foreach (var id in deck) { var c = pool.Get(id); if (c == null) continue; x.Curve[DeckAnalyzer.CurveBucket(c.Cost)]++; if (c.IsQuest) x.Quests.Add(id); }
            return x;
        }

        public double CardScore(PoolCard c, IList<string> deck, string style, OpponentArchetype arch, VirtualPlayer player)
        {
            return CardScore(c, Context(deck), style, arch, player);
        }

        /// <summary>How much a card helps this deck now: validated links, archetype keys, missing functions, curve gaps,
        /// standalone quality; conflicts (anti-synergy) count strongly against. A card that progresses the deck's Quest (a
        /// validated link to it) counts extra: a Quest deck is built around completing it.</summary>
        public double CardScore(PoolCard c, PickContext x, string style, OpponentArchetype arch, VirtualPlayer player)
        {
            double s = 0;
            s += (1.2 + player.ComboPreference) * Math.Min(3.0, analyzer.LinksTo(c.Id, x.Set));
            if (x.Quests.Count > 0 && x.Quests.Any(q => analyzer.ProgressesQuest(q, c.Id))) s += 2.0;
            if (arch != null && arch.KeyCards.Contains(c.Id)) s += 2.0;
            s += 1.2 * analyzer.Quality(c.Id);
            var f = analyzer.Functions(c.Id);
            int wantDraw = style == "CONTROL" || style == "COMBO" ? 3 : 2;
            int wantRemoval = style == "CONTROL" ? 4 : style == "AGGRO" ? 1 : 2;
            if ((f & (CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate)) != 0 && x.Draw < wantDraw) s += 1.2 + 0.5 * player.ResourceConservation;
            if ((f & (CardFunction.Removal | CardFunction.Aoe)) != 0 && x.Removal < wantRemoval) s += 1.2;
            if ((f & CardFunction.Aoe) != 0 && style == "CONTROL" && x.Aoe < 2) s += 0.6;
            if (style == "AGGRO" && (f & (CardFunction.Burn | CardFunction.Charge)) != 0) s += 0.5 * player.Aggression;
            if (style == "CONTROL" && (f & (CardFunction.Heal | CardFunction.Taunt)) != 0) s += 0.4;
            // curve: favour cost buckets under the style's target share
            var target = DeckAnalyzer.CurveTarget(style);
            int bucket = DeckAnalyzer.CurveBucket(c.Cost);
            double have = x.Curve[bucket];
            double want = target[bucket] * rules.StartingDeckSize;
            s += have < want ? 0.8 : -0.6 * (have - want + 1);
            if (style == "AGGRO" && c.Cost >= 6) s -= 1.5;
            if (c.Class != "NEUTRAL") s += 0.15;
            int anti = analyzer.AntiWith(c.Id, x.Deck);
            s -= 3.0 * anti;
            return s;
        }

        /// <summary>0.30: every (Hero Power x Signature Treasure x archetype) of the hero is scored (BuildSynergy.Score); the pick
        /// is weighted random among the viable ones (close to the best), so different valid builds of one class keep appearing
        /// and a clearly incompatible one (e.g. Magnetic Mines without any Armor) is not chosen while a viable one exists.</summary>
        private BuildCombo ChooseBuild(VirtualRun run, CatalogHero hero, List<OpponentArchetype> options, Func<OpponentArchetype, List<string>> keysOf,
            VirtualPlayer player, DifficultyProfile mode, HashSet<string> eligibleIds, double skill, DuelsRandom rng, BuildReport trace)
        {
            var powers = hero.Powers.Where(content.IsPlayable).ToList();
            var sigs = hero.Treasures.Where(content.IsPlayable).ToList();
            if (powers.Count == 0 || sigs.Count == 0) return null;
            var archs = options.Count > 0 ? options : new List<OpponentArchetype> { null };
            var combos = new List<BuildCombo>();
            foreach (var a in archs)
            {
                var keys = a == null ? new List<string>() : keysOf(a);
                var fitting = FitPlan(sigs, PlanOf(a, keys));   // 0.31
                foreach (var hp in powers.Where(p => a == null || !a.Profile || a.HeroPowers.Contains(p)))   // 0.33: a profile names its Hero Powers
                    foreach (var sig in fitting)
                        combos.Add(Synergy.Score(hp, sig, a, keys));
            }
            if (combos.Count == 0) return null;
            powers = powers.Where(p => combos.Any(c => c.HeroPowerId == p)).ToList();
            double best = combos.Max(c => c.Score);
            // 1. the Hero Power, softly (as wide as 0.25's power choice): every power that has a viable build of its own stays
            //    possible, so one class keeps showing different powers; a power with no compatible build at all is not drawn
            var bestByPower = powers.ToDictionary(hp => hp, hp => combos.Where(c => c.HeroPowerId == hp).Max(c => c.Score), StringComparer.Ordinal);
            var powerOk = powers.Where(hp => bestByPower[hp] >= Math.Max(0.35, best - 0.25)).ToList();
            if (powerOk.Count == 0) powerOk = powers;
            string power = Softmax(powerOk, hp => bestByPower[hp], Math.Max(0.18, mode.PickTemperature * 0.9), rng);
            // 2. treasure and archetype for that power: weighted random among its viable combinations
            var mine = combos.Where(c => c.HeroPowerId == power).ToList();
            double mineBest = mine.Max(c => c.Score);
            var viable = mine.Where(c => c.Score >= Math.Max(0.25, mineBest - 0.22)).ToList();
            if (viable.Count == 0) viable = mine;
            double t = Math.Max(0.04, ComboTemperature + 0.10 * (1 - skill));
            var chosen = rng.WeightedDistinct(viable, c => (c.Archetype == null ? 1.0 : ArchetypeWeight(player, mode, c.Archetype, eligibleIds)) * Math.Exp((c.Score - mineBest) / t), 1)[0];
            viable = combos.Where(c => c.Score >= Math.Max(0.25, best - 0.22) || viable.Contains(c)).ToList();
            trace.Combos = combos.Count;
            foreach (var c in combos.OrderByDescending(c => c.Score).Take(4)) trace.Considered.Add(c.Short());
            foreach (var c in combos.Where(c => !viable.Contains(c)).OrderBy(c => c.Score).Take(3)) trace.Rejected.Add(c.Short());
            run.RewardLog.Add("build: " + chosen.Short() + " (" + viable.Count + " viable of " + combos.Count + ", best " + best.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");
            return chosen;
        }

        /// <summary>0.31: the treasures that keep the plan's conditions (all of them when none does: the plan is then dropped).</summary>
        private List<string> FitPlan(List<string> treasures, DeckConditions.Plan plan)
        {
            if (plan.Conditions.Count == 0) return treasures;
            var ok = treasures.Where(id => plan.AllowsTreasure(id, pool)).ToList();
            return ok.Count > 0 ? ok : treasures;
        }

        /// <summary>0.25: a Duels hero of the class (uniform), then one of its playable Hero Powers: weighted by how well the
        /// class's archetypes could use it, with a wide temperature so every compatible power appears. Returns the catalog hero
        /// (null for a class without a playable Duels hero: base hero, its own power).</summary>
        private CatalogHero ChooseHero(VirtualRun run, List<List<string>> archetypeKeys, DifficultyProfile mode, DuelsRandom rng)
        {
            string cls = run.Class;
            // 0.35: a dual-class hero (Reno) is played only through its own archetype profiles (BuildBound)
            var heroes = catalog.Heroes.Where(h => content.IsPlayable(h.HeroCardId) && heroClasses(h.HeroCardId).Count == 1 && heroClasses(h.HeroCardId).Contains(cls)
                && h.Powers.Any(content.IsPlayable) && h.Treasures.Any(content.IsPlayable)).ToList();
            if (heroes.Count == 0)
            {
                run.HeroCardId = pool.ClassHeroes[cls];
                run.HeroName = RewardGenerator.ThemeTitle("CLASS:" + cls).Replace(" Specials", "") + " Duelist";
                run.HeroClasses.Add(cls);
                return null;
            }
            var hero = heroes[rng.Next(heroes.Count)];
            run.HeroCardId = hero.HeroCardId;
            run.HeroName = hero.Name;
            run.HeroClasses.AddRange(heroClasses(hero.HeroCardId));
            var powers = hero.Powers.Where(content.IsPlayable).ToList();
            Func<string, double> best = id => archetypeKeys.Count == 0 ? 0.7 : archetypeKeys.Max(k => PowerFit(id, cls, k));
            run.HeroPowerId = Softmax(powers, best, Math.Max(0.35, mode.PickTemperature * 1.5), rng);
            return hero;
        }

        /// <summary>TreasureFit usability of a Hero Power / treasure for a set of cards (0.7 without card text).</summary>
        public double PowerFit(string id, string cls, IList<string> cards)
        {
            if (string.IsNullOrEmpty(id) || cardText == null) return 0.7;
            var probe = new RunState();
            probe.HeroClasses.Add(cls);
            probe.Deck.AddRange(cards);
            return TreasureFit.Evaluate(id, probe, pool, cardText).Usability;
        }

        /// <summary>Softmax pick over a fitness (lower temperature = nearly always the best one).</summary>
        public static string Softmax(IList<string> ids, Func<string, double> score, double temperature, DuelsRandom rng)
        {
            if (ids.Count == 0) return null;
            var s = ids.ToDictionary(id => id, score, StringComparer.Ordinal);
            double max = s.Values.Max();
            return rng.WeightedDistinct(ids, id => Math.Exp((s[id] - max) / Math.Max(0.02, temperature)), 1)[0];
        }
    }
}
