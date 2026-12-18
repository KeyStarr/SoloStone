using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SoloStoneMods.Duels.Core.Buckets;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>
    /// Plays a virtual player's run forward to a record through the SAME reward schedule and generators the human player
    /// gets (RewardGenerator.Treasures / Buckets after every round: the scheduled treasure first, then a bucket). Nothing
    /// is added that a player would not receive. The history is a plausible sequence of choices; no match is claimed to
    /// have been played (the round results are only the record's order of wins and losses).
    /// </summary>
    public sealed class VirtualRunSimulator
    {
        private readonly CardPool pool;
        private readonly DuelsRules rules;
        private readonly RewardGenerator rewards;
        private readonly DeckAnalyzer analyzer;
        private readonly Func<string, string> cardText;

        public VirtualRunSimulator(CardPool pool, DuelsRules rules, RewardGenerator rewards, DeckAnalyzer analyzer, Func<string, string> cardText)
        { this.pool = pool; this.rules = rules; this.rewards = rewards; this.analyzer = analyzer; this.cardText = cardText; }

        /// <summary>0.30: build-aware reward choice (null = the 0.25 scoring).</summary>
        public BuildSynergy Synergy;
        /// <summary>0.33: every archetype (allowed pivots are looked up here).</summary>
        public List<OpponentArchetype> Archetypes = new List<OpponentArchetype>();
        /// <summary>0.33 pivot rules of the package: activators in the deck, supporting choices, confidence, switches per run.</summary>
        public const int PivotActivators = 2, PivotChoices = 2, PivotSwitches = 1; public const double PivotConfidence = 0.72;
        [ThreadStatic] private static VirtualRun current;

        public void Advance(VirtualRun run, int wins, int losses, DifficultyProfile mode)
        {
            current = run;
            try { AdvanceCore(run, wins, losses, mode); }
            finally { current = null; }
            if (Synergy != null && run.Package != null)
            {
                // the build report follows the grown deck (and the passives taken), the chosen combination stays
                run.Package = Synergy.Package(run, run.LegalKeys);
                var old = run.Build;
                var report = Synergy.Validate(run, old == null ? null : old.Chosen, run.LegalKeys, analyzer);
                if (old != null) { report.Combos = old.Combos; report.Considered = old.Considered; report.Rejected = old.Rejected; }
                run.Build = report;
            }
        }

        private void AdvanceCore(VirtualRun run, int wins, int losses, DifficultyProfile mode)
        {
            var rng = DuelsRandom.For(run.RunSeed, "virtual-run", wins * 16 + losses);
            // the record's order: losses spread over the rounds (the run is still alive, so losses <= MaxLosses - 1)
            int rounds = wins + losses;
            var results = Enumerable.Repeat(true, wins).Concat(Enumerable.Repeat(false, losses)).ToList();
            rng.Shuffle(results);
            var sim = DeckAnalyzer.AsRunState(run);
            sim.Wins = 0; sim.Losses = 0;
            var picksByArchetype = new Dictionary<string, int>(StringComparer.Ordinal);
            var cardsByArchetype = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            for (int round = 1; round <= rounds; round++)
            {
                if (results[round - 1]) sim.Wins++; else sim.Losses++;
                sim.MaxHealth = rules.MaxHealthAfterRounds(round);
                long seed = DuelsRandom.For(sim.Seed, "reward", round).Next(int.MaxValue);
                foreach (var kind in new[] { "Passive", "Active" })
                {
                    if (!(kind == "Passive" ? rules.PassiveRounds : rules.ActiveRounds).Contains(round)) continue;
                    var offer = rewards.Treasures(sim, kind, round, seed);
                    if (offer == null || offer.Treasures.Count == 0) continue;
                    string pick = PickTreasure(sim, offer, run.Player, mode, rng, run.RewardLog);
                    if (kind == "Passive") sim.PassiveTreasures.Add(pick); else sim.ActiveTreasures.Add(pick);
                    QuelDelar.Assemble(sim.ActiveTreasures);
                    if (kind == "Passive" && Synergy != null && run.Package != null)
                    {
                        // 0.31.1: the build's package follows the passive at once (it was refreshed only after the whole run)
                        run.Passives = new List<string>(sim.PassiveTreasures);
                        run.Package = Synergy.Package(run, run.LegalKeys);
                    }
                }
                var buckets = rewards.Buckets(sim, round, seed);
                if (buckets.Buckets.Count < rules.BucketCount) { run.RewardLog.Add("round " + round + ": no full bucket offer (skipped, as for the player)"); continue; }
                int index = PickBucket(sim, buckets, run, mode, rng);
                if (index < 0) { run.RewardLog.Add("round " + round + ": every bucket would break the deck's condition; skipped"); continue; }
                var b = buckets.Buckets[index];
                sim.MarkBucketChosen(buckets, index);
                sim.Deck.AddRange(b.Cards);
                if (CardPool.UsesRunes(sim.HeroClasses)) sim.DeckRunes = CardPool.Describe(pool.Runes(sim.Deck));
                sim.RecentThemes.Add(b.Theme);
                foreach (var o in buckets.Buckets) if (!sim.RecentThemes.Contains(o.Theme)) sim.RecentThemes.Add(o.Theme);
                while (sim.RecentThemes.Count > 6) sim.RecentThemes.RemoveAt(0);
                string key = b.Archetype ?? b.Category ?? "";
                int n; picksByArchetype.TryGetValue(key, out n); picksByArchetype[key] = n + 1;
                List<string> cards; if (!cardsByArchetype.TryGetValue(key, out cards)) cardsByArchetype[key] = cards = new List<string>();
                cards.AddRange(b.Cards);
                TryPivot(run, sim, round);
            }
            run.Wins = wins; run.Losses = losses;
            run.MaxHealth = rules.MaxHealthAfterRounds(rounds);
            run.Deck = new List<string>(sim.Deck);
            run.DeckRunes = sim.DeckRunes ?? "";
            run.Passives = new List<string>(sim.PassiveTreasures);
            run.Actives = new List<string>(sim.ActiveTreasures);
            Evolve(run, picksByArchetype, cardsByArchetype);
        }

        /// <summary>0.33: an AI run turns towards another plan only when its archetype allows exactly that one, the deck holds at least two
        /// of its key cards and two chosen buckets (not one lucky card) supported it, the confidence is high enough, every condition the
        /// deck keeps also holds for it, and the run has not turned before. The first plan stays the win condition and the style.</summary>
        public bool TryPivot(VirtualRun run, RunState sim, int round)
        {
            if (run.Pivot != null || run.Archetype == null || run.Archetype.AllowedPivots.Count == 0 || Synergy == null) return false;
            var met = DeckConditions.Met(sim, pool);
            foreach (var id in run.Archetype.AllowedPivots)
            {
                var target = Archetypes.FirstOrDefault(a => a.Id == id);
                if (target == null || target.Class != run.Class || !target.Enabled || (target.HeroCardId ?? "") != (run.Archetype.HeroCardId ?? "")) continue;   // 0.35: a pivot keeps the hero
                ulong core = 0; foreach (var m in target.Mechanics) core |= Mechanics.Mask(m);
                int keys = target.KeyCards.Count(k => sim.Deck.Contains(k) && !run.StartingDeck.Contains(k));
                int activators = sim.Deck.Count(c => (Synergy.MechanicsOf(c).En & core) != 0);
                int choices = sim.BucketOffers.Count(o => o.Selected && o.Cards.Any(c => target.KeyCards.Contains(c) || (core != 0 && (Synergy.MechanicsOf(c).All & core) != 0)));
                double confidence = Math.Min(1, 0.24 * Math.Min(2, keys) + 0.10 * Math.Min(3, activators) + 0.12 * Math.Min(3, choices));
                if (keys < PivotActivators || activators < PivotActivators || choices < PivotChoices || confidence < PivotConfidence) continue;
                var missing = target.KeyCards.Where(k => !sim.Deck.Contains(k)).ToList();
                if (missing.Any(k => DeckConditions.Broken(met, sim, new[] { k }, pool).Count > 0)) continue;
                if (CardPool.UsesRunes(sim.HeroClasses) && CardPool.Total(pool.Runes(sim.Deck.Concat(missing))) > CardPool.MaxRunes) continue;
                run.Pivot = target; run.PivotRound = round;
                run.LegalKeys = run.LegalKeys.Concat(target.KeyCards).Distinct().ToList();
                run.RewardLog.Add("pivot: " + run.Archetype.Name + " also plays " + target.Name + " (" + keys + " key cards, " + activators + " activators, " + choices + " choices, confidence "
                    + confidence.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                return true;
            }
            return false;
        }

        /// <summary>A secondary direction only with real mechanical support: at least two buckets of one other direction whose
        /// cards have >= 3 validated links to the rest of the deck. The main archetype is never replaced.</summary>
        private void Evolve(VirtualRun run, Dictionary<string, int> picks, Dictionary<string, List<string>> cards)
        {
            foreach (var kv in picks.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (kv.Value < 2 || string.IsNullOrEmpty(kv.Key)) continue;
                var added = cards[kv.Key];
                var rest = new HashSet<string>(run.Deck.Where(id => !added.Contains(id)), StringComparer.Ordinal);
                double links = added.Sum(id => analyzer.LinksTo(id, rest));
                if (links < 3) continue;
                // 0.25: a secondary PACKAGE only. The primary archetype keeps its style and win condition (it used to be replaced
                // by a style guessed from the added cards' average cost, which turned Combo/Aggro decks into Midrange/Control).
                run.SecondaryPackage = kv.Key;
                run.SecondaryLinks = links;
                run.RewardLog.Add("secondary package: +" + kv.Key + " (" + kv.Value + " buckets, " + links.ToString("0.0", CultureInfo.InvariantCulture)
                    + " validated links to the deck); primary stays " + (run.Archetype == null ? run.PrimaryStyle : run.Archetype.Name + " [" + run.PrimaryStyle + "]"));
                break;
            }
        }

        /// <summary>Bucket choice as a whole package: links to the deck and inside the bucket, archetype key cards, missing
        /// functions, curve, conflicts, and the player's tendencies; softmax by the difficulty's temperature.</summary>
        public int PickBucket(RunState sim, RewardOffer offer, VirtualRun run, DifficultyProfile mode, DuelsRandom rng)
        {
            var scores = offer.Buckets.Select(b => PackageScore(sim, b, run)).ToList();
            double max = scores.Max();
            double t = Math.Max(0.05, mode.PickTemperature * (1.4 - run.Player.DeckBuildingSkill) * 2.5);
            // 0.31: never a bucket that breaks the deck's condition while another choice (also the empty one) exists
            var choices = Enumerable.Range(0, scores.Count).Where(i => !RewardGenerator.Breaking(offer.Buckets[i])).ToList();
            if (choices.Count == 0) return -1;   // 0.33: nothing safe (not even an empty bucket): the bot takes nothing
            if (choices.Count < scores.Count) max = choices.Max(i => scores[i]);
            var idx = rng.WeightedDistinct(choices, i => Math.Exp((scores[i] - max) / t), 1)[0];
            run.RewardLog.Add("round " + offer.Round + ": bucket " + (offer.Buckets[idx].Title ?? offer.Buckets[idx].Theme) + " [" + string.Join(",", offer.Buckets[idx].Cards.ToArray())
                + "] score " + scores[idx].ToString("0.0", CultureInfo.InvariantCulture) + " vs " + string.Join("/", scores.Select(s => s.ToString("0.0", CultureInfo.InvariantCulture)).ToArray()));
            return idx;
        }

        public double PackageScore(RunState sim, Bucket b, VirtualRun run)
        {
            var deck = sim.Deck;
            var set = new HashSet<string>(deck, StringComparer.Ordinal);
            var p = run.Player;
            string style = run.EffectiveStyle;
            double s = 0;
            int draw = analyzer.Count(deck, CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate);
            int removal = analyzer.Count(deck, CardFunction.Removal | CardFunction.Aoe);
            double n = Math.Max(15, deck.Count);
            var quests = deck.Where(id => { var q = pool.Get(id); return q != null && q.IsQuest; }).Distinct().ToList();
            foreach (var id in b.Cards)
            {
                if (quests.Any(q => analyzer.ProgressesQuest(q, id))) s += 1.0;   // advances the deck's Quest
                var c = pool.Get(id);
                if (c == null) continue;
                var f = analyzer.Functions(id);
                s += (1.0 + p.ComboPreference) * Math.Min(3.0, analyzer.LinksTo(id, set));
                if (run.Archetype != null && run.Archetype.KeyCards.Contains(id)) s += 2.0;
                else if (run.Pivot != null && run.Pivot.KeyCards.Contains(id)) s += 1.2;
                s += analyzer.Quality(id);
                if ((f & (CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate)) != 0 && draw < n * 0.18) s += 0.8 + 0.6 * p.ResourceConservation;
                if ((f & (CardFunction.Removal | CardFunction.Aoe)) != 0 && removal < n * (style == "CONTROL" ? 0.25 : 0.15)) s += 1.0;
                if (style == "AGGRO" && c.Cost <= 3) s += 0.4 * p.Aggression;
                if (style == "AGGRO" && c.Cost >= 6) s -= 1.0;
                if (style == "CONTROL" && (f & (CardFunction.Heal | CardFunction.Taunt | CardFunction.Aoe)) != 0) s += 0.4;
                if (c.IsLegendary) s += 0.3 * p.RiskTolerance;
                s -= 3.0 * analyzer.AntiWith(id, deck);
            }
            // links inside the package (a weaker single card that completes a combination counts here)
            for (int i = 0; i < b.Cards.Count; i++)
                for (int j = i + 1; j < b.Cards.Count; j++)
                {
                    var d = analyzer.Data;
                    if (d == null) continue;
                    int level = d.LinkLevel(b.Cards[i], b.Cards[j]);
                    if (level == 1) s += 1.0; else if (level == 2) s += 0.5;
                    if (d.Anti(b.Cards[i], b.Cards[j])) s -= 1.5;
                }
            // curve after adding the package (judged by the PRIMARY style)
            var after = new List<string>(deck); after.AddRange(b.Cards);
            s += 2.0 * (analyzer.CurveFit(after, style) - analyzer.CurveFit(deck, style));
            // 0.33: a profile's run does not drift: another plan counts only when the profile allows exactly that one
            if (run.Archetype != null && run.Archetype.Profile && b.Cards.Count > 0 && Synergy != null)
            {
                ulong own = 0, allowed = 0;
                foreach (var m in run.Archetype.Mechanics) own |= Mechanics.Mask(m);
                foreach (var id in run.Archetype.AllowedPivots) { var t = Archetypes.FirstOrDefault(a => a.Id == id); if (t != null) foreach (var m in t.Mechanics) allowed |= Mechanics.Mask(m); }
                int serve = b.Cards.Count(id => (Synergy.MechanicsOf(id).All & (own | allowed)) != 0 || run.Archetype.KeyCards.Contains(id) || run.Archetype.OptionalCards.Contains(id));
                if (own != 0) s += 0.5 * serve;
                bool elsewhere = b.Role == HybridBucketGenerator.NewPlan || b.Role == HybridBucketGenerator.Experiment;
                if (elsewhere && serve == 0) s -= 3.0;
                if (run.Archetype.Constraints.Any(k => k.Condition == null && k.Missing(deck, pool, Synergy.MechanicsOf) > 0 && b.Cards.Any(id => pool.Get(id) != null && k.Helps(pool.Get(id), deck, pool, Synergy.MechanicsOf)))) s += 1.5;
            }
            // 0.25: the secondary package (picked so far in this run) makes buckets of the same direction a little more attractive
            string direction = SecondaryKey(sim, b);
            if (direction != null && direction == CurrentSecondary(sim)) s += 0.8;
            // 0.30: the whole build (archetype + Hero Power + Signature Treasure + passives) - cards that feed its package. A bucket
            // of an unrelated direction is not forbidden (natural randomness) but gets nothing from this, so a Bomb Warrior does
            // not drift into another plan because of a few defensive cards.
            if (Synergy != null && run.Package != null)
            {
                double bonus = 0;
                // a bucket with a card that conflicts with the deck gets no build bonus at all
                if (b.Cards.All(id => analyzer.AntiWith(id, deck) == 0))
                    foreach (var id in b.Cards) bonus += Synergy.CardBonus(id, run.Package, deck);
                s += 0.9 * bonus;
            }
            return s;
        }

        /// <summary>A bucket's direction (its archetype or need id, else its category).</summary>
        /// <summary>0.30: a treasure's fit to the build's package weights (0..1, 0.5 for a flexible treasure).</summary>
        public double PackageFit(string id, string kind, Dictionary<string, double> package)
        {
            var prof = Synergy.Profile(id, kind);
            var pseudo = new SynergyProfile { Id = "package", Kind = "Archetype", Name = "the build" };
            foreach (var kv in package) pseudo.Tags[kv.Key] = Math.Min(1.5, kv.Value);
            return Synergy.Fit(prof, pseudo, null);
        }

        public static string SecondaryKey(RunState sim, Bucket b) { return string.IsNullOrEmpty(b.Archetype) ? b.Category : b.Archetype; }

        /// <summary>The direction this run has CHOSEN at least twice so far (null when none): the secondary package in progress.</summary>
        public static string CurrentSecondary(RunState sim)
        {
            return sim.BucketOffers.Where(o => o.Selected && !string.IsNullOrEmpty(o.Direction))
                .GroupBy(o => o.Direction).Where(g => g.Count() >= 2)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
        }

        /// <summary>Treasure choice from the offered three by TreasureFit (what it needs vs what the run has), personality and
        /// the difficulty temperature. Logs the reasoning.</summary>
        public string PickTreasure(RunState sim, RewardOffer offer, VirtualPlayer p, DifficultyProfile mode, DuelsRandom rng, List<string> log)
        {
            var fits = offer.Treasures.ToDictionary(id => id, id => cardText == null ? new TreasureFitResult { Id = id, Usability = 0.7 } : TreasureFit.Evaluate(id, sim, pool, cardText), StringComparer.Ordinal);
            Func<string, double> value = id =>
            {
                var f = fits[id];
                double v = f.Usability;
                if (f.Dead) v -= 1.0;
                // a requirement the run strongly supports is worth more to combo-minded players; broad ones to cautious players
                if (!string.IsNullOrEmpty(f.Requirement)) v += 0.2 * p.ComboPreference * Math.Min(3, f.Support) / 3.0;
                else v += 0.1 * (1 - p.RiskTolerance);
                // 0.30: how well the treasure fits the BUILD's package, not only the class's cards
                if (Synergy != null && current != null && current.Package != null) v += 0.5 * (PackageFit(id, offer.Kind, current.Package) - 0.5);
                return v;
            };
            // 0.31: an Active Treasure joins the deck: never one that breaks its condition while another exists
            IList<string> options = offer.Treasures;
            if (offer.Kind == "Active")
            {
                var met = DeckConditions.Met(sim, pool);
                if (met.Count > 0)
                {
                    var keep = offer.Treasures.Where(id => DeckConditions.BrokenByActive(met, sim, id, pool).Count == 0).ToList();
                    if (keep.Count > 0) options = keep;
                }
            }
            string pick = VirtualDeckBuilder.Softmax(options, value, Math.Max(0.03, mode.PickTemperature * (1.3 - p.DeckBuildingSkill)), rng);
            log.Add("round " + offer.Round + ": " + offer.Kind + " " + pick + " (" + fits[pick].Explain + ") over "
                + string.Join(", ", offer.Treasures.Where(t => t != pick).Select(t => t + " (" + fits[t].Usability.ToString("0.0", CultureInfo.InvariantCulture) + ")").ToArray()));
            return pick;
        }
    }
}
