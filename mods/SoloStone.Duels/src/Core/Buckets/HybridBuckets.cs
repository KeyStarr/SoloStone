using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>What Hybrid Buckets knows about one card: independent dimensions (set, archetypes it enables, archetypes it pays
    /// off, roles, mechanics). Derived from the engine card data (class, set, cost, rarity, tribes, keywords, school, type,
    /// text) plus curated overrides; custom cards add their registered tags.</summary>
    public sealed class CardMeta
    {
        public PoolCard Card;
        public readonly HashSet<string> Archetypes = new HashSet<string>(StringComparer.Ordinal);   // enables
        public readonly HashSet<string> Payoffs = new HashSet<string>(StringComparer.Ordinal);      // pays off
        public readonly HashSet<string> Roles = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> Mechanics = new HashSet<string>(StringComparer.Ordinal);
        public bool Custom; public string CustomExpansion; public double Weight = 1.0;
        public bool Touches(string arch) { return Archetypes.Contains(arch) || Payoffs.Contains(arch); }
        public IEnumerable<string> AllArchetypes { get { return Archetypes.Concat(Payoffs).Distinct(); } }
        public string Id { get { return Card.Id; } }
    }

    /// <summary>The run as the generator sees it: archetype strengths (deck + hero + treasures), curve and role needs.</summary>
    public sealed class DeckProfile
    {
        public readonly Dictionary<string, double> Deck = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly Dictionary<string, double> Hero = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly Dictionary<string, double> Needs = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> RoleCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        public double AverageCost;
        public int Size;
        public double DeckOf(string a) { double v; return Deck.TryGetValue(a, out v) ? v : 0; }
        public double HeroOf(string a) { double v; return Hero.TryGetValue(a, out v) ? v : 0; }
        public string Describe()
        {
            return "deck[" + string.Join(", ", Deck.OrderByDescending(k => k.Value).Take(6).Select(k => k.Key + " " + k.Value.ToString("0.00")).ToArray()) + "] hero["
                + string.Join(", ", Hero.OrderByDescending(k => k.Value).Take(6).Select(k => k.Key + " " + k.Value.ToString("0.0")).ToArray()) + "] needs["
                + string.Join(", ", Needs.Where(k => k.Value > 0).OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value.ToString("0.0")).ToArray()) + "] avgCost " + AverageCost.ToString("0.0");
        }
    }

    /// <summary>One candidate three-card package with its score components.</summary>
    public sealed class Package
    {
        public string Category, Archetype, Template, Title, Label;
        /// <summary>0.33 Buckets 2.2: direct, bridge, utility, new plan, experiment (null: 0.25 generator, Fabled, Empty).</summary>
        public string Kind;
        public readonly List<CardMeta> Cards = new List<CardMeta>();
        public readonly List<string> SlotRoles = new List<string>();
        public readonly Dictionary<string, double> Parts = new Dictionary<string, double>(StringComparer.Ordinal);
        public double Score;
        /// <summary>0.25: the card ids the bucket adds when they differ from Cards (Fabled: the Fabled card plus its companions;
        /// empty bucket: none). Null = the ids of Cards.</summary>
        public List<string> Ids;
        /// <summary>0.25: strategic role on the screen (A core synergy, B functional support, C strategic alternative, Fabled, Empty)
        /// and the archetype tags of its cards (primary: touched by 2+ cards).</summary>
        public string Role;
        public List<string> PrimaryTags = new List<string>(), SecondaryTags = new List<string>();
        /// <summary>0.31: deck conditions this package would break (a last resort, see Offer).</summary>
        public List<string> Breaks = new List<string>();
        public List<string> CardIds { get { return Ids ?? Cards.Select(m => m.Id).ToList(); } }
        public string Explain()
        {
            return (Kind == null ? "" : Kind + " / ") + Category + " / " + (Archetype ?? "-") + " / " + Template + (Role != null ? " / role " + Role : "") + " | score " + Score.ToString("0.00") + " ("
                + string.Join(", ", Parts.Select(p => p.Key + " " + p.Value.ToString("0.00")).ToArray()) + ") | "
                + (CardIds.Count == 0 ? "no cards" : string.Join("; ", Cards.Select((c, i) => c.Id + " " + c.Card.Name + " [" + (i < SlotRoles.Count ? SlotRoles[i] : "") + "]").ToArray())
                    + (Ids != null && Ids.Count > Cards.Count ? " + " + string.Join(", ", Ids.Skip(Cards.Count).ToArray()) : ""));
        }
    }

    /// <summary>
    /// Hybrid Buckets 1.0 - the Duels card-bucket generator. Offline, deterministic (run seed + round), data-driven
    /// (BucketData). Steps: eligibility index (cached per pool) -> deck/hero profile -> per category, templates instantiated for
    /// archetypes and filled slot by slot (weighted by synergy with the cards already chosen) -> package score (internal
    /// pairwise synergy, deck, hero/treasure signals, curve, roles, novelty, penalties, controlled randomness) -> three
    /// distinct categories chosen by stage weights, best shortlisted package of each picked with weighted randomness.
    /// It never enumerates all three-card combinations: each package is built greedily from a shortlist of each slot.
    /// </summary>
    public sealed partial class HybridBucketGenerator
    {
        private readonly CardPool pool;
        private readonly BucketData data;
        private readonly DuelsRules rules;
        private List<CardMeta> all;
        private static readonly Regex Tags = new Regex("<[^>]+>|\\[x\\]|\\$|#", RegexOptions.Compiled);
        private static readonly Regex DealDamage = new Regex("deal \\d+ damage", RegexOptions.Compiled);

        /// <summary>Card text of a non-pool card (hero powers, treasures, passives) for hero signals; set by the plugin/tests.</summary>
        public Func<string, string> CardText;
        /// <summary>Resolves a custom card id to a PoolCard (engine card, implemented, client-known) or null.</summary>
        public Func<string, PoolCard> ResolveCustom;
        public readonly List<string> Log = new List<string>();

        public HybridBucketGenerator(CardPool pool, BucketData data, DuelsRules rules)
        {
            this.pool = pool; this.data = data; this.rules = rules;
        }

        public BucketData Data { get { return data; } }
        /// <summary>0.30: the pool the generator describes (build-aware virtual opponents use the same card classifier).</summary>
        public CardPool Pool { get { return pool; } }

        // ---- metadata ---------------------------------------------------------------------------------------------------

        public static string Plain(string text) { return Tags.Replace(text ?? "", "").Replace('_', ' ').Replace("\n", " ").ToLowerInvariant(); }

        public CardMeta Describe(PoolCard c, CustomCardDef custom)
        {
            var m = new CardMeta { Card = c };
            string t = Plain(c.Text);
            var engineMech = TreasureEligibility.MechanicsOfId == null ? null : TreasureEligibility.MechanicsOfId(c.Id);
            foreach (var a in data.Archetypes)
            {
                bool enables = a.Keywords.Any(c.Keywords.Contains) || a.Races.Any(r => c.Races.Contains(r)) || (c.SpellSchool.Length > 0 && a.Schools.Contains(c.SpellSchool))
                    || a.Types.Contains(c.Type) || a.Text.Any(t.Contains) || (a.MinionMaxCost >= 0 && c.Type == "MINION" && c.Cost <= a.MinionMaxCost)
                    || (engineMech != null && a.Mechanics.Any(engineMech.Contains));
                if (enables) m.Archetypes.Add(a.Id);
                if (a.PayoffText.Any(p => t.Contains(p)) && (!enables || t.Contains("whenever") || t.Contains("after") || t.Contains("for each") || t.Contains("your ")))
                    m.Payoffs.Add(a.Id);
            }
            // mechanics
            if (t.Contains("summon")) m.Mechanics.Add("summon");
            if (t.Contains("draw")) m.Mechanics.Add("draw");
            if (c.Keywords.Contains("DISCOVER") || t.Contains("discover")) m.Mechanics.Add("discover");
            if (DealDamage.IsMatch(t) || t.Contains("damage")) m.Mechanics.Add("damage");
            if (t.Contains("restore") || c.Keywords.Contains("LIFESTEAL")) m.Mechanics.Add("heal");
            if (c.Keywords.Contains("FREEZE") || t.Contains("freeze")) m.Mechanics.Add("freeze");
            if (t.Contains("give") && t.Contains("+")) m.Mechanics.Add("buff");
            if (t.Contains("discard")) m.Mechanics.Add("discard");
            if (t.Contains("transform")) m.Mechanics.Add("transform");
            if (t.Contains("to your hand") || t.Contains("get a ") || t.Contains("add a")) m.Mechanics.Add("generate");
            if (t.Contains("copy") || t.Contains("copies")) m.Mechanics.Add("copy");
            if (t.Contains("destroy")) m.Mechanics.Add("destroy");
            if (t.Contains("armor")) m.Mechanics.Add("armor");
            if (c.Type == "SPELL") m.Mechanics.Add("spell");
            if (t.Contains("all enemy minions") || t.Contains("all minions") || t.Contains("all enemies") || t.Contains("all other minions")) m.Mechanics.Add("aoe");
            // roles
            if (m.Archetypes.Count > 0) m.Roles.Add("enabler");
            if (m.Payoffs.Count > 0) m.Roles.Add("payoff");
            bool removal = (t.Contains("destroy") && (t.Contains("minion") || t.Contains("enemy"))) || (DealDamage.IsMatch(t) && (t.Contains("minion") || t.Contains("enem") || t.Contains("a character")))
                || (t.Contains("transform") && t.Contains("enemy"));
            if (removal && c.Type != "LOCATION") m.Roles.Add("removal");
            if (t.Contains("draw")) m.Roles.Add("draw");
            if (c.Keywords.Contains("TAUNT") || t.Contains("gain") && t.Contains("armor") || t.Contains("restore") || c.Keywords.Contains("DIVINE_SHIELD")) m.Roles.Add("defense");
            if (t.Contains("restore") || c.Keywords.Contains("LIFESTEAL")) m.Roles.Add("heal");
            if (c.Cost <= 3 && (c.Type == "MINION" || c.Type == "WEAPON" || c.Type == "SPELL" && removal)) m.Roles.Add("tempo");
            if (c.Keywords.Contains("RUSH")) m.Roles.Add("tempo");
            if ((c.Type == "MINION" && c.Cost >= 6) || t.Contains("charge") || t.Contains("enemy hero")) m.Roles.Add("finisher");
            if (m.Mechanics.Contains("discover") || m.Mechanics.Contains("generate") || (m.Mechanics.Contains("summon") && c.Cost >= 3) || c.IsLegendary) m.Roles.Add("value");
            if ((c.IsLegendary || c.Rarity == "EPIC") && (m.Payoffs.Count > 0 || m.Archetypes.Count > 0 && t.Contains("whenever") || t.Contains("after you"))) m.Roles.Add("core");
            if (m.Payoffs.Count > 0 && (t.Contains("whenever") || t.Contains("after you") || t.Contains("for each"))) m.Roles.Add("core");
            m.Roles.Add("support");
            // curated overrides
            CardOverride o;
            if (data.Overrides.TryGetValue(c.Id, out o))
            {
                foreach (var a in o.AddArchetypes) m.Archetypes.Add(a);
                foreach (var a in o.RemoveArchetypes) { m.Archetypes.Remove(a); m.Payoffs.Remove(a); }
                foreach (var r in o.AddRoles) m.Roles.Add(r);
                foreach (var r in o.RemoveRoles) m.Roles.Remove(r);
            }
            if (custom != null)
            {
                m.Custom = true; m.CustomExpansion = custom.Expansion; m.Weight = custom.Weight;
                foreach (var a in custom.Archetypes) m.Archetypes.Add(a);
                foreach (var r in custom.Roles) m.Roles.Add(r);
                foreach (var x in custom.Mechanics) m.Mechanics.Add(x);
            }
            return m;
        }

        /// <summary>Metadata of the whole Duels pool (built once per generator) plus the registered custom cards.</summary>
        public List<CardMeta> Index()
        {
            if (all != null) return all;
            lock (warm)
            {
                if (all == null) all = BuildIndex();
                return all;
            }
        }

        private readonly object warm = new object();

        private List<CardMeta> BuildIndex()
        {
            var list = new List<CardMeta>();
            foreach (var c in pool.All.Where(c => c.Implemented && c.Collectible && c.StandardLegal)) list.Add(Describe(c, null));
            if (data.CustomEnabled && ResolveCustom != null)
                foreach (var cc in data.CustomCards.Where(x => data.CustomExpansionsEnabled.Contains(x.Expansion)))
                {
                    if (list.Any(x => x.Id == cc.CardId)) { Log.Add("custom " + cc.CardId + " duplicates an existing card; skipped"); continue; }
                    PoolCard pc = null;
                    try { pc = ResolveCustom(cc.CardId); } catch (Exception) { }
                    if (pc == null || !pc.Implemented) { Log.Add("custom " + cc.CardId + " not usable (no client/engine card or no script)"); continue; }
                    list.Add(Describe(pc, cc));
                }
            return list;
        }

        /// <summary>Cards a bucket may offer to this run: the Duels singles rules (class, Standard, implemented, deny list incl.
        /// Rafaam, no Fabled singles), Death Knight runes, no owned Legendary, no Quests unless configured, enabled sets.</summary>
        public List<CardMeta> Eligible(RunState run)
        {
            var allowed = new HashSet<string>(pool.EligibleSingles(run.HeroClasses).Select(c => c.Id), StringComparer.Ordinal);
            var inDeck = new HashSet<string>(run.Deck, StringComparer.Ordinal);
            bool runes = CardPool.UsesRunes(run.HeroClasses) && RewardGenerator.BucketsFollowRunes;
            var result = new List<CardMeta>();
            foreach (var m in Index())
            {
                var c = m.Card;
                CardOverride o; if (data.Overrides.TryGetValue(c.Id, out o) && o.Exclude) continue;
                if (pool.Format.Deny.Contains(c.Id)) continue;
                if (m.Custom) { if (!(c.Class == "NEUTRAL" || run.HeroClasses.Contains(c.Class))) continue; }
                else
                {
                    if (!allowed.Contains(c.Id)) continue;
                    if (!data.SetEnabled(c.Set)) continue;
                }
                if (c.IsQuest && !data.AllowQuests) continue;
                if (c.IsLegendary && inDeck.Contains(c.Id)) continue;
                if (runes && !m.Custom && !pool.FitsRunes(run.Deck, c.Id)) continue;
                result.Add(m);
            }
            return result;
        }

        // ---- profile ----------------------------------------------------------------------------------------------------

        public DeckProfile Profile(RunState run)
        {
            var p = new DeckProfile();
            var byId = Index().ToDictionary(m => m.Id, m => m, StringComparer.Ordinal);
            var deck = run.Deck.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            p.Size = deck.Count;
            p.AverageCost = deck.Count == 0 ? 3 : deck.Average(m => m.Card.Cost);
            foreach (var m in deck)
            {
                foreach (var a in m.Archetypes) p.Deck[a] = p.DeckOf(a) + 1.0;
                foreach (var a in m.Payoffs) p.Deck[a] = p.DeckOf(a) + 0.7;
                foreach (var r in m.Roles) { int n; p.RoleCounts.TryGetValue(r, out n); p.RoleCounts[r] = n + 1; }
            }
            foreach (var k in p.Deck.Keys.ToList()) p.Deck[k] = p.Deck[k] / Math.Max(6.0, deck.Count);
            // hero, Signature Treasure, Passive and Active Treasures: archetype signals from their text + registry signals
            Action<string, double> signal = (id, weight) =>
            {
                if (string.IsNullOrEmpty(id)) return;
                string text = Plain(CardText == null ? "" : CardText(id));
                foreach (var a in data.Archetypes)
                {
                    double w = 0;
                    if (a.Text.Any(text.Contains) || a.PayoffText.Any(text.Contains) || a.Keywords.Any(k => text.Contains(k.ToLowerInvariant().Replace("_", " ")))
                        || a.Races.Any(r => text.Contains(r.ToLowerInvariant()))) w += weight;
                    double s; if (a.Signals.TryGetValue(id, out s)) w += s;
                    if (w > 0) p.Hero[a.Id] = p.HeroOf(a.Id) + w;
                }
            };
            signal(run.HeroPowerId, 2.0);
            signal(run.SignatureTreasureId, 1.5);
            foreach (var id in run.PassiveTreasures) signal(id, 1.0);
            foreach (var id in run.ActiveTreasures) signal(id, 0.5);
            // needs (Support): what the deck lacks
            Func<string, int> roles = r => { int n; return p.RoleCounts.TryGetValue(r, out n) ? n : 0; };
            int early = deck.Count(m => m.Card.Cost <= 2), mid = deck.Count(m => m.Card.Cost >= 3 && m.Card.Cost <= 4);
            p.Needs["early"] = Math.Max(0, 4 - early) * 0.8;
            p.Needs["draw"] = Math.Max(0, 2 - roles("draw")) * 1.0;
            p.Needs["removal"] = Math.Max(0, 3 - roles("removal")) * 0.8;
            p.Needs["defense"] = Math.Max(0, 2 - roles("defense")) * 0.6;
            p.Needs["curve"] = Math.Max(0, 3 - mid) * 0.5 + (p.AverageCost > 4.5 ? 1.0 : 0);
            p.Needs["reach"] = Math.Max(0, 1 - roles("finisher")) * 0.6;
            p.Needs["clear"] = deck.Any(m => m.Mechanics.Contains("aoe")) ? 0 : 0.6;
            return p;
        }

        // ---- package building ---------------------------------------------------------------------------------------------

        private sealed class Ctx
        {
            public RunState Run; public DeckProfile Profile; public List<CardMeta> Eligible; public DuelsRandom Rng; public HashSet<string> Used;
            public Dictionary<string, List<CardMeta>> ByArch;
            public bool UsesRunes;
            public int ClassCards;   // eligible cards of the hero's class (class identity expected when there are many)
            public HashSet<string> DeckSet;   // 0.24: deck + treasures (validated links)
            public int Round;                 // 0.25: the round being offered (reward history)
            public List<BucketOfferRecord> Recent;   // 0.25: bucket offers of the last HistoryWindow rounds
            public List<DeckCondition> Protect = new List<DeckCondition>();   // 0.31: deck conditions the run meets and must keep
            // 0.33 Buckets 2.2
            public HashSet<string> Blocked = new HashSet<string>(StringComparer.Ordinal), ConditionCards, MetCards, DeckIds;
            public double[] Specific; public ulong Sources; public bool[] Absent;
            public Dictionary<string, double> LinkCache = new Dictionary<string, double>(StringComparer.Ordinal); public Dictionary<string, int> AntiCache = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        private static bool CostOk(SlotDef s, PoolCard c) { return (s.MinCost < 0 || c.Cost >= s.MinCost) && (s.MaxCost < 0 || c.Cost <= s.MaxCost); }

        private bool Matches(CardMeta m, string role, string arch, SlotDef s)
        {
            if (!CostOk(s, m.Card)) return false;
            if (!string.IsNullOrEmpty(s.Mechanic) && !m.Mechanics.Contains(s.Mechanic)) return false;
            switch (role)
            {
                case "enabler": return arch != null ? m.Archetypes.Contains(arch) : m.Archetypes.Count > 0;
                case "payoff": return arch != null ? m.Payoffs.Contains(arch) : m.Payoffs.Count > 0;
                case "core": return m.Roles.Contains("core") && (arch == null || m.Touches(arch));
                case "legendary": return m.Card.IsLegendary && (arch == null || m.Touches(arch));
                default: return m.Roles.Contains(role) && (arch == null || m.Touches(arch));
            }
        }

        private double Pair(CardMeta a, CardMeta b)
        {
            double s = 0;
            foreach (var x in a.Archetypes) { if (b.Archetypes.Contains(x)) s += 1.0; if (b.Payoffs.Contains(x)) s += 1.5; }
            foreach (var x in a.Payoffs) if (b.Archetypes.Contains(x)) s += 1.5;
            s += a.Mechanics.Count(b.Mechanics.Contains) * 0.25;
            if (a.Card.Class != "NEUTRAL" && a.Card.Class == b.Card.Class) s += 0.2;
            // 0.24: validated card-to-card links (engine-confirmed 2.0, exact-text rule 1.0); conflicts count against
            int level = data.LinkLevel(a.Id, b.Id);
            if (level == 1) s += data.Score("linkEngine", 2.0); else if (level == 2) s += data.Score("linkText", 1.0);
            if (data.Anti(a.Id, b.Id)) s -= data.Score("antiPair", 2.0);
            return s;
        }

        /// <summary>0.24: validated links between a candidate card and the run's deck (and its treasures): payoffs in the deck
        /// this card enables, enablers in the deck this card pays off. Engine-confirmed links count double.</summary>
        private double DeckLinks(Ctx x, CardMeta m)
        {
            if (x.DeckSet == null) return 0;
            List<BucketData.Link> links;
            if (!data.LinksByCard.TryGetValue(m.Id, out links)) return 0;
            double s;
            if (x.LinkCache.TryGetValue(m.Id, out s)) return s;   // 0.33: the same card is weighed many times per offer
            s = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var l in links)
            {
                string other = l.Enabler == m.Id ? l.Payoff : l.Enabler;
                if (other == m.Id || !x.DeckSet.Contains(other) || !seen.Add(other)) continue;
                s += l.Level == 1 ? 1.0 : 0.5;
            }
            x.LinkCache[m.Id] = s;
            return s;
        }

        /// <summary>0.24: conflicts with the deck: a card whose deck rule the deck breaks (or the reverse), or a known conflicting pair.</summary>
        private int DeckAnti(Ctx x, CardMeta m)
        {
            if (x.DeckSet == null) return 0;
            int n;
            if (x.AntiCache.TryGetValue(m.Id, out n)) return n;
            n = x.DeckSet.Count(d => data.Anti(m.Id, d));
            string rule;
            if (data.AntiRules.TryGetValue(m.Id, out rule) && DeckBreaks(x, rule)) n++;
            foreach (var d in x.DeckSet)
                if (data.AntiRules.TryGetValue(d, out rule) && CardBreaks(m, rule, x)) { n++; break; }
            x.AntiCache[m.Id] = n;
            return n;
        }

        private bool DeckBreaks(Ctx x, string rule)
        {
            if (rule == "*MINION*") return x.Run.Deck.Any(id => { var c = pool.Get(id); return c != null && c.Type == "MINION"; });
            if (rule == "*SPELL*") return x.Run.Deck.Any(id => { var c = pool.Get(id); return c != null && c.Type == "SPELL"; });
            if (rule == "*DUPLICATE*") return x.Run.Deck.GroupBy(id => id).Any(g => g.Count() > 1);
            return false;
        }

        private static bool CardBreaks(CardMeta m, string rule, Ctx x)
        {
            if (rule == "*MINION*") return m.Card.Type == "MINION";
            if (rule == "*SPELL*") return m.Card.Type == "SPELL";
            if (rule == "*DUPLICATE*") return x.Run.Deck.Contains(m.Id);
            return false;
        }

        private string Resolve(string slotArch, string arch, string arch2)
        {
            if (slotArch == null) return null;
            if (slotArch == "$") return arch;
            if (slotArch == "#1") return arch;
            if (slotArch == "#2") return arch2;
            return slotArch;
        }

        /// <summary>Fills a template's slots in order: each slot picks from its matching cards (unused, not already in the
        /// package), weighted by synergy with the cards already chosen. Null when a required slot has no card.</summary>
        private Package Fill(Ctx x, TemplateDef t, string arch, string arch2)
        {
            var p = new Package { Category = t.Category, Template = t.Id, Archetype = arch };
            foreach (var s in t.Slots)
            {
                CardMeta pick = null; string usedRole = s.Role;
                foreach (var attempt in new[] { new { Role = s.Role, Arch = Resolve(s.Archetype, arch, arch2) },
                                               new { Role = s.FallbackRole, Arch = Resolve(s.FallbackArchetype ?? s.Archetype, arch, arch2) } })
                {
                    if (attempt.Role == null) continue;
                    var cands = x.Eligible.Where(m => !x.Used.Contains(m.Id) && !p.Cards.Any(c => c.Id == m.Id) && Matches(m, attempt.Role, attempt.Arch, s) && RunesFit(x, p, m) && KeepsConditions(x, p, m)).ToList();
                    if (cands.Count == 0) { if (!s.Optional) break; continue; }
                    var shortlist = cands.OrderByDescending(m => Weight(x, p, m, arch)).ThenBy(m => m.Id, StringComparer.Ordinal).Take(12).ToList();
                    pick = x.Rng.WeightedDistinct(shortlist, m => Weight(x, p, m, arch), 1).FirstOrDefault();
                    usedRole = attempt.Role;
                    if (pick != null) break;
                }
                if (pick == null) return null;
                p.Cards.Add(pick); p.SlotRoles.Add(usedRole + (Resolve(s.Archetype, arch, arch2) != null ? ":" + Resolve(s.Archetype, arch, arch2) : ""));
            }
            return p.Cards.Count == 3 ? p : null;
        }

        /// <summary>0.31: single cards that break a condition are not in x.Eligible; this catches what only breaks together (two
        /// reprints of one card in a deck without duplicates).</summary>
        private bool KeepsConditions(Ctx x, Package p, CardMeta m)
        {
            if (p.Cards.Count == 0 || !x.Protect.Any(k => k.Unique)) return true;
            return !p.Cards.Any(c => c.Card.Name == m.Card.Name);
        }

        /// <summary>Death Knight: the deck plus the package's cards so far plus this card must stay within 3 runes (a card that fits
        /// alone can break the deck together with another card of the same package).</summary>
        private bool RunesFit(Ctx x, Package p, CardMeta m)
        {
            if (!x.UsesRunes || m.Custom) return true;
            return pool.FitsRunes(x.Run.Deck.Concat(p.Cards.Select(c => c.Id)).ToList(), m.Id);
        }

        private double Weight(Ctx x, Package p, CardMeta m, string arch)
        {
            double w = 1.0 * m.Weight;
            foreach (var c in p.Cards) w += Pair(m, c);
            foreach (var a in m.AllArchetypes) w += x.Profile.DeckOf(a) * 2.0 + x.Profile.HeroOf(a) * 0.3;
            if (arch != null && m.Touches(arch)) w += 1.0;
            if (m.Card.Class != "NEUTRAL" && x.Run.HeroClasses.Contains(m.Card.Class)) w *= 1.0 + data.Score("classWeight", 1.5);   // class cards first
            if (m.Card.Type == "MINION" && m.Card.Cost >= 6 && (arch == null || !m.Payoffs.Contains(arch))) w *= 0.6;              // big generic minions
            if (x.Run.Deck.Contains(m.Id)) w *= 0.35;   // duplicate penalty (duplicates stay possible, as before)
            w += data.Score("deckLinkWeight", 0.8) * Math.Min(3.0, DeckLinks(x, m));   // 0.24: linked to the deck's cards
            if (DeckAnti(x, m) > 0) w *= 0.2;                                          // 0.24: conflicts with the deck
            return Math.Max(0.05, w);
        }

        private void ScorePackage(Ctx x, Package p)
        {
            var c = p.Cards;
            double internalSyn = (Pair(c[0], c[1]) + Pair(c[0], c[2]) + Pair(c[1], c[2])) / 3.0;
            int orphans = Enumerable.Range(0, 3).Count(i => Enumerable.Range(0, 3).Where(j => j != i).All(j => Pair(c[i], c[j]) < 0.5));
            bool roleTemplate = p.Category == "Support" || p.Archetype == "aggro" || p.Archetype == "control" || p.Archetype == "midrange" || p.Archetype == "lategame";
            // the package's own strategy counts most; the other archetypes its cards touch add a little (mixed decks)
            var archs = c.SelectMany(m => m.AllArchetypes).Distinct().ToList();
            string main = p.Archetype != null && data.Archetype(p.Archetype) != null ? p.Archetype : null;
            double others = archs.Where(a => a != main).Sum(a => x.Profile.DeckOf(a)) / Math.Max(1, archs.Count);
            double deck = (main != null ? x.Profile.DeckOf(main) * 3.0 : 0) + others;
            double hero = (main != null ? x.Profile.HeroOf(main) : 0) + 0.2 * c.Sum(m => m.AllArchetypes.Where(a => a != main).Sum(a => x.Profile.HeroOf(a))) / 3.0;
            double curve = 0;
            if (x.Profile.Needs["early"] > 0 && c.Any(m => m.Card.Cost <= 2)) curve += 0.5;
            if (x.Profile.AverageCost > 4.2 && c.Average(m => (double)m.Card.Cost) < 4) curve += 0.5;
            int big = c.Count(m => m.Card.Cost >= 6);
            double expensive = big >= 3 ? 1.0 : big == 2 ? 0.5 : 0.0;
            // class identity: class cards of the hero's class (configurable); no class card where class cards were available
            int classCards = c.Count(m => m.Card.Class != "NEUTRAL" && x.Run.HeroClasses.Contains(m.Card.Class));
            bool classExpected = (p.Category == "Archetype" || p.Category == "Core" || p.Category == "HeroSynergy" || p.Category == "Support") && x.ClassCards > 20;
            double classScore = data.Score("classCard", 0.8) * Math.Min(classCards, 2) - (classCards == 0 && classExpected ? data.Score("noClassPenalty", 1.5) : 0);
            // functional synergy: a strategy package needs a payoff (or a deck that already plays it); generic keyword traits more so
            double superficial = 0;
            var mainDef = main == null ? null : data.Archetype(main);
            if (mainDef != null && !roleTemplate)
            {
                bool payoff = c.Any(m => m.Payoffs.Contains(main));
                bool supported = x.Profile.DeckOf(main) >= 0.25 || x.Profile.HeroOf(main) >= 1.5;
                if (!payoff && !supported) superficial = mainDef.Generic ? 2.0 : 1.0;
                else if (!payoff && mainDef.Generic) superficial = 0.5;
            }
            double roles = c.SelectMany(m => m.Roles).Distinct().Count() / 6.0;
            string key = p.Category + ":" + (p.Archetype ?? "");
            int seen = x.Run.BucketHistory.Count(h => h == key);
            double novelty = seen == 0 ? 1.0 : -0.5 * seen;
            double dup = c.Count(m => x.Run.Deck.Contains(m.Id)) / 3.0;
            // 0.24: validated links to the deck (capped) and conflicts with it
            double deckLinks = Math.Min(6.0, c.Sum(m => DeckLinks(x, m)));
            int anti = c.Sum(m => DeckAnti(x, m)) + (data.Anti(c[0].Id, c[1].Id) ? 1 : 0) + (data.Anti(c[0].Id, c[2].Id) ? 1 : 0) + (data.Anti(c[1].Id, c[2].Id) ? 1 : 0);
            p.Parts["links"] = deckLinks; p.Parts["anti"] = anti;
            p.Parts["class"] = classCards; p.Parts["superficial"] = superficial;
            p.Parts["internal"] = internalSyn; p.Parts["deck"] = deck; p.Parts["hero"] = hero; p.Parts["curve"] = curve; p.Parts["roles"] = roles; p.Parts["novelty"] = novelty;
            // 0.25 reward history: the exact same three cards again, cards shown recently and not taken, the same template again
            string comp = string.Join("|", c.Select(m => m.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
            bool exact = x.Run.BucketOffers.Any(o => o.Round < x.Round && o.Cards.Count > 0 && o.Composition == comp);
            var recent = x.Recent ?? new List<BucketOfferRecord>();
            int recentCards = c.Count(m => recent.Any(o => !o.Selected && o.Cards.Contains(m.Id)));
            int templates = recent.Count(o => o.Template == p.Template);
            p.Parts["exactRepeat"] = exact ? 1 : 0; p.Parts["recentCards"] = recentCards; p.Parts["templateRepeat"] = templates;
            double history = (exact ? data.Score("exactRepeatPenalty", 6.0) : 0) + data.Score("recentCardPenalty", 0.5) * recentCards
                + data.Score("templateRepeatPenalty", 0.35) * templates;
            // internal synergy saturates at 4 (a tight package of an unrelated strategy must not beat the run's own plan)
            p.Score = data.Score("internalSynergy", 3) * Math.Min(4.0, roleTemplate ? Math.Max(internalSyn, 0.8) : internalSyn) / 3.0
                + data.Score("deckSynergy", 2) * deck + data.Score("heroSynergy", 2.5) * Math.Min(hero, 4) / 2.0
                + data.Score("curve", 1) * curve + data.Score("roleCoverage", 1) * roles + data.Score("novelty", 0.8) * novelty
                - data.Score("duplicatePenalty", 1.5) * dup - data.Score("expensivePenalty", 2) * expensive
                - (roleTemplate ? 0 : data.Score("orphanPenalty", 4) * orphans / 3.0)
                + classScore - data.Score("superficialPenalty", 2.0) * superficial
                + data.Score("deckLinks", 0.6) * deckLinks - data.Score("antiSynergy", 2.5) * anti
                - history
                + data.Score("randomness", 0.6) * x.Rng.NextDouble();
            p.Parts["orphans"] = orphans;
        }

        // ---- categories -----------------------------------------------------------------------------------------------------

        private IEnumerable<TemplateDef> TemplatesFor(string category, string arch)
        {
            var specific = data.Templates.Where(t => t.Category == category && t.Archetype == arch).ToList();
            var generic = data.Templates.Where(t => t.Category == category && t.Archetype == "*").ToList();
            return specific.Concat(generic);
        }

        private List<string> UsableArchetypes(Ctx x, int min)
        {
            return data.Archetypes.Where(a => x.ByArch.ContainsKey(a.Id) && x.ByArch[a.Id].Count >= min).Select(a => a.Id).ToList();
        }

        private string Label(string arch, TemplateDef t)
        {
            if (t != null && !string.IsNullOrEmpty(t.Label)) return t.Label;
            var a = arch == null ? null : data.Archetype(arch);
            return a != null ? a.LabelFor(currentClasses) : "PVPDR_Duels_Buckets_NCute";
        }

        private IList<string> currentClasses = new string[0];

        private string Title(TemplateDef t, string arch)
        {
            var a = arch == null ? null : data.Archetype(arch);
            return (t.Title ?? "{name}").Replace("{name}", a != null ? a.Name : (arch ?? ""));
        }

        private Package Build(Ctx x, string category)
        {
            var many = BuildMany(x, category, 1);
            return many.Count == 0 ? null : many[0];
        }

        /// <summary>0.25: up to `count` shortlisted packages of a category (weighted order; the first is what Build returned before),
        /// so the screen selection can trade a little score for a less similar package.</summary>
        private List<Package> BuildMany(Ctx x, string category, int count)
        {
            var packages = new List<Package>();
            Action<TemplateDef, string, string> tryOne = (t, arch, arch2) =>
            {
                var p = Fill(x, t, arch, arch2);
                if (p == null) return;
                p.Category = category; p.Title = Title(t, arch); p.Label = Label(arch, t);
                ScorePackage(x, p);
                packages.Add(p);
            };
            var usable = UsableArchetypes(x, 2).Where(a => !data.Archetype(a).Generic || x.Profile.DeckOf(a) >= 0.3 || x.Profile.HeroOf(a) >= 1.5).ToList();
            Func<string, double> deckW = a => data.Archetype(a).Weight * (0.4 + x.Profile.DeckOf(a) * 3 + x.Profile.HeroOf(a) * 0.5) * Diminish(x, category, a);
            int n = data.CandidatesPerCategory;
            switch (category)
            {
                case "Archetype":
                {
                    var archs = x.Rng.WeightedDistinct(usable, deckW, n);
                    foreach (var a in archs) foreach (var t in TemplatesFor("Archetype", a).Take(2)) tryOne(t, a, null);
                    foreach (var pseudo in new[] { "aggro", "control", "midrange", "lategame" })
                        if (x.Rng.NextDouble() < 0.35) foreach (var t in data.Templates.Where(t => t.Archetype == pseudo)) tryOne(t, pseudo, null);
                    break;
                }
                case "Core":
                {
                    var archs = x.Rng.WeightedDistinct(usable, a => deckW(a) * (x.ByArch[a].Any(m => m.Roles.Contains("core")) ? 1 : 0.01), n);
                    foreach (var a in archs) foreach (var t in TemplatesFor("Core", a)) tryOne(t, a, null);
                    break;
                }
                case "HeroSynergy":
                {
                    var archs = x.Rng.WeightedDistinct(usable.Where(a => x.Profile.HeroOf(a) > 0).ToList(), a => x.Profile.HeroOf(a) * data.Archetype(a).Weight * Diminish(x, category, a), n);
                    foreach (var a in archs) foreach (var t in TemplatesFor("Archetype", a).Where(t => t.Archetype == a).Concat(TemplatesFor("HeroSynergy", a))) tryOne(t, a, null);
                    foreach (var p in packages) p.Category = "HeroSynergy";
                    break;
                }
                case "Wildcard":
                {
                    var fresh = usable.Where(a => x.Profile.DeckOf(a) < 0.15 && !data.Archetype(a).Generic).ToList();
                    var archs = x.Rng.WeightedDistinct(fresh, a => data.Archetype(a).Weight * Diminish(x, category, a), n);
                    foreach (var a in archs) foreach (var t in TemplatesFor("Wildcard", a).Where(t => t.Archetype == "*")) tryOne(t, a, null);
                    var top = usable.Where(a => !data.Archetype(a).Generic).OrderByDescending(a => x.Profile.DeckOf(a)).ThenBy(a => a, StringComparer.Ordinal).FirstOrDefault();
                    var bridge = data.Templates.FirstOrDefault(t => t.Archetype == "hybrid");
                    if (top != null && bridge != null) foreach (var a in archs.Take(2)) if (a != top) { var p0 = packages.Count; tryOne(bridge, top, a); if (packages.Count > p0) packages[packages.Count - 1].Title = data.Archetype(top).Name + " + " + data.Archetype(a).Name; }
                    foreach (var p in packages) { p.Category = "Wildcard"; if (p.Label == null || p.Template == "hybrid_bridge") p.Label = "PVPDR_Duels_Buckets_NCute"; }
                    break;
                }
                case "LegendaryBoom":
                {
                    if (x.Run.LegendaryBoomOffers >= data.LegendaryBoomMaxPerRun || x.Run.Wins < data.LegendaryBoomMinWins) return packages;
                    var archs = x.Rng.WeightedDistinct(usable.Where(a => x.ByArch[a].Any(m => m.Card.IsLegendary)).ToList(), deckW, n);
                    foreach (var a in archs) foreach (var t in TemplatesFor("LegendaryBoom", a)) tryOne(t, a, null);
                    foreach (var p in packages) p.Label = "PVPDR_Duels_Buckets_Big";
                    break;
                }
                case "Support":
                {
                    var needs = x.Profile.Needs.Where(k => k.Value > 0).Select(k => k.Key).ToList();
                    if (needs.Count == 0) needs = x.Profile.Needs.Keys.ToList();
                    var picks = x.Rng.WeightedDistinct(needs, k => 0.3 + x.Profile.Needs[k] * Diminish(x, category, k), Math.Min(3, needs.Count));
                    foreach (var need in picks)
                        foreach (var t in data.SupportTemplates.Where(t => t.Need == need))
                        {
                            var p = Fill(x, t, null, null);
                            if (p == null) continue;
                            p.Category = "Support"; p.Archetype = need; p.Title = t.Title; p.Label = t.Label;
                            ScorePackage(x, p); p.Score += x.Profile.Needs[need] * 0.5; packages.Add(p);
                        }
                    break;
                }
                case "Expansion":
                {
                    var bySet = x.Eligible.Where(m => !m.Custom && !x.Used.Contains(m.Id)).GroupBy(m => data.GroupOf(m.Card.Set)).Where(g => g.Count() >= 3).ToList();
                    var sets = x.Rng.WeightedDistinct(bySet.Select(g => g.Key).ToList(), s => Diminish(x, category, s), Math.Min(n, bySet.Count));
                    foreach (var set in sets)
                    {
                        var cards = bySet.First(g => g.Key == set).ToList();
                        var p = Greedy(x, cards, "Expansion", set);
                        if (p == null) continue;
                        var dominant = p.Cards.SelectMany(m => m.AllArchetypes).GroupBy(a => a).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
                        p.Title = SetTitle(set); p.Label = Label(dominant, null);
                        ScorePackage(x, p); packages.Add(p);
                    }
                    break;
                }
                case "Custom":
                {
                    var custom = x.Eligible.Where(m => m.Custom && !x.Used.Contains(m.Id)).ToList();
                    foreach (var g in custom.GroupBy(m => m.CustomExpansion).Where(g => g.Count() >= 3))
                    {
                        var p = Greedy(x, g.ToList(), "Custom", g.Key);
                        if (p == null) continue;
                        var dominant = p.Cards.SelectMany(m => m.AllArchetypes).GroupBy(a => a).OrderByDescending(gg => gg.Count()).Select(gg => gg.Key).FirstOrDefault();
                        p.Title = g.Key; p.Label = Label(dominant, null);
                        ScorePackage(x, p); packages.Add(p);
                    }
                    break;
                }
            }
            if (packages.Count == 0) return packages;
            double best = packages.Max(p => p.Score);
            var shortlist = packages.Where(p => p.Score >= best - Math.Abs(best) * (1 - data.ShortlistQuality) - 0.01).OrderByDescending(p => p.Score).ThenBy(p => p.Template, StringComparer.Ordinal).ToList();
            double floor = shortlist.Min(p => p.Score);
            return x.Rng.WeightedDistinct(shortlist, p => 0.2 + (p.Score - floor), Math.Min(count, shortlist.Count));
        }

        /// <summary>Expansion / Custom: a seed card (weighted by deck synergy) and the two cards of the same group that fit it best.</summary>
        private Package Greedy(Ctx x, List<CardMeta> cards, string category, string group)
        {
            if (cards.Count < 3) return null;
            var p = new Package { Category = category, Template = category.ToLowerInvariant() + ":" + group, Archetype = group };
            var seed = x.Rng.WeightedDistinct(cards, m => Weight(x, p, m, null), 1).First();
            p.Cards.Add(seed); p.SlotRoles.Add("seed");
            for (int i = 0; i < 2; i++)
            {
                var rest = cards.Where(m => !p.Cards.Contains(m) && RunesFit(x, p, m) && KeepsConditions(x, p, m)).OrderByDescending(m => Weight(x, p, m, null)).ThenBy(m => m.Id, StringComparer.Ordinal).Take(6).ToList();
                if (rest.Count == 0) return null;
                p.Cards.Add(x.Rng.WeightedDistinct(rest, m => Weight(x, p, m, null), 1).First()); p.SlotRoles.Add("fits seed");
            }
            return p;
        }

        private static string SetTitle(string set)
        {
            var words = (set ?? "").Replace('_', ' ').ToLowerInvariant().Split(' ');
            return string.Join(" ", words.Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)).ToArray());
        }

        private static double Diminish(Ctx x, string category, string key)
        {
            int seen = x.Run.BucketHistory.Count(h => h == category + ":" + key);
            return 1.0 / (1.0 + seen);
        }

        // ---- offer ------------------------------------------------------------------------------------------------------------

        /// <summary>Three buckets for this round (fewer only when the pool cannot build them: the caller then falls back).
        /// Updates the run's BucketHistory, Legendary Boom count and Fabled flag for the offered buckets.
        /// 0.25: three strategic directions - A Core Synergy (Archetype / Hero Synergy / Core), B Functional Support (Support),
        /// C Strategic Alternative (Wildcard / Expansion / Legendary Boom / Custom) - each picked by maximal marginal relevance
        /// (score minus its similarity to the buckets already on the screen), with reward-history penalties in the score (exact
        /// repeats, recently shown cards, repeated templates). Then the once-per-run Fabled bucket and, after round 6, an empty
        /// bucket may replace one direction; titles follow the cards; the display order is shuffled (no slot is locked to a role).</summary>
        public List<Package> Offer(RunState run, int round, long seed)
        {
            var x = NewCtx(run, round, seed, Use22 ? "buckets-22" : "hybrid-buckets", true);
            var stage = data.Stage(run.Wins);
            var weights = BucketData.Categories.ToDictionary(c => c, c => { double w; return stage != null && stage.Weights.TryGetValue(c, out w) ? w : 1.0; });
            if (run.LegendaryBoomOffers >= data.LegendaryBoomMaxPerRun || run.Wins < data.LegendaryBoomMinWins) weights["LegendaryBoom"] = 0;
            if (!x.Eligible.Any(m => m.Custom)) weights["Custom"] = 0;
            var chosen = Use22 ? Choose22(x, run, round, seed, stage) : new List<Package>();
            // candidates from every category (two from the stage's favourites), several per category since 0.25
            var candidates = new List<Package>();
            var cats = BucketData.Categories.Where(c => weights[c] > 0).ToList();
            var favourites = x.Rng.WeightedDistinct(cats, c => weights[c], Math.Min(3, cats.Count));
            if (!Use22) foreach (var category in cats.Concat(favourites))
                foreach (var p in BuildMany(x, category, Math.Max(1, (int)data.Score("packagesPerCategory", 3))))
                    if (!candidates.Any(q => SameCards(q, p))) { Tag(p); candidates.Add(p); }
            double maxW = weights.Values.Max();
            double lambda = data.Score("mmrLambda", 3.0);
            Func<Package, List<Package>, double> value = (p, picked) =>
            {
                double v = p.Score + data.Score("categoryWeight", 0.6) * weights[p.Category] / Math.Max(0.01, maxW);
                if (picked.Any(q => q.Category == p.Category)) v -= data.Score("sameCategoryPenalty", 1.0);
                double sim = picked.Count == 0 ? 0 : picked.Max(q => Similarity(p, q));
                p.Parts["similarity"] = sim;
                return v - lambda * sim;
            };
            var groups = data.Score("abcSlots", 1) > 0
                ? new[] { ChoiceA, ChoiceB, ChoiceC }
                : new[] { (string[])null, null, null };
            string[] roleNames = { "A core synergy", "B functional support", "C strategic alternative" };
            for (int slot = chosen.Count; slot < rules.BucketCount && !Use22; slot++)
            {
                var pickable = candidates.Where(p => !chosen.Contains(p)
                    && !(p.Archetype != null && chosen.Any(q => q.Archetype == p.Archetype))          // never the same strategy twice
                    && !p.Cards.Any(m => chosen.Any(q => q.Cards.Contains(m)))).ToList();            // never a card twice
                if (pickable.Count == 0) break;
                var group = slot < groups.Length ? groups[slot] : null;
                var inGroup = group == null ? pickable : pickable.Where(p => group.Contains(p.Category)).ToList();
                var from = inGroup.Count > 0 ? inGroup : pickable;
                var best = from.Select(p => new { p, v = value(p, chosen) }).OrderByDescending(t => t.v).ThenBy(t => t.p.Template, StringComparer.Ordinal).First().p;
                best.Parts["choice"] = slot;   // 0 = A, 1 = B, 2 = C (fallback when its group had no package)
                best.Role = slot < roleNames.Length ? roleNames[slot] : "extra";
                if (inGroup.Count == 0) best.Parts["groupFallback"] = 1;
                chosen.Add(best);
                foreach (var m in best.Cards) x.Used.Add(m.Id);
            }
            // thin pools (e.g. a rune-restricted Death Knight deck): more packages from any category, same strategy allowed
            for (int pass = 0; pass < 2 && chosen.Count < rules.BucketCount; pass++)
                foreach (var category in BucketData.Categories.Where(c => (c != "LegendaryBoom" && c != "Custom") || weights[c] > 0))
                {
                    if (chosen.Count >= rules.BucketCount) break;
                    var p = Build(x, category);
                    if (p == null || p.Cards.Any(m => chosen.Any(q => q.Cards.Contains(m)))) continue;
                    if (Use22) { p.Kind = KindOf(category); if (x.ConditionCards.Any(id => !x.MetCards.Contains(id) && p.Cards.Any(m => m.Id == id))) continue; }
                    Tag(p);
                    p.Parts["fallback"] = 1;
                    p.Parts["choice"] = chosen.Count;
                    p.Role = "fallback";
                    chosen.Add(p);
                    foreach (var m in p.Cards) x.Used.Add(m.Id);
                }
            // 0.31: a deck with a condition (Chef, Hamuul, Mug'Zee, no duplicates ...) has a small safe pool the templates may not fill:
            // plain packages of safe cards next, and only then packages that break the condition (named so, placed last)
            if (x.Protect.Count > 0)
            {
                while (chosen.Count < rules.BucketCount)
                {
                    var p = SafePackage(x, chosen);
                    if (p == null) break;
                    chosen.Add(p);
                    foreach (var m in p.Cards) x.Used.Add(m.Id);
                }
                if (chosen.Count < rules.BucketCount)
                {
                    var open = NewCtx(run, round, seed, "hybrid-buckets-open", false);
                    foreach (var id in x.Used) open.Used.Add(id);
                    foreach (var category in BucketData.Categories.Where(c => (c != "LegendaryBoom" && c != "Custom") || weights[c] > 0))
                    {
                        if (chosen.Count >= rules.BucketCount) break;
                        var p = Build(open, category);
                        if (p == null || p.Cards.Any(m => chosen.Any(q => q.Cards.Contains(m)))) continue;
                        Tag(p);
                        p.Parts["fallback"] = 1; p.Parts["choice"] = chosen.Count; p.Role = "fallback";
                        p.Breaks = DeckConditions.Broken(x.Protect, run, p.CardIds, pool).Select(k => k.Id).ToList();
                        chosen.Add(p);
                        foreach (var m in p.Cards) open.Used.Add(m.Id);
                    }
                }
            }
            if (chosen.Count >= rules.BucketCount) Specials(x, chosen, round, seed);
            if (data.Score("contentTitles", 1) > 0) Name(x, chosen);
            if (data.Score("shuffleSlots", 1) > 0 && chosen.Count > 1)
                DuelsRandom.For(seed, "bucket-order", round).Shuffle(chosen);
            foreach (var p in chosen.Where(p => p.Breaks.Count > 0)) { p.Label = BucketLabels.Breaks; p.Title = BucketLabels.BreaksName; p.Parts["breaks"] = p.Breaks.Count; }
            if (x.Protect.Count > 0) Log.Add("round " + round + " keeps: " + DeckConditions.Describe(x.Protect));
            foreach (var p in chosen)
            {
                run.BucketHistory.Add(p.Category + ":" + (p.Archetype ?? ""));
                if (p.Category == "LegendaryBoom") run.LegendaryBoomOffers++;
                if (p.Category == FabledCategory) { run.FabledBucketOffered = true; run.FabledBucketRound = round; }
            }
            while (run.BucketHistory.Count > 30) run.BucketHistory.RemoveAt(0);
            Log.Add("round " + round + " stage " + (stage == null ? "-" : stage.Name) + " " + x.Profile.Describe());
            foreach (var p in chosen) Log.Add("  " + p.Title + " <" + p.Label + "> " + p.Explain());
            return chosen;
        }

        /// <summary>0.31: three safe cards that fit each other and the deck best, when no template fills a place with safe cards.</summary>
        private Package SafePackage(Ctx x, List<Package> chosen)
        {
            var cards = x.Eligible.Where(m => !x.Used.Contains(m.Id) && !chosen.Any(q => q.Cards.Contains(m))).ToList();
            var p = Greedy(x, cards, "Support", "safe");
            if (p == null) return null;
            p.Archetype = null;
            p.Template = "support:safe";
            var dominant = p.Cards.SelectMany(m => m.AllArchetypes).GroupBy(a => a).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
            p.Title = dominant == null || data.Archetype(dominant) == null ? "" : data.Archetype(dominant).Name;
            p.Label = Label(dominant, null);
            ScorePackage(x, p);
            Tag(p);
            p.Role = "fallback"; p.Parts["safe"] = 1; p.Parts["choice"] = chosen.Count;
            return p;
        }

        public const string FabledCategory = "Fabled", EmptyCategory = "Empty";

        /// <summary>0.25: the once-per-run Fabled bucket and the empty bucket (after round EmptyAfterRound). Each replaces one
        /// direction (Fabled the strategic alternative, the empty bucket a random one other than the Fabled bucket); never both
        /// on more than two of the three places, so the screen always keeps at least one ordinary bucket.</summary>
        private void Specials(Ctx x, List<Package> chosen, int round, long seed)
        {
            var rng = DuelsRandom.For(seed, "bucket-specials", round);
            double fabledRoll = rng.NextDouble(), emptyRoll = rng.NextDouble();
            if (data.FabledEnabled && !x.Run.FabledBucketOffered && round >= data.FabledMinRound && fabledRoll < data.FabledChance)
            {
                var f = FabledPackage(x, rng);
                if (f != null)
                {
                    int at = chosen.FindIndex(p => p.Role != null && (p.Role.StartsWith("C") || p.Kind == NewPlan || p.Kind == Experiment));
                    if (at < 0) at = chosen.Count - 1;
                    chosen[at] = f;
                }
            }
            // 0.29.1: empty buckets are no longer rolled here: RewardGenerator.EnforceEmptyRule places exactly one from 4 wins
            // (emptyRoll is still drawn so the Fabled roll and every later draw of this seed stay as before).
        }

        /// <summary>An empty bucket: no cards. Taking it keeps the deck as it is.</summary>
        public static Package EmptyPackage()
        {
            var p = new Package { Category = EmptyCategory, Template = "empty", Label = BucketLabels.Empty, Title = BucketLabels.EmptyName, Role = "empty (no cards)" };
            p.Ids = new List<string>();
            p.Parts["empty"] = 1;
            return p;
        }

        /// <summary>Fabled cards that may go into this run's Fabled bucket: the Duels eligibility of the run's classes (Standard,
        /// implemented, deny list), set filter, not owned, Death Knight runes, and a two-companion package (the engine's
        /// FabledRules.Bundle). Rafaam (nine companions and a 40-card deck rule) never qualifies.</summary>
        public List<CardMeta> FabledCandidates(RunState run)
        {
            if (pool.FabledBundle == null) return new List<CardMeta>();
            var byId = Index().ToDictionary(m => m.Id, m => m, StringComparer.Ordinal);
            var inDeck = new HashSet<string>(run.Deck, StringComparer.Ordinal);
            bool runes = CardPool.UsesRunes(run.HeroClasses) && RewardGenerator.BucketsFollowRunes;
            return pool.Eligible(run.HeroClasses)
                .Where(c => pool.IsFabled(c.Id) && pool.FabledBundle(c.Id).Count == 2 && byId.ContainsKey(c.Id) && !inDeck.Contains(c.Id)
                    && data.SetEnabled(c.Set) && !pool.Format.Deny.Contains(c.Id) && (!runes || pool.FitsRunes(run.Deck, c.Id)))
                .Select(c => byId[c.Id]).OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
        }

        private Package FabledPackage(Ctx x, DuelsRandom rng)
        {
            var cands = FabledCandidates(x.Run);
            if (x.Protect.Count > 0)   // 0.31: the Fabled card AND its companions must keep the deck's conditions
                cands = cands.Where(m => DeckConditions.Broken(x.Protect, x.Run, new[] { m.Id }.Concat(pool.FabledBundle(m.Id)).ToList(), pool).Count == 0).ToList();
            if (cands.Count == 0) return null;
            var probe = new Package();
            var pick = rng.WeightedDistinct(cands, m => Weight(x, probe, m, null), 1)[0];
            var p = new Package { Category = FabledCategory, Archetype = "fabled", Template = "fabled", Label = BucketLabels.Fabled,
                Title = BucketLabels.FabledName + ": " + pick.Card.Name, Role = "Fabled (once per run)" };
            p.Cards.Add(pick); p.SlotRoles.Add("fabled");
            p.Ids = new List<string> { pick.Id };
            p.Ids.AddRange(pool.FabledBundle(pick.Id));
            p.Parts["fabled"] = 1;
            p.Parts["candidates"] = cands.Count;
            Tag(p);
            return p;
        }

        private static bool SameCards(Package a, Package b)
        {
            var x = a.CardIds; var y = b.CardIds;
            return x.Count == y.Count && x.All(y.Contains);
        }

        /// <summary>Archetype tags of the package's cards: primary = touched by 2+ of its cards, secondary = the rest.</summary>
        private static void Tag(Package p)
        {
            var counts = p.Cards.SelectMany(m => m.AllArchetypes).GroupBy(a => a).ToDictionary(g => g.Key, g => g.Count());
            p.PrimaryTags = counts.Where(k => k.Value >= 2).OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key).ToList();
            p.SecondaryTags = counts.Where(k => k.Value < 2).OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key).ToList();
            if (p.Archetype != null && !p.PrimaryTags.Contains(p.Archetype) && counts.ContainsKey(p.Archetype)) p.PrimaryTags.Insert(0, p.Archetype);
        }

        private static double Jaccard(ICollection<string> a, ICollection<string> b)
        {
            if (a.Count == 0 && b.Count == 0) return 0;
            int inter = a.Count(b.Contains);
            int union = a.Count + b.Count - inter;
            return union == 0 ? 0 : (double)inter / union;
        }

        private static readonly HashSet<string> GenericMechanics = new HashSet<string>(StringComparer.Ordinal) { "spell", "damage", "summon" };

        /// <summary>0.25: how alike two buckets are (0..1): same cards, same primary archetype tags, same mechanics, same title card.</summary>
        public static double Similarity(Package a, Package b)
        {
            if (a.Cards.Count == 0 || b.Cards.Count == 0) return 0;
            double cards = Jaccard(a.CardIds, b.CardIds);
            double tags = Jaccard(a.PrimaryTags.Count > 0 ? a.PrimaryTags : a.SecondaryTags, b.PrimaryTags.Count > 0 ? b.PrimaryTags : b.SecondaryTags);
            var ma = new HashSet<string>(a.Cards.SelectMany(m => m.Mechanics).Where(m => !GenericMechanics.Contains(m)), StringComparer.Ordinal);
            var mb = new HashSet<string>(b.Cards.SelectMany(m => m.Mechanics).Where(m => !GenericMechanics.Contains(m)), StringComparer.Ordinal);
            double mech = Jaccard(ma, mb);
            double label = a.Label != null && a.Label == b.Label ? 1 : 0;
            return 0.3 * cards + 0.35 * tags + 0.15 * mech + 0.2 * label;
        }

        /// <summary>What a package's cards do, most frequent first (a function needs 2+ of its cards, or all of them for cost bands).</summary>
        public static List<string> Functions(Package p)
        {
            var c = p.Cards;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            Action<string, bool> add = (k, ok) => { if (ok) { int n; counts.TryGetValue(k, out n); counts[k] = n + 1; } };
            foreach (var m in c)
            {
                add("removal", m.Roles.Contains("removal")); add("draw", m.Roles.Contains("draw")); add("defense", m.Roles.Contains("defense"));
                add("heal", m.Roles.Contains("heal")); add("finisher", m.Roles.Contains("finisher")); add("armor", m.Mechanics.Contains("armor"));
                add("aoe", m.Mechanics.Contains("aoe")); add("buff", m.Mechanics.Contains("buff")); add("summon", m.Mechanics.Contains("summon"));
                add("generate", m.Mechanics.Contains("generate")); add("discover", m.Mechanics.Contains("discover"));
                add("weapon", m.Card.Type == "WEAPON"); add("spell", m.Card.Type == "SPELL");
            }
            var list = counts.Where(k => k.Value >= 2).OrderByDescending(k => k.Value).ThenBy(k => Array.IndexOf(FunctionOrder, k.Key)).Select(k => k.Key).ToList();
            if (c.Count > 0)
            {
                if (c.All(m => m.Card.Cost <= 2)) list.Add("early");
                else if (c.All(m => m.Card.Cost >= 3 && m.Card.Cost <= 4)) list.Add("mid");
                else if (c.Count(m => m.Card.Cost >= 6) >= 2) list.Add("big");
            }
            return list;
        }

        private static readonly string[] FunctionOrder = { "armor", "removal", "aoe", "draw", "heal", "defense", "weapon", "buff", "summon", "discover", "generate", "finisher", "spell" };

        /// <summary>0.25: the client shows the label card's name as the bucket title, so the label is chosen to describe the cards:
        /// the template/archetype label first, then labels of what the cards do (removal, draw, armor ...) and of the other
        /// archetypes they share. No two buckets of one screen share a title; the previous bucket screen's titles are avoided when
        /// another fitting title exists. Title = the label's name.</summary>
        private void Name(Ctx x, List<Package> chosen)
        {
            int last = x.Run.BucketOffers.Where(o => o.Round < x.Round).Select(o => o.Round).DefaultIfEmpty(-1).Max();
            var previous = new HashSet<string>(x.Run.BucketOffers.Where(o => o.Round == last).Select(o => o.Label).Where(l => l != null), StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in chosen)
            {
                if (p.Category == EmptyCategory || p.Category == FabledCategory) { used.Add(p.Label); continue; }
                var options = LabelOptions(p);
                string pick = options.FirstOrDefault(l => !used.Contains(l) && !previous.Contains(l)) ?? options.FirstOrDefault(l => !used.Contains(l)) ?? p.Label;
                if (pick != p.Label) p.Parts["relabelled"] = 1;
                p.Label = pick;
                used.Add(pick);
                string name = BucketLabels.NameOf(pick);
                if (name != null) p.Title = name;
            }
        }

        private List<string> LabelOptions(Package p)
        {
            var list = new List<string>();
            Action<string> add = l => { if (!string.IsNullOrEmpty(l) && !list.Contains(l) && l != BucketLabels.Empty && l != BucketLabels.Fabled && l != BucketLabels.Breaks) list.Add(l); };
            add(p.Label);
            foreach (var f in Functions(p))
            {
                string[] labels;
                if (!BucketLabels.ByFunction.TryGetValue(f, out labels)) continue;
                foreach (var l in labels)
                {
                    int colon = l.IndexOf(':');
                    if (colon < 0) add(l);
                    else if (currentClasses.Contains(l.Substring(0, colon))) add(l.Substring(colon + 1));
                }
            }
            foreach (var a in p.PrimaryTags.Concat(p.SecondaryTags))
            {
                var def = data.Archetype(a);
                if (def != null) add(def.LabelFor(currentClasses));
            }
            return list;
        }

        public static readonly string[] ChoiceA = { "Archetype", "HeroSynergy", "Core" };
        public static readonly string[] ChoiceB = { "Support" };
        public static readonly string[] ChoiceC = { "Wildcard", "Expansion", "LegendaryBoom", "Custom" };

        private Ctx NewCtx(RunState run, int round, long seed, string purpose, bool protect)
        {
            currentClasses = run.HeroClasses;
            var x = new Ctx { Run = run, Profile = Profile(run), Eligible = Eligible(run), Rng = DuelsRandom.For(seed, purpose, round), Used = new HashSet<string>(StringComparer.Ordinal) };
            x.Round = round;
            if (protect)
            {
                x.Protect = DeckConditions.Met(run, pool);
                if (x.Protect.Count > 0) x.Eligible = x.Eligible.Where(m => DeckConditions.Allows(x.Protect, run, m.Card, pool)).ToList();
            }
            if (Use22) x.Eligible = x.Eligible.Where(m => DeckConditions.CanWork(run, m.Card, pool)).ToList();   // 0.33.1: every path, fallbacks too
            x.Recent = run.BucketOffers.Where(o => o.Round < round && o.Round >= round - data.HistoryWindow).ToList();
            x.ByArch = new Dictionary<string, List<CardMeta>>(StringComparer.Ordinal);
            // 0.29.3: an archetype that needs a run capability (Imbue: a class with an Imbue Blessing) is not a direction without it
            var blocked = new HashSet<string>(data.Archetypes.Where(a => !string.IsNullOrEmpty(a.Requires)
                && (TreasureEligibility.HeroPowerSupports == null || !TreasureEligibility.HeroPowerSupports(a.Requires, run))).Select(a => a.Id), StringComparer.Ordinal);
            foreach (var m in x.Eligible) foreach (var a in m.AllArchetypes) { if (blocked.Contains(a)) continue; List<CardMeta> l; if (!x.ByArch.TryGetValue(a, out l)) x.ByArch[a] = l = new List<CardMeta>(); l.Add(m); }
            x.Blocked = blocked;
            x.UsesRunes = CardPool.UsesRunes(run.HeroClasses) && RewardGenerator.BucketsFollowRunes;
            x.ClassCards = x.Eligible.Count(m => m.Card.Class != "NEUTRAL" && run.HeroClasses.Contains(m.Card.Class));
            // 0.24: the run's own cards for validated links (deck + treasures + signature)
            x.DeckSet = new HashSet<string>(run.Deck.Concat(run.PassiveTreasures).Concat(run.ActiveTreasures)
                .Concat(new[] { run.SignatureTreasureId, run.HeroPowerId }).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            return x;
        }

        /// <summary>Tests / diagnostics: one package of a given category for this run (no run change).</summary>
        public Package BuildCategory(RunState run, string category, int round, long seed)
        {
            return Build(NewCtx(run, round, seed, "hybrid-category-" + category, false), category);
        }

        /// <summary>Tests / diagnostics: the best package of an archetype's templates in a category (no run change).</summary>
        public Package BuildArchetype(RunState run, string archetype, string category, int round, long seed)
        {
            var x = NewCtx(run, round, seed, "hybrid-arch-" + archetype, false);
            Package best = null;
            foreach (var t in TemplatesFor(category, archetype))
                for (int i = 0; i < 3; i++)
                {
                    var p = Fill(x, t, archetype, null);
                    if (p == null) continue;
                    p.Category = category; p.Title = Title(t, archetype); p.Label = Label(archetype, t);
                    ScorePackage(x, p);
                    if (best == null || p.Score > best.Score) best = p;
                }
            return best;
        }

        /// <summary>Developer preview (no run change): profile + the three packages with every score component.</summary>
        public string Preview(RunState run, int round, long seed)
        {
            var copy = MiniJson.ToObject<RunState>(MiniJson.ToTree(run));
            var offer = Offer(copy, round, seed);
            var sb = new StringBuilder();
            sb.AppendLine("Hero " + run.HeroCardId + " power " + run.HeroPowerId + " signature " + run.SignatureTreasureId + " wins " + run.Wins + " passives [" + string.Join(", ", run.PassiveTreasures.ToArray()) + "]");
            sb.AppendLine("Profile: " + Profile(run).Describe());
            foreach (var p in offer)
            {
                sb.AppendLine("- " + p.Title + " [" + p.Category + "] label " + p.Label);
                sb.AppendLine("  " + p.Explain());
            }
            return sb.ToString();
        }
    }
}
