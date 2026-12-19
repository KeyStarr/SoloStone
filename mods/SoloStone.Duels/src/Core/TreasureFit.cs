using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One treasure's fit for a run: what it needs, how many of the run's cards provide it, a usability value.</summary>
    public sealed class TreasureFitResult
    {
        public string Id, Requirement = "", Explain = "";
        public int Support;          // deck cards (+ hero power / treasures counted 2) that enable the requirement
        public double Usability;     // 0 = dead for this run, 0.7 = broadly useful, up to 1.5 = strong synergy
        /// <summary>0.26: the deck cards and sources counted for the weakest requirement (diagnostics).</summary>
        public readonly List<string> Supporters = new List<string>();
        public bool Dead { get { return Usability <= 0; } }
    }

    /// <summary>
    /// 0.23.1: deck-aware Passive/Active Treasure offers. The pools and effects are unchanged; only WHICH three of a pool are
    /// offered depends on the run. A treasure's requirement is read from its own text (spell school, tribe, keyword, card type,
    /// Corpses ...); the run's support = deck cards that provide it, plus 2 for the Hero Power / Signature / owned treasures
    /// whose text provides it (e.g. Connections adds minions; Roguish Maneuvers equips weapons). Heuristic usability:
    /// no requirement 0.7 (broadly useful); requirement with no support 0 (dead: not offered while 3 usable ones exist);
    /// otherwise 0.3 + 0.2 per supporting card (max 1.5).
    /// </summary>
    public static class TreasureFit
    {
        private static readonly Regex Condition = new Regex(@"\b(after|whenever|if|your|the first|every third|for each|while)\b[^,.;]*", RegexOptions.Compiled);
        private static readonly Regex SchoolDamage = new Regex(@"\b(fire|frost|nature|arcane|holy|shadow|fel) spell damage", RegexOptions.Compiled);
        private static readonly Regex Tags = new Regex("<[^>]+>|\\[x\\]|\\$", RegexOptions.Compiled);

        private sealed class Req
        {
            public string Name; public string[] Phrases; public Func<PoolCard, bool> Card; public string[] SourceText;
        }

        private static readonly Req[] Reqs =
        {
            School("fel"), School("nature"), School("fire"), School("frost"), School("arcane"), School("holy"), School("shadow"),
            Tribe("dragon"), Tribe("beast"), Tribe("demon"), Tribe("murloc"), Tribe("pirate"), Tribe("naga"), Tribe("elemental"), Tribe("totem"), Tribe("undead"),
            new Req { Name = "mech", Phrases = new[] { " mech" }, Card = c => c.Races.Contains("MECHANICAL"), SourceText = new[] { "mech" } },
            Kw("battlecry", "BATTLECRY"), Kw("deathrattle", "DEATHRATTLE"), Kw("divine shield", "DIVINE_SHIELD"), Kw("taunt", "TAUNT"), Kw("rush", "RUSH"),
            Kw("discover", "DISCOVER"), Kw("combo", "COMBO"), Kw("overload", "OVERLOAD"), Kw("secret", "SECRET"),
            new Req { Name = "freeze", Phrases = new[] { "freeze", "frozen" }, Card = c => c.Keywords.Contains("FREEZE") || (c.Text ?? "").ToLowerInvariant().Contains("freeze"), SourceText = new[] { "freeze" } },
            new Req { Name = "legendary", Phrases = new[] { "legendary minion" }, Card = c => c.IsLegendary && c.Type == "MINION", SourceText = new[] { "legendary" } },
            new Req { Name = "weapon", Phrases = new[] { "weapon" }, Card = c => c.Type == "WEAPON", SourceText = new[] { "equip", "weapon" } },
            new Req { Name = "corpse", Phrases = new[] { "corpse" }, Card = c => (c.Text ?? "").ToLowerInvariant().Contains("corpse") || c.Class == "DEATHKNIGHT", SourceText = new[] { "corpse" } },
            new Req { Name = "dredge", Phrases = new[] { "dredge" }, Card = c => (c.Text ?? "").ToLowerInvariant().Contains("dredge"), SourceText = new[] { "dredge" } },
            new Req { Name = "colossal", Phrases = new[] { "colossal" }, Card = c => (c.Text ?? "").Contains("Colossal"), SourceText = new string[0] },
            new Req { Name = "neutral minion", Phrases = new[] { "neutral minion" }, Card = c => c.Class == "NEUTRAL" && c.Type == "MINION", SourceText = new string[0] },
            new Req { Name = "spell", Phrases = new[] { "spell" }, Card = c => c.Type == "SPELL", SourceText = new[] { "spell" } },
        };

        private static Req School(string s)
        {
            string up = s.ToUpperInvariant();
            return new Req { Name = s + " spell", Phrases = new[] { s + " spell" }, Card = c => c.Type == "SPELL" && c.SpellSchool == up, SourceText = new[] { s + " spell" } };
        }

        private static Req Tribe(string t)
        {
            string up = t.ToUpperInvariant();
            return new Req { Name = t, Phrases = new[] { " " + t }, Card = c => c.Races.Contains(up) || c.Races.Contains("ALL"), SourceText = new[] { t } };
        }

        private static Req Kw(string phrase, string kw)
        {
            // a keyword is a requirement only as a kind of card ("Battlecry card", "Taunt minions", "the first Discover"), not as an
            // effect ("has Rush", "give it Poisonous")
            return new Req { Name = phrase, Phrases = new[] { phrase + " card", phrase + " minion", "first " + phrase, "your " + phrase }, Card = c => c.Keywords.Contains(kw), SourceText = new[] { phrase } };
        }

        public static string Plain(string text) { return Tags.Replace(text ?? "", "").Replace('_', ' ').Replace("\n", " ").ToLowerInvariant(); }

        /// <summary>Fit of one treasure for a run. cardText: text of a non-pool card (treasures, Hero Power).</summary>
        public static TreasureFitResult Evaluate(string treasureId, RunState run, CardPool pool, Func<string, string> cardText)
        {
            var r = new TreasureFitResult { Id = treasureId };
            string full = Plain(cardText == null ? "" : cardText(treasureId));
            // requirements come from CONDITION clauses ("after you cast a fel spell", "whenever ...", "your battlecry cards",
            // "the first dragon ..."), "<school> spell damage" and "a spell you've cast"; an effect word is not a requirement
            // (Pure Cold freezes: it does not need Freeze)
            string text = string.Join(" | ", Condition.Matches(full).Cast<Match>().Select(m => " " + m.Value).ToArray());
            var sd = SchoolDamage.Match(full); if (sd.Success) text += " | " + sd.Groups[1].Value + " spell";
            if (full.Contains("spell you've cast") || full.Contains("spells you've cast")) text += " | spell";
            var matched = Reqs.Where(q => q.Phrases.Any(ph => text.Contains(ph))).ToList();
            if (matched.Any(q => q.Name.EndsWith(" spell") && q.Name != "spell")) matched.RemoveAll(q => q.Name == "spell");
            if (full.Contains("spell damage +") && !sd.Success) matched.RemoveAll(q => q.Name == "spell");   // plain Spell Damage +N is broad
            if (matched.Count == 0) { r.Usability = 0.7; r.Explain = "no requirement (broadly useful)"; return r; }
            var deck = run.Deck.Select(pool.Get).Where(c => c != null).ToList();
            var sources = new List<string> { run.HeroPowerId, run.SignatureTreasureId };
            sources.AddRange(run.PassiveTreasures); sources.AddRange(run.ActiveTreasures);
            var sourceTexts = sources.Where(s => !string.IsNullOrEmpty(s) && s != treasureId).Select(s => Plain(cardText == null ? "" : cardText(s))).ToList();
            int worst = int.MaxValue; string worstName = null; List<string> worstIds = null;
            var srcIds = sources.Where(s => !string.IsNullOrEmpty(s) && s != treasureId).ToList();
            foreach (var q in matched)
            {
                var ids = deck.Where(q.Card).Select(c => c.Id).ToList();
                var srcHits = srcIds.Where(s => q.SourceText.Any(Plain(cardText == null ? "" : cardText(s)).Contains)).ToList();
                int n = ids.Count + 2 * srcHits.Count;
                if (n < worst) { worst = n; worstName = q.Name; worstIds = ids.Concat(srcHits).ToList(); }
            }
            if (worstIds != null) r.Supporters.AddRange(worstIds);
            r.Requirement = string.Join("+", matched.Select(q => q.Name).ToArray());
            r.Support = worst;
            r.Usability = worst <= 0 ? 0 : Math.Min(1.5, 0.3 + 0.2 * worst);
            r.Explain = "needs " + r.Requirement + "; weakest: " + worstName + " x" + worst + " in the run";
            return r;
        }
    }
}
