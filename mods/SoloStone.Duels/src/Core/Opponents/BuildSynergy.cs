using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SoloStoneMods.Duels.Core.Buckets;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>What the engine layer reads from a card's own definition (task tree, keyword tags, engine mechanics).</summary>
    public sealed class EngineEffects
    {
        public readonly Dictionary<string, double> Tags = new Dictionary<string, double>(StringComparer.Ordinal);   // bucket archetype ids
        public readonly HashSet<string> Effects = new HashSet<string>(StringComparer.Ordinal);    // resource, modify, summon, damage, draw, generate, removal, passive ...
        public readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal);   // engine GameTag names set on the card
        public readonly List<string> Evidence = new List<string>();
        public bool Opaque;   // part of the effect is a script callback the walk cannot see into
    }

    /// <summary>0.30: the compatibility profile of a Hero Power, a Signature Treasure, any treasure or a research archetype.</summary>
    public sealed class SynergyProfile
    {
        public string Id, Kind, Name, Text = "";
        /// <summary>Synergy tags = Hybrid Bucket archetype ids (armor, bomb, weapon, deathrattle, spells, discover, imbue ...).</summary>
        public readonly Dictionary<string, double> Tags = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> TagSource = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Activators: tags the effect does nothing without ("if your hero has Armor ..." -> armor).</summary>
        public readonly HashSet<string> Requires = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> Effects = new HashSet<string>(StringComparer.Ordinal);
        public bool Upgrades, Passive, Opaque;

        public double Of(string t) { double v; return Tags.TryGetValue(t, out v) ? v : 0; }
        public List<string> Primary { get { return Tags.Where(kv => kv.Value >= 0.9).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).ToList(); } }
        public List<string> Secondary { get { return Tags.Where(kv => kv.Value >= 0.35 && kv.Value < 0.9).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).ToList(); } }
        /// <summary>No strategic tag: a flexible effect (generic ping, attack, a passive bonus) that fits most decks moderately.</summary>
        public bool Generic { get { return !Tags.Any(kv => kv.Value >= 0.35) && Requires.Count == 0; } }

        public string Describe()
        {
            var p = Primary; var s = Secondary;
            return (Generic ? "flexible (no package)" : string.Join("+", p.Count > 0 ? p.ToArray() : s.Take(2).ToArray()) + "-focused")
                + (Requires.Count > 0 ? ", needs " + string.Join("+", Requires.OrderBy(x => x).ToArray()) : "")
                + (Effects.Count > 0 ? " [" + string.Join(",", Effects.OrderBy(x => x).ToArray()) + "]" : "")
                + (Upgrades ? " (upgrades)" : "") + (Passive ? " (passive)" : "");
        }
    }

    /// <summary>One scored (Hero Power, Signature Treasure, archetype) combination.</summary>
    public sealed class BuildCombo
    {
        public string HeroPowerId, SignatureId; public OpponentArchetype Archetype;
        public double Score, PowerFit, SignatureFit, PairFit;
        public readonly List<string> Warnings = new List<string>();
        public string Level { get { return BuildSynergy.LevelOf(Score); } }
        public string Short()
        {
            return (Archetype == null ? "-" : Archetype.Name) + " / " + HeroPowerId + " / " + SignatureId + " = " + Score.ToString("0.00", CultureInfo.InvariantCulture)
                + " (power " + PowerFit.ToString("0.00", CultureInfo.InvariantCulture) + ", treasure " + SignatureFit.ToString("0.00", CultureInfo.InvariantCulture)
                + ", pair " + PairFit.ToString("0.00", CultureInfo.InvariantCulture) + ")" + (Warnings.Count > 0 ? " ! " + string.Join("; ", Warnings.ToArray()) : "");
        }
    }

    /// <summary>The build a virtual opponent plays: its package, counted support, score and the selection trace (inspector).</summary>
    public sealed class BuildReport
    {
        public BuildCombo Chosen;
        public SynergyProfile Power, Signature, ArchetypeProfile;
        public List<string> MainPackage = new List<string>(), SecondaryPackage = new List<string>();
        public Dictionary<string, int> Enablers = new Dictionary<string, int>(StringComparer.Ordinal), Payoffs = new Dictionary<string, int>(StringComparer.Ordinal);
        public int Removal, Draw;
        public List<string> Missing = new List<string>(), Warnings = new List<string>(), Provided = new List<string>();
        public List<string> Considered = new List<string>(), Rejected = new List<string>();
        public int Combos;
        public double Score { get { return Chosen == null ? 0 : Chosen.Score; } }
    }

    /// <summary>
    /// 0.30: build-aware virtual opponents. Hero Power and Signature Treasure are deck-building INPUTS, scored together with
    /// the research archetype on one vocabulary: the Hybrid Bucket archetype ids (armor, bomb, weapon, deathrattle, spells,
    /// discover, imbue, secret, ...).
    ///  - Hero Power / treasure tags come first from the ENGINE definition of the card (EngineEffectTags: its task tree,
    ///    keyword tags and engine mechanics), then from the curated bucket signals (archetypes.json "signals"), and only then
    ///    from the card text (weaker). Activators ("if your hero has Armor") are read from the conditional clause of the text.
    ///  - Archetype tags come from what its Duels-legal key cards enable / pay off (the bucket card classifier).
    /// Selection keeps fully random matchmaking and a random class/hero; it only makes the (power, treasure, archetype) choice
    /// compatibility-aware (weighted, never "always the best").
    /// </summary>
    public sealed class BuildSynergy
    {
        /// <summary>Set by the engine layer (TreasureEligibilityHooks.Install): engine reading of a card id, null if unknown.</summary>
        public static Func<string, EngineEffects> EngineEffectTags;
        /// <summary>Card ids whose effect improves during a run (registry), set by the engine layer; may stay null.</summary>
        public static Func<string, bool> ImprovesDuringRun;
        /// <summary>Card name of any id the engine knows (Hero Powers, treasures), set by the engine layer.</summary>
        public static Func<string, string> CardName;

        private readonly HybridBucketGenerator hybrid;
        private readonly Func<string, string> cardText;
        private readonly Dictionary<string, SynergyProfile> profiles = new Dictionary<string, SynergyProfile>(StringComparer.Ordinal);
        private readonly Dictionary<string, CardMeta> metaCache = new Dictionary<string, CardMeta>(StringComparer.Ordinal);
        private readonly Dictionary<string, SynergyProfile> archetypeProfiles = new Dictionary<string, SynergyProfile>(StringComparer.Ordinal);
        private Dictionary<string, CardMeta> index;
        private static readonly Regex Markup = new Regex("<[^>]+>|\\[x\\]|[$#@]", RegexOptions.Compiled);
        private static readonly Regex Plural = new Regex("\\|4\\(([^,)]*),\\s*([^)]*)\\)", RegexOptions.Compiled);   // |4(Bomb, Bombs) -> "Bomb Bombs"
        private static readonly Regex IfClause = new Regex(@"\bif (?:your hero has|you have|you're|you are|you've|you played|you have played|a friendly|it's|its)\b([^.,;:]*)", RegexOptions.Compiled);

        /// <summary>Tags never used as a build package by themselves (they describe roles, not strategies).</summary>
        private static readonly HashSet<string> NonPackage = new HashSet<string>(StringComparer.Ordinal) { "battlecry", "draw", "generate", "cheapminions", "summon", "rush", "taunt", "temporary" };

        public BuildSynergy(HybridBucketGenerator hybrid, Func<string, string> cardText) { this.hybrid = hybrid; this.cardText = cardText; }

        public BucketData Data { get { return hybrid.Data; } }
        public int ProfileCount(string kind) { return profiles.Values.Count(p => p.Kind == kind); }
        public int ArchetypeProfileCount { get { return archetypeProfiles.Count; } }
        public IEnumerable<SynergyProfile> Profiles { get { return profiles.Values; } }

        public static string LevelOf(double score) { return score >= 0.55 ? "HIGH" : score >= 0.35 ? "MEDIUM" : "LOW"; }
        private static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        public static string Plain(string text) { return Markup.Replace(Plural.Replace(text ?? "", "$1 $2"), " ").Replace('_', ' ').Replace("\n", " ").ToLowerInvariant(); }

        // ---- card metadata -------------------------------------------------------------------------------------------------

        public CardMeta Meta(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            CardMeta m;
            if (metaCache.TryGetValue(id, out m)) return m;
            if (index == null) { index = new Dictionary<string, CardMeta>(StringComparer.Ordinal); foreach (var x in hybrid.Index()) index[x.Id] = x; }
            if (!index.TryGetValue(id, out m))
            {
                var pc = hybrid.Pool.Get(id);
                m = pc == null ? null : hybrid.Describe(pc, null);
            }
            metaCache[id] = m;
            return m;
        }

        /// <summary>0.33: mechanics of a card (the Buckets 2.2 classifier).</summary>
        public CardMechanics MechanicsOf(string id) { return hybrid.MechanicsOf(id); }
        public HybridBucketGenerator Hybrid { get { return hybrid; } }

        /// <summary>Does this card support the tag (enables it or pays it off)?</summary>
        public bool Supports(string id, string tag) { var m = Meta(id); return m != null && m.Touches(tag); }
        public bool Enables(string id, string tag) { var m = Meta(id); return m != null && m.Archetypes.Contains(tag); }
        public bool PaysOff(string id, string tag) { var m = Meta(id); return m != null && m.Payoffs.Contains(tag); }

        // ---- profiles ------------------------------------------------------------------------------------------------------

        /// <summary>Profile of a Hero Power or treasure id (cached). kind: HeroPower, Signature, Passive, Active.</summary>
        public SynergyProfile Profile(string id, string kind)
        {
            if (string.IsNullOrEmpty(id)) return null;
            SynergyProfile p;
            if (profiles.TryGetValue(id, out p)) return p;
            p = new SynergyProfile { Id = id, Kind = kind };
            string raw = cardText == null ? null : cardText(id);
            p.Text = Plain(raw);
            var pc = hybrid.Pool.Get(id);
            string nm = null;
            try { nm = CardName == null ? null : CardName(id); } catch (Exception) { }
            p.Name = pc != null ? pc.Name : nm ?? id;
            // 1. the engine's own definition
            EngineEffects e = null;
            try { e = EngineEffectTags == null ? null : EngineEffectTags(id); } catch (Exception) { e = null; }
            if (e != null)
            {
                foreach (var kv in e.Tags) Add(p, kv.Key, kv.Value, "engine");
                foreach (var x in e.Effects) p.Effects.Add(x);
                foreach (var a in Data.Archetypes)
                    if (a.Keywords.Any(e.Keywords.Contains)) Add(p, a.Id, 0.8, "engine keyword");
                if (e.Effects.Contains("passive")) p.Passive = true;
                p.Opaque = e.Opaque;
            }
            // 2. curated bucket signals for this exact id
            foreach (var a in Data.Archetypes)
            {
                double s;
                if (a.Signals.TryGetValue(id, out s) && s > 0) Add(p, a.Id, Math.Min(1.5, 0.6 + s * 0.4), "curated signal");
            }
            // 3. the card text: weaker than the engine reading, but the best evidence when the engine cannot read the effect
            //    (a Duels script callback) or knows nothing about it
            bool engineBlind = e == null || e.Opaque || e.Tags.Count == 0;
            foreach (var a in Data.Archetypes)
            {
                bool hit = a.Text.Any(p.Text.Contains) || a.PayoffText.Any(p.Text.Contains) || a.Races.Any(r => Regex.IsMatch(p.Text, @"\b" + Regex.Escape(r.ToLowerInvariant()) + "s?\\b"))
                    || a.Keywords.Any(k => p.Text.Contains(k.ToLowerInvariant().Replace("_", " ")));
                if (hit) Add(p, a.Id, engineBlind ? 0.9 : 0.6, "text");
            }
            // activators: the condition clause of the text ("if your hero has Armor" -> armor)
            foreach (Match m in IfClause.Matches(p.Text))
            {
                string clause = m.Groups[1].Value;
                foreach (var a in Data.Archetypes)
                    if (!NonPackage.Contains(a.Id) && (a.Text.Any(clause.Contains) || a.Keywords.Any(k => clause.Contains(k.ToLowerInvariant().Replace("_", " "))) || clause.Contains(a.Id) || clause.Contains(a.Name.ToLowerInvariant())))
                    { p.Requires.Add(a.Id); Add(p, a.Id, 1.0, "activator"); }
            }
            p.Upgrades = (ImprovesDuringRun != null && ImprovesDuringRun(id)) || p.Text.Contains("improves during run") || p.Text.Contains("upgrades each time");
            if (p.Text.Contains("passive")) p.Passive = true;
            // packages only: a role tag alone is not a strategy
            foreach (var t in p.Tags.Keys.ToList()) if (NonPackage.Contains(t)) p.Tags[t] = Math.Min(p.Tags[t], 0.3);
            profiles[id] = p;
            return p;
        }

        private static void Add(SynergyProfile p, string tag, double w, string source)
        {
            double old = p.Of(tag);
            // sources add up but saturate (engine 1.0 + signal + text never exceeds 1.6)
            double v = Math.Min(1.6, old + w * (old > 0 ? 0.5 : 1.0));
            p.Tags[tag] = v;
            string s; p.TagSource[tag] = p.TagSource.TryGetValue(tag, out s) ? (s.Contains(source) ? s : s + "+" + source) : source;
        }

        /// <summary>Archetype profile: the share of its Duels-legal key cards that enable / pay off each tag (scaled 0..1.5).</summary>
        public SynergyProfile Archetype(OpponentArchetype a, ICollection<string> legalKeys)
        {
            if (a == null) return null;
            SynergyProfile p;
            // 0.31.1: the cards, not their number: two key sets of one size (a deck plan, another class) must not share a profile
            string key = a.Id + "|" + string.Join(",", legalKeys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            if (archetypeProfiles.TryGetValue(key, out p)) return p;
            p = new SynergyProfile { Id = a.Id, Kind = "Archetype", Name = a.Name };
            var keys = legalKeys.Where(k => Meta(k) != null).ToList();
            if (keys.Count > 0)
                foreach (var t in Data.Archetypes.Select(x => x.Id))
                {
                    double share = keys.Count(k => Enables(k, t)) + 0.7 * keys.Count(k => PaysOff(k, t));
                    share /= Math.Max(4.0, keys.Count);
                    if (share > 0.05) { p.Tags[t] = Math.Min(1.5, share * 2.2); p.TagSource[t] = "key cards"; }
                }
            // the archetype's name names its package ("Armor Quest Warrior", "Pirate Warrior", "Deathrattle Hunter")
            string name = (a.Name ?? "").ToLowerInvariant();
            foreach (var x in Data.Archetypes)
                if (Regex.IsMatch(name, @"\b" + Regex.Escape(x.Name.ToLowerInvariant()) + "s?\\b") || Regex.IsMatch(name, @"\b" + Regex.Escape(x.Id) + "s?\\b"))
                { p.Tags[x.Id] = Math.Max(p.Of(x.Id), 1.0); p.TagSource[x.Id] = "name+key cards"; }
            foreach (var t in p.Tags.Keys.ToList()) if (NonPackage.Contains(t)) p.Tags[t] = Math.Min(p.Tags[t], 0.3);
            archetypeProfiles[key] = p;
            return p;
        }

        // ---- compatibility -------------------------------------------------------------------------------------------------

        /// <summary>How much of 'source' (a power / treasure) the archetype supports, 0..1; a generic source fits moderately.</summary>
        public double Fit(SynergyProfile source, SynergyProfile arch, List<string> warnings)
        {
            if (source == null) return 0.5;
            if (arch == null) return source.Generic ? 0.5 : 0.35;
            double fit;
            var tags = source.Tags.Where(kv => kv.Value >= 0.35 && !NonPackage.Contains(kv.Key)).ToList();
            if (tags.Count == 0) fit = 0.5;
            else
            {
                // an activator must be in the deck (weight 1.5, no floor); any other tag is what the effect itself produces or
                // rewards: supported by the archetype it is worth more, unsupported it is not a contradiction (floor 0.35)
                double total = 0, got = 0;
                foreach (var kv in tags)
                {
                    bool need = source.Requires.Contains(kv.Key);
                    double w = need ? 1.5 * kv.Value : kv.Value;
                    double sat = Math.Min(1.0, arch.Of(kv.Key) / 0.6);
                    total += w;
                    got += w * (need ? sat : 0.35 + 0.65 * sat);
                }
                fit = got / total;
            }
            foreach (var need in source.Requires)
                if (arch.Of(need) < 0.25)
                {
                    fit *= 0.35;
                    if (warnings != null) warnings.Add(source.Name + " needs " + need + " but " + arch.Name + " has almost no " + need + " cards");
                }
            return Math.Max(0, Math.Min(1, fit));
        }

        /// <summary>Do power and treasure point the same way (shared tags, one feeding the other's activator)?</summary>
        public double Pair(SynergyProfile a, SynergyProfile b)
        {
            if (a == null || b == null || a.Generic || b.Generic) return 0.5;
            var ta = a.Tags.Where(kv => kv.Value >= 0.35 && !NonPackage.Contains(kv.Key)).Select(kv => kv.Key).ToList();
            var tb = b.Tags.Where(kv => kv.Value >= 0.35 && !NonPackage.Contains(kv.Key)).Select(kv => kv.Key).ToList();
            if (ta.Count == 0 || tb.Count == 0) return 0.5;
            double shared = ta.Intersect(tb).Count();
            double feeds = a.Requires.Count(tb.Contains) + b.Requires.Count(ta.Contains);
            return Math.Min(1, 0.2 + 0.4 * shared / Math.Min(ta.Count, tb.Count) + 0.4 * feeds);
        }

        public BuildCombo Score(string powerId, string signatureId, OpponentArchetype arch, ICollection<string> legalKeys)
        {
            var c = new BuildCombo { HeroPowerId = powerId, SignatureId = signatureId, Archetype = arch };
            var hp = Profile(powerId, "HeroPower"); var sig = Profile(signatureId, "Signature");
            var ap = Archetype(arch, legalKeys);
            c.PowerFit = Fit(hp, ap, c.Warnings);
            c.SignatureFit = Fit(sig, ap, c.Warnings);
            c.PairFit = Pair(hp, sig);
            c.Score = 0.45 * c.PowerFit + 0.35 * c.SignatureFit + 0.20 * c.PairFit;
            if (hp != null && !hp.Generic && c.PowerFit < 0.3 && sig != null && !sig.Generic && c.SignatureFit < 0.3)
                c.Warnings.Add("Hero Power and Signature Treasure do not meaningfully support the primary archetype");
            return c;
        }

        /// <summary>The build's package weights: archetype + power + treasure (+ passives), what deck building and rewards
        /// pursue. Role-only tags are left out.</summary>
        public Dictionary<string, double> Package(VirtualRun run, ICollection<string> legalKeys)
        {
            var w = new Dictionary<string, double>(StringComparer.Ordinal);
            Action<SynergyProfile, double> add = (p, k) =>
            {
                if (p == null) return;
                foreach (var kv in p.Tags) if (kv.Value >= 0.35 && !NonPackage.Contains(kv.Key)) { double o; w.TryGetValue(kv.Key, out o); w[kv.Key] = o + k * kv.Value; }
                foreach (var r in p.Requires) { double o; w.TryGetValue(r, out o); w[r] = o + 0.6 * k; }
            };
            var parts = new[] { Archetype(run.Archetype, legalKeys), Profile(run.HeroPowerId, "HeroPower"), Profile(run.SignatureTreasure, "Signature") };
            add(parts[0], 1.0);
            add(parts[1], 1.0);
            add(parts[2], 0.8);
            foreach (var id in run.Passives) add(Profile(id, "Passive"), 0.4);
            // consensus: the build's package is what its parts agree on (a tag of two or three parts counts more; a tag only the
            // treasure has is a side package, not the deck's plan)
            foreach (var t in w.Keys.ToList())
            {
                int agree = parts.Count(p => p != null && (p.Of(t) >= 0.35 || p.Requires.Contains(t)));
                bool onlyTreasure = agree == 1 && parts[2] != null && parts[2].Of(t) >= 0.35;
                w[t] *= agree >= 3 ? 1.5 : agree == 2 ? 1.25 : onlyTreasure ? 0.7 : 1.0;
            }
            return w;
        }

        // ---- deck and reward support ------------------------------------------------------------------------------------

        /// <summary>Extra score for a deck/reward card that supports the build's package (enabler or payoff), with diminishing
        /// returns once the package has enough cards; a card that only shares a keyword with a treasure but supports none of
        /// the build's main tags gets nothing.</summary>
        public double CardBonus(string id, Dictionary<string, double> package, IList<string> deck)
        {
            if (package == null || package.Count == 0) return 0;
            var m = Meta(id); if (m == null) return 0;
            double s = 0, top = package.Values.Max();
            foreach (var kv in package.Where(x => x.Value >= 0.5))
            {
                if (!m.Touches(kv.Key)) continue;
                int have = deck == null ? 0 : deck.Count(d => Supports(d, kv.Key));
                double weight = Math.Min(1.6, kv.Value);
                // the primary package must reach a working core (4 cards) before anything else
                double need = have < 4 ? (kv.Value >= top - 1e-9 ? 2.6 : 1.8) : have < 7 ? 0.6 : 0.1;
                s += need * weight * (m.Payoffs.Contains(kv.Key) && !m.Archetypes.Contains(kv.Key) ? 0.9 : 1.0);
            }
            return Math.Min(4.2, s);
        }

        private static bool Provides(SynergyProfile p, string tag) { return p != null && p.Of(tag) >= 0.9 && !p.Requires.Contains(tag); }

        public BuildReport Validate(VirtualRun run, BuildCombo chosen, ICollection<string> legalKeys, DeckAnalyzer analyzer)
        {
            var r = new BuildReport { Chosen = chosen };
            r.Power = Profile(run.HeroPowerId, "HeroPower");
            r.Signature = Profile(run.SignatureTreasure, "Signature");
            r.ArchetypeProfile = Archetype(run.Archetype, legalKeys);
            var pkg = Package(run, legalKeys).OrderByDescending(kv => kv.Value).ToList();
            r.MainPackage = pkg.Where(kv => kv.Value >= 1.2).Select(kv => kv.Key).Take(2).ToList();
            if (r.MainPackage.Count == 0 && pkg.Count > 0) r.MainPackage.Add(pkg[0].Key);
            r.SecondaryPackage = pkg.Where(kv => kv.Value >= 0.5 && !r.MainPackage.Contains(kv.Key)).Select(kv => kv.Key).Take(3).ToList();
            foreach (var t in r.MainPackage.Concat(r.SecondaryPackage))
            {
                r.Enablers[t] = run.Deck.Count(id => Enables(id, t));
                r.Payoffs[t] = run.Deck.Count(id => PaysOff(id, t) && !Enables(id, t));
            }
            if (analyzer != null)
            {
                r.Removal = analyzer.Count(run.Deck, CardFunction.Removal | CardFunction.Aoe);
                r.Draw = analyzer.Count(run.Deck, CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate);
            }
            foreach (var t in r.MainPackage)
            {
                // a package the Hero Power / treasure produces itself (Magnetic Mines makes the Bombs) needs no deck cards
                if (Provides(r.Power, t) || Provides(r.Signature, t)) { r.Provided.Add(t); continue; }
                if (r.Enablers[t] + r.Payoffs[t] < 4) r.Missing.Add(t + " support (" + (r.Enablers[t] + r.Payoffs[t]) + " cards)");
            }
            foreach (var p in new[] { r.Power, r.Signature })
                if (p != null) foreach (var need in p.Requires)
                    { int n = run.Deck.Count(id => Enables(id, need)); if (n < 3) r.Missing.Add(need + " activators for " + p.Name + " (" + n + ")"); }
            if (r.Removal < 2 && run.PrimaryStyle != "AGGRO") r.Missing.Add("removal (" + r.Removal + ")");
            if (r.Draw < 2) r.Missing.Add("draw (" + r.Draw + ")");
            if (chosen != null) r.Warnings.AddRange(chosen.Warnings);
            return r;
        }

        public static string Render(VirtualRun run, BuildReport r)
        {
            var b = new StringBuilder();
            b.AppendLine("Opponent: " + run.HeroName + " (" + run.Class + ")" + (run.Player == null ? "" : " - " + run.Player.DisplayName) + " " + run.Wins + "-" + run.Losses);
            b.AppendLine("Primary Archetype: " + (run.Archetype == null ? "none (" + run.PrimaryStyle + ")" : run.Archetype.Name + " [" + run.Archetype.Category + ", " + run.Archetype.Style + "]"));
            b.AppendLine("Hero Power: " + (r.Power == null ? (run.HeroPowerId ?? "the class's own") : r.Power.Name + " (" + r.Power.Id + ") - " + r.Power.Describe()));
            b.AppendLine("Signature Treasure: " + (r.Signature == null ? "-" : r.Signature.Name + " (" + r.Signature.Id + ") - " + r.Signature.Describe()));
            b.AppendLine("Main synergy package: " + (r.MainPackage.Count == 0 ? "-" : string.Join(", ", r.MainPackage.ToArray())));
            b.AppendLine("Secondary package: " + (r.SecondaryPackage.Count == 0 ? "-" : string.Join(", ", r.SecondaryPackage.ToArray())));
            b.AppendLine("Deck support:");
            foreach (var t in r.MainPackage.Concat(r.SecondaryPackage))
                b.AppendLine("  " + t + ": enablers " + r.Enablers[t] + ", payoffs " + r.Payoffs[t] + (r.Provided.Contains(t) ? " (produced by the Hero Power / treasure itself)" : ""));
            b.AppendLine("  removal tools: " + r.Removal + ", draw/generation: " + r.Draw);
            b.AppendLine("Missing support: " + (r.Missing.Count == 0 ? "none" : string.Join("; ", r.Missing.ToArray())));
            b.AppendLine("Compatibility: " + LevelOf(r.Score) + " (" + F(r.Score) + (r.Chosen == null ? "" : ": power " + F(r.Chosen.PowerFit) + ", treasure " + F(r.Chosen.SignatureFit) + ", pair " + F(r.Chosen.PairFit)) + ")");
            b.AppendLine("Warnings: " + (r.Warnings.Count == 0 ? "None" : string.Join("; ", r.Warnings.ToArray())));
            if (r.Combos > 0)
            {
                b.AppendLine("Selection: " + r.Combos + " combinations scored; weighted random among the viable ones");
                foreach (var c in r.Considered) b.AppendLine("  top: " + c);
                foreach (var c in r.Rejected) b.AppendLine("  rejected: " + c);
            }
            return b.ToString();
        }
    }
}
