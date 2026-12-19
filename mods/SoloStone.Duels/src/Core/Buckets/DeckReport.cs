using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>Buckets 2.2: the immutable input of the analyzers. Everything a report depends on is in the fingerprint.</summary>
    public sealed class DeckSnapshot
    {
        public readonly string HeroId, PowerId, SignatureId, Runes, ManifestHash, RulesVersion;
        public readonly int Wins, Round;
        public readonly ReadOnlyCollection<string> Classes, Deck, Passives, Actives;
        /// <summary>The last three chosen buckets (pivot evidence) and the earlier offers (repetition); this round's own offer is not in
        /// it, so a reroll of the round uses the same report.</summary>
        public readonly ReadOnlyCollection<BucketOfferRecord> Chosen, Earlier;
        public readonly string Fingerprint;

        public DeckSnapshot(RunState run, int round, int window, string manifestHash, string rulesVersion, string runes)
        {
            HeroId = run.HeroCardId ?? ""; PowerId = run.HeroPowerId ?? ""; SignatureId = run.SignatureTreasureId ?? ""; Runes = runes ?? "";
            ManifestHash = manifestHash; RulesVersion = rulesVersion; Wins = run.Wins; Round = round;
            Classes = run.HeroClasses.ToList().AsReadOnly();
            Deck = run.Deck.OrderBy(id => id, StringComparer.Ordinal).ToList().AsReadOnly();
            Passives = run.PassiveTreasures.OrderBy(id => id, StringComparer.Ordinal).ToList().AsReadOnly();
            Actives = run.ActiveTreasures.OrderBy(id => id, StringComparer.Ordinal).ToList().AsReadOnly();
            Earlier = run.BucketOffers.Where(o => o.Round < round).ToList().AsReadOnly();
            Chosen = Earlier.Where(o => o.Selected).OrderByDescending(o => o.Round).Take(3).ToList().AsReadOnly();
            var sb = new StringBuilder("buckets-2.2|");
            foreach (var s in new[] { RulesVersion, ManifestHash, HeroId, PowerId, SignatureId, Runes }) sb.Append(s).Append('|');
            sb.Append(Wins).Append('|').Append(round).Append('|').Append(window).Append('|');
            foreach (var list in new[] { Classes, Deck, Passives, Actives }) sb.Append(string.Join(",", list.ToArray())).Append('|');
            foreach (var o in Earlier) sb.Append(o.Round).Append(o.Selected ? '+' : '-').Append(o.Template).Append(o.Direction).Append(o.Composition).Append(';');
            Fingerprint = Hash(sb.ToString());
        }

        public static string Hash(string s)
        {
            using (var sha = SHA256.Create())
            {
                var b = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                var sb = new StringBuilder(64);
                foreach (var x in b) sb.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }

    public sealed class AnalyzerNeed { public string Mechanic, Reason; public double Deficit, Priority; }
    public sealed class AnalyzerBlocker { public string Code, CardId, Condition, Explanation; }

    /// <summary>What one analyzer found. It never changes the run.</summary>
    public sealed class AnalyzerResult
    {
        public readonly string Id, Mechanic;
        public readonly bool Hard;
        public readonly List<AnalyzerNeed> Needs = new List<AnalyzerNeed>();
        public readonly List<AnalyzerBlocker> Blockers = new List<AnalyzerBlocker>();
        public readonly Dictionary<string, double> Values = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly List<string> Evidence = new List<string>();
        public double Score, Confidence = 1.0;
        public AnalyzerResult(string id, string mechanic, bool hard) { Id = id; Mechanic = mechanic; Hard = hard; }
        internal void Need(string mechanic, double deficit, double priority, string reason) { if (deficit > 0) Needs.Add(new AnalyzerNeed { Mechanic = mechanic, Deficit = deficit, Priority = priority, Reason = reason }); }
        internal void Block(string code, string card, string condition, string why) { Blockers.Add(new AnalyzerBlocker { Code = code, CardId = card, Condition = condition, Explanation = why }); }
    }

    /// <summary>A possible new plan: its anchor and the cards that already support it.</summary>
    public sealed class PivotEvidence { public string Mechanic, Anchor; public int Activators, SupportingChoices; public double Confidence; }

    /// <summary>The result of all analyzers for one snapshot (immutable: built once, read by every candidate and reroll).</summary>
    public sealed class DeckReport
    {
        public readonly DeckSnapshot Snapshot;
        public readonly ReadOnlyCollection<AnalyzerResult> Results;
        /// <summary>Per mechanic bit: enablers, payoffs, weight of the mechanic in this deck (0..1) and its deficit (0..1).</summary>
        public readonly int[] Enablers, Payoffs;
        public readonly double[] Share, Deficit;
        public readonly ulong Present, MainMask;
        public readonly ReadOnlyCollection<string> Main;
        public readonly int[] Curve;           // 0-1, 2, 3, 4, 5-6, 7+
        public readonly double AverageCost, Confidence;
        public readonly int Size;
        public readonly ReadOnlyCollection<DeckCondition> Conditions;       // met: every reward must keep them
        public readonly ReadOnlyCollection<MechanicEdge> Edges;             // the graph edges whose condition the deck meets
        public readonly ReadOnlyCollection<PivotEvidence> Pivots;
        public readonly ulong[] EdgeA, EdgeB;  // masks of the active edges
        public string Hash { get { return Snapshot.Fingerprint; } }

        internal DeckReport(DeckSnapshot s, List<AnalyzerResult> results, AnalysisContext x)
        {
            Snapshot = s; Results = results.AsReadOnly();
            Enablers = x.Enablers; Payoffs = x.Payoffs; Share = x.Share; Deficit = x.Deficit; Present = x.Present; MainMask = x.MainMask;
            Main = x.Main.AsReadOnly(); Curve = x.Curve; AverageCost = x.AverageCost; Size = x.Cards.Count;
            Conditions = x.Conditions.AsReadOnly(); Edges = x.Edges.AsReadOnly(); Pivots = x.Pivots.AsReadOnly();
            Confidence = results.Count == 0 ? 0 : results.Average(r => r.Confidence);
            EdgeA = Edges.Select(e => Mechanics.Mask(e.A)).ToArray(); EdgeB = Edges.Select(e => Mechanics.Mask(e.B)).ToArray();
        }

        public AnalyzerResult Of(string id) { return Results.FirstOrDefault(r => r.Id == id); }
        public string Describe()
        {
            return "report " + Hash.Substring(0, 8) + " main [" + string.Join(", ", Main.ToArray()) + "] shares [" + string.Join(", ", Mechanics.All.Where(m => Share[m.Bit] > 0.05).OrderByDescending(m => Share[m.Bit]).Take(6)
                .Select(m => m.Id + " " + Share[m.Bit].ToString("0.00", CultureInfo.InvariantCulture) + " (" + Enablers[m.Bit] + "+" + Payoffs[m.Bit] + ")").ToArray())
                + "] needs [" + string.Join(", ", Results.SelectMany(r => r.Needs).OrderByDescending(n => n.Priority * n.Deficit).Take(5).Select(n => n.Mechanic + " " + (n.Priority * n.Deficit).ToString("0.00", CultureInfo.InvariantCulture)).ToArray())
                + "] keeps [" + string.Join(", ", Conditions.Select(k => k.Id).ToArray()) + "] confidence " + Confidence.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Working data of one analysis (built from the snapshot only).</summary>
    internal sealed class AnalysisContext
    {
        public DeckSnapshot S; public CardPool Pool; public RunState Run; public MechanicGraph Graph;
        public List<PoolCard> Cards = new List<PoolCard>(); public List<string> Unknown = new List<string>(); public List<CardMechanics> Mech = new List<CardMechanics>();
        public Func<string, CardMechanics> Sources;      // Hero Power and treasures
        public CardMechanics Power, Treasures;
        public int[] Enablers = new int[64], Payoffs = new int[64], Curve = new int[6];
        public double[] Share = new double[64], Deficit = new double[64], Specific = new double[64];
        public ulong Present, MainMask; public List<string> Main = new List<string>();
        public double AverageCost = 3;
        public List<DeckCondition> Conditions = new List<DeckCondition>(); public List<MechanicEdge> Edges = new List<MechanicEdge>(); public List<PivotEvidence> Pivots = new List<PivotEvidence>();

        public int En(string id) { var m = Mechanics.Get(id); return m == null ? 0 : Enablers[m.Bit]; }
        public int Pay(string id) { var m = Mechanics.Get(id); return m == null ? 0 : Payoffs[m.Bit]; }
        public bool Src(string id) { return ((Power.En | Treasures.En) & Mechanics.Mask(id)) != 0; }
        public double ShareOf(string id) { var m = Mechanics.Get(id); return m == null ? 0 : Share[m.Bit]; }
    }

    /// <summary>The 26 analyzers of the package's registry. Each is called exactly once per report (see DeckReportCache).</summary>
    public static class DeckAnalyzers
    {
        public const string RulesVersion = "2.2.0-duels-0.33";
        internal delegate void Analyzer(AnalysisContext x, AnalyzerResult r);
        internal sealed class Def { public string Id, Mechanic; public bool Hard; public Analyzer Run; }
        internal static readonly List<Def> All = new List<Def>();
        public static IList<string> Ids { get { return All.Select(d => d.Id).ToList(); } }
        /// <summary>Diagnostics/tests: how often an analyzer ran since start.</summary>
        public static long Invocations;

        private static void Add(string id, string mechanic, bool hard, Analyzer run) { All.Add(new Def { Id = id, Mechanic = mechanic, Hard = hard, Run = run }); }

        /// <summary>enablers/payoffs balance of one mechanic: a need when payoffs lack enablers (or the plan lacks its payoff).</summary>
        private static void Engine(AnalysisContext x, AnalyzerResult r, string mechanic, int wantEnablers, int wantPayoffs, double priority)
        {
            var m = Mechanics.Get(mechanic);
            int e = x.Enablers[m.Bit] + (x.Src(mechanic) ? 2 : 0), p = x.Payoffs[m.Bit];
            r.Values["enablers"] = e; r.Values["payoffs"] = p;
            double share = x.Share[m.Bit];
            r.Score = Math.Min(1, (Math.Min(e, wantEnablers) / (double)Math.Max(1, wantEnablers) + (wantPayoffs == 0 ? 1 : Math.Min(p, wantPayoffs) / (double)wantPayoffs)) / 2) * (e + p > 0 ? 1 : 0);
            if (e + p == 0) return;
            double weight = Math.Max(share, p > 1 || m.PayoffNeedsEnabler && p > 0 ? 0.35 : p > 0 ? 0.15 : 0);
            if (p > 0 && e < wantEnablers) r.Need(mechanic, (wantEnablers - e) / (double)wantEnablers, priority * weight, p + " payoff(s), " + e + " enabler(s)");
            else if (e >= wantEnablers && p < wantPayoffs) r.Need(mechanic, (wantPayoffs - p) / (double)wantPayoffs, priority * 0.6 * weight, e + " enabler(s) without a payoff");
            if (p > 0 && e == 0 && m.PayoffNeedsEnabler) r.Evidence.Add("unsupported payoff");
        }

        static DeckAnalyzers()
        {
            Add("class_and_set_legality", "legality", true, (x, r) =>
            {
                var companions = x.Pool.CompanionsIn(x.S.Deck);
                foreach (var id in x.S.Deck.Distinct())
                {
                    if (companions.Contains(id)) continue;
                    string why = x.Pool.Ineligible(id, x.S.Classes);
                    if (why != null) r.Block("illegal_card", id, "class/set", why);
                }
                r.Score = r.Blockers.Count == 0 ? 1 : 0; r.Confidence = x.Unknown.Count == 0 ? 1 : 0.5;
            });
            Add("rune_composition", "dk_runes", true, (x, r) =>
            {
                r.Score = 1;
                if (!CardPool.UsesRunes(x.S.Classes)) { r.Evidence.Add("not a Death Knight"); return; }
                var runes = x.Pool.Runes(x.S.Deck);
                r.Values["blood"] = runes[0]; r.Values["frost"] = runes[1]; r.Values["unholy"] = runes[2];
                if (CardPool.Total(runes) > CardPool.MaxRunes) { r.Block("runes", null, CardPool.Describe(runes), "more than 3 runes"); r.Score = 0; }
            });
            Add("start_conditions", "start_of_game", true, (x, r) =>
            {
                r.Values["met"] = x.Conditions.Count; r.Score = 1;
                foreach (var k in x.Conditions) r.Evidence.Add(k.CardName + ": " + k.Text);
                foreach (var line in DeckConditions.Unmet(x.Run, x.Pool)) { r.Evidence.Add(line); r.Score = 0.5; }
            });
            Add("hamuul_nature", "nature_only_spells", true, (x, r) => Condition(x, r, DeckConditions.Hamuul, "hamuul", c => c.Type == "SPELL" && c.SpellSchool != "NATURE"));
            Add("chef_low_curve", "all_cost_le_3", true, (x, r) => Condition(x, r, DeckConditions.Chef, "chef", c => c.Cost > 3));
            Add("mug_zee_modes", "exclusive_deck_types", true, (x, r) =>
            {
                r.Score = 1;
                if (!x.S.Deck.Contains(DeckConditions.MugZee)) { r.Evidence.Add("no Mug'Zee"); return; }
                r.Values["other_minions"] = x.Cards.Count(c => c.Type == "MINION" && c.Id != DeckConditions.MugZee);
                r.Values["spells"] = x.Cards.Count(c => c.Type == "SPELL");
                var met = x.Conditions.Where(k => k.Id == "mug" || k.Id == "zee").Select(k => k.Id).ToList();
                r.Evidence.Add(met.Count == 0 ? "neither mode" : "mode " + string.Join("+", met.ToArray()));
                r.Score = met.Count > 0 ? 1 : 0.3;
            });
            Add("highlander", "singleton", true, (x, r) =>
            {
                var dup = x.Cards.GroupBy(c => c.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                r.Values["duplicates"] = dup.Count; r.Values["payoffs"] = x.Pay("highlander");
                r.Score = dup.Count == 0 ? 1 : 0;
                if (dup.Count > 0 && x.Pay("highlander") > 0) foreach (var d in dup) r.Block("duplicate", null, "no duplicates", d);
            });
            Add("food_chain", "beast_attack_milestones", false, (x, r) =>
            {
                r.Score = 0;
                if (x.Pay("beast_attack_quest") == 0) return;
                int got = 0;
                foreach (int a in new[] { 1, 3, 5, 7 })
                {
                    int n = x.Cards.Count(c => c.Type == "MINION" && c.Races.Contains("BEAST") && c.Attack == a);
                    r.Values["attack" + a] = n;
                    if (n > 0) got++; else r.Need("beast_attack_quest", 1, 0.9, "no " + a + "-Attack Beast");
                }
                r.Score = got / 4.0;
            });
            Add("plague_pressure", "shuffle_plague", false, (x, r) => Engine(x, r, "plague", 3, 1, 1.0));
            Add("excavate", "excavate", false, (x, r) => { Engine(x, r, "excavate", 4, 1, 1.0); r.Values["tier"] = Math.Min(4, x.En("excavate")); });
            Add("corpse_economy", "corpse_spend", false, (x, r) =>
            {
                if (!x.S.Classes.Contains("DEATHKNIGHT")) return;
                int spend = x.Cards.Where((c, i) => (x.Mech[i].En & Mechanics.Mask("corpse_spend")) != 0).Count();
                int bodies = x.Cards.Count(c => c.Type == "MINION"), gain = x.En("corpse_gain");
                r.Values["spenders"] = spend; r.Values["projected"] = bodies + 3 * gain;
                r.Score = spend == 0 ? 0 : Math.Min(1, (bodies + 3 * gain) / (3.0 * spend));
                if (spend > 0 && bodies + 3 * gain < 3 * spend) r.Need("corpse_gain", Math.Min(1, (3 * spend - bodies - 3 * gain) / (3.0 * spend)), 0.8, spend + " spender(s), about " + (bodies + 3 * gain) + " Corpses");
            });
            Add("undead_deathrattle", "undead_deathrattle", false, (x, r) =>
            {
                ulong both = Mechanics.Mask("undead") , dr = Mechanics.Mask("deathrattle");
                int n = x.Mech.Count(m => (m.En & both) != 0 && (m.En & dr) != 0);
                r.Values["undead_deathrattles"] = n; r.Score = Math.Min(1, n / 4.0);
                Engine(x, r, "deathrattle", 4, 1, 0.8);
            });
            Add("resurrection_pool", "resurrection", false, (x, r) =>
            {
                int revive = x.Pay("resurrection"), targets = x.En("resurrection"), small = x.Cards.Count(c => c.Type == "MINION" && c.Cost <= 2);
                r.Values["targets"] = targets; r.Values["pollution"] = small;
                r.Score = revive == 0 ? 0 : targets / (double)Math.Max(1, targets + small);
                if (revive > 0 && targets < 3) r.Need("resurrection", (3 - targets) / 3.0, 0.9, revive + " revive effect(s), " + targets + " target(s)");
            });
            Add("spell_school_diversity", "rainbow_spells", false, (x, r) =>
            {
                var schools = x.Cards.Where(c => c.Type == "SPELL" && c.SpellSchool.Length > 0).Select(c => c.SpellSchool).Distinct().ToList();
                r.Values["schools"] = schools.Count; r.Score = Math.Min(1, schools.Count / 4.0);
                if (x.Pay("rainbow_spells") > 0 && schools.Count < 4) r.Need("rainbow_spells", (4 - schools.Count) / 4.0, 0.9, "schools: " + string.Join(", ", schools.ToArray()));
            });
            Add("elemental_streak", "elemental_streak", false, (x, r) =>
            {
                var cost = x.Cards.Where(c => c.Type == "MINION" && c.Races.Contains("ELEMENTAL")).Select(c => Math.Min(7, Math.Max(1, c.Cost))).ToList();
                r.Values["elementals"] = cost.Count; r.Values["turns"] = cost.Distinct().Count();
                Engine(x, r, "elemental_streak", 6, 2, 0.9);
                if (cost.Count >= 3) r.Score = Math.Min(1, cost.Distinct().Count() / 5.0);
            });
            Add("magnetic_targets", "magnetic", false, (x, r) =>
            {
                int mag = x.En("magnetic"), mechs = x.En("mech");
                r.Values["magnetic"] = mag; r.Values["mechs"] = mechs;
                r.Score = mag == 0 ? 0 : Math.Min(1, (mechs - 0.5 * mag) / 4.0);
                if (mag > 0 && mechs < 5) r.Need("mech", (5 - mechs) / 5.0, 0.9, mag + " Magnetic, " + mechs + " Mech(s)");
                else if (mechs >= 5 && mag < 2) r.Need("magnetic", (2 - mag) / 2.0, 0.5, mechs + " Mechs, " + mag + " Magnetic");
            });
            Add("forge_payoff", "forge", false, (x, r) => { r.Values["forge"] = x.En("forge"); r.Score = Math.Min(1, x.En("forge") / 4.0); if (x.Pay("forge") > 0 && x.En("forge") < 4) r.Need("forge", (4 - x.En("forge")) / 4.0, 0.7, "Forge payoffs need Forge cards"); });
            Add("overload_tempo", "overload", false, (x, r) =>
            {
                int n = x.En("overload"); r.Values["overload"] = n; Engine(x, r, "overload", 4, 1, 0.8);
                if (n > x.Cards.Count * 0.45) { r.Values["lockout"] = 1; r.Evidence.Add("next-turn lockout risk"); }
            });
            Add("hero_power_affinity", "hero_power", true, (x, r) =>
            {
                r.Score = 0.5;
                if (x.S.PowerId.Length == 0) { r.Confidence = 0.6; return; }
                ulong want = (x.Power.En | x.Power.Pay) & ~RoleMask;
                int support = x.Mech.Count(m => (m.All & want) != 0);
                r.Values["supporting_cards"] = support;
                if (want != 0) r.Score = Math.Min(1, support / 5.0);
                foreach (var m in Mechanics.In(x.Power.Pay & ~RoleMask))
                    if (x.Enablers[m.Bit] < 3) r.Need(m.Id, (3 - x.Enablers[m.Bit]) / 3.0, 0.6, "the Hero Power rewards " + m.Name);
            });
            Add("treasure_activation", "treasure", true, (x, r) =>
            {
                r.Score = 1;
                foreach (var id in new[] { x.S.SignatureId }.Concat(x.S.Passives).Concat(x.S.Actives).Where(i => !string.IsNullOrEmpty(i)).Distinct())
                {
                    var m = x.Sources == null ? new CardMechanics() : x.Sources(id);
                    foreach (var w in Mechanics.In(m.Pay & ~RoleMask))
                        if (w.PayoffNeedsEnabler && x.Enablers[w.Bit] == 0) { r.Need(w.Id, 1, 0.5, id + " rewards " + w.Name); r.Score = Math.Min(r.Score, 0.5); }
                }
            });
            Add("titan_ability_state", "titan", false, (x, r) => { r.Values["titans"] = x.En("titan"); r.Score = Math.Min(1, x.En("titan") / 2.0); });
            Add("hero_weapon_synergy", "weapons", false, (x, r) => Engine(x, r, "weapon_attacks", 3, 1, 0.7));
            Add("hand_resource", "hand_resource", false, (x, r) =>
            {
                int draw = x.En("draw") + x.En("discover"); double want = Math.Max(2, x.Cards.Count * 0.16);
                r.Values["draw"] = x.En("draw"); r.Values["generate"] = x.En("discover"); r.Score = Math.Min(1, draw / want);
                if (draw < want) r.Need("draw", (want - draw) / want, 0.55, draw + " draw/generation cards");
                if (x.En("draw") > x.Cards.Count * 0.4) r.Evidence.Add("hand overflow risk");
            });
            Add("early_curve", "curve", false, (x, r) =>
            {
                int n = Math.Max(1, x.Cards.Count), early = x.Curve[0] + x.Curve[1], heavy = x.Curve[4] + x.Curve[5];
                r.Values["early"] = early; r.Values["heavy_ratio"] = heavy / (double)n;
                r.Score = Math.Max(0, 1 - Math.Abs(early / (double)n - 0.36) * 1.5);
                if (early < n * 0.28) r.Need("curve_early", Math.Min(1, (n * 0.28 - early) / (n * 0.28)), 0.5, early + " cards that cost 2 or less");
                int removal = x.En("removal") + x.En("control"); double wantR = Math.Max(2, n * 0.15);
                r.Values["removal"] = removal;
                if (removal < wantR) r.Need("removal", (wantR - removal) / wantR, 0.5, removal + " removal cards");
            });
            Add("pivot_detector", "archetype_shift", false, (x, r) =>
            {
                foreach (var p in x.Pivots) r.Evidence.Add(p.Mechanic + ": " + p.Activators + " activators, " + p.SupportingChoices + " choices, confidence " + p.Confidence.ToString("0.00", CultureInfo.InvariantCulture));
                r.Score = x.Pivots.Count == 0 ? 0 : x.Pivots.Max(p => p.Confidence);
            });
            Add("repeated_offer", "variety", false, (x, r) =>
            {
                var last = x.S.Earlier.Where(o => o.Round >= x.S.Round - 4).ToList();
                int repeats = last.SelectMany(o => o.Cards.Distinct()).GroupBy(c => c).Count(g => g.Count() > 1);
                r.Values["repeated_cards"] = repeats; r.Values["recent_offers"] = last.Count;
                r.Score = last.Count == 0 ? 0 : Math.Min(1, repeats / 6.0);
            });
        }

        private static void Condition(AnalysisContext x, AnalyzerResult r, string card, string id, Func<PoolCard, bool> breaks)
        {
            r.Score = 1;
            if (!x.S.Deck.Contains(card)) { r.Evidence.Add("card not in the deck"); return; }
            int n = x.Cards.Count(c => c.Id != card && breaks(c));
            r.Values["breaking_cards"] = n;
            bool met = x.Conditions.Any(k => k.Id == id);
            r.Score = met ? 1 : 0.2;
            r.Evidence.Add(met ? "condition met: rewards must keep it" : "condition not met (" + n + " deck cards, treasures count too)");
        }

        private static readonly HashSet<string> PlanNeedsPayoff = new HashSet<string>(StringComparer.Ordinal) { "beast_attack_quest", "rainbow_spells", "resurrection", "odyn", "hero_power" };

        /// <summary>Roles every deck has: never a plan.</summary>
        internal static readonly ulong RoleMask = Mechanics.All.Where(m => !m.Package).Aggregate(0UL, (a, m) => a | m.Mask);

        internal static DeckReport Run(DeckSnapshot s, RunState run, CardPool pool, MechanicGraph graph, Func<string, CardMechanics> mechanicsOf, Func<string, CardMechanics> sources, double[] specific)
        {
            var x = new AnalysisContext { S = s, Run = run, Pool = pool, Graph = graph, Sources = sources, Specific = specific };
            foreach (var id in s.Deck)
            {
                var c = DeckConditions.CardOf(pool, id);
                if (c == null) { x.Unknown.Add(id); continue; }
                x.Cards.Add(c); x.Mech.Add(mechanicsOf(id));
                x.Curve[c.Cost <= 1 ? 0 : c.Cost == 2 ? 1 : c.Cost == 3 ? 2 : c.Cost == 4 ? 3 : c.Cost <= 6 ? 4 : 5]++;
            }
            x.AverageCost = x.Cards.Count == 0 ? 3 : x.Cards.Average(c => c.Cost);
            foreach (var m in x.Mech) foreach (var k in Mechanics.In(m.All)) { if ((m.En & k.Mask) != 0) x.Enablers[k.Bit]++; if ((m.Pay & k.Mask) != 0) x.Payoffs[k.Bit]++; }
            x.Power = sources == null || s.PowerId.Length == 0 ? new CardMechanics() : sources(s.PowerId);
            foreach (var id in new[] { s.SignatureId }.Concat(s.Passives).Where(i => !string.IsNullOrEmpty(i))) { var m = sources == null ? new CardMechanics() : sources(id); x.Treasures.En |= m.En; x.Treasures.Pay |= m.Pay; }
            x.Conditions = DeckConditions.Met(run, pool);
            // the weight of each mechanic: how much of the deck serves it, how special it is, and what the last choices added
            // (policy: recent choices count x1.35 but never more than 45% of the evidence)
            int size = Math.Max(1, x.Cards.Count);
            var recent = new double[64];
            foreach (var o in s.Chosen) foreach (var id in o.Cards) foreach (var k in Mechanics.In(mechanicsOf(id).All)) recent[k.Bit] += 0.35;
            foreach (var k in Mechanics.All)
            {
                double base_ = x.Enablers[k.Bit] + 1.3 * x.Payoffs[k.Bit];
                double extra = Math.Min(recent[k.Bit], base_ * 0.45);
                if (PlanNeedsPayoff.Contains(k.Id) && x.Payoffs[k.Bit] == 0) base_ = 0;   // a Beast is no Food Chain deck, a Fire spell no school deck
                if (k.Id == "spell_damage" && x.Enablers[k.Bit] == 0) base_ *= 0.35;
                double src = ((x.Power.All & k.Mask) != 0 ? 2.0 : 0) + ((x.Treasures.All & k.Mask) != 0 ? 1.2 : 0);
                double v = (base_ + extra + (base_ > 0 ? src : 0.5 * src)) * x.Specific[k.Bit];
                x.Share[k.Bit] = Math.Min(1, v / (0.55 * Math.Max(12, size)));
                if (base_ > 0) x.Present |= k.Mask;
            }
            foreach (var k in Mechanics.All.Where(m => m.Package && x.Share[m.Bit] >= 0.12 && x.Enablers[m.Bit] + x.Payoffs[m.Bit] >= 2).OrderByDescending(m => x.Share[m.Bit]).ThenBy(m => m.Bit).Take(3))
            { x.Main.Add(k.Id); x.MainMask |= k.Mask; }
            if (x.Conditions.Any(k => k.Unique) && !x.Main.Contains("highlander")) { x.Main.Add("highlander"); x.MainMask |= Mechanics.Mask("highlander"); }
            foreach (var e in graph.Edges) if (EdgeHolds(e, x)) x.Edges.Add(e);
            Pivots(x);
            var results = new List<AnalyzerResult>();
            foreach (var d in All)
            {
                var r = new AnalyzerResult(d.Id, d.Mechanic, d.Hard);
                System.Threading.Interlocked.Increment(ref Invocations);
                try { d.Run(x, r); } catch (Exception e) { r.Confidence = 0; r.Evidence.Add("analyzer failed: " + e.GetBaseException().Message); }
                if (x.Unknown.Count > 0) r.Confidence = Math.Min(r.Confidence, 1.0 - 0.5 * x.Unknown.Count / (double)Math.Max(1, s.Deck.Count));
                results.Add(r);
                foreach (var n in r.Needs) { var m = Mechanics.Get(n.Mechanic); if (m != null) x.Deficit[m.Bit] = Math.Max(x.Deficit[m.Bit], Math.Min(1, n.Deficit * n.Priority)); }
            }
            return new DeckReport(s, results, x);
        }

        /// <summary>The graph's conditions in words, checked on the deck. A condition that cannot be read from a deck (draw timing,
        /// mana of a turn) holds; nothing here is a legality rule.</summary>
        private static bool EdgeHolds(MechanicEdge e, AnalysisContext x)
        {
            switch (e.Condition ?? "")
            {
                case "DK and friendly minion deaths": case "DK rune legal": return x.S.Classes.Contains("DEATHKNIGHT");
                case "valuable targets exist": return x.En("resurrection") >= 1;
                case "two complete engines, not same trigger": return x.En("plague") + x.Pay("plague") >= 1 || x.En("excavate") >= 1;
                case "actual excavation events": return x.En("excavate") >= 1;
                case "unique card IDs per match": return x.Conditions.Any(k => k.Unique);
                case "valid friendly mech target": return x.En("mech") >= 1;
                case "relevant forge effects": return x.En("forge") >= 1;
                case "Odyn Battlecry already played": return x.Pay("odyn") >= 1;
                case "distinct schools available": return x.Cards.Where(c => c.SpellSchool.Length > 0).Select(c => c.SpellSchool).Distinct().Count() >= 2;
                case "legal Shaman targeting": return x.S.Classes.Contains("SHAMAN");
                case "correct barrel location and trigger": return x.En("sludge") >= 1;
                case "Popgar attribution active": return x.S.Deck.Contains("WW_091");
                case "legal activators": return x.En("herald") >= 1;
                case "specific Choose One+Forge card": return x.Mech.Any(m => (m.En & Mechanics.Mask("choose_one")) != 0 && (m.En & Mechanics.Mask("forge")) != 0);
                case "power not overwritten": return !x.S.Deck.Contains(DeckConditions.MugZee) && (TreasureEligibility.HeroPowerSupports == null || TreasureEligibility.HeroPowerSupports("imbue", x.Run));
                case "exact attack gaps": return x.Pay("beast_attack_quest") >= 1;
                default: return true;
            }
        }

        /// <summary>A pivot needs an anchor (a payoff outside the main plan), activators in the deck and chosen buckets that support it.
        /// One anchor alone is exploratory (confidence below 0.5).</summary>
        private static void Pivots(AnalysisContext x)
        {
            foreach (var m in Mechanics.All.Where(k => k.Package && (x.MainMask & k.Mask) == 0))
            {
                int activators = x.Enablers[m.Bit];
                int anchorAt = x.Mech.FindIndex(c => (c.Pay & m.Mask) != 0);
                if (anchorAt < 0 || activators == 0) continue;
                int choices = x.S.Chosen.Count(o => o.Cards.Any(id => (x_Mech(x, id) & m.Mask) != 0));
                double conf = Math.Min(1, 0.18 * Math.Min(4, activators) + 0.16 * Math.Min(3, choices) + 0.1 * Math.Min(2, x.Payoffs[m.Bit]));
                x.Pivots.Add(new PivotEvidence { Mechanic = m.Id, Anchor = x.Cards[anchorAt].Id, Activators = activators, SupportingChoices = choices, Confidence = conf });
            }
            x.Pivots = x.Pivots.OrderByDescending(p => p.Confidence).ThenBy(p => p.Mechanic, StringComparer.Ordinal).Take(6).ToList();
        }

        private static ulong x_Mech(AnalysisContext x, string id)
        {
            int i = x.Cards.FindIndex(c => c.Id == id);
            return i < 0 ? 0 : x.Mech[i].All;
        }
    }

    /// <summary>One report per fingerprint (the 64 most recent). Any change of the deck, Hero Power, treasures, wins, round, earlier
    /// choices, card data or rules changes the fingerprint; nothing is ever updated in place and nothing is saved with the run.</summary>
    public sealed class DeckReportCache
    {
        public const int Limit = 64;
        private readonly Dictionary<string, DeckReport> map = new Dictionary<string, DeckReport>(StringComparer.Ordinal);
        private readonly LinkedList<string> order = new LinkedList<string>();
        private readonly object gate = new object();
        public long Hits, Misses;
        public int Count { get { lock (gate) return map.Count; } }

        public DeckReport Get(string key, Func<DeckReport> build)
        {
            lock (gate)
            {
                DeckReport r;
                if (map.TryGetValue(key, out r)) { Hits++; order.Remove(key); order.AddFirst(key); return r; }
                Misses++;
                r = build();
                map[key] = r; order.AddFirst(key);
                while (order.Count > Limit) { map.Remove(order.Last.Value); order.RemoveLast(); }
                return r;
            }
        }
    }
}
