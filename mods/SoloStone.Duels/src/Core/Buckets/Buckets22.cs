using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>Settings of the Buckets 2.2 generator (bucket_policy.json of the package; config.json "buckets22" may change them).</summary>
    public sealed class Buckets22Settings
    {
        public int MinCandidates = 25, MaxCandidates = 44, TopN = 5;
        public double Temperature = 0.16, SharedMechanicPenalty = 0.20, MinQuality = 0.58, FlexRatio = 0.65;
        public double Mechanical = 0.30, WinCon = 0.25, Gaps = 0.20, Curve = 0.10, Novelty = 0.10, Historical = 0.05;
        public double CategoryWeight = 0.08, SitOut = 0.40, SitOutRare = 0.40, ClassFit = 0.36, ClassScore = 0.07;
    }

    /// <summary>
    /// Buckets 2.2 (0.33): three buckets from at least 25 candidate triples. One DeckReport per deck state (26 analyzers, cached), hard
    /// rules on the projected deck before scoring, scores from cheap deltas, weighted random choice among the best five (softmax), so a
    /// screen is never simply the three highest scores. Kinds: direct (the deck's plan), bridge (two mechanics the deck links),
    /// utility (what the deck lacks), new plan (another strategy with enough support), experiment. Fabled, Empty, rerolls, runes, deck
    /// conditions, history and titles are the rules that were there before.
    /// </summary>
    public sealed partial class HybridBucketGenerator
    {
        /// <summary>true: Buckets 2.2; false: the 0.25 three-direction generator (config Rules.BucketGenerator).</summary>
        public static bool Use22 = true;
        public readonly Buckets22Settings S22 = new Buckets22Settings();
        public readonly DeckReportCache Reports = new DeckReportCache();
        public DeckReport LastReport;
        /// <summary>Diagnostics of the last 2.2 offer.</summary>
        public int LastCandidates, LastGated; public string LastFallback = "";
        /// <summary>Key cards of the known archetypes (class, cards): the historical prior (never a win rate). Set by the opponent layer.</summary>
        public static Func<List<KeyValuePair<string, List<string>>>> KnownArchetypes;

        public const string Direct = "direct", Bridge = "bridge", Utility = "utility", NewPlan = "new plan", Experiment = "experiment";
        public static readonly string[] Kinds = { Direct, Bridge, Utility, NewPlan, Experiment };

        private Dictionary<string, CardMechanics> mech22;
        private readonly Dictionary<string, CardMechanics> source22 = new Dictionary<string, CardMechanics>(StringComparer.Ordinal);
        private readonly Dictionary<string, double[]> specific22 = new Dictionary<string, double[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> prior22 = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private string manifest22;
        private readonly Dictionary<string, List<DeckCondition>> conditions22 = new Dictionary<string, List<DeckCondition>>(StringComparer.Ordinal);
        private sealed class Prepared { public List<Delta> Cards; public Dictionary<ulong, double> Pairs = new Dictionary<ulong, double>(); }
        private readonly Dictionary<string, Prepared> prepared = new Dictionary<string, Prepared>(StringComparer.Ordinal);
        private readonly Queue<string> preparedOrder = new Queue<string>();

        /// <summary>The mechanics of a pool card (cached; the classification of the whole pool is made once).</summary>
        public CardMechanics MechanicsOf(string id)
        {
            if (mech22 == null) Warm();
            CardMechanics r;
            if (mech22.TryGetValue(id, out r)) return r;
            var c = DeckConditions.CardOf(pool, id);
            r = Mechanics.Of(c, data.MechanicExceptions);
            mech22[id] = r;
            return r;
        }

        /// <summary>Builds the card tables (about a second once per start). The plugin calls it on a background thread after loading, so
        /// the first loot screen does not wait for it.</summary>
        public void Warm()
        {
            var index = Index();
            lock (warm)
            {
                if (mech22 != null) return;
                var d = new Dictionary<string, CardMechanics>(StringComparer.Ordinal);
                foreach (var m in index) d[m.Id] = Mechanics.Of(m.Card, data.MechanicExceptions);
                mech22 = d;
            }
        }

        /// <summary>The mechanics of a Hero Power or treasure, from its text and engine mechanics.</summary>
        public CardMechanics MechanicsOfSource(string id)
        {
            CardMechanics r;
            if (source22.TryGetValue(id, out r)) return r;
            var c = new PoolCard { Id = id, Name = id, Type = "SOURCE", Text = CardText == null ? "" : CardText(id) ?? "", Class = "NEUTRAL" };
            var m = TreasureEligibility.MechanicsOfId == null ? null : TreasureEligibility.MechanicsOfId(id);
            if (m != null) foreach (var x in m) c.Mechanics.Add(x);
            r = Mechanics.Of(c, data.MechanicExceptions);
            source22[id] = r;
            return r;
        }

        /// <summary>Hash of everything card data contributes: legal ids with cost, type, school and text, overrides, graph, rules.</summary>
        public string ManifestHash
        {
            get
            {
                if (manifest22 != null) return manifest22;
                var sb = new System.Text.StringBuilder(DeckAnalyzers.RulesVersion).Append(pool.Format.Version);
                foreach (var m in Index().OrderBy(m => m.Id, StringComparer.Ordinal)) sb.Append(m.Id).Append(m.Card.Cost).Append(m.Card.Type).Append(m.Card.SpellSchool).Append(m.Card.Text == null ? 0 : m.Card.Text.Length).Append(';');
                foreach (var d in pool.Format.Deny.OrderBy(x => x, StringComparer.Ordinal)) sb.Append('!').Append(d);
                foreach (var e in data.Graph.Edges) sb.Append(e.A).Append(e.B).Append(e.Prior.ToString(CultureInfo.InvariantCulture));
                sb.Append(data.LinkCount).Append('|').Append(data.MechanicExceptions.Count);
                return manifest22 = DeckSnapshot.Hash(sb.ToString());
            }
        }

        /// <summary>How special each mechanic is for a class: a mechanic a third of the class pool touches says little about a deck.</summary>
        private double[] Specific(IList<string> classes)
        {
            string key = string.Join("+", classes.ToArray());
            double[] v;
            if (specific22.TryGetValue(key, out v)) return v;
            v = new double[64];
            var cards = pool.EligibleSingles(classes);
            foreach (var m in Mechanics.All)
            {
                int n = cards.Count(c => (MechanicsOf(c.Id).All & m.Mask) != 0);
                double share = n / (double)Math.Max(1, cards.Count);
                v[m.Bit] = !m.Package ? 0.15 : Math.Max(0.25, Math.Min(1.0, 1.1 - 3.0 * share));
            }
            specific22[key] = v;
            return v;
        }

        public DeckSnapshot Snapshot(RunState run, int round)
        {
            string runes = CardPool.UsesRunes(run.HeroClasses) ? CardPool.Describe(pool.Runes(run.Deck)) : "";
            return new DeckSnapshot(run, round, data.HistoryWindow, ManifestHash, DeckAnalyzers.RulesVersion, runes);
        }

        /// <summary>The report of the run's present state: computed once per fingerprint.</summary>
        public DeckReport Report(RunState run, int round)
        {
            var s = Snapshot(run, round);
            return Reports.Get(s.Fingerprint, () => DeckAnalyzers.Run(s, run, pool, data.Graph, MechanicsOf, MechanicsOfSource, Specific(run.HeroClasses)));
        }

        // ---- candidate deltas ---------------------------------------------------------------------------------------------

        /// <summary>What one eligible card would add to this deck (computed once per report; a candidate's score only adds these up).</summary>
        private sealed class Delta
        {
            public CardMeta M; public CardMechanics K; public int Index;
            public double Link, Win, Gap, Curve, Prior, Penalty, Fit;
            public ulong GapMask;
        }

        private Prepared Prepare(Ctx x, DeckReport rep)
        {
            // the eligible list follows the run too (runes, owned Legendaries, protected conditions): all of it is in the fingerprint
            Prepared p;
            if (prepared.TryGetValue(rep.Hash, out p)) return p;
            p = new Prepared { Cards = new List<Delta>() };
            var keys = PriorKeys(x.Run);
            double topShare = Math.Max(0.12, rep.Main.Count == 0 ? 0.12 : rep.Main.Max(id => rep.Share[Mechanics.Get(id).Bit]));
            int n = Math.Max(1, rep.Size);
            double[] target = { 0.14, 0.22, 0.20, 0.16, 0.18, 0.10 };
            int i = 0;
            foreach (var m in x.Eligible)
            {
                var d = new Delta { M = m, K = MechanicsOf(m.Id), Index = i++ };
                double win = 0, gap = 0, syn = 0;
                foreach (var k in Mechanics.In(d.K.All))
                {
                    double share = rep.Share[k.Bit];
                    if ((rep.MainMask & k.Mask) != 0) win = Math.Max(win, Math.Min(1, share / topShare));
                    // enabler for the deck's payoffs, payoff for the deck's enablers, more of the same otherwise
                    double spec = x.Specific[k.Bit];
                    if ((d.K.En & k.Mask) != 0 && rep.Payoffs[k.Bit] > 0) syn += 0.55 * spec * Math.Min(1, 0.4 + 0.3 * rep.Payoffs[k.Bit]);
                    if ((d.K.Pay & k.Mask) != 0 && rep.Enablers[k.Bit] > 0) syn += 0.55 * spec * Math.Min(1, rep.Enablers[k.Bit] / 4.0);
                    else if ((d.K.En & k.Mask) != 0) syn += 0.25 * spec * Math.Min(1, rep.Enablers[k.Bit] / 4.0);
                    double def = rep.Deficit[k.Bit];
                    if (def > 0.05) { gap += def; d.GapMask |= k.Mask; }
                }
                for (int e = 0; e < rep.EdgeA.Length; e++)
                {
                    ulong a = rep.EdgeA[e], b = rep.EdgeB[e];
                    if ((d.K.All & a) != 0 && (rep.Present & b) != 0 && (rep.Present & a) == 0) syn += 0.25 * rep.Edges[e].Prior;
                    if ((d.K.All & b) != 0 && (rep.Present & a) != 0 && (rep.Present & b) == 0) syn += 0.25 * rep.Edges[e].Prior;
                }
                int bucket = m.Card.Cost <= 1 ? 0 : m.Card.Cost == 2 ? 1 : m.Card.Cost == 3 ? 2 : m.Card.Cost == 4 ? 3 : m.Card.Cost <= 6 ? 4 : 5;
                d.Curve = Math.Max(0, Math.Min(1, 0.5 + 2.5 * (target[bucket] - rep.Curve[bucket] / (double)n)));
                foreach (var need in rep.Results.SelectMany(r => r.Needs)) if (need.Mechanic == "curve_early" && m.Card.Cost <= 2) gap += 0.5 * need.Deficit * need.Priority;
                double links = DeckLinks(x, m);
                d.Link = Math.Min(1, 0.50 * Math.Min(1.4, syn) + 0.20 * Math.Min(4, links));   // validated links count as much as shared mechanics
                d.Win = win; d.Gap = Math.Min(1, gap);
                d.Prior = keys.Contains(m.Id) ? 1 : Math.Min(0.6, 0.3 * links);
                int anti = DeckAnti(x, m);
                int seen = x.Recent.Count(o => !o.Selected && o.Cards.Contains(m.Id));
                d.Penalty = 0.10 * Math.Min(2, anti) + 0.035 * Math.Min(3, seen) + (x.DeckIds.Contains(m.Id) ? 0.15 : 0)
                    + (m.Card.Type == "MINION" && m.Card.Cost >= 8 && win < 0.5 ? 0.04 : 0);
                // heroes see their class first (the 0.24 rule)
                d.Fit = 0.45 * d.Link + 0.30 * d.Win + 0.20 * d.Gap + 0.08 * d.Curve + 0.06 * d.Prior + 0.10 * Math.Min(4, links) + (m.Card.Class != "NEUTRAL" ? S22.ClassFit : 0) - d.Penalty;
                p.Cards.Add(d);
            }
            prepared[rep.Hash] = p; preparedOrder.Enqueue(rep.Hash);
            while (preparedOrder.Count > 8) prepared.Remove(preparedOrder.Dequeue());
            return p;
        }

        /// <summary>Key cards of archetypes of the class the deck already holds two key cards of.</summary>
        private HashSet<string> PriorKeys(RunState run)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var known = KnownArchetypes == null ? null : KnownArchetypes();
            if (known == null) return result;
            var deck = new HashSet<string>(run.Deck, StringComparer.Ordinal);
            foreach (var a in known)
                if ((run.HeroClasses.Contains(a.Key) || a.Key == string.Join("+", run.HeroClasses.ToArray())) && a.Value.Count(deck.Contains) >= 2) foreach (var k in a.Value) result.Add(k);   // 0.35: dual-class keys "MAGE+ROGUE"
            return result;
        }

        private double Pair22(Prepared p, DeckReport rep, double[] spec, Delta a, Delta b)
        {
            ulong key = a.Index < b.Index ? ((ulong)a.Index << 32) | (uint)b.Index : ((ulong)b.Index << 32) | (uint)a.Index;
            double s;
            if (p.Pairs.TryGetValue(key, out s)) return s;
            s = 0;
            ulong feeds = (a.K.En & b.K.Pay) | (b.K.En & a.K.Pay), shared = a.K.En & b.K.En;
            foreach (var m in Mechanics.In(feeds | shared))
                s += (feeds & m.Mask) != 0 ? 0.75 * spec[m.Bit] : 0.28 * spec[m.Bit];
            for (int e = 0; e < rep.EdgeA.Length; e++)
            {
                ulong x = rep.EdgeA[e], y = rep.EdgeB[e];
                if (((a.K.All & x) != 0 && (b.K.All & y) != 0) || ((a.K.All & y) != 0 && (b.K.All & x) != 0)) s += 0.35 * rep.Edges[e].Prior;
            }
            int level = data.LinkLevel(a.M.Id, b.M.Id);
            if (level == 1) s += 0.8; else if (level == 2) s += 0.4;
            if (data.Anti(a.M.Id, b.M.Id)) s -= 1.0;
            s = Math.Max(-1, Math.Min(1.2, s));
            p.Pairs[key] = s;
            return s;
        }

        // ---- hard rules ----------------------------------------------------------------------------------------------------

        /// <summary>Rules a candidate may never break, checked on the deck as it would be after the pick, before any scoring: card
        /// legality (Eligible), runes, deck conditions, conflicts, and cards that could not do anything in that deck.</summary>
        private string Gate(Ctx x, DeckReport rep, IList<Delta> c)
        {
            foreach (var d in c) if (DeckAnti(x, d.M) > 0) return "conflict";
            for (int i = 0; i < c.Count; i++)
                for (int j = i + 1; j < c.Count; j++)
                {
                    if (c[i].M.Id == c[j].M.Id) return "duplicate";
                    if (data.Anti(c[i].M.Id, c[j].M.Id)) return "conflict";
                }
            if (x.UsesRunes && CardPool.Total(pool.Runes(x.Run.Deck.Concat(c.Where(d => !d.M.Custom).Select(d => d.M.Id)))) > CardPool.MaxRunes) return "runes";
            if (x.Protect.Count > 0 && DeckConditions.Broken(x.Protect, x.Run, c.Select(d => d.M.Id).ToList(), pool).Count > 0) return "deck condition";
            // three cards of 6 or more mana are no bucket, unless big minions are the deck's plan; an Imbue bucket has one or two Imbue cards (0.29.3)
            if (c.Count == 3 && c.All(d => d.M.Card.Cost >= 6) && ((rep.MainMask & BigPlan.Mask) == 0 || rep.Payoffs[BigPlan.Bit] < 2 || rep.Share[BigPlan.Bit] < 0.5 || rep.AverageCost < 4.5)) return "top-heavy";
            if (c.Count == 3 && c.All(d => (d.K.En & ImbueMask) != 0)) return "three Imbue cards";
            ulong en = 0; foreach (var d in c) en |= d.K.En;
            foreach (var d in c) { string why = Dead(x, rep, d, en); if (why != null) return why; }
            // a condition card must work with the whole bucket in the deck (Vigilant Sentry beside a neutral card does nothing)
            if (c.Any(d => x.ConditionCards.Contains(d.M.Id)))
            {
                var deck = x.Run.Deck.Concat(c.Select(d => d.M.Id)).ToList(); var treasures = DeckConditions.TreasuresOf(x.Run);
                foreach (var d in c.Where(d => x.ConditionCards.Contains(d.M.Id))) if (!DeckConditions.Of(d.M.Card).Any(k => DeckConditions.IsMet(k, deck, treasures, pool))) return "condition broken by the bucket";
            }
            return null;
        }

        /// <summary>A card with no reachable function: it only pays off a mechanic nothing enables, or asks for a deck condition that the
        /// deck (with the bucket) does not meet.</summary>
        private string Dead(Ctx x, DeckReport rep, Delta d, ulong bucketEnablers)
        {
            ulong only = d.K.Pay & ~d.K.En;
            foreach (var m in Mechanics.In(only))
                if (m.PayoffNeedsEnabler && rep.Enablers[m.Bit] == 0 && (bucketEnablers & m.Mask) == 0 && (x.Sources & m.Mask) == 0) return "no " + m.Id;
            if (x.ConditionCards.Contains(d.M.Id) && !x.MetCards.Contains(d.M.Id)) return "unmet condition";
            return null;
        }

        private void Conditions22(Ctx x, DeckReport rep)
        {
            x.ConditionCards = new HashSet<string>(StringComparer.Ordinal); x.MetCards = new HashSet<string>(StringComparer.Ordinal);
            var treasures = DeckConditions.TreasuresOf(x.Run);
            foreach (var m in x.Eligible)
            {
                List<DeckCondition> ks;
                if (!conditions22.TryGetValue(m.Id, out ks)) conditions22[m.Id] = ks = DeckConditions.Of(m.Card);
                if (ks.Count == 0) continue;
                x.ConditionCards.Add(m.Id);
                var deck = x.Run.Deck.Concat(new[] { m.Id }).ToList();
                if (ks.Any(k => DeckConditions.IsMet(k, deck, treasures, pool))) x.MetCards.Add(m.Id);
            }
            x.Specific = Specific(x.Run.HeroClasses);
            x.DeckIds = new HashSet<string>(x.Run.Deck, StringComparer.Ordinal);
            x.Sources = 0;
            foreach (var id in new[] { x.Run.HeroPowerId, x.Run.SignatureTreasureId }.Concat(x.Run.PassiveTreasures).Concat(x.Run.ActiveTreasures).Where(i => !string.IsNullOrEmpty(i)))
                x.Sources |= MechanicsOfSource(id).En;
        }

        // ---- score ---------------------------------------------------------------------------------------------------------

        private void Score22(Ctx x, DeckReport rep, Prepared p, Package b, IList<Delta> c)
        {
            double inner = (Pair22(p, rep, x.Specific, c[0], c[1]) + Pair22(p, rep, x.Specific, c[0], c[2]) + Pair22(p, rep, x.Specific, c[1], c[2])) / 3.0;
            double link = c.Average(d => d.Link);
            double mechanical = Math.Max(0, Math.Min(1, 0.5 * Math.Max(0, inner) + 0.75 * link + (b.Kind == Utility ? 0.18 : 0)));
            double win = c.Average(d => d.Win);
            double gaps = Math.Min(1, c.Sum(d => d.Gap) / 1.2);
            double curve = c.Average(d => d.Curve);
            int big = c.Count(d => d.M.Card.Cost >= 6);
            if (big == 3) curve *= 0.4;
            string histKey = b.Category + ":" + (b.Archetype ?? "");
            int seen = x.Run.BucketHistory.Count(h => h == histKey);
            double novelty = 1.0 / (1.0 + 0.6 * seen);
            double prior = c.Average(d => d.Prior);
            int classCards = c.Count(d => d.M.Card.Class != "NEUTRAL" && x.Run.HeroClasses.Contains(d.M.Card.Class));
            string comp = string.Join("|", c.Select(d => d.M.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
            bool exact = x.Run.BucketOffers.Any(o => o.Round < x.Round && o.Cards.Count > 0 && o.Composition == comp);
            double penalty = c.Sum(d => d.Penalty) + (exact ? 0.5 : 0) + (classCards == 0 && x.ClassCards > 20 ? 0.14 : 0)
                + 0.02 * x.Recent.Count(o => o.Template == b.Template);
            // the flex card may be weaker than the rest, but not a stranger: a card that fits neither its bucket nor the deck counts against it
            double best = c.Max(d => d.Fit), least = c.Min(d => d.Fit);
            int orphans = Enumerable.Range(0, 3).Count(i => c[i].Link < 0.12 && Enumerable.Range(0, 3).Where(j => j != i).All(j => Pair22(p, rep, x.Specific, c[i], c[j]) < 0.15));
            if (best > 0.2 && least < best * (1 - S22.FlexRatio)) penalty += 0.04;
            penalty += (b.Kind == Utility ? 0.02 : 0.06) * orphans;
            // scale: a tight bucket of the deck's own plan is near 1, a plain playable one near 0.5
            double raw = S22.Mechanical * mechanical + S22.WinCon * win + S22.Gaps * gaps + S22.Curve * curve + S22.Novelty * novelty + S22.Historical * prior;
            double v = 0.18 + 1.02 * raw + S22.ClassScore * classCards - penalty;
            if (b.Kind == Utility) v += 0.05; else if (b.Kind == NewPlan) v += 0.10 + 0.10 * Math.Max(0, inner); else if (b.Kind == Experiment) v += 0.08 + 0.06 * Math.Max(0, inner);
            v += 0.022 * Math.Min(9, c.Sum(d => DeckLinks(x, d.M)));
            b.Score = v;
            b.Parts["mechanical"] = mechanical; b.Parts["wincon"] = win; b.Parts["gaps"] = gaps; b.Parts["curve"] = curve; b.Parts["novelty"] = novelty; b.Parts["prior"] = prior;
            b.Parts["internal"] = inner; b.Parts["deckLink"] = link; b.Parts["penalty"] = penalty; b.Parts["class"] = classCards; b.Parts["orphans"] = orphans;
            b.Parts["links"] = c.Sum(d => DeckLinks(x, d.M)); b.Parts["anti"] = c.Sum(d => DeckAnti(x, d.M));
        }

        // ---- candidates ----------------------------------------------------------------------------------------------------

        private Delta Draw(Ctx x, Prepared p, DeckReport rep, List<Delta> chosen, Func<Delta, bool> fits, double sharp)
        {
            // the dozen best of the slot (fit plus synergy with the cards already chosen), one of them by weight
            var best = new List<KeyValuePair<double, Delta>>(13);
            foreach (var d in p.Cards)
            {
                if (x.Absent[d.Index] || x.Used.Contains(d.M.Id) || chosen.Contains(d) || !fits(d)) continue;
                double w = d.Fit;
                foreach (var c in chosen) w += 0.45 * Pair22(p, rep, x.Specific, c, d);
                w += 0.28 * x.Rng.NextDouble();
                if (best.Count < 20) best.Add(new KeyValuePair<double, Delta>(w, d));
                else
                {
                    int low = 0; for (int i = 1; i < best.Count; i++) if (best[i].Key < best[low].Key) low = i;
                    if (w > best[low].Key) best[low] = new KeyValuePair<double, Delta>(w, d);
                }
            }
            if (best.Count == 0) return null;
            double max = best.Max(k => k.Key);
            return x.Rng.WeightedDistinct(best, k => Math.Exp((k.Key - max) / sharp) * k.Value.M.Weight, 1)[0].Value;
        }

        /// <summary>Variety: a part of the legal cards sits out this screen, so the best cards of a deck do not come back every round.
        /// Cards of a plan mechanic with few cards (Plague, Excavate, Sludge ...) and small pools never sit out.</summary>
        private void Sample(Ctx x, DeckReport rep, Prepared p)
        {
            x.Absent = new bool[p.Cards.Count];
            if (p.Cards.Count < 40) return;
            double share = p.Cards.Count < 120 ? 0.5 : 1.0;   // a small pool (Mug, Chef) cannot spare as many
            // cards of the previous screen rest one round
            int before = x.Recent.Count == 0 ? -1 : x.Recent.Max(o => o.Round);
            var last = new HashSet<string>(x.Recent.Where(o => o.Round == before).SelectMany(o => o.Cards), StringComparer.Ordinal);
            ulong rare = 0;
            foreach (var id in rep.Main) { var m = Mechanics.Get(id); if (p.Cards.Count(d => (d.K.All & m.Mask) != 0) < 18) rare |= m.Mask; }
            for (int i = 0; i < x.Absent.Length; i++)
            {
                double roll = x.Rng.NextDouble();
                // scarce plan cards rest less often, but no card comes on every screen
                if (p.Cards[i].M.Weight <= 1.0) x.Absent[i] = roll < share * ((p.Cards[i].K.All & rare) == 0 ? S22.SitOut : S22.SitOutRare);
                if (last.Contains(p.Cards[i].M.Id)) x.Absent[i] = true;
            }
        }

        private static readonly string[] Templates22 = { "payoff_enabler_flex", "double_enabler_payoff", "support_triple", "bridge_engine_flex" };

        private Package Triple(Ctx x, Prepared p, DeckReport rep, string kind, Mechanic m, Mechanic m2, string template, double sharp)
        {
            var c = new List<Delta>(3); var roles = new List<string>();
            Func<Func<Delta, bool>, string, bool> slot = (f, role) =>
            {
                var d = Draw(x, p, rep, c, f, sharp);
                if (d == null) return false;
                c.Add(d); roles.Add(role); return true;
            };
            Func<Mechanic, Func<Delta, bool>> en = k => d => (d.K.En & k.Mask) != 0;
            Func<Mechanic, Func<Delta, bool>> pay = k => d => (d.K.Pay & k.Mask) != 0;
            Func<Mechanic, Func<Delta, bool>> any = k => d => (d.K.All & k.Mask) != 0;
            switch (template)
            {
                case "payoff_enabler_flex":
                    if (!slot(pay(m), "payoff:" + m.Id) && !slot(en(m), "enabler:" + m.Id)) return null;
                    if (!slot(en(m), "enabler:" + m.Id) && !slot(any(m), "any:" + m.Id)) return null;
                    if (!slot(d => true, "flex")) return null;
                    break;
                case "double_enabler_payoff":
                    if (!slot(en(m), "enabler:" + m.Id) || !slot(en(m), "enabler:" + m.Id)) return null;
                    if (!slot(pay(m), "payoff:" + m.Id) && !slot(any(m), "any:" + m.Id)) return null;
                    break;
                case "bridge_engine_flex":
                    ulong two = m.Mask | m2.Mask;
                    if (!slot(d => (d.K.All & two) == two, "bridge:" + m.Id + "+" + m2.Id) && !slot(any(m), "any:" + m.Id)) return null;
                    if (!slot(any(m2), "any:" + m2.Id)) return null;
                    if (!slot(d => (d.K.All & two) != 0, "flex") && !slot(d => true, "flex")) return null;
                    break;
                default:   // support_triple: what the deck lacks
                    for (int i = 0; i < 3; i++)
                    {
                        ulong want = m == null ? 0 : m.Mask;
                        bool first = i == 0 && want != 0;
                        if (!slot(d => first ? (d.K.En & want) != 0 : d.Gap > 0.08 || (d.K.En & SupportMask) != 0, "utility") && !slot(d => true, "flex")) return null;
                    }
                    break;
            }
            if (c.Count != 3) return null;
            string gate = Gate(x, rep, c);
            if (gate != null) { LastGated++; return null; }
            // the bucket is named after what two of its cards share; a mechanic without a title card gets its name from what the cards do
            string arch = null;
            foreach (var k in new[] { m2, m }.Where(k => k != null && k.Archetype != null && data.Archetype(k.Archetype) != null))
                if (c.Count(d => d.M.Touches(k.Archetype)) >= 2) { arch = k.Archetype; break; }
            if (arch == null && (m2 ?? m) != null) arch = "~" + (m2 == null ? m.Id : m.Id + "+" + m2.Id);
            if (kind == Utility) arch = m == null ? null : "~" + m.Id;
            var b = new Package { Kind = kind, Category = CategoryOf(kind), Template = "22:" + template + (m == null ? "" : ":" + m.Id), Archetype = arch };
            foreach (var d in c) b.Cards.Add(d.M);
            b.SlotRoles.AddRange(roles);
            var def = arch == null ? null : data.Archetype(arch);
            b.Label = def == null ? "PVPDR_Duels_Buckets_NCute" : def.LabelFor(currentClasses);
            b.Title = def != null ? def.Name : m == null ? "" : m.Name;
            Score22(x, rep, p, b, c);
            return b;
        }

        private static readonly Mechanic BigPlan = Mechanics.Get("big_minion");
        private static readonly ulong ImbueMask = Mechanics.Mask("imbue");
        private static readonly ulong SupportMask = Mechanics.Mask("draw") | Mechanics.Mask("removal") | Mechanics.Mask("control") | Mechanics.Mask("discover");

        private static string CategoryOf(string kind)
        {
            return kind == Direct ? "Archetype" : kind == Bridge ? "Bridge" : kind == Utility ? "Support" : kind == NewPlan ? "Wildcard" : "Experiment";
        }

        private static string KindOf(string category)
        {
            return category == "Archetype" || category == "Core" || category == "HeroSynergy" ? Direct : category == "Support" ? Utility : category == "Wildcard" ? NewPlan : Experiment;
        }

        private List<Package> Candidates22(Ctx x, DeckReport rep, Prepared p, StageDef stage)
        {
            var list = new List<Package>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            Action<Package> add = b =>
            {
                if (b == null) return;
                string k = string.Join("|", b.Cards.Select(m => m.Id).OrderBy(i => i, StringComparer.Ordinal).ToArray());
                if (keys.Add(k)) { Tag(b); list.Add(b); }
            };
            // what the eligible cards can do at all
            var en = new int[64]; var pay = new int[64];
            foreach (var d in p.Cards) foreach (var m in Mechanics.In(d.K.All)) { if ((d.K.En & m.Mask) != 0) en[m.Bit]++; if ((d.K.Pay & m.Mask) != 0) pay[m.Bit]++; }
            var main = rep.Main.Select(Mechanics.Get).Where(m => en[m.Bit] + pay[m.Bit] >= 2).ToList();
            var hero = Mechanics.In(x.Sources & ~DeckAnalyzers.RoleMask).Where(m => en[m.Bit] + pay[m.Bit] >= 3 && !main.Contains(m)).ToList();
            var present = Mechanics.All.Where(m => m.Package && rep.Share[m.Bit] > 0.06 && en[m.Bit] + pay[m.Bit] >= 3).OrderByDescending(m => rep.Share[m.Bit]).ThenBy(m => m.Bit).Take(8).ToList();
            var direct = main.Concat(hero).Concat(present).Distinct().ToList();
            var lacking = Mechanics.All.Where(m => rep.Deficit[m.Bit] > 0.05 && en[m.Bit] >= 1).OrderByDescending(m => rep.Deficit[m.Bit]).ThenBy(m => m.Bit).ToList();
            var fresh = Mechanics.All.Where(m => m.Package && rep.Share[m.Bit] < 0.10 && en[m.Bit] >= 3 && pay[m.Bit] >= 1 && !x.Blocked.Contains(m.Archetype ?? "")).ToList();
            var bridges = new List<KeyValuePair<Mechanic, Mechanic>>();
            foreach (var e in rep.Edges)
            {
                Mechanic a = Mechanics.Get(e.A), b = Mechanics.Get(e.B);
                if ((rep.Present & a.Mask) != 0 && en[b.Bit] + pay[b.Bit] >= 2) bridges.Add(new KeyValuePair<Mechanic, Mechanic>(a, b));
                else if ((rep.Present & b.Mask) != 0 && en[a.Bit] + pay[a.Bit] >= 2) bridges.Add(new KeyValuePair<Mechanic, Mechanic>(b, a));
            }
            foreach (var a in direct.Take(3)) foreach (var b in direct.Take(6)) if (a != b) bridges.Add(new KeyValuePair<Mechanic, Mechanic>(a, b));
            // a keyword trait (Taunt, Lifesteal, Hero Power ...) is a direction only for a deck that already leans on it
            Func<Mechanic, bool> leaned = m =>
            {
                var def = m.Archetype == null ? null : data.Archetype(m.Archetype);
                return def == null || !def.Generic || x.Profile.DeckOf(def.Id) >= 0.3 || x.Profile.HeroOf(def.Id) >= 1.5;
            };
            direct = direct.Where(leaned).ToList(); fresh = fresh.Where(m => { var def = m.Archetype == null ? null : data.Archetype(m.Archetype); return def == null || !def.Generic; }).ToList();
            bridges = bridges.Where(b => leaned(b.Key) && leaned(b.Value)).ToList();
            Func<Mechanic, double> dw = m => ((rep.MainMask & m.Mask) != 0 ? 1.0 : 0.35) * (0.15 + rep.Share[m.Bit] * 2) / (1.0 + 0.5 * x.Run.BucketHistory.Count(h => h == "Archetype:" + (m.Archetype ?? m.Id)));
            // the package's template mix: payoff+enabler+flex 55 %, double enabler 15 %, support 15 %, bridge 15 %
            for (int i = 0; i < 4 * S22.MaxCandidates && list.Count < S22.MaxCandidates; i++)
            {
                double r = x.Rng.NextDouble(), q = x.Rng.NextDouble();
                if (r < 0.15) { var m = lacking.Count == 0 ? null : x.Rng.WeightedDistinct(lacking, k => 0.1 + rep.Deficit[k.Bit], 1)[0]; add(Triple(x, p, rep, Utility, m, null, Templates22[2], 0.25)); }
                else if (r < 0.32 && bridges.Count > 0) { var b = bridges[x.Rng.Next(bridges.Count)]; add(Triple(x, p, rep, Bridge, b.Key, b.Value, Templates22[3], 0.22)); }
                else if (r < 0.72 && direct.Count > 0) { var m = x.Rng.WeightedDistinct(direct, dw, 1)[0]; add(Triple(x, p, rep, Direct, m, null, q < 0.79 ? Templates22[0] : Templates22[1], 0.26)); }
                else if (r < 0.87 && fresh.Count > 0) { var m = fresh[x.Rng.Next(fresh.Count)]; add(Triple(x, p, rep, NewPlan, m, null, q < 0.6 ? Templates22[0] : Templates22[1], 0.25)); }
                else
                {
                    var wild = Mechanics.All.Where(k => k.Package && en[k.Bit] + pay[k.Bit] >= 3 && !x.Blocked.Contains(k.Archetype ?? "") && leaned(k)).ToList();
                    if (wild.Count > 0) add(Triple(x, p, rep, Experiment, wild[x.Rng.Next(wild.Count)], null, Templates22[0], 0.6));
                }
            }
            // curated packages of archetypes the deck plays (Imbue, Armor, Burn, Freeze, Deathrattle army ...)
            var known = p.Cards.ToDictionary(d => d.M.Id, d => d, StringComparer.Ordinal);
            foreach (var t in data.Templates.Where(t => data.Archetype(t.Archetype ?? "") != null && x.ByArch.ContainsKey(t.Archetype) && (x.Profile.DeckOf(t.Archetype) >= 0.15 || x.Profile.HeroOf(t.Archetype) >= 1.5)))
            {
                var b = Fill(x, t, t.Archetype, null);
                if (b == null || !b.Cards.All(m => known.ContainsKey(m.Id))) continue;
                var c = b.Cards.Select(m => known[m.Id]).ToList();
                if (Gate(x, rep, c) != null) { LastGated++; continue; }
                b.Kind = Direct; b.Category = t.Category; b.Title = Title(t, t.Archetype); b.Label = Label(t.Archetype, t);
                Score22(x, rep, p, b, c);
                b.Score += 0.06;
                add(b);
            }
            // the curated templates stay: Hero Power packages, expansion and custom packages, the Legendary Boom, the support kits
            var byId = known;
            foreach (var category in new[] { "HeroSynergy", "Expansion", "LegendaryBoom", "Custom" })
            {
                if (category == "LegendaryBoom" && (x.Run.LegendaryBoomOffers >= data.LegendaryBoomMaxPerRun || x.Run.Wins < data.LegendaryBoomMinWins || x.Rng.NextDouble() > 0.35)) continue;
                if (category == "Custom" && !x.Eligible.Any(m => m.Custom)) continue;
                double w; if (stage != null && stage.Weights.TryGetValue(category, out w) && w <= 0) continue;
                foreach (var b in BuildMany(x, category, 1))
                {
                    Delta d0, d1, d2;
                    if (!byId.TryGetValue(b.Cards[0].Id, out d0) || !byId.TryGetValue(b.Cards[1].Id, out d1) || !byId.TryGetValue(b.Cards[2].Id, out d2)) continue;
                    var c = new[] { d0, d1, d2 };
                    if (Gate(x, rep, c) != null) { LastGated++; continue; }
                    b.Kind = KindOf(category); b.Parts.Clear();
                    Score22(x, rep, p, b, c);
                    if (category == "LegendaryBoom") b.Score += 0.12;
                    add(b);
                }
            }
            DualCandidates(x, rep, p, add);   // 0.35: cross-class templates for a dual-class hero (no-op otherwise)
            return list;
        }

        // ---- offer ----------------------------------------------------------------------------------------------------------

        private List<Package> Choose22(Ctx x, RunState run, int round, long seed, StageDef stage)
        {
            var rep = Report(run, round);
            LastReport = rep; LastGated = 0; LastFallback = "";
            Conditions22(x, rep);
            var p = Prepare(x, rep);
            Sample(x, rep, p);
            var all = Candidates22(x, rep, p, stage);
            if (all.Count < S22.MinCandidates) { x.Absent = new bool[p.Cards.Count]; all = Candidates22(x, rep, p, stage); LastFallback = "whole pool"; }
            LastCandidates = all.Count;
            var chosen = new List<Package>();
            // soft preference of the kinds by stage: early decks want their plan, late decks may look around
            double late = Math.Min(1, run.Wins / 9.0);
            Func<string, double> kindWeight = k => k == Direct ? 1.0 - 0.25 * late : k == Bridge ? 0.75 : k == Utility ? 0.70 : k == NewPlan ? 0.30 + 0.30 * late : 0.25 + 0.25 * late;
            for (int slot = 0; slot < rules.BucketCount; slot++)
            {
                var pickable = all.Where(b => !chosen.Contains(b) && !(b.Archetype != null && chosen.Any(q => q.Archetype == b.Archetype)) && !b.Cards.Any(m => chosen.Any(q => q.Cards.Contains(m)))).ToList();
                if (pickable.Count == 0) break;
                // no template twice on a screen while another is there
                var otherTemplate = pickable.Where(b => !chosen.Any(q => q.Template == b.Template)).ToList();
                if (otherTemplate.Count > 0) pickable = otherTemplate;
                // the first bucket serves the deck's plan whenever one exists; after that the kinds are only a preference
                if (slot == 0) { var plan = pickable.Where(b => b.Kind == Direct || b.Kind == Bridge).ToList(); if (plan.Count > 0) pickable = plan; }
                else if (chosen.All(q => q.Kind == Direct)) { var other = pickable.Where(b => b.Kind != Direct).ToList(); if (other.Count > 0) pickable = other; }
                Func<Package, double> value = b =>
                {
                    double v = b.Score + S22.CategoryWeight * kindWeight(b.Kind);
                    foreach (var q in chosen)
                    {
                        if (q.Kind == b.Kind) v -= 0.08;
                        v -= S22.SharedMechanicPenalty * Similarity(b, q);
                    }
                    return v;
                };
                var good = pickable.Where(b => b.Score >= S22.MinQuality).ToList();
                if (good.Count < 3) { good = pickable; LastFallback = "quality floor relaxed"; }
                var top = good.Select(b => new KeyValuePair<Package, double>(b, value(b))).OrderByDescending(k => k.Value).ThenBy(k => k.Key.Template, StringComparer.Ordinal)
                    .ThenBy(k => k.Key.Cards[0].Id, StringComparer.Ordinal).Take(S22.TopN).ToList();
                double max = top[0].Value;
                var pick = x.Rng.WeightedDistinct(top, k => Math.Exp((k.Value - max) / S22.Temperature), 1)[0].Key;
                pick.Parts["rank"] = top.FindIndex(k => k.Key == pick) + 1; pick.Parts["choice"] = slot; pick.Role = pick.Kind;
                chosen.Add(pick);
                foreach (var m in pick.Cards) x.Used.Add(m.Id);
            }
            EnsurePlan(x, rep, p, all, chosen);   // 0.35.1: a committed narrow package (Leylines, Excavate, Herald ...) keeps a bucket
            EnsureMixed(x, all, chosen);   // 0.35: a dual-class screen shows a genuinely mixed bucket when one passes the quality floor
            Log.Add("round " + round + " " + rep.Describe());
            Log.Add("round " + round + " candidates " + all.Count + " (" + string.Join(", ", all.GroupBy(b => b.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + " " + g.Count()).ToArray()) + "), gated " + LastGated
                + ", report cache " + Reports.Hits + "/" + (Reports.Hits + Reports.Misses) + (LastFallback.Length > 0 ? ", " + LastFallback : ""));
            if (all.Count < S22.MinCandidates) Log.Add("round " + round + " scarcity: " + all.Count + " of " + S22.MinCandidates + " candidates from " + x.Eligible.Count + " legal cards (report " + rep.Hash.Substring(0, 8) + ", gated " + LastGated + ")");
            return chosen;
        }

        /// <summary>Tests / diagnostics: every candidate with its score (no run change, no pick).</summary>
        public List<Package> Candidates(RunState run, int round, long seed)
        {
            var x = NewCtx(run, round, seed, "buckets-22", true);
            var rep = Report(run, round);
            Conditions22(x, rep);
            var p = Prepare(x, rep);
            x.Absent = new bool[p.Cards.Count];
            return Candidates22(x, rep, p, data.Stage(run.Wins));
        }
    }
}
