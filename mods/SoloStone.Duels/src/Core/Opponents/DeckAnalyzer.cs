using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SoloStoneMods.Duels.Core.Buckets;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>Card functions read from exact card text and tags (what a deck needs besides its synergy: draw, removal ...).</summary>
    [Flags]
    public enum CardFunction
    {
        None = 0, Draw = 1, Generate = 2, Removal = 4, Aoe = 8, Heal = 16, Taunt = 32, Burn = 64, Token = 128, Buff = 256,
        Discount = 512, Tutor = 1024, Weapon = 2048, BigThreat = 4096, Charge = 8192
    }

    /// <summary>
    /// Deck analysis for deck building, reward choice and the explainable power estimate. Only the card's own text/tags,
    /// the 0.24 validated synergy links and anti-synergies, and TreasureFit are used; nothing is a win rate.
    /// </summary>
    public sealed class DeckAnalyzer
    {
        private static readonly Regex Markup = new Regex("<[^>]+>|\\[x\\]|[$#@]", RegexOptions.Compiled);
        private static readonly Regex Damage = new Regex(@"deal (\d+) damage", RegexOptions.Compiled);
        private readonly CardPool pool;
        private readonly Func<BucketData> data;
        private readonly Func<string, string> cardText;
        private readonly Dictionary<string, CardFunction> cache = new Dictionary<string, CardFunction>(StringComparer.Ordinal);

        public DeckAnalyzer(CardPool pool, Func<BucketData> data, Func<string, string> cardText)
        { this.pool = pool; this.data = data; this.cardText = cardText; }

        public BucketData Data { get { return data == null ? null : data(); } }

        public static string Plain(string text) { return Markup.Replace(text ?? "", "").Replace('_', ' ').Replace("\n", " ").ToLowerInvariant(); }

        public CardFunction Functions(string id)
        {
            CardFunction f;
            if (cache.TryGetValue(id, out f)) return f;
            var c = pool.Get(id);
            f = c == null ? CardFunction.None : Functions(c);
            cache[id] = f;
            return f;
        }

        public static CardFunction Functions(PoolCard c)
        {
            string t = Plain(c.Text);
            var f = CardFunction.None;
            int dmg = 0;
            foreach (Match m in Damage.Matches(t)) dmg = Math.Max(dmg, int.Parse(m.Groups[1].Value));
            bool all = Regex.IsMatch(t, @"\ball (other |enemy )?(minions|characters|enemies)\b|\bdestroy all\b|\beach enemy\b");
            if (Regex.IsMatch(t, @"\bdraws? (a|an|\d|two|three|cards?)\b")) f |= CardFunction.Draw;
            if (Regex.IsMatch(t, @"\bdraw an? [a-z\- ]*(minion|spell|weapon|card that)|\bdraw (a|your) [a-z]+ (minion|spell)")) f |= CardFunction.Tutor;
            if (t.Contains("discover") || Regex.IsMatch(t, @"\badd [^.]* to your hand\b|\bget (a|an|two|three) ")) f |= CardFunction.Generate;
            if (all && (dmg > 0 || t.Contains("destroy"))) f |= CardFunction.Aoe;
            else if (dmg > 0 && Regex.IsMatch(t, @"\b(a|an enemy|enemy) (minion|character)\b|\bdeal \d+ damage\.?$|\bdeal \d+ damage to a\b")
                || Regex.IsMatch(t, @"\bdestroy (a|an|an enemy) (random )?(enemy )?minion\b|\bsilence\b|\btransform an? (enemy )?minion|\bfreeze (a|an enemy)\b|\breturn an enemy\b"))
                f |= CardFunction.Removal;
            if (dmg >= 2 && Regex.IsMatch(t, @"enemy hero|your opponent|to all enemies|\bto the enemy\b")) f |= CardFunction.Burn;
            if (t.Contains("restore") || Regex.IsMatch(t, @"\bgain \d+ armor\b") || c.Keywords.Contains("LIFESTEAL")) f |= CardFunction.Heal;
            if (c.Keywords.Contains("TAUNT")) f |= CardFunction.Taunt;
            if (c.Keywords.Contains("CHARGE") || c.Keywords.Contains("RUSH")) f |= CardFunction.Charge;
            if (Regex.IsMatch(t, @"\bsummon (a|an|two|three|four|\d)\b|\bfill your board\b")) f |= CardFunction.Token;
            if (Regex.IsMatch(t, @"\+\d+/\+\d+|\+\d+ attack|\+\d+ health")) f |= CardFunction.Buff;
            if (Regex.IsMatch(t, @"costs? \(\d+\) less|\bcost \(\d+\)|reduce the cost")) f |= CardFunction.Discount;
            if (c.Type == "WEAPON") f |= CardFunction.Weapon;
            if (c.Type == "MINION" && c.Cost >= 6) f |= CardFunction.BigThreat;
            return f;
        }

        public int Count(IEnumerable<string> deck, CardFunction f) { return deck.Count(id => (Functions(id) & f) != 0); }

        /// <summary>Validated links between card and the deck (engine-confirmed 1.0, exact-text 0.5).</summary>
        public double LinksTo(string card, IEnumerable<string> deck)
        {
            var d = Data;
            if (d == null) return 0;
            List<BucketData.Link> links;
            if (!d.LinksByCard.TryGetValue(card, out links)) return 0;
            var set = deck as HashSet<string> ?? new HashSet<string>(deck, StringComparer.Ordinal);
            double s = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var l in links)
            {
                string other = l.Enabler == card ? l.Payoff : l.Enabler;
                if (other == card || !set.Contains(other) || !seen.Add(other)) continue;
                s += l.Level == 1 ? 1.0 : 0.5;
            }
            return s;
        }

        /// <summary>
        /// Does this card advance this Quest? A validated link counts; otherwise the Quest's own condition clause (text before
        /// "Reward:") is matched against what the card does, by exact text: Corpses spent, exactly 2 damage, filling the
        /// board (summons), Temporary cards, Discover, shuffling into the deck, a tribe / spell school / card type played or
        /// cast, and "survive N turns" (removal, Taunt, healing/armor). A shared keyword alone is not enough.
        /// </summary>
        public bool ProgressesQuest(string questId, string cardId)
        {
            if (questId == cardId) return false;
            var d = Data;
            if (d != null && d.LinkLevel(questId, cardId) + d.LinkLevel(cardId, questId) > 0) return true;
            var q = pool.Get(questId); var c = pool.Get(cardId);
            if (q == null || c == null) return false;
            string qt = Plain(q.Text);
            int cut = qt.IndexOf("reward:", StringComparison.Ordinal);
            if (cut > 0) qt = qt.Substring(0, cut);
            string ct = Plain(c.Text);
            var f = Functions(cardId);
            if (qt.Contains("corpse")) return ct.Contains("corpse");
            if (Regex.IsMatch(qt, @"deal exactly (\d+) damage")) { var m = Regex.Match(qt, @"deal exactly (\d+) damage"); return ct.Contains("deal " + m.Groups[1].Value + " damage"); }
            if (qt.Contains("fill your board")) return (f & CardFunction.Token) != 0;
            if (qt.Contains("temporary")) return ct.Contains("temporary");
            if (qt.Contains("discover")) return ct.Contains("discover");
            if (qt.Contains("shuffle")) return ct.Contains("shuffle");
            if (qt.Contains("survive")) return (f & (CardFunction.Removal | CardFunction.Aoe | CardFunction.Taunt | CardFunction.Heal)) != 0;
            foreach (var race in new[] { "beast", "dragon", "demon", "murloc", "pirate", "naga", "elemental", "undead", "mech", "totem", "draenei" })
                if (Regex.IsMatch(qt, @"\b" + race + "s?\\b")) return c.Races.Contains(race == "mech" ? "MECHANICAL" : race.ToUpperInvariant()) || c.Races.Contains("ALL");
            foreach (var school in new[] { "fire", "frost", "nature", "arcane", "holy", "shadow", "fel" })
                if (qt.Contains(school + " spell")) return c.Type == "SPELL" && c.SpellSchool == school.ToUpperInvariant();
            if (Regex.IsMatch(qt, @"\b(cast|play) \d+ spells?\b")) return c.Type == "SPELL";
            if (Regex.IsMatch(qt, @"\b(play|summon) \d+ minions?\b")) return c.Type == "MINION";
            if (qt.Contains("taunt")) return c.Keywords.Contains("TAUNT");
            if (qt.Contains("deathrattle")) return c.Keywords.Contains("DEATHRATTLE");
            if (qt.Contains("battlecry")) return c.Keywords.Contains("BATTLECRY");
            return false;
        }

        /// <summary>Conflicts of a card with the deck: anti-synergy pairs and deck rules (*MINION*, *SPELL*, *DUPLICATE*).</summary>
        public int AntiWith(string card, IList<string> deck)
        {
            var d = Data;
            if (d == null) return 0;
            int n = deck.Count(x => x != card && d.Anti(card, x));
            string rule;
            var c = pool.Get(card);
            if (d.AntiRules.TryGetValue(card, out rule) && Breaks(rule, deck)) n++;
            if (c != null)
                foreach (var x in deck)
                    if (d.AntiRules.TryGetValue(x, out rule) && (rule == "*MINION*" && c.Type == "MINION" || rule == "*SPELL*" && c.Type == "SPELL")) { n++; break; }
            return n;
        }

        private bool Breaks(string rule, IList<string> deck)
        {
            if (rule == "*MINION*") return deck.Any(id => { var c = pool.Get(id); return c != null && c.Type == "MINION"; });
            if (rule == "*SPELL*") return deck.Any(id => { var c = pool.Get(id); return c != null && c.Type == "SPELL"; });
            if (rule == "*DUPLICATE*") return deck.GroupBy(id => id).Any(g => g.Count() > 1);
            return false;
        }

        /// <summary>A card's standalone quality proxy 0..1 (stat line for its cost, functions, rarity). A documented heuristic.</summary>
        public double Quality(string id)
        {
            var c = pool.Get(id);
            if (c == null) return 0.4;
            var f = Functions(id);
            double q = 0.45;
            int functions = 0;
            foreach (CardFunction x in Enum.GetValues(typeof(CardFunction))) if (x != CardFunction.None && (f & x) != 0) functions++;
            q += Math.Min(0.25, 0.08 * functions);
            if (c.Rarity == "LEGENDARY") q += 0.12; else if (c.Rarity == "EPIC") q += 0.06;
            return Math.Min(1.0, q);
        }

        /// <summary>Target curve share of cost buckets (1-2, 3-4, 5-6, 7+) per deck style.</summary>
        public static double[] CurveTarget(string style)
        {
            switch (style)
            {
                case "AGGRO": return new[] { 0.55, 0.35, 0.08, 0.02 };
                case "TEMPO": return new[] { 0.40, 0.40, 0.15, 0.05 };
                case "CONTROL": return new[] { 0.25, 0.35, 0.25, 0.15 };
                case "COMBO": return new[] { 0.35, 0.35, 0.20, 0.10 };
                default: return new[] { 0.32, 0.40, 0.20, 0.08 };
            }
        }

        public static int CurveBucket(int cost) { return cost <= 2 ? 0 : cost <= 4 ? 1 : cost <= 6 ? 2 : 3; }

        /// <summary>1 = the deck's curve matches its style's target, 0 = completely off.</summary>
        public double CurveFit(IList<string> deck, string style)
        {
            var target = CurveTarget(style);
            var have = new double[4];
            int n = 0;
            foreach (var id in deck) { var c = pool.Get(id); if (c == null) continue; have[CurveBucket(c.Cost)]++; n++; }
            if (n == 0) return 0;
            double diff = 0;
            for (int i = 0; i < 4; i++) diff += Math.Abs(have[i] / n - target[i]);
            return Math.Max(0, 1 - diff);
        }

        /// <summary>Synergy density: validated links between deck cards per card (capped at 1.0 = 2 links per card).</summary>
        public double SynergyDensity(IList<string> deck)
        {
            var d = Data;
            if (d == null || deck.Count == 0) return 0;
            var set = new HashSet<string>(deck, StringComparer.Ordinal);
            double s = deck.Distinct().Sum(id => LinksTo(id, set));
            return Math.Min(1.0, s / Math.Max(1, deck.Count) / 2.0);
        }

        /// <summary>The explainable power estimate of a simulated run (deck + hero power + treasures).</summary>
        public DeckPower Power(VirtualRun run)
        {
            var p = new DeckPower();
            var deck = run.Deck;
            string style = run.EffectiveStyle;
            int n = Math.Max(1, deck.Count);
            p.Quality = deck.Average(id => Quality(id));
            p.Synergy = SynergyDensity(deck);
            int keys = run.Archetype == null ? 0 : run.Archetype.KeyCards.Count(deck.Contains);
            int keyTotal = run.Archetype == null ? 0 : Math.Min(8, run.Archetype.KeyCards.Count);
            double draw = Count(deck, CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate);
            p.Consistency = Math.Min(1.0, (keyTotal == 0 ? 0.4 : 0.6 * keys / keyTotal) + 0.4 * Math.Min(1.0, draw / (n * 0.2)));
            // treasures: mean TreasureFit usability of owned treasures and the hero power (0.7 = broadly useful)
            var sources = new List<string>(run.Passives); sources.AddRange(run.Actives);
            if (run.HeroPowerId != null) sources.Add(run.HeroPowerId);
            if (sources.Count > 0 && cardText != null)
            {
                var state = AsRunState(run);
                p.Treasures = Math.Min(1.0, sources.Average(id => TreasureFit.Evaluate(id, state, pool, cardText).Usability) / 1.2);
            }
            else p.Treasures = sources.Count == 0 ? 0 : 0.5;
            p.Curve = CurveFit(deck, style);
            p.Resources = Math.Min(1.0, draw / (n * 0.22));
            double removal = Count(deck, CardFunction.Removal) + 1.5 * Count(deck, CardFunction.Aoe);
            double wantRemoval = style == "CONTROL" ? 0.25 : style == "AGGRO" ? 0.1 : 0.17;
            p.Removal = Math.Min(1.0, removal / (n * wantRemoval));
            p.WinCondition = WinConditionReliability(deck, style, run.Archetype);
            int anti = 0;
            for (int i = 0; i < deck.Count; i++) anti += AntiWith(deck[i], deck.Skip(i + 1).ToList());
            p.AntiPenalty = Math.Min(1.0, anti * 0.15);
            // more cards and more treasures = a more developed run: the size term rewards real run progress, not invented power
            double size = Math.Min(1.0, (deck.Count - 15) / 33.0);
            double baseScore = 0.16 * p.Quality + 0.16 * p.Synergy + 0.12 * p.Consistency + 0.10 * p.Treasures + 0.10 * p.Curve
                + 0.10 * p.Resources + 0.10 * p.Removal + 0.16 * p.WinCondition;
            p.Score = Math.Max(0, Math.Min(100, 100 * (0.7 * baseScore + 0.3 * size) - 10 * p.AntiPenalty));
            // confidence: share of cards whose text gave at least one function or that are plain minions; unknown treasures lower it
            int readable = deck.Count(id => { var c = pool.Get(id); return c != null && (Functions(id) != CardFunction.None || c.Type == "MINION"); });
            p.Confidence = Math.Round((double)readable / n * (cardText == null ? 0.8 : 1.0), 2);
            return p;
        }

        private double WinConditionReliability(IList<string> deck, string style, OpponentArchetype arch)
        {
            int n = Math.Max(1, deck.Count);
            switch (style)
            {
                case "AGGRO":
                    int cheap = deck.Count(id => { var c = pool.Get(id); return c != null && c.Type == "MINION" && c.Cost <= 3; });
                    return Math.Min(1.0, cheap / (n * 0.45) * 0.7 + Count(deck, CardFunction.Burn | CardFunction.Charge) / (n * 0.15) * 0.3);
                case "CONTROL":
                    return Math.Min(1.0, Count(deck, CardFunction.BigThreat) / (n * 0.12) * 0.5 + Count(deck, CardFunction.Heal | CardFunction.Taunt) / (n * 0.2) * 0.5);
                case "COMBO":
                    int keys = arch == null ? 0 : arch.KeyCards.Count(deck.Contains);
                    return Math.Min(1.0, keys / 5.0 * 0.7 + Count(deck, CardFunction.Draw | CardFunction.Tutor) / (n * 0.2) * 0.3);
                default:
                    int mid = deck.Count(id => { var c = pool.Get(id); return c != null && c.Type == "MINION" && c.Cost >= 3 && c.Cost <= 6; });
                    return Math.Min(1.0, mid / (n * 0.35) * 0.7 + Count(deck, CardFunction.Buff | CardFunction.Token) / (n * 0.15) * 0.3);
            }
        }

        public static RunState AsRunState(VirtualRun run)
        {
            var s = new RunState { Seed = run.RunSeed, HeroCardId = run.HeroCardId, HeroPowerId = run.HeroPowerId, SignatureTreasureId = run.SignatureTreasure,
                Wins = run.Wins, Losses = run.Losses, MaxHealth = run.MaxHealth, DeckRunes = run.DeckRunes };
            s.HeroClasses.AddRange(run.HeroClasses);
            s.Deck.AddRange(run.Deck);
            s.PassiveTreasures.AddRange(run.Passives);
            s.ActiveTreasures.AddRange(run.Actives);
            return s;
        }
    }
}
