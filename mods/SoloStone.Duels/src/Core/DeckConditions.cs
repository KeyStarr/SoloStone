using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One deck condition of one card: what every other card of the deck must be like for the card to work.</summary>
    public sealed class DeckCondition
    {
        public string Id;               // chef, hamuul, mug, zee, nospells, nominions, noneutrals, unique
        public string Text;             // shown in logs and on the plugin screen
        public string CardId, CardName; // the card that asks for it
        /// <summary>The engine reads the whole starting deck (the Signature Treasure and the Active Treasures are in it). False: the
        /// card looks at the cards still in the deck when it is played, so treasures only matter until they are drawn.</summary>
        public bool WholeDeck = true;
        /// <summary>No two cards of one name (reprints are the same card).</summary>
        public bool Unique;
        /// <summary>May this single card be in the deck? (The asking card itself is always allowed.)</summary>
        public Func<PoolCard, bool> Allows = c => true;

        public bool AllowsCard(PoolCard c) { return c != null && (c.Id == CardId || Allows(c)); }
    }

    /// <summary>
    /// 0.31: deck conditions that a reward can break (Start of Game cards and "if your deck ..." cards). The meaning is the
    /// engine's own (SoloStone 0.4.0 card scripts): Chef Neth'rek = every card's printed cost is 3 or less; Hamuul = every spell is
    /// Nature; Mug = the deck holds exactly one minion (Mug'Zee); Zee = no spell. They are captured before the deal from the WHOLE
    /// deck, and MatchSetup puts the Signature Treasure and the Active Treasures into that deck.
    /// A condition protects a run only while the deck MEETS it: one Mug'Zee in a mixed deck restricts nothing.
    /// </summary>
    public static class DeckConditions
    {
        public const string Chef = "JAIL_860", Hamuul = "EDR_845", MugZee = "JAIL_800";
        /// <summary>Cards that do nothing (or only their body) when their condition fails: bots use them only as a plan.</summary>
        public static readonly string[] StartCards = { Chef, Hamuul, MugZee };
        /// <summary>Broxigar leaves the deck at the Start of Game (engine FabledRules.Vanish), so it never counts for cards that look
        /// at the remaining deck.</summary>
        private const string Broxigar = "TIME_020";

        /// <summary>Data of a card that is not in the pool (treasures, Fabled companions), set by the engine layer. Null: such cards
        /// are ignored (engine-free use).</summary>
        public static Func<string, PoolCard> CardInfo;

        /// <summary>0.33: card data of a pool card, treasure or Fabled companion (null when nothing is known about it).</summary>
        public static PoolCard CardOf(CardPool pool, string id) { return Info(pool, id); }

        private static PoolCard Info(CardPool pool, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var c = pool == null ? null : pool.Get(id);
            if (c != null) return c;
            var f = CardInfo;
            if (f == null) return null;
            try { return f(id); } catch (Exception) { return null; }
        }

        /// <summary>The conditions a card asks for (Mug'Zee has two, either is enough for one of its Hero Powers).</summary>
        public static List<DeckCondition> Of(PoolCard c)
        {
            var list = new List<DeckCondition>();
            if (c == null) return list;
            Action<string, string, bool, Func<PoolCard, bool>> add = (id, text, whole, allows) =>
                list.Add(new DeckCondition { Id = id, Text = text, CardId = c.Id, CardName = c.Name, WholeDeck = whole, Allows = allows });
            switch (c.Id)
            {
                case Chef: add("chef", "only cards that cost (3) or less", true, x => x.Cost <= 3); return list;
                case Hamuul: add("hamuul", "every spell is Nature", true, x => x.Type != "SPELL" || x.SpellSchool == "NATURE"); return list;
                case MugZee:
                    add("mug", "no other minion", true, x => x.Type != "MINION");
                    add("zee", "no spell", true, x => x.Type != "SPELL");
                    return list;
            }
            string t = Plain(c.Text);
            if (t.Contains("no duplicates")) { add("unique", "no duplicates", true, x => true); list[list.Count - 1].Unique = true; }
            if (t.Contains("deck started with no spells")) add("nospells", "no spell", true, x => x.Type != "SPELL");
            if (t.Contains("if your deck has no minions")) add("nominions", "no minion", false, x => x.Type != "MINION" || x.Id == Broxigar);
            if (t.Contains("if your deck has no neutral cards")) add("noneutrals", "no neutral card", false, x => x.Class != "NEUTRAL");
            return list;
        }

        private static string Plain(string text)
        {
            var s = System.Text.RegularExpressions.Regex.Replace(text ?? "", "<[^>]+>|\\[x\\]", "").Replace('_', ' ').Replace("\n", " ").ToLowerInvariant();
            return System.Text.RegularExpressions.Regex.Replace(s, "\\s+", " ");
        }

        /// <summary>Is the condition met by these deck cards and these treasures (Signature + Actives)?</summary>
        public static bool IsMet(DeckCondition k, IEnumerable<string> deck, IEnumerable<string> treasures, CardPool pool)
        {
            var cards = (deck ?? new string[0]).Select(id => Info(pool, id)).Where(c => c != null).ToList();
            if (k.WholeDeck && treasures != null) cards.AddRange(treasures.Select(id => Info(pool, id)).Where(c => c != null));
            if (!cards.All(k.AllowsCard)) return false;
            if (k.Unique && cards.GroupBy(c => c.Name, StringComparer.Ordinal).Any(g => g.Count() > 1)) return false;
            if (k.Id == "mug" && cards.Count(c => c.Type == "MINION") != 1) return false;   // a second Mug'Zee also breaks it
            return true;
        }

        public static List<string> TreasuresOf(RunState run)
        {
            var list = new List<string>();
            if (!string.IsNullOrEmpty(run.SignatureTreasureId)) list.Add(run.SignatureTreasureId);
            list.AddRange(run.ActiveTreasures);
            return list;
        }

        /// <summary>Every condition the run's deck meets now (one per condition id): what rewards must not break.</summary>
        public static List<DeckCondition> Met(RunState run, CardPool pool)
        {
            var met = new List<DeckCondition>();
            if (run == null) return met;
            var treasures = TreasuresOf(run);
            foreach (var id in run.Deck.Distinct())
                foreach (var k in Of(Info(pool, id)))
                    if (!met.Any(m => m.Id == k.Id) && IsMet(k, run.Deck, treasures, pool)) met.Add(k);
            return met;
        }

        /// <summary>Conditions in the deck that are NOT met, with the cards that break them (run log).</summary>
        public static List<string> Unmet(RunState run, CardPool pool)
        {
            var lines = new List<string>();
            if (run == null) return lines;
            var treasures = TreasuresOf(run);
            foreach (var id in run.Deck.Distinct())
            {
                var all = Of(Info(pool, id));
                if (all.Count == 0 || all.Any(k => IsMet(k, run.Deck, treasures, pool))) continue;
                foreach (var k in all)
                {
                    var src = k.WholeDeck ? run.Deck.Concat(treasures) : run.Deck;
                    var bad = src.Select(x => Info(pool, x)).Where(c => c != null && !k.AllowsCard(c)).Select(c => c.Name).Distinct().ToList();
                    lines.Add("deck condition not met: " + k.CardName + " (" + k.Text + ")" + (bad.Count > 0 ? ": " + string.Join(", ", bad.Take(5).ToArray()) + (bad.Count > 5 ? " and " + (bad.Count - 5) + " more" : "") : ""));
                }
            }
            return lines;
        }

        /// <summary>0.33.1: false for a card that asks for a deck condition (no duplicates, no neutral cards, Chef ...) which the deck with this
        /// card does not meet: it would do nothing. Cards without a condition are always true.</summary>
        public static bool CanWork(RunState run, PoolCard c, CardPool pool)
        {
            var ks = Of(c);
            if (ks.Count == 0) return true;
            var deck = run.Deck.Concat(new[] { c.Id }).ToList(); var treasures = TreasuresOf(run);
            return ks.Any(k => IsMet(k, deck, treasures, pool));
        }

        /// <summary>May this one card join the deck without breaking a met condition? Unknown cards are refused (fail closed).</summary>
        public static bool Allows(IList<DeckCondition> met, RunState run, PoolCard c, CardPool pool)
        {
            if (met == null || met.Count == 0) return true;
            return c != null && Broken(met, run, new[] { c.Id }, pool).Count == 0;
        }

        /// <summary>Conditions (of the met ones) that adding these cards to the deck would break.</summary>
        public static List<DeckCondition> Broken(IList<DeckCondition> met, RunState run, ICollection<string> added, CardPool pool)
        {
            if (met == null || met.Count == 0 || added == null || added.Count == 0) return new List<DeckCondition>();
            var deck = run.Deck.Concat(added).ToList();
            var treasures = TreasuresOf(run);
            bool unknown = CardInfo != null && added.Any(id => Info(pool, id) == null);
            return met.Where(k => unknown || !IsMet(k, deck, treasures, pool)).ToList();
        }

        /// <summary>Conditions that taking this Active Treasure would break (Quel'Delar's two parts are forged first).</summary>
        public static List<DeckCondition> BrokenByActive(IList<DeckCondition> met, RunState run, string treasureId, CardPool pool)
        {
            if (met == null || met.Count == 0) return new List<DeckCondition>();
            var actives = new List<string>(run.ActiveTreasures) { treasureId };
            QuelDelar.Assemble(actives);
            if (!string.IsNullOrEmpty(run.SignatureTreasureId)) actives.Add(run.SignatureTreasureId);
            bool unknown = CardInfo != null && Info(pool, treasureId) == null;
            return met.Where(k => k.WholeDeck && (unknown || !IsMet(k, run.Deck, actives, pool))).ToList();
        }

        public static string Describe(IEnumerable<DeckCondition> list)
        {
            return string.Join(", ", list.Select(k => k.CardName + " (" + k.Text + ")").ToArray());
        }

        // ---- deck plans of virtual opponents ------------------------------------------------------------------------------

        /// <summary>How a bot builds around (or without) the Start of Game cards: conditions its deck must meet, cards it must not use.</summary>
        public sealed class Plan
        {
            public readonly List<DeckCondition> Conditions = new List<DeckCondition>();
            public readonly HashSet<string> Avoid = new HashSet<string>(StringComparer.Ordinal);
            public bool Allows(PoolCard c) { return c != null && !Avoid.Contains(c.Id) && Conditions.All(k => k.AllowsCard(c)); }
            public bool AllowsTreasure(string id, CardPool pool)
            {
                var c = Info(pool, id);
                return c == null ? Conditions.All(k => !k.WholeDeck) || CardInfo == null : Conditions.All(k => !k.WholeDeck || k.AllowsCard(c));
            }
        }

        /// <summary>The plan for an archetype's key cards: a Start of Game card stays only when the other key cards can live with one
        /// of its conditions (at most a quarter of them give way and three keys remain); otherwise the card is left out. Start of
        /// Game cards that are not key cards are never fillers.</summary>
        public static Plan PlanFor(IList<string> keys, CardPool pool)
        {
            var plan = new Plan();
            foreach (var start in StartCards)
            {
                var card = pool.Get(start);
                if (card == null || !keys.Contains(start)) { plan.Avoid.Add(start); continue; }
                var others = keys.Where(k => k != start && pool.Get(k) != null).Select(pool.Get).ToList();
                DeckCondition best = null; int bestLost = int.MaxValue;
                foreach (var k in Of(card))
                {
                    int lost = others.Count(c => !k.AllowsCard(c));
                    if (lost < bestLost) { best = k; bestLost = lost; }
                }
                if (best != null && bestLost * 4 <= others.Count && keys.Count - bestLost >= 3) plan.Conditions.Add(best);
                else plan.Avoid.Add(start);
            }
            return plan;
        }
    }
}
