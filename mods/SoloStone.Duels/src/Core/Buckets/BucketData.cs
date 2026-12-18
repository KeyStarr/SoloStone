using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>One archetype of data\buckets\archetypes.json.</summary>
    public sealed class ArchetypeDef
    {
        public string Id, Name, Label;
        public Dictionary<string, string> ClassLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> Keywords = new List<string>(), Races = new List<string>(), Schools = new List<string>(), Types = new List<string>();
        public List<string> Text = new List<string>(), PayoffText = new List<string>(), Support = new List<string>();
        public Dictionary<string, double> Signals = new Dictionary<string, double>(StringComparer.Ordinal);
        public double Weight = 1.0;
        /// <summary>A keyword trait (Taunt, Battlecry ...) rather than a strategy: a bucket only when the run already leans on it.</summary>
        public bool Generic;
        /// <summary>Minions costing this much or less enable the archetype (-1: off).</summary>
        public int MinionMaxCost = -1;
        /// <summary>0.29.3: engine mechanics (EnginePool, e.g. "imbue") that enable the archetype, checked on the engine card.</summary>
        public List<string> Mechanics = new List<string>();
        /// <summary>0.29.3: a run capability the archetype needs (TreasureEligibility.HeroPowerSupports, e.g. "imbue": a class with an
        /// engine Imbue Blessing). Without it the archetype never becomes a bucket for that run.</summary>
        public string Requires;

        public string LabelFor(IList<string> classes)
        {
            foreach (var c in classes ?? new string[0]) { string l; if (ClassLabels.TryGetValue(c, out l)) return l; }
            return Label;
        }
    }

    public sealed class SlotDef
    {
        public string Role, Archetype, Mechanic, FallbackRole, FallbackArchetype;
        public int MinCost = -1, MaxCost = -1;
        public bool Optional;
    }

    public sealed class TemplateDef
    {
        public string Id, Category, Archetype, Title, Label, Need;
        public List<SlotDef> Slots = new List<SlotDef>();
    }

    public sealed class StageDef
    {
        public string Name; public int MinWins, MaxWins;
        public Dictionary<string, double> Weights = new Dictionary<string, double>(StringComparer.Ordinal);
    }

    public sealed class CustomCardDef
    {
        public string CardId, Expansion;
        public List<string> Archetypes = new List<string>(), Roles = new List<string>(), Mechanics = new List<string>();
        public double Weight = 1.0;
    }

    public sealed class CardOverride
    {
        public string CardId; public bool Exclude;
        public List<string> AddArchetypes = new List<string>(), RemoveArchetypes = new List<string>(), AddRoles = new List<string>(), RemoveRoles = new List<string>();
    }

    /// <summary>
    /// Hybrid Buckets 1.0 data: archetypes, templates, balance configuration, card overrides and custom expansions. Loaded from
    /// the DLL's embedded data\buckets\*.json; a file of the same name in the override folder (BepInEx\SoloStone.Duels\buckets)
    /// replaces it, so balance changes need no rebuild. Everything the generator knows about strategies comes from here.
    /// </summary>
    public sealed class BucketData
    {
        public static readonly string[] Categories = { "Archetype", "Expansion", "Support", "Core", "LegendaryBoom", "Wildcard", "HeroSynergy", "Custom" };
        public readonly List<ArchetypeDef> Archetypes = new List<ArchetypeDef>();
        public readonly List<TemplateDef> Templates = new List<TemplateDef>();
        public readonly List<TemplateDef> SupportTemplates = new List<TemplateDef>();
        public readonly List<StageDef> Stages = new List<StageDef>();
        public readonly Dictionary<string, double> Scoring = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly Dictionary<string, CardOverride> Overrides = new Dictionary<string, CardOverride>(StringComparer.Ordinal);
        public readonly List<CustomCardDef> CustomCards = new List<CustomCardDef>();
        public readonly HashSet<string> CustomExpansionsEnabled = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> DisabledSets = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> EnabledSets = new HashSet<string>(StringComparer.Ordinal);   // empty = all
        public readonly Dictionary<string, string> SetGroups = new Dictionary<string, string>(StringComparer.Ordinal);
        public bool Enabled = true, AllowQuests, CustomEnabled = true;
        public int LegendaryBoomMaxPerRun = 1, LegendaryBoomMinWins = 3, CandidatesPerCategory = 6;
        public double ShortlistQuality = 0.6;
        /// <summary>0.25 Fabled bucket: one per run at most (RunState.FabledBucketOffered), from round FabledMinRound, chance per bucket screen.</summary>
        public bool FabledEnabled = true; public double FabledChance = 0.3; public int FabledMinRound = 2;
        /// <summary>0.25 empty bucket: only after EmptyAfterRound completed rounds (round > EmptyAfterRound), at most one per screen.</summary>
        public bool EmptyEnabled = true; public double EmptyChance = 0.15; public int EmptyAfterRound = 6;
        /// <summary>0.25 reward history: rounds of earlier offers the repetition penalties look at.</summary>
        public int HistoryWindow = 4;
        public readonly List<string> Log = new List<string>();
        /// <summary>0.33 Buckets 2.2: the mechanic graph and the card-specific exceptions.</summary>
        public MechanicGraph Graph = new MechanicGraph();
        public MechanicOverrides MechanicExceptions = new MechanicOverrides();

        public ArchetypeDef Archetype(string id) { return Archetypes.FirstOrDefault(a => a.Id == id); }
        public double Score(string key, double fallback) { double v; return Scoring.TryGetValue(key, out v) ? v : fallback; }

        public StageDef Stage(int wins)
        {
            return Stages.FirstOrDefault(s => wins >= s.MinWins && wins <= s.MaxWins) ?? Stages.LastOrDefault();
        }

        public string GroupOf(string set) { string g; return set != null && SetGroups.TryGetValue(set, out g) ? g : set; }
        public bool SetEnabled(string set) { return !DisabledSets.Contains(set ?? "") && (EnabledSets.Count == 0 || EnabledSets.Contains(set ?? "")); }

        /// <summary>Loads from (name -> text) readers: embedded first, override folder second.</summary>
        public static BucketData Load(Func<string, string> embedded, string overrideFolder)
        {
            Func<string, string> read = name =>
            {
                if (!string.IsNullOrEmpty(overrideFolder))
                {
                    var p = Path.Combine(overrideFolder, name);
                    try { if (File.Exists(p)) return File.ReadAllText(p); } catch (Exception) { }
                }
                return embedded(name);
            };
            var d = new BucketData();
            d.ParseArchetypes(read("archetypes.json"));
            d.ParseTemplates(read("templates.json"));
            d.ParseConfig(read("config.json"));
            d.ParseOverrides(read("card-overrides.tsv"));
            d.ParseCustom(read("custom-expansions.json"));
            d.ParseLinks(read("synergy-links.tsv"));                // 0.24: validated card-to-card links (research v7)
            d.ParseAnti(read("anti-synergies.tsv"));
            d.Graph = MechanicGraph.Parse(read("mechanic-graph.json"));             // 0.33: Buckets 2.2
            d.MechanicExceptions = MechanicOverrides.Parse(read("mechanic-overrides.tsv"));
            d.Log.AddRange(d.Graph.Problems); d.Log.AddRange(d.MechanicExceptions.Problems);
            return d;
        }

        private static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        private static List<object> Arr(object o) { return o as List<object> ?? new List<object>(); }
        private static string Str(Dictionary<string, object> o, string k) { object v; return o.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : null; }
        private static List<string> Strs(Dictionary<string, object> o, string k) { object v; return o.TryGetValue(k, out v) ? Arr(v).Select(x => Convert.ToString(x)).ToList() : new List<string>(); }
        private static double Num(Dictionary<string, object> o, string k, double d) { object v; return o.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture) : d; }
        private static bool Bool(Dictionary<string, object> o, string k, bool d) { object v; return o.TryGetValue(k, out v) && v is bool ? (bool)v : d; }

        public void ParseArchetypes(string json)
        {
            if (string.IsNullOrEmpty(json)) { Log.Add("archetypes.json missing"); return; }
            foreach (var x in Arr(Obj(MiniJson.Parse(json))["archetypes"]))
            {
                var o = Obj(x);
                var a = new ArchetypeDef { Id = Str(o, "id"), Name = Str(o, "name") ?? Str(o, "id"), Label = Str(o, "label"), Weight = Num(o, "weight", 1.0),
                    Keywords = Strs(o, "keywords"), Races = Strs(o, "races"), Schools = Strs(o, "schools"), Types = Strs(o, "types"),
                    Text = Strs(o, "text").Select(t => t.ToLowerInvariant()).ToList(), PayoffText = Strs(o, "payoffText").Select(t => t.ToLowerInvariant()).ToList(), Support = Strs(o, "support") };
                a.Generic = Bool(o, "generic", false); a.MinionMaxCost = (int)Num(o, "minionMaxCost", -1);
                a.Mechanics = Strs(o, "mechanics"); a.Requires = Str(o, "requires");
                object cl; if (o.TryGetValue("classLabels", out cl)) foreach (var kv in Obj(cl)) a.ClassLabels[kv.Key] = Convert.ToString(kv.Value);
                object sg; if (o.TryGetValue("signals", out sg)) foreach (var kv in Obj(sg)) a.Signals[kv.Key] = Convert.ToDouble(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
                if (string.IsNullOrEmpty(a.Id)) continue;
                Archetypes.RemoveAll(e => e.Id == a.Id);
                Archetypes.Add(a);
            }
        }

        private static TemplateDef ParseTemplate(Dictionary<string, object> o)
        {
            var t = new TemplateDef { Id = Str(o, "id"), Category = Str(o, "category") ?? "Support", Archetype = Str(o, "archetype"), Title = Str(o, "title"), Label = Str(o, "label"), Need = Str(o, "need") };
            object slots; if (o.TryGetValue("slots", out slots))
                foreach (var s in Arr(slots))
                {
                    var so = Obj(s);
                    t.Slots.Add(new SlotDef { Role = Str(so, "role") ?? "support", Archetype = Str(so, "archetype"), Mechanic = Str(so, "mechanic"), FallbackRole = Str(so, "fallbackRole"),
                        FallbackArchetype = Str(so, "fallbackArchetype"), MinCost = (int)Num(so, "minCost", -1), MaxCost = (int)Num(so, "maxCost", -1), Optional = Bool(so, "optional", false) });
                }
            return t;
        }

        public void ParseTemplates(string json)
        {
            if (string.IsNullOrEmpty(json)) { Log.Add("templates.json missing"); return; }
            var root = Obj(MiniJson.Parse(json));
            object v;
            if (root.TryGetValue("templates", out v)) foreach (var x in Arr(v)) Templates.Add(ParseTemplate(Obj(x)));
            if (root.TryGetValue("support", out v)) foreach (var x in Arr(v)) { var t = ParseTemplate(Obj(x)); t.Category = "Support"; SupportTemplates.Add(t); }
        }

        public void ParseConfig(string json)
        {
            if (string.IsNullOrEmpty(json)) { Log.Add("config.json missing: defaults"); return; }
            var o = Obj(MiniJson.Parse(json));
            Enabled = Bool(o, "enabled", true); AllowQuests = Bool(o, "allowQuests", false); CustomEnabled = Bool(o, "customExpansions", true);
            CandidatesPerCategory = Math.Max(1, (int)Num(o, "candidatesPerCategory", 6)); ShortlistQuality = Num(o, "shortlistQuality", 0.6);
            object v;
            if (o.TryGetValue("stages", out v))
                foreach (var x in Arr(v))
                {
                    var so = Obj(x); var st = new StageDef { Name = Str(so, "name"), MinWins = (int)Num(so, "minWins", 0), MaxWins = (int)Num(so, "maxWins", 99) };
                    object w; if (so.TryGetValue("weights", out w)) foreach (var kv in Obj(w)) st.Weights[kv.Key] = Convert.ToDouble(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
                    Stages.Add(st);
                }
            if (o.TryGetValue("legendaryBoom", out v)) { var lb = Obj(v); LegendaryBoomMaxPerRun = (int)Num(lb, "maxPerRun", 1); LegendaryBoomMinWins = (int)Num(lb, "minWins", 3); }
            if (o.TryGetValue("fabledBucket", out v)) { var fb = Obj(v); FabledEnabled = Bool(fb, "enabled", true); FabledChance = Num(fb, "chance", 0.3); FabledMinRound = (int)Num(fb, "minRound", 2); }
            if (o.TryGetValue("emptyBucket", out v)) { var eb = Obj(v); EmptyEnabled = Bool(eb, "enabled", true); EmptyChance = Num(eb, "chance", 0.15); EmptyAfterRound = Math.Max(6, (int)Num(eb, "afterRound", 6)); }
            HistoryWindow = Math.Max(1, (int)Num(o, "historyWindow", 4));
            if (o.TryGetValue("scoring", out v)) foreach (var kv in Obj(v)) Scoring[kv.Key] = Convert.ToDouble(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
            if (o.TryGetValue("expansions", out v))
            {
                var e = Obj(v); object en;
                if (e.TryGetValue("enabled", out en) && en is List<object>) foreach (var s in Arr(en)) EnabledSets.Add(Convert.ToString(s));
                foreach (var s in Strs(e, "disabled")) DisabledSets.Add(s);
                object g; if (e.TryGetValue("groups", out g)) foreach (var kv in Obj(g)) SetGroups[kv.Key] = Convert.ToString(kv.Value);
            }
        }

        // ---- 0.24 validated synergy links ------------------------------------------------------------------------------

        /// <summary>One validated mechanical link: the enabler supplies what the payoff's condition needs. Level 1 = the engine
        /// test saw the payoff react; level 2 = exact-text rule (no co-listing or historical inclusion is ever a link).</summary>
        public sealed class Link { public string Enabler, Payoff, Category, Tag; public int Level; }

        public readonly Dictionary<string, List<Link>> LinksByCard = new Dictionary<string, List<Link>>(StringComparer.Ordinal);
        public readonly Dictionary<string, HashSet<string>> AntiPairs = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        /// <summary>Deck-rule anti-synergies: card id -> "*MINION*" / "*SPELL*" / "*DUPLICATE*" (needs a deck without them).</summary>
        public readonly Dictionary<string, string> AntiRules = new Dictionary<string, string>(StringComparer.Ordinal);
        public int LinkCount;

        public void ParseLinks(string tsv)
        {
            foreach (var raw in (tsv ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("enabler\t")) continue;
                var c = line.Split('\t');
                if (c.Length < 5) continue;
                int level; if (!int.TryParse(c[4], out level)) continue;
                var l = new Link { Enabler = c[0], Payoff = c[1], Category = c[2], Tag = c[3], Level = level };
                foreach (var id in new[] { l.Enabler, l.Payoff })
                {
                    List<Link> list; if (!LinksByCard.TryGetValue(id, out list)) LinksByCard[id] = list = new List<Link>();
                    list.Add(l);
                }
                LinkCount++;
            }
        }

        public void ParseAnti(string tsv)
        {
            foreach (var raw in (tsv ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("card_a\t")) continue;
                var c = line.Split('\t');
                if (c.Length < 2) continue;
                if (c[1].StartsWith("*")) { AntiRules[c[0]] = c[1]; continue; }
                foreach (var pair in new[] { new[] { c[0], c[1] }, new[] { c[1], c[0] } })
                {
                    HashSet<string> set; if (!AntiPairs.TryGetValue(pair[0], out set)) AntiPairs[pair[0]] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(pair[1]);
                }
            }
        }

        /// <summary>Strongest link level between two cards in either direction (0 = none).</summary>
        public int LinkLevel(string a, string b)
        {
            List<Link> list;
            if (!LinksByCard.TryGetValue(a, out list)) return 0;
            int best = 0;
            foreach (var l in list)
                if ((l.Enabler == a && l.Payoff == b) || (l.Payoff == a && l.Enabler == b))
                    if (best == 0 || l.Level < best) best = l.Level;
            return best;
        }

        public bool Anti(string a, string b) { HashSet<string> s; return AntiPairs.TryGetValue(a, out s) && s.Contains(b); }

        public void ParseOverrides(string tsv)
        {
            foreach (var raw in (tsv ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("cardId\t")) continue;
                var c = line.Split('\t');
                Func<int, List<string>> list = i => i < c.Length ? c[i].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList() : new List<string>();
                Overrides[c[0].Trim()] = new CardOverride { CardId = c[0].Trim(), AddArchetypes = list(1), RemoveArchetypes = list(2), AddRoles = list(3), RemoveRoles = list(4),
                    Exclude = c.Length > 5 && c[5].Trim().Equals("yes", StringComparison.OrdinalIgnoreCase) };
            }
        }

        public void ParseCustom(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var x in Arr(Obj(MiniJson.Parse(json))["expansions"]))
            {
                var e = Obj(x); string id = Str(e, "id");
                if (string.IsNullOrEmpty(id)) continue;
                if (Bool(e, "enabled", true)) CustomExpansionsEnabled.Add(id);
                object cards; if (!e.TryGetValue("cards", out cards)) continue;
                foreach (var cx in Arr(cards))
                {
                    var co = Obj(cx); string cid = Str(co, "cardId");
                    if (string.IsNullOrEmpty(cid)) continue;
                    if (!seen.Add(cid)) { Log.Add("custom card " + cid + " registered twice; the first registration is kept"); continue; }
                    CustomCards.Add(new CustomCardDef { CardId = cid, Expansion = id, Archetypes = Strs(co, "archetypes"), Roles = Strs(co, "roles"), Mechanics = Strs(co, "mechanics"), Weight = Num(co, "weight", 1.0) });
                }
            }
        }
    }
}
