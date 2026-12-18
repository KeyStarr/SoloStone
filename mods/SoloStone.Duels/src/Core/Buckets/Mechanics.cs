using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>Buckets 2.2: one mechanic. Bit = its place in the 64-bit masks of CardMechanics.</summary>
    public sealed class Mechanic
    {
        public string Id, Name;
        public int Bit;
        /// <summary>The mechanic is in the package's graph (41 of them); the others only serve profile minimums.</summary>
        public bool InGraph = true;
        /// <summary>A plan of its own (Plague, Magnetic ...), not a role every deck has (draw, removal, Battlecry ...).</summary>
        public bool Package = true;
        /// <summary>A card that only PAYS this mechanic off does nothing without an enabler.</summary>
        public bool PayoffNeedsEnabler;
        /// <summary>The Hybrid Bucket archetype (title, Hero Power signals) closest to it; null: none.</summary>
        public string Archetype;
        public Func<PoolCard, string, bool> Enables, Pays;
        public ulong Mask { get { return 1UL << Bit; } }
    }

    /// <summary>What one card does in terms of mechanics (bit masks: enabler and payoff).</summary>
    public struct CardMechanics
    {
        public ulong En, Pay;
        public ulong All { get { return En | Pay; } }
    }

    /// <summary>One edge of the mechanic graph (a design prior of the package, never a win rate).</summary>
    public sealed class MechanicEdge { public string A, B, Condition; public double Prior; }

    /// <summary>
    /// Buckets 2.2: the mechanic vocabulary (the 41 mechanics of the package's graph plus a few that only profile minimums need), read
    /// from engine facts (tribe, keyword, spell school, cost, Attack, engine mechanics) and the card's exact text. "Excavate a
    /// treasure" enables Excavate, "If you've Excavated twice" only pays it off; a card that merely names a keyword is neither.
    /// data\buckets\mechanic-overrides.tsv holds the card-specific exceptions, data\buckets\mechanic-graph.json the graph.
    /// </summary>
    public static class Mechanics
    {
        public static readonly List<Mechanic> All = new List<Mechanic>();
        private static readonly Dictionary<string, Mechanic> byId = new Dictionary<string, Mechanic>(StringComparer.Ordinal);
        private static readonly Regex Markup = new Regex(@"<[^>]+>|\[x\]|[$#@&]", RegexOptions.Compiled);
        private static readonly Regex Space = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Dictionary<string, Regex> regexes = new Dictionary<string, Regex>(StringComparer.Ordinal);

        public static Mechanic Get(string id) { Mechanic m; return id != null && byId.TryGetValue(id, out m) ? m : null; }
        public static ulong Mask(string id) { var m = Get(id); return m == null ? 0 : m.Mask; }

        public static string Plain(string text) { return Space.Replace(Markup.Replace(text ?? "", "").Replace('_', ' ').Replace("\\n", " ").Replace('\n', ' '), " ").Trim().ToLowerInvariant(); }

        private static bool Is(string text, string pattern)
        {
            Regex r;
            lock (regexes) { if (!regexes.TryGetValue(pattern, out r)) regexes[pattern] = r = new Regex(pattern, RegexOptions.Compiled); }
            return r.IsMatch(text);
        }

        private static void Add(string id, string name, Func<PoolCard, string, bool> enables, Func<PoolCard, string, bool> pays, bool package = true, bool needs = false, string archetype = null, bool graph = true)
        {
            var m = new Mechanic { Id = id, Name = name, Bit = All.Count, Enables = enables, Pays = pays, Package = package, PayoffNeedsEnabler = needs, Archetype = archetype, InGraph = graph };
            All.Add(m); byId[id] = m;
        }

        private static bool Race(PoolCard c, string race) { return c.Type == "MINION" && c.Races.Contains(race); }
        private static bool Spell(PoolCard c, string school) { return c.Type == "SPELL" && c.SpellSchool == school; }
        private static bool Kw(PoolCard c, string k) { return c.Keywords.Contains(k); }

        static Mechanics()
        {
            Func<PoolCard, string, bool> no = (c, t) => false;
            Add("undead", "Undead", (c, t) => Race(c, "UNDEAD"), (c, t) => Is(t, @"\bundead\b"), true, false, "undead");
            Add("deathrattle", "Deathrattle", (c, t) => Kw(c, "DEATHRATTLE"), (c, t) => Is(t, @"(trigger|give|gain|copy)\w*[^.]{0,40}\bdeathrattle|\bdeathrattles? (minion|card|trigger)|\byour deathrattles?\b|with deathrattle"), true, false, "deathrattle");
            Add("corpse_gain", "Corpses", (c, t) => Is(t, @"\b(gain|leave|get)\w*\b[^.]{0,30}\bcorpses?\b|\bextra corpse"), no, true, false, "corpse");
            Add("corpse_spend", "Corpse spending", (c, t) => c.Mechanics.Contains("corpse_spend") || Is(t, @"\bspend\b[^.]{0,40}\bcorpses?\b"), no, true, false, "corpse");
            Add("resurrection", "Resurrection", (c, t) => c.Type == "MINION" && (c.Cost >= 5 || (Kw(c, "DEATHRATTLE") && c.Cost >= 3)), (c, t) => Is(t, @"\b(resurrect|resummon)|\bsummon\b[^.]{0,60}\bthat died\b|\bminions? that died this game\. (re)?summon"), true, true);
            Add("plague", "Plagues", (c, t) => Is(t, @"\bshuffle\b[^.]{0,40}\bplagues?\b"), (c, t) => Is(t, @"\bplagues?\b") && !Is(t, @"plaguespreader"), true, true, "plague");
            Add("excavate", "Excavate", (c, t) => Is(t, @"\bexcavate a\b"), (c, t) => Is(t, @"\bexcavated\b|\bexcavate to\b|\btime you excavate\b|\bafter you excavate\b|\byour excavate\b"), true, true, "excavate");
            Add("highlander", "No duplicates", no, (c, t) => Is(t, @"\bno duplicates\b"), true);
            Add("battlecry", "Battlecry", (c, t) => Kw(c, "BATTLECRY"), (c, t) => Is(t, @"\b(your|repeat|trigger)\w*\b[^.:]{0,40}\bbattlecr(y|ies)\b|\bbattlecr(y|ies)\b (minion|card|trigger|cost)"), false, false, "battlecry");
            Add("magnetic", "Magnetic", (c, t) => Is(t, @"(^|[.,] |rush |taunt )magnetic\b"), (c, t) => Is(t, @"\bmagnetiz|\bmagnetic (minion|mech|card|upgrade)|\b(attach|magnetic)\b[^.]{0,20}\bmech"), true, false, "magnetic");
            Add("mech", "Mechs", (c, t) => Race(c, "MECHANICAL"), (c, t) => Is(t, @"\bmechs?\b"), true, false, "mech");
            Add("forge", "Forge", (c, t) => Is(t, @"\bforge:"), (c, t) => Is(t, @"\bforged\b|\bforge (a|your|all|cards)\b|\byou forge\b"), true, true, "forge");
            Add("armor_gain", "Armor", (c, t) => Is(t, @"\bgain(s|ed)?\b[^.]{0,24}\barmor\b"), (c, t) => Is(t, @"\byour armor\b|equal to [^.]{0,20}armor|\bif [^.]{0,30}\barmor\b|\b(lose|spend)\b[^.]{0,20}\barmor\b|\byou gain armor\b|\bgained? armor\b"), true, false, "armor");
            Add("odyn", "Odyn", no, (c, t) => c.Id == "TTN_811", true, true, "armor");
            Add("spell_damage", "Spell Damage", (c, t) => Kw(c, "SPELLPOWER") || Is(t, @"\bspell damage \+|\+\d+ spell damage"), (c, t) => c.Type == "SPELL" && Is(t, @"\bdeal(s)? \d+ damage\b"), true, false, "spelldamage");
            Add("rainbow_spells", "Spell schools", (c, t) => c.Type == "SPELL" && c.SpellSchool.Length > 0, (c, t) => Is(t, @"\bspell schools?\b|\bdifferent schools?\b|\bspells? of (a|each) (different )?school"), true, true);
            Add("nature_spells", "Nature spells", (c, t) => Spell(c, "NATURE"), (c, t) => Is(t, @"\bnature spells?\b|\beach spell in your deck is nature\b"), true, false, "nature");
            Add("overload", "Overload", (c, t) => Kw(c, "OVERLOAD"), (c, t) => Is(t, @"\boverloaded\b|\bunlock\b|\bmana crystals? you('ve)? overload|\byou overload\b|\boverload card"), true, false, "overload");
            Add("elemental_streak", "Elementals", (c, t) => Race(c, "ELEMENTAL"), (c, t) => Is(t, @"\belementals?\b"), true, false, "elemental");
            Add("dragon", "Dragons", (c, t) => Race(c, "DRAGON"), (c, t) => Is(t, @"\bdragons?\b"), true, false, "dragon");
            Add("control", "Control", (c, t) => Is(t, @"\b(destroy|deal|freeze|return)\w*\b[^.]{0,40}\ball (other |enemy )?(minions|enemies|characters)\b|\bto all (other |enemy )?(minions|enemies)\b|\bdestroy all\b"), no, false);
            Add("draw", "Draw", (c, t) => Is(t, @"\bdraws? (a|an|\d|two|three|your|cards?|until|all|both)\b"), (c, t) => Is(t, @"\b(whenever|after|when|each time) you draw\b|\bcards? (you('ve)? )?drawn\b"), false, false, "draw");
            Add("removal", "Removal", (c, t) => Is(t, @"\bdeal \d+ damage to (a|an enemy|the) (minion|enemy minion)|\bdestroy (a|an|an enemy)\b[^.]{0,20}\bminion|\btransform an? (enemy )?minion|\bdeal \d+ damage( to a minion)?\.|\bsilence (a|an enemy) minion"), no, false);
            Add("quickdraw", "Quickdraw", (c, t) => Is(t, @"\bquickdraw( or combo)?:|\band quickdraw\b"), (c, t) => Is(t, @"\bquickdraw card|\byour [^.]*quickdraw"), true, false, "quickdraw");
            Add("outcast", "Outcast", (c, t) => Is(t, @"\boutcast( and \w+)?:"), (c, t) => Is(t, @"\boutcast card"), true, false, "outcast");
            Add("hand_discard", "Discard", (c, t) => Is(t, @"\bdiscard (a|an|\d|two|three|your|all|the|this)\b"), (c, t) => Is(t, @"\b(is|are|was|were|be|you) discard(ed)?\b|\bdiscarded\b|\bwhen(ever)?\b[^.]{0,20}\bdiscard"), true, true, "discard");
            Add("fel", "Fel", (c, t) => Spell(c, "FEL"), (c, t) => Is(t, @"\bfel spells?\b"), true, false, "fel");
            Add("sludge", "Barrels of Sludge", (c, t) => Is(t, @"\bbarrels? of sludge\b"), (c, t) => c.Id == "WW_091" || Is(t, @"\bsludge\b") && !Is(t, @"\b(get|put|add)\b[^.]{0,30}\bbarrels? of sludge\b"), true, true, "sludge");
            Add("prepare", "Prepare", (c, t) => c.Mechanics.Contains("prepare"), (c, t) => Is(t, @"\bprepared\b"), true);
            Add("herald", "Herald", (c, t) => Is(t, @"\bherald \{0\}|\bherald\b[^.]{0,6}\.") && !Is(t, @"^\[?x?\]?herald twice"), (c, t) => Is(t, @"\bherald (twice )?to (improve|upgrade)\b|\bheralded\b"), true, true, "herald");
            Add("reborn", "Reborn", (c, t) => Kw(c, "REBORN"), (c, t) => Is(t, @"\breborn\b") && !Kw(c, "REBORN"), true, false, "reborn");
            Add("token_board", "Wide board", (c, t) => Is(t, @"\bsummon (two|three|four|five|six|seven|\d)\b|\bfill your board\b"), (c, t) => Is(t, @"\b(give|gives) (all )?(your|friendly) (other )?minions\b|\byour (other )?minions have\b|\bfor each (other )?friendly minion\b"), true, false, "summon");
            Add("hero_power", "Hero Power", no, (c, t) => Is(t, @"\bhero power\b"), true, false, "heropower");
            Add("imbue", "Imbue", (c, t) => c.Mechanics.Contains("imbue"), (c, t) => Is(t, @"\bimbued\b"), true, true, "imbue");
            Add("big_minion", "Big minions", (c, t) => c.Type == "MINION" && c.Cost >= 7, (c, t) => Is(t, @"\bthat costs? \((5|6|7|8|9|10)\) or more\b|\bhighest-cost\b|\b(summon|recruit)\b[^.]{0,40}\bfrom your (hand|deck)\b"), true);
            Add("beast_attack_quest", "Food Chain", (c, t) => Race(c, "BEAST") && (c.Attack == 1 || c.Attack == 3 || c.Attack == 5 || c.Attack == 7), (c, t) => c.Id == "TLC_830", true, true, "beast");
            Add("weapon_attacks", "Weapons", (c, t) => c.Type == "WEAPON" || Is(t, @"\bequip an?\b|\byour hero \+\d|\bgive your hero\b[^.]{0,12}\battack\b"), (c, t) => Is(t, @"\byour hero attacks\b|\byour weapon\b|\bhero has attacked\b|\battacked with\b"), true, false, "weapon");
            Add("discover", "Discover", (c, t) => c.Mechanics.Contains("discover"), (c, t) => Is(t, @"\b(whenever|after) you discover\b|\byou('ve)? discovered\b"), false, false, "discover");
            Add("titan", "Titans", (c, t) => Is(t, @"^titan\b"), (c, t) => Is(t, @"\btitans?\b") && !Is(t, @"^titan\b"), true);
            Add("choose_one", "Choose One", (c, t) => c.Mechanics.Contains("chooseone") || Kw(c, "CHOOSE_ONE"), (c, t) => Is(t, @"\bchoose one (card|effect|minion|spell)s?\b|\bboth (effects|options)\b"), true, false, "choose");
            Add("start_of_game", "Start of Game", no, (c, t) => Is(t, @"\bstart of game\b"), false);
            // ---- mechanics outside the graph: profile minimums and tribes
            Add("beast", "Beasts", (c, t) => Race(c, "BEAST"), (c, t) => Is(t, @"\bbeasts?\b"), true, false, "beast", false);
            Add("demon", "Demons", (c, t) => Race(c, "DEMON"), (c, t) => Is(t, @"\bdemons?\b"), true, false, "demon", false);
            Add("naga", "Naga", (c, t) => Race(c, "NAGA"), (c, t) => Is(t, @"\bnagas?\b"), true, false, "naga", false);
            Add("murloc", "Murlocs", (c, t) => Race(c, "MURLOC"), (c, t) => Is(t, @"\bmurlocs?\b"), true, false, "murloc", false);
            Add("totem", "Totems", (c, t) => Race(c, "TOTEM"), (c, t) => Is(t, @"\btotems?\b"), true, false, "totem", false);
            Add("pirate", "Pirates", (c, t) => Race(c, "PIRATE"), (c, t) => Is(t, @"\bpirates?\b"), true, false, "pirate", false);
            Add("secret", "Secrets", (c, t) => Kw(c, "SECRET"), (c, t) => Is(t, @"\bsecrets?\b") && !Kw(c, "SECRET"), true, false, "secret", false);
            Add("concoction", "Concoctions", (c, t) => Is(t, @"\b(add|get|discover)\b[^.]{0,30}\bconcoctions?\b"), (c, t) => Is(t, @"\bconcoctions? (you|cost)|\bnext concoction\b|\bwhenever you play a concoction"), true, true, "concoction", false);
            Add("coin", "Coins", (c, t) => Is(t, @"\b(get|add|gain|transform into)\b[^.]{0,30}\bcoins?\b") && !Is(t, @"^[^.]*opponent[^.]*coin[^.]*\.?$"), (c, t) => Is(t, @"\b(for each|play(ed)? a|whenever you play a|your) coins?\b|\bcoins? you"), true, false, null, false);
            Add("end_turn", "End of turn", (c, t) => Is(t, @"\bat the end of your turn\b"), (c, t) => Is(t, @"\bend of (your )?turn effects?\b"), true, false, null, false);
            Add("spell", "Spells", (c, t) => c.Type == "SPELL", (c, t) => Is(t, @"\b(whenever|after) you cast a spell\b|\bspells? you('ve)? cast\b|\bspells? cost\b"), false, false, "spells", false);
            Add("minion", "Minions", (c, t) => c.Type == "MINION", no, false, false, null, false);
            Add("cheap_spell", "Cheap spells", (c, t) => c.Type == "SPELL" && c.Cost <= 3, no, false, false, null, false);
            Add("damage_spell", "Damage spells", (c, t) => c.Type == "SPELL" && Is(t, @"\bdeals? \d+ damage\b"), no, false, false, "burn", false);
            Add("corpse_source", "Corpse sources", (c, t) => Is(t, @"\b(gain|leave|get)\w*\b[^.]{0,30}\bcorpses?\b") || c.Type == "MINION" && (Kw(c, "REBORN") || Is(t, @"\bsummon\b")) || c.Type != "MINION" && Is(t, @"\bsummon (a|an|two|three|four|five|six|\d)\b"), no, false, false, null, false);
            Add("rewind", "Rewind", (c, t) => c.Mechanics.Contains("rewind"), no, true, false, null, false);
            Add("handbuff", "Hand buffs", (c, t) => Is(t, @"\bminions? in your hand \+|\bin your hand \+\d|\bgive\b[^.]{0,40}\bin your hand\b[^.]{0,6}\+"), no, true, false, "handbuff", false);
            // 0.35.1: Leylines (Cataclysm Mage), appended last so the bits of every earlier mechanic stay the same. The three Leyline
            // SPELLS never say "Leyline" in their own text (Leyline Nexus, Bursting Leyline, Crystallized Leyline): a spell is a Leyline by
            // its card name; generators say "get ... Leyline(s)"; payoffs change "your Leylines" (cost, extra triggers, stronger effects,
            // upgrades). Enablers = Leyline spells + generators; payoffs need a Leyline. Kept apart from generic Arcane/spell synergy.
            Add("leyline", "Leylines", (c, t) => (c.Type == "SPELL" && Regex.IsMatch(c.Name ?? "", @"(^|\s)Leyline(\s|$)")) || Is(t, @"\bget\b[^.]{0,20}\bleylines?\b"),
                (c, t) => Is(t, @"\byour leylines\b|\bupgrade for your leylines\b"), true, true, null);
        }

        public static CardMechanics Of(PoolCard c, MechanicOverrides o)
        {
            var r = new CardMechanics();
            if (c == null) return r;
            string t = Plain(c.Text);
            foreach (var m in All)
            {
                bool en = m.Enables(c, t), pay = m.Pays(c, t);
                if (en) r.En |= m.Mask;
                // a pure tribe/keyword card whose text does not mention the mechanic again is an enabler, not a payoff
                if (pay) r.Pay |= m.Mask;
            }
            if (o != null) o.Apply(c.Id, ref r);
            return r;
        }

        public static IEnumerable<Mechanic> In(ulong mask) { for (int b = 0; mask != 0; b++, mask >>= 1) if ((mask & 1) != 0) yield return All[b]; }
        public static List<string> Names(ulong mask) { return In(mask).Select(m => m.Id).ToList(); }
    }

    /// <summary>Card-specific exceptions (data\buckets\mechanic-overrides.tsv): id, + enables, + pays, - mechanics, note.</summary>
    public sealed class MechanicOverrides
    {
        private sealed class Row { public ulong En, Pay, Remove; public string Note; }
        private readonly Dictionary<string, Row> rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        public readonly List<string> Problems = new List<string>();
        public int Count { get { return rows.Count; } }
        public bool Has(string id) { return rows.ContainsKey(id); }

        public static MechanicOverrides Parse(string tsv)
        {
            var o = new MechanicOverrides();
            foreach (var raw in (tsv ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#' || line.StartsWith("cardId\t")) continue;
                var c = line.Split('\t');
                Func<int, ulong> mask = i =>
                {
                    ulong v = 0;
                    if (i < c.Length) foreach (var x in c[i].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)) { var m = Mechanics.Get(x); if (m == null) o.Problems.Add(c[0] + ": unknown mechanic " + x); else v |= m.Mask; }
                    return v;
                };
                o.rows[c[0].Trim()] = new Row { En = mask(1), Pay = mask(2), Remove = mask(3), Note = c.Length > 4 ? c[4] : "" };
            }
            return o;
        }

        public void Apply(string id, ref CardMechanics m)
        {
            Row r; if (!rows.TryGetValue(id, out r)) return;
            m.En = (m.En & ~r.Remove) | r.En; m.Pay = (m.Pay & ~r.Remove) | r.Pay;
        }
    }

    /// <summary>The mechanic graph (data\buckets\mechanic-graph.json; the package's 22 edges with their conditions).</summary>
    public sealed class MechanicGraph
    {
        public readonly List<MechanicEdge> Edges = new List<MechanicEdge>();
        public readonly List<string> Problems = new List<string>();

        public static MechanicGraph Parse(string json)
        {
            var g = new MechanicGraph();
            if (string.IsNullOrEmpty(json)) return g;
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            object list;
            if (root == null || !root.TryGetValue("edges", out list)) return g;
            foreach (var x in (list as List<object>) ?? new List<object>())
            {
                var o = x as Dictionary<string, object>; if (o == null) continue;
                var e = new MechanicEdge { A = Convert.ToString(o["a"]), B = Convert.ToString(o["b"]), Prior = Convert.ToDouble(o["prior"], System.Globalization.CultureInfo.InvariantCulture),
                    Condition = o.ContainsKey("condition") && o["condition"] != null ? Convert.ToString(o["condition"]) : null };
                if (Mechanics.Get(e.A) == null || Mechanics.Get(e.B) == null) { g.Problems.Add("unknown mechanic in edge " + e.A + " - " + e.B); continue; }
                g.Edges.Add(e);
            }
            return g;
        }
    }

    /// <summary>Canonical ids of the package's constraints; the misspelled id of older drafts is read, never written.</summary>
    public static class ConstraintIds
    {
        public static string Canonical(string id)
        {
            return id == "hamuuul_nature" ? "hamuul_nature" : id;
        }
    }
}
