using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One treasure's eligibility rule (data\treasure-eligibility.json). Gate:
    /// BROAD = always usable; DEPENDENT = needs MinActivators cards/sources that use one of Needs; SELF_STARTER = makes its own
    /// activators, needs a non-empty generation pool (SelfPool) for the run's classes; HERO_POWER = needs a Hero Power
    /// capability (HeroPower) and, when Needs is set, deck activators too; DISABLED = never offered (Notes says why).
    /// AUTO (no rule) = derived from the treasure's text by TreasureFit (condition clauses).</summary>
    public sealed class TreasureRule
    {
        public string Id, Name, Gate = "AUTO", Notes = "", SelfPool, HeroPower, Origin = "original";
        public List<string> Needs = new List<string>();
        public int MinActivators = 1;
    }

    /// <summary>The decision for one treasure candidate (diagnostics: why it was or was not offered, and with which weight).</summary>
    public sealed class EligibilityResult
    {
        public string Id, Name, Gate, Reason, Needs = "";
        public bool Blocked;
        public double Weight;
        public readonly List<string> Activators = new List<string>();
        public string Describe()
        {
            return Id + " " + (Name ?? "") + " | gate " + Gate + (Needs.Length > 0 ? " needs " + Needs : "") + " | activators " + Activators.Count
                + (Activators.Count > 0 ? " (" + string.Join(", ", Activators.Take(6).ToArray()) + (Activators.Count > 6 ? " ..." : "") + ")" : "")
                + " | " + (Blocked ? "BLOCKED" : "eligible, weight " + Weight.ToString("0.00", CultureInfo.InvariantCulture)) + " | " + Reason;
        }
    }

    /// <summary>
    /// 0.26 shared treasure eligibility for the player AND virtual opponents (RewardGenerator.Treasures). Hard gates: the
    /// user's always-blocked list (Black Soulstone), DISABLED rules, missing Hero Power capability, zero activators for a
    /// DEPENDENT treasure, an empty generation pool for a SELF_STARTER. Soft: fewer than SoftUnder activators lower the weight.
    /// An activator is a deck card that USES the mechanic (PoolCard.Mechanics / tribe / school / keyword / type), or the Hero
    /// Power, Signature Treasure or an owned treasure whose own card uses it (counted twice: it is always available). A
    /// keyword merely mentioned in a sentence is not a mechanic (EnginePool.MechanicsOf reads tags and bold ability keywords).
    /// </summary>
    public static class TreasureEligibility
    {
        public static readonly Dictionary<string, TreasureRule> Rules = new Dictionary<string, TreasureRule>(StringComparer.Ordinal);
        /// <summary>Never offered, whatever its scripts (user ruling: Black Soulstone is disabled in this installation).</summary>
        public static readonly HashSet<string> AlwaysBlocked = new HashSet<string>(StringComparer.Ordinal) { "PVPDR_GUEST_Diablot6s4" };
        public static int SoftUnder = 3;
        public static double OneActivatorWeight = 0.35, PerActivator = 0.2, BaseWeight = 0.3, MaxWeight = 1.5, BroadWeight = 0.7, SelfStarterWeight = 0.7;
        /// <summary>Engine: mechanics of any card id (Hero Power, treasure). Null: sources count only through their text.</summary>
        public static Func<string, ICollection<string>> MechanicsOfId;
        /// <summary>Engine: size of a self-starter's generation pool for the run's classes (pool key, classes) -> eligible cards.</summary>
        public static Func<string, IList<string>, int> SelfPoolSize;
        /// <summary>Engine: does the run's Hero Power / class support a capability ("imbue": the class has an Imbue Blessing).</summary>
        public static Func<string, RunState, bool> HeroPowerSupports;
        public static bool Diagnostics = true;
        public static readonly List<string> Log = new List<string>();
        public static string LoadNote = "";

        /// <summary>Loads thresholds, the always-blocked list and the rules. Unknown keys are ignored; a bad file keeps the defaults.</summary>
        public static void Load(string json)
        {
            // custom treasures register their rules with the content registry (CustomTreasures.Add); they are kept
            foreach (var k in Rules.Where(kv => kv.Value.Origin != "custom" && kv.Value.Origin != "custom-active").Select(kv => kv.Key).ToList()) Rules.Remove(k);
            if (string.IsNullOrEmpty(json)) { LoadNote = "no treasure-eligibility.json: AUTO rules only"; return; }
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) { LoadNote = "treasure-eligibility.json unreadable: AUTO rules only"; return; }
            object v;
            if (root.TryGetValue("thresholds", out v) && v is Dictionary<string, object>)
            {
                var t = (Dictionary<string, object>)v;
                SoftUnder = (int)Num(t, "softUnder", SoftUnder); OneActivatorWeight = Num(t, "oneActivatorWeight", OneActivatorWeight);
                PerActivator = Num(t, "perActivator", PerActivator); BaseWeight = Num(t, "baseWeight", BaseWeight); MaxWeight = Num(t, "maxWeight", MaxWeight);
                BroadWeight = Num(t, "broadWeight", BroadWeight); SelfStarterWeight = Num(t, "selfStarterWeight", SelfStarterWeight);
            }
            if (root.TryGetValue("alwaysBlocked", out v) && v is List<object>) foreach (var x in (List<object>)v) AlwaysBlocked.Add(Convert.ToString(x));
            if (root.TryGetValue("diagnostics", out v) && v is bool) Diagnostics = (bool)v;
            if (root.TryGetValue("rules", out v) && v is List<object>)
                foreach (var o in (List<object>)v)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var r = new TreasureRule { Id = Str(d, "id"), Name = Str(d, "name"), Gate = Str(d, "gate") ?? "AUTO", Notes = Str(d, "notes") ?? "",
                        SelfPool = Str(d, "selfPool"), HeroPower = Str(d, "heroPower"), Origin = Str(d, "origin") ?? "original", MinActivators = (int)Num(d, "minActivators", 1) };
                    object n; if (d.TryGetValue("needs", out n) && n is List<object>) r.Needs = ((List<object>)n).Select(x => Convert.ToString(x)).ToList();
                    if (!string.IsNullOrEmpty(r.Id)) Rules[r.Id] = r;
                }
            LoadNote = Rules.Count + " treasure rules, " + AlwaysBlocked.Count + " always blocked";
        }

        private static double Num(Dictionary<string, object> o, string k, double d)
        { object v; return o.TryGetValue(k, out v) && v != null && !(v is string) && !(v is bool) ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : d; }
        private static string Str(Dictionary<string, object> o, string k) { object v; return o.TryGetValue(k, out v) && v is string ? (string)v : null; }

        /// <summary>Does a deck card provide a need? Keys: tribe:X, school:X (spell of that school), kw:X (keyword tag), type:X,
        /// class:X, cost>=N, legendary_minion, neutral_minion, minion, spell, otherwise a mechanic of PoolCard.Mechanics.</summary>
        public static bool Provides(PoolCard c, string need)
        {
            if (c == null || string.IsNullOrEmpty(need)) return false;
            int colon = need.IndexOf(':');
            string kind = colon < 0 ? need : need.Substring(0, colon), val = colon < 0 ? "" : need.Substring(colon + 1);
            switch (kind)
            {
                case "tribe": return c.Races.Contains(val) || c.Races.Contains("ALL");
                case "school": return c.Type == "SPELL" && c.SpellSchool == val;
                case "kw": return c.Keywords.Contains(val);
                case "type": return c.Type == val;
                case "class": return c.Class == val;
                case "legendary_minion": return c.IsLegendary && c.Type == "MINION";
                case "neutral_minion": return c.Class == "NEUTRAL" && c.Type == "MINION";
                case "minion": return c.Type == "MINION";
                case "spell": return c.Type == "SPELL";
                case "freeze": return c.Keywords.Contains("FREEZE") || (c.Text ?? "").IndexOf("<b>Freeze", StringComparison.OrdinalIgnoreCase) >= 0;
                default:
                    if (need.StartsWith("cost>=", StringComparison.Ordinal)) { int n; return int.TryParse(need.Substring(6), out n) && c.Cost >= n; }
                    return c.Mechanics.Contains(need);
            }
        }

        private static bool SourceProvides(string sourceId, string need)
        {
            if (MechanicsOfId == null || need.IndexOf(':') >= 0) return false;
            var m = MechanicsOfId(sourceId);
            return m != null && m.Contains(need);
        }

        public static TreasureRule RuleFor(string id) { TreasureRule r; return id != null && Rules.TryGetValue(id, out r) ? r : null; }

        /// <summary>The decision for one treasure for this run.</summary>
        public static EligibilityResult Evaluate(string id, RunState run, CardPool pool, Func<string, string> cardText)
        {
            var rule = RuleFor(id);
            var res = new EligibilityResult { Id = id, Name = rule == null ? null : rule.Name, Gate = rule == null ? "AUTO" : rule.Gate };
            if (AlwaysBlocked.Contains(id)) { res.Blocked = true; res.Reason = "disabled in this installation (always blocked)"; return Done(res); }
            if (rule == null || rule.Gate == "AUTO")
            {
                // derived from the treasure's own text: condition clauses name what it needs (TreasureFit)
                var fit = TreasureFit.Evaluate(id, run, pool, cardText);
                res.Needs = fit.Requirement;
                res.Activators.AddRange(fit.Supporters);
                if (fit.Requirement.Length == 0) { res.Gate = "AUTO/BROAD"; res.Weight = BroadWeight; res.Reason = "no requirement in its text (broadly useful)"; }
                else if (fit.Support <= 0) { res.Gate = "AUTO/DEPENDENT"; res.Blocked = true; res.Reason = "no activators for " + fit.Requirement + " in the deck, Hero Power or treasures"; }
                else { res.Gate = "AUTO/DEPENDENT"; res.Weight = WeightFor(fit.Support); res.Reason = fit.Explain; }
                return Done(res);
            }
            res.Needs = string.Join("|", rule.Needs.ToArray());
            switch (rule.Gate)
            {
                case "DISABLED":
                    res.Blocked = true; res.Reason = "disabled: " + rule.Notes; return Done(res);
                case "BROAD":
                    res.Weight = BroadWeight; res.Reason = "broadly useful" + (rule.Notes.Length > 0 ? " (" + rule.Notes + ")" : ""); return Done(res);
                case "SELF_STARTER":
                {
                    int size = SelfPoolSize == null || string.IsNullOrEmpty(rule.SelfPool) ? 1 : SelfPoolSize(rule.SelfPool, run.HeroClasses);
                    if (size <= 0) { res.Blocked = true; res.Reason = "self-starter with an empty " + rule.SelfPool + " pool for " + string.Join("/", run.HeroClasses.ToArray()); }
                    else { res.Weight = SelfStarterWeight; res.Reason = "makes its own activators (" + rule.SelfPool + " pool " + size + ")"; }
                    return Done(res);
                }
                case "HERO_POWER":
                    if (HeroPowerSupports != null && !HeroPowerSupports(rule.HeroPower, run))
                    { res.Blocked = true; res.Reason = "the Hero Power / class cannot " + rule.HeroPower; return Done(res); }
                    if (rule.Needs.Count == 0) { res.Weight = BroadWeight; res.Reason = "Hero Power supports " + rule.HeroPower; return Done(res); }
                    goto case "DEPENDENT";
                case "DEPENDENT":
                {
                    int n = CountActivators(run, pool, rule.Needs, res.Activators);
                    if (n < Math.Max(1, rule.MinActivators))
                    { res.Blocked = true; res.Reason = (n == 0 ? "no" : "only " + n) + " activators (" + res.Needs + "); needs " + Math.Max(1, rule.MinActivators); return Done(res); }
                    res.Weight = WeightFor(n);
                    res.Reason = n + " activators" + (n < SoftUnder ? " (few: lower weight)" : "");
                    return Done(res);
                }
                default:
                    res.Blocked = true; res.Reason = "unknown gate " + rule.Gate; return Done(res);
            }
        }

        /// <summary>Deck cards providing any need (each card once), plus sources (Hero Power, Signature, owned treasures) counted twice.</summary>
        public static int CountActivators(RunState run, CardPool pool, IList<string> needs, List<string> ids)
        {
            int n = 0;
            foreach (var id in run.Deck)
            {
                var c = pool.Get(id);
                if (c != null && needs.Any(k => Provides(c, k))) { n++; ids.Add(id); }
            }
            var sources = new List<string> { run.HeroPowerId, run.SignatureTreasureId };
            sources.AddRange(run.PassiveTreasures); sources.AddRange(run.ActiveTreasures);
            foreach (var s in sources.Where(x => !string.IsNullOrEmpty(x)).Distinct())
                if (needs.Any(k => SourceProvides(s, k))) { n += 2; ids.Add(s + " (source)"); }
            return n;
        }

        public static double WeightFor(int activators)
        {
            if (activators <= 0) return 0;
            if (activators == 1) return OneActivatorWeight;
            double w = Math.Min(MaxWeight, BaseWeight + PerActivator * activators);
            return activators < SoftUnder ? Math.Min(w, OneActivatorWeight + 0.15 * (activators - 1)) : w;
        }

        private static EligibilityResult Done(EligibilityResult r)
        {
            if (Diagnostics) { Log.Add(r.Describe()); while (Log.Count > 400) Log.RemoveAt(0); }
            return r;
        }
    }
}
