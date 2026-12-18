using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>What the content layer reports about Duels-exclusive cards (Content\ContentRegistry.cs implements it).</summary>
    public interface IDuelsContent
    {
        /// <summary>Scripted and covered by a passing headless test; only these appear in offers.</summary>
        bool IsPlayable(string cardId);
        /// <summary>Treasure pools (Passive1, Passive2, Passive2UltraRare, Active1, Active2, Active2UltraRare) → playable ids.</summary>
        IList<string> TreasurePool(string pool);
    }

    /// <summary>
    /// Builds reward offers. Buckets: the original Duels structure (three buckets of three cards, one chosen) generated
    /// from the Duels Standard pool by synergy with the current deck. The original hand-made bucket lists were server data
    /// that did not survive (docs\01-inventory.md §9); the theme generator is a documented modern adaptation that follows
    /// Blizzard's published smart-bucket ideas: deck synergy, mana-curve correction, duplicate penalty, weighted sampling.
    /// </summary>
    public sealed class RewardGenerator
    {
        /// <summary>0.16 (labelled approximation, config Rules.BucketsFollowRunes): Death Knight buckets offer only cards that
        /// keep the run deck within 3 runes. The original server rule is not documented.</summary>
        public static bool BucketsFollowRunes = true;
        private readonly CardPool pool;
        private readonly DuelsRules rules;
        private readonly IDuelsContent content;

        public RewardGenerator(CardPool pool, DuelsRules rules, IDuelsContent content)
        {
            this.pool = pool; this.rules = rules; this.content = content;
            if (HybridFactory != null) { try { Hybrid = HybridFactory(pool, rules); } catch (Exception) { Hybrid = null; } }
        }

        /// <summary>Hybrid Buckets 1.0 (Core\Buckets): set by the plugin / tests; null = the classic theme buckets only.</summary>
        public static Func<CardPool, DuelsRules, Buckets.HybridBucketGenerator> HybridFactory;
        public Buckets.HybridBucketGenerator Hybrid;

        // ---- themes ---------------------------------------------------------------------------------------------------

        private static readonly string[] KeywordThemes = { "BATTLECRY", "DEATHRATTLE", "TAUNT", "RUSH", "DIVINE_SHIELD", "SPELLPOWER",
            "SECRET", "DISCOVER", "LIFESTEAL", "COMBO", "OVERLOAD", "CHOOSE_ONE", "FREEZE", "POISONOUS", "WINDFURY", "STEALTH", "REBORN" };

        public static IEnumerable<string> ThemesOf(PoolCard c)
        {
            foreach (var race in c.Races) yield return "RACE:" + race;
            if (c.SpellSchool.Length > 0) yield return "SCHOOL:" + c.SpellSchool;
            foreach (var k in KeywordThemes) if (c.Keywords.Contains(k)) yield return "KW:" + k;
            if (c.Type == "WEAPON") yield return "TYPE:WEAPON";
            if (c.Type == "SPELL") yield return "TYPE:SPELL";
            if (c.Type == "MINION" && c.Cost <= 2) yield return "CURVE:EARLY";
            if (c.Cost >= 6) yield return "CURVE:BIG";
            if (c.Class != "NEUTRAL") yield return "CLASS:" + c.Class;
        }

        /// <summary>
        /// The client's original bucket-name cards (PVPDR_Duels_Buckets_*; the loot screen shows option[0]'s card name as
        /// the bucket title, data\duels_bucket_labels.tsv). Only themes whose content matches an original label are mapped;
        /// buckets are built from mapped themes first, so the titles are the original Duels names.
        /// </summary>
        public static readonly Dictionary<string, string> ThemeLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "RACE:BEAST", "PVPDR_Duels_Buckets_Beast" },            // Beasts
            { "RACE:DRAGON", "PVPDR_Duels_Buckets_NDragons" },        // Dragons
            { "RACE:MURLOC", "PVPDR_Duels_Buckets_WMurloc" },         // Chum Bucket
            { "RACE:MECHANICAL", "PVPDR_Duels_Buckets_PMech" },       // Divine Engines
            { "RACE:DEMON", "PVPDR_Duels_Buckets_WDemons" },          // Demons
            { "RACE:NAGA", "PVPDR_Duels_Buckets_Naga" },              // Down where it's wetter
            { "RACE:ELEMENTAL", "PVPDR_Duels_Buckets_SElement" },     // Invoke the Elements
            { "RACE:PIRATE", "PVPDR_Duels_Buckets_WrARRRRRRG" },      // ARRRRRRG!
            { "RACE:TOTEM", "PVPDR_Duels_Buckets_ShTotems" },         // Totems
            { "KW:DEATHRATTLE", "PVPDR_Duels_Buckets_NDeathratt" },   // Deathrattle
            { "KW:TAUNT", "PVPDR_Duels_Buckets_NTaunt" },             // Taunt
            { "KW:BATTLECRY", "PVPDR_Duels_Buckets_NBattlecry" },     // Battlecries and Combos
            { "KW:COMBO", "PVPDR_Duels_Buckets_RCombo" },             // Combos
            { "KW:SECRET", "PVPDR_Duels_Buckets_Secret" },            // Traps and Trappers
            { "KW:RUSH", "PVPDR_Duels_Buckets_WRush" },               // Rush
            { "KW:SPELLPOWER", "PVPDR_Duels_Buckets_MSpellPowe" },    // Path to Power
            { "KW:OVERLOAD", "PVPDR_Duels_Buckets_ShOverload" },      // Overloaded!
            { "KW:FREEZE", "PVPDR_Duels_Buckets_IceCold" },           // Ice Cold
            { "KW:STEALTH", "PVPDR_Duels_Buckets_RStealth" },         // Shadow Agents
            { "KW:DIVINE_SHIELD", "PVPDR_Duels_Buckets_PaDivine" },   // Holy Warriors
            { "KW:LIFESTEAL", "PVPDR_Duels_Buckets_NLiveToWin" },     // Live to Win
            { "KW:CHOOSE_ONE", "PVPDR_Duels_Buckets_Balance" },       // Balance
            { "KW:DISCOVER", "PVPDR_Duels_Buckets_PShenaniga" },      // Visions
            { "SCHOOL:FIRE", "PVPDR_Duels_Buckets_MFire" },           // Fire!!!
            { "SCHOOL:FROST", "PVPDR_Duels_Buckets_MFrost" },         // Frost
            { "SCHOOL:SHADOW", "PVPDR_Duels_Buckets_PShadow" },       // Shadows
            { "SCHOOL:FEL", "PVPDR_Duels_Buckets_DHFurusFel" },       // Furious Fel
            { "SCHOOL:NATURE", "PVPDR_Duels_Buckets_Tokens" },        // Nature's Army
            { "SCHOOL:HOLY", "PVPDR_Duels_Buckets_PaHealing" },       // Caretaking
            { "TYPE:WEAPON", "PVPDR_Duels_Buckets_Weapon" },          // Arsenal
            { "TYPE:SPELL", "PVPDR_Duels_Buckets_MSpells" },          // More Spells!
            { "CURVE:EARLY", "PVPDR_Duels_Buckets_NLowCost" },        // Underlings
            { "CURVE:BIG", "PVPDR_Duels_Buckets_NHighCost" },         // Bruisers
        };

        public static string ThemeTitle(string theme)
        {
            int colon = theme.IndexOf(':');
            string kind = theme.Substring(0, colon), value = theme.Substring(colon + 1);
            string nice = Title(value.Replace('_', ' '));
            switch (kind)
            {
                case "RACE": return nice + "s";
                case "SCHOOL": return nice + " Spells";
                case "TYPE": return value == "WEAPON" ? "Armory" : "Spellbook";
                case "CURVE": return value == "EARLY" ? "Early Game" : "Big Plays";
                case "CLASS": return nice + " Specials";
                default:
                    switch (value)
                    {
                        case "SPELLPOWER": return "Spell Damage";
                        case "CHOOSE_ONE": return "Choose One";
                        default: return nice;
                    }
            }
        }

        private static string Title(string s)
        {
            var words = s.ToLowerInvariant().Split(' ');
            for (int i = 0; i < words.Length; i++)
                if (words[i].Length > 0) words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        private double RarityWeight(PoolCard c, int round)
        {
            // Early rounds favour commons/rares; later rounds open up epics and legendaries ("strength by progression").
            switch (c.Rarity)
            {
                case "LEGENDARY": return round <= 2 ? 0.15 : round <= 6 ? 0.45 : 0.8;
                case "EPIC": return round <= 2 ? 0.45 : round <= 6 ? 0.8 : 1.0;
                case "RARE": return 1.0;
                default: return round <= 4 ? 1.1 : 0.9;
            }
        }

        // ---- buckets --------------------------------------------------------------------------------------------------

        public RewardOffer Buckets(RunState run, int round, long seed)
        {
            var met = DeckConditions.Met(run, pool);   // 0.31: conditions the deck meets (Chef, Hamuul, Mug'Zee, no duplicates ...)
            if (Hybrid != null && Hybrid.Data.Enabled)
            {
                List<Buckets.Package> packages = null;
                try { packages = Hybrid.Offer(run, round, seed); } catch (Exception e) { Hybrid.Log.Add("hybrid buckets failed: " + e.GetBaseException().Message); }
                if (packages != null && packages.Count > 0)
                {
                    var hybrid = new RewardOffer { Kind = "Bucket", Round = round, Seed = seed };
                    foreach (var p in packages)
                        hybrid.Buckets.Add(new Bucket { Theme = p.Category + ":" + (p.Archetype ?? ""), Title = p.Title, LabelCardId = p.Label, Category = p.Category,
                            Archetype = p.Archetype, Template = p.Template, Explain = p.Explain(), Cards = p.CardIds, Role = p.Role,
                            PrimaryTags = new List<string>(p.PrimaryTags), SecondaryTags = new List<string>(p.SecondaryTags), Breaks = new List<string>(p.Breaks) });
                    if (hybrid.Buckets.Count < rules.BucketCount)
                    {
                        // documented safe fallback: classic theme buckets with cards not already offered fill the missing places
                        var used = new HashSet<string>(hybrid.Buckets.SelectMany(b => b.Cards), StringComparer.Ordinal);
                        foreach (var b in ClassicSafeFirst(run, round, seed, met).Buckets.Where(b => !b.Cards.Any(used.Contains)))
                        {
                            if (hybrid.Buckets.Count >= rules.BucketCount) break;
                            b.Category = "Classic"; hybrid.Buckets.Add(b);
                        }
                    }
                    EnforceEmptyRule(run, hybrid, round, seed);
                    BreakingLast(hybrid);
                    if (hybrid.Buckets.Count >= rules.BucketCount) return Remember(run, hybrid);
                }
            }
            var classic = ClassicSafeFirst(run, round, seed, met);
            EnforceEmptyRule(run, classic, round, seed);
            BreakingLast(classic);
            return Remember(run, classic);
        }

        /// <summary>0.31: a bucket that breaks a deck condition is shown after the others (and named so).</summary>
        private static void BreakingLast(RewardOffer offer)
        {
            if (!offer.Buckets.Any(Breaking)) return;
            offer.Buckets = offer.Buckets.OrderBy(b => Breaking(b) ? 1 : 0).ToList();   // stable
        }

        public static bool Breaking(Bucket b) { return b != null && b.Breaks != null && b.Breaks.Count > 0; }

        /// <summary>0.31: classic buckets that keep the deck's conditions; buckets that break one only fill what is missing.</summary>
        private RewardOffer ClassicSafeFirst(RunState run, int round, long seed, List<DeckCondition> met)
        {
            if (met.Count == 0) return ClassicBuckets(run, round, seed);
            var offer = ClassicBuckets(run, round, seed, met);
            if (offer.Buckets.Count >= rules.BucketCount) return offer;
            var used = new HashSet<string>(offer.Buckets.SelectMany(b => b.Cards), StringComparer.Ordinal);
            foreach (var b in ClassicBuckets(run, round, seed).Buckets.Where(b => !b.Cards.Any(used.Contains) && !offer.Buckets.Any(o => o.Theme == b.Theme)).ToList())
            {
                if (offer.Buckets.Count >= rules.BucketCount) break;
                b.Breaks = DeckConditions.Broken(met, run, b.Cards, pool).Select(k => k.Id).ToList();
                if (b.Breaks.Count > 0) { b.LabelCardId = SoloStoneMods.Duels.Core.Buckets.BucketLabels.Breaks; b.Title = SoloStoneMods.Duels.Core.Buckets.BucketLabels.BreaksName; }
                offer.Buckets.Add(b);
            }
            return offer;
        }

        public static bool IsEmptyBucket(Bucket b) { return b != null && (b.Category == "Empty" || (b.Cards.Count == 0 && b.LabelCardId == SoloStoneMods.Duels.Core.Buckets.BucketLabels.Empty)); }

        /// <summary>
        /// 0.29.1 (user rule, replaces the 0.25 "after round 6, 15 %" empty bucket): with fewer than EmptyBucketFromWins
        /// completed wins no bucket is empty; from then on exactly ONE of the BucketCount choices is an empty bucket, at a
        /// random position (seeded), and the other choices keep their cards. The Fabled bucket is never the one replaced. With
        /// one normal bucket too few, the empty bucket is added instead of replacing one; there is never a second empty bucket.
        /// </summary>
        public void EnforceEmptyRule(RunState run, RewardOffer offer, int round, long seed)
        {
            if (offer == null || offer.Kind != "Bucket") return;
            var empties = offer.Buckets.Where(IsEmptyBucket).ToList();
            bool required = rules.EmptyBucketFromWins > 0 && run.Wins >= rules.EmptyBucketFromWins;
            if (!required) { foreach (var e in empties) offer.Buckets.Remove(e); return; }   // an empty choice below the threshold is never intended
            foreach (var e in empties.Skip(1)) offer.Buckets.Remove(e);
            var rng = DuelsRandom.For(seed, "bucket-empty", round);
            var empty = empties.FirstOrDefault();
            if (empty == null)
            {
                if (offer.Buckets.Count < rules.BucketCount - 1) return;                      // too few normal buckets: the round has no loot
                var e = SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator.EmptyPackage();
                empty = new Bucket { Theme = "Empty:", Title = e.Title, LabelCardId = e.Label, Category = e.Category, Template = e.Template, Role = e.Role, Explain = "0.29.1: mandatory empty bucket from " + rules.EmptyBucketFromWins + " wins" };
                if (offer.Buckets.Count >= rules.BucketCount)
                {
                    var places = Enumerable.Range(0, offer.Buckets.Count).Where(i => offer.Buckets[i].Category != "Fabled").ToList();
                    // 0.31: the empty bucket replaces one that breaks the deck before it replaces a safe one
                    var breaking = places.Where(i => Breaking(offer.Buckets[i])).ToList();
                    if (breaking.Count > 0) places = breaking;
                    offer.Buckets.RemoveAt(places[rng.Next(places.Count)]);
                }
            }
            else offer.Buckets.Remove(empty);
            while (offer.Buckets.Count > rules.BucketCount - 1) offer.Buckets.RemoveAt(offer.Buckets.Count - 1);
            offer.Buckets.Insert(rng.Next(offer.Buckets.Count + 1), empty);                    // position: random, seeded
            run.EmptyBucketsOffered++;
        }

        /// <summary>0.25 reward history: every offered bucket of this round goes into RunState.BucketOffers (an offer rebuilt for
        /// the same round replaces its earlier records). Selection is marked later (RunState.MarkBucketChosen).</summary>
        public static RewardOffer Remember(RunState run, RewardOffer offer)
        {
            if (run == null || offer == null) return offer;
            run.BucketOffers.RemoveAll(r => r.Round == offer.Round);
            for (int i = 0; i < offer.Buckets.Count; i++)
            {
                var b = offer.Buckets[i];
                var rec = new BucketOfferRecord { Round = offer.Round, Slot = i, Template = b.Template ?? b.Theme, Category = b.Category, Archetype = b.Archetype,
                    Title = b.Title, Label = b.LabelCardId, Role = b.Role, Cards = new List<string>(b.Cards),
                    Direction = string.IsNullOrEmpty(b.Archetype) ? (b.Category ?? b.Theme) : b.Archetype };
                if (b.PrimaryTags != null) rec.PrimaryTags.AddRange(b.PrimaryTags);
                if (b.SecondaryTags != null) rec.SecondaryTags.AddRange(b.SecondaryTags);
                run.BucketOffers.Add(rec);
            }
            while (run.BucketOffers.Count > 120) run.BucketOffers.RemoveAt(0);
            return offer;
        }

        /// <summary>The pre-1.0 theme buckets (kept as the fallback and for Rules.HybridBuckets = false).</summary>
        public RewardOffer ClassicBuckets(RunState run, int round, long seed) { return ClassicBuckets(run, round, seed, null); }

        private RewardOffer ClassicBuckets(RunState run, int round, long seed, List<DeckCondition> keep)
        {
            var rng = DuelsRandom.For(seed, "buckets", round);
            var candidates = pool.EligibleSingles(run.HeroClasses);   // 0.19: no Fabled cards in buckets
            var deckCards = run.Deck.Select(pool.Get).Where(c => c != null).ToList();
            var inDeck = new HashSet<string>(run.Deck, StringComparer.Ordinal);
            // A legendary already in the deck is never offered again; other duplicates stay possible but are penalised.
            candidates = candidates.Where(c => !(c.IsLegendary && inDeck.Contains(c.Id))).ToList();
            // 0.16: a Death Knight deck stays rune-legal (deck cards, not in-match generation: Discover etc. are unaffected)
            if (CardPool.UsesRunes(run.HeroClasses) && BucketsFollowRunes)
                candidates = candidates.Where(c => pool.FitsRunes(run.Deck, c.Id)).ToList();
            if (keep != null && keep.Count > 0) candidates = candidates.Where(c => DeckConditions.Allows(keep, run, c, pool)).ToList();   // 0.31
            if (SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator.Use22) candidates = candidates.Where(c => DeckConditions.CanWork(run, c, pool)).ToList();      // 0.33.1

            var byTheme = new Dictionary<string, List<PoolCard>>(StringComparer.Ordinal);
            foreach (var c in candidates)
                foreach (var t in ThemesOf(c))
                {
                    List<PoolCard> list;
                    if (!byTheme.TryGetValue(t, out list)) byTheme[t] = list = new List<PoolCard>();
                    list.Add(c);
                }
            var deckThemes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var c in deckCards) foreach (var t in ThemesOf(c)) deckThemes[t] = (deckThemes.ContainsKey(t) ? deckThemes[t] : 0) + 1;
            double avgCost = deckCards.Count == 0 ? 3 : deckCards.Average(c => c.Cost);

            var themes = byTheme.Where(kv => kv.Value.Count >= rules.CardsPerBucket).Select(kv => kv.Key).ToList();
            // Original bucket names first: unlabelled themes (e.g. CLASS:*) only when fewer than three labelled ones exist.
            var labelled = themes.Where(ThemeLabels.ContainsKey).ToList();
            if (labelled.Count >= rules.BucketCount) themes = labelled;
            themes.Sort(StringComparer.Ordinal);   // deterministic order before weighted sampling
            Func<string, double> themeWeight = t =>
            {
                int count; deckThemes.TryGetValue(t, out count);
                double w = 1.0 + 3.0 * count / Math.Max(1, deckCards.Count);
                if (t == "CURVE:BIG" && avgCost < 3.2) w *= 1.6;      // curve correction: cheap decks are offered big plays
                if (t == "CURVE:EARLY" && avgCost > 4.2) w *= 1.6;
                if (run.RecentThemes.Contains(t)) w *= 0.25;           // avoid repeating the last offers
                return w;
            };
            var chosen = rng.WeightedDistinct(themes, themeWeight, rules.BucketCount);

            var offer = new RewardOffer { Kind = "Bucket", Round = round, Seed = seed };
            var used = new HashSet<string>(StringComparer.Ordinal);
            // 0.6.1: a drawn theme whose cards were already taken by the other buckets used to be dropped with no
            // replacement, leaving 2 buckets; the client's loot screen waits for all three and froze (user report
            // 2026-11-13 19:48, save data 25=[0]). Back-up themes, labelled first, fill the missing buckets.
            var fillRng = DuelsRandom.For(seed, "buckets-fill", round);
            var backups = fillRng.WeightedDistinct(themes.Where(t => !chosen.Contains(t)).ToList(), themeWeight, themes.Count)
                .Concat(byTheme.Keys.Where(t => !themes.Contains(t)).OrderBy(t => ThemeLabels.ContainsKey(t) ? 0 : 1).ThenBy(t => t, StringComparer.Ordinal))
                .ToList();
            foreach (var theme in chosen.Concat(backups))
            {
                if (offer.Buckets.Count >= rules.BucketCount) break;
                if (offer.Buckets.Any(b => b.Theme == theme)) continue;
                var list = byTheme[theme].Where(c => !used.Contains(c.Id)).ToList();
                var picks = rng.WeightedDistinct(list, c =>
                {
                    double w = RarityWeight(c, round);
                    if (inDeck.Contains(c.Id)) w *= 0.25;                                   // duplicate penalty
                    int shared = ThemesOf(c).Count(t => deckThemes.ContainsKey(t));
                    return w * (1.0 + 0.35 * shared);                                       // synergy with the deck
                }, rules.CardsPerBucket);
                if (picks.Count < rules.CardsPerBucket) continue;
                if (keep != null && keep.Count > 0 && DeckConditions.Broken(keep, run, picks.Select(p => p.Id).ToList(), pool).Count > 0) continue;
                foreach (var p in picks) used.Add(p.Id);
                string label;
                ThemeLabels.TryGetValue(theme, out label);
                offer.Buckets.Add(new Bucket { Theme = theme, Title = ThemeTitle(theme), LabelCardId = label, Cards = picks.Select(p => p.Id).ToList() });
            }
            return offer;
        }

        // ---- treasures ------------------------------------------------------------------------------------------------

        /// <summary>Ultra Rare chance per offer slot (wiki: Ultra Rare treasures "only had a 1% chance to be offered"; whether
        /// per slot or per offer is not documented - SoloStone: per slot, at most one Ultra Rare in an offer).</summary>
        public static double UltraRareChance = 0.01;

        /// <summary>Text of a treasure / Hero Power card (catalog); set by the plugin and tests. Null: no deck-aware filtering.</summary>
        public static Func<string, string> TreasureText;
        /// <summary>0.35.1: how often each treasure was shown in the last finished runs (RunManager.LoadRecentTreasures; null = none).</summary>
        public Dictionary<string, int> RecentRunTreasures;
        /// <summary>0.35.1 tuning (measured in tests\buckets22 -Mode treasures; see docs\38-v0351-recommendations.md).</summary>
        public static double LastOfferPenalty = 0.30, EarlierOfferPenalty = 0.60, RecentRunPenalty = 0.85, RecentRunFloor = 0.60,
            WinConditionBonus = 1.30, WeakCommitment = 0.60, CardsSeenPerMatch = 12;
        /// <summary>0.35.1 diagnostics of the last treasure offer: commitment, history and composition per candidate.</summary>
        public string LastVariety = "";
        public readonly Dictionary<string, double> LastCommitment = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Diagnostics: the fit of every candidate of the last treasure offer.</summary>
        public readonly List<TreasureFitResult> LastFits = new List<TreasureFitResult>();
        /// <summary>0.26 diagnostics: the eligibility decision for every candidate of the last treasure offer.</summary>
        public readonly List<EligibilityResult> LastEligibility = new List<EligibilityResult>();

        /// <summary>A treasure offer for this round, or null when no playable treasure exists (logged by the caller).
        /// 0.20: pools come from the treasure manifest (IDuelsContent.TreasurePool); at most one Ultra Rare per offer; when
        /// the scheduled pool cannot fill the offer, the other pool of the same kind fills the remaining slots (Note says
        /// so) - never a duplicate, never an owned treasure, never an untested one.</summary>
        public RewardOffer Treasures(RunState run, string kind, int round, long seed) { return Treasures(run, kind, round, seed, null); }

        /// <summary>0.29: 'exclude' (a reroll's previous choices) is removed from the candidates like an owned treasure; every
        /// other rule (pool, Ultra Rare chance, eligibility, fallback pool) is the same as for the first offer.</summary>
        public RewardOffer Treasures(RunState run, string kind, int round, long seed, ICollection<string> exclude)
        {
            var rng = DuelsRandom.For(seed, "treasure-" + kind, round);
            string basePool = kind == "Passive" ? (round <= 1 ? "Passive1" : "Passive2") : (round == 4 ? "Active2" : "Active1");
            if (rules.ScheduleVersion == "launch")
                basePool = kind == "Passive" ? (round <= 1 ? "Passive1" : "Passive2") : (round == 7 || round == 11 ? "Active2" : "Active1");
            var owned = new HashSet<string>(run.PassiveTreasures.Concat(run.ActiveTreasures), StringComparer.Ordinal);
            // Quel'Delar: once assembled, neither part is offered again (the run holds the whole sword).
            if (owned.Contains(QuelDelar.Sword)) { owned.Add(QuelDelar.Blade); owned.Add(QuelDelar.Hilt); }
            if (exclude != null) foreach (var x in exclude) owned.Add(x);
            var regular = content.TreasurePool(basePool).Where(id => !owned.Contains(id) && content.IsPlayable(id)).ToList();
            var ultra = basePool.EndsWith("2") ? content.TreasurePool(basePool + "UltraRare").Where(id => !owned.Contains(id) && content.IsPlayable(id)).ToList()
                : new List<string>();
            var offer = new RewardOffer { Kind = kind, Pool = basePool, Round = round, Seed = seed };
            // 0.26: shared eligibility (TreasureEligibility, also for virtual opponents). Blocked treasures - always-blocked ones,
            // disabled ones, a DEPENDENT treasure without activators, a self-starter with an empty pool - are never offered, not
            // even to fill a slot; the eligible ones are drawn weighted by their activator count (few activators = lower weight).
            LastFits.Clear(); LastEligibility.Clear();
            Func<string, EligibilityResult> judge = id =>
            {
                var e = TreasureText == null && TreasureEligibility.RuleFor(id) == null
                    ? new EligibilityResult { Id = id, Gate = "NO-TEXT", Weight = 0.7, Reason = "no card text available (tests)" }
                    : TreasureEligibility.Evaluate(id, run, pool, TreasureText);
                LastEligibility.Add(e);
                LastFits.Add(new TreasureFitResult { Id = id, Usability = e.Blocked ? 0 : e.Weight, Explain = e.Reason, Requirement = e.Needs ?? "" });
                return e;
            };
            var judged = regular.Concat(ultra).Distinct().ToDictionary(id => id, judge, StringComparer.Ordinal);
            var usable = regular.Where(id => !judged[id].Blocked).ToList();
            ultra = ultra.Where(id => !judged[id].Blocked).ToList();
            // 0.35.1: the weight follows how often the treasure can really work (commitment), the deck's win condition and the offer
            // history; the draw is weighted, without replacement (WeightedDistinct), and composed so that weakly supported mechanics do
            // not fill the screen and the same screen is not shown again.
            var history = (run.TreasureOffers ?? new List<TreasureOfferRecord>()).Where(o => o.Kind == kind).ToList();
            var last = history.Count == 0 ? new HashSet<string>() : new HashSet<string>(history[history.Count - 1].Ids, StringComparer.Ordinal);
            var earlier = new HashSet<string>(history.SelectMany(o => o.Ids), StringComparer.Ordinal);
            var mainMask = MainMechanics(run, round);
            LastCommitment.Clear();
            Func<string, double> weight = id =>
            {
                var e = judged[id];
                double c = Commitment(e, run);
                LastCommitment[id] = c;
                double w = (0.05 + e.Weight) * c;
                if (c < 1 && SupportsWinCondition(e, mainMask)) w *= WinConditionBonus;
                if (last.Contains(id)) w *= LastOfferPenalty; else if (earlier.Contains(id)) w *= EarlierOfferPenalty;
                int seen; if (RecentRunTreasures != null && RecentRunTreasures.TryGetValue(id, out seen)) w *= Math.Max(RecentRunFloor, Math.Pow(RecentRunPenalty, seen));
                return Math.Max(0.002, w);
            };
            var shuffled = rng.WeightedDistinct(usable, weight, usable.Count);
            shuffled = Compose(shuffled, judged, rules.TreasureChoices, history);
            // 0.31: Active Treasures go into the deck: one that breaks a condition the deck meets is drawn only when nothing else is left
            var met = kind == "Active" ? DeckConditions.Met(run, pool) : new List<DeckCondition>();
            Func<string, bool> breaks = id => met.Count > 0 && DeckConditions.BrokenByActive(met, run, id, pool).Count > 0;
            var risky = shuffled.Where(breaks).ToList();
            if (risky.Count > 0) shuffled = shuffled.Where(id => !risky.Contains(id)).ToList();
            if (met.Count > 0) ultra = ultra.Where(id => !breaks(id)).ToList();
            bool ultraUsed = false;
            for (int i = 0; i < rules.TreasureChoices && (shuffled.Count > 0 || (ultra.Count > 0 && !ultraUsed)); i++)
            {
                if (ultra.Count > 0 && !ultraUsed && (shuffled.Count == 0 || rng.NextDouble() < UltraRareChance))
                {
                    int u = rng.Next(ultra.Count); offer.Treasures.Add(ultra[u]); ultra.RemoveAt(u); ultraUsed = true;
                }
                else { offer.Treasures.Add(shuffled[0]); shuffled.RemoveAt(0); }
            }
            if (offer.Treasures.Count < rules.TreasureChoices)
            {
                string other = basePool.EndsWith("1") ? basePool.Substring(0, basePool.Length - 1) + "2" : basePool.Substring(0, basePool.Length - 1) + "1";
                var fill = content.TreasurePool(other).Where(id => !owned.Contains(id) && content.IsPlayable(id) && !offer.Treasures.Contains(id)).ToList();
                rng.Shuffle(fill);
                fill = fill.Where(id => !judge(id).Blocked).ToList();   // 0.26: the fallback pool obeys the same eligibility
                if (met.Count > 0) { var later = fill.Where(breaks).ToList(); fill = fill.Where(id => !later.Contains(id)).ToList(); risky.AddRange(later); }
                int before = offer.Treasures.Count;
                while (offer.Treasures.Count < rules.TreasureChoices && fill.Count > 0) { offer.Treasures.Add(fill[0]); fill.RemoveAt(0); }
                if (offer.Treasures.Count > before)
                    offer.Note = basePool + " had " + before + " playable treasure(s) left; " + (offer.Treasures.Count - before) + " filled from " + other;
                else if (offer.Treasures.Count > 0) offer.Note = basePool + " and " + other + " have only " + offer.Treasures.Count + " playable treasure(s) left";
            }
            int safe = offer.Treasures.Count;
            while (offer.Treasures.Count < rules.TreasureChoices && risky.Count > 0) { if (!offer.Treasures.Contains(risky[0])) offer.Treasures.Add(risky[0]); risky.RemoveAt(0); }
            if (offer.Treasures.Count > safe) offer.Note = (offer.Note == null ? "" : offer.Note + "; ") + (offer.Treasures.Count - safe) + " choice(s) break " + DeckConditions.Describe(met);
            LastVariety = string.Join(", ", offer.Treasures.Select(id => id + " (" + (judged.ContainsKey(id) ? judged[id].Gate : "?") + ", commitment "
                + (LastCommitment.ContainsKey(id) ? LastCommitment[id].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "-")
                + (last.Contains(id) ? ", shown last time" : earlier.Contains(id) ? ", shown earlier" : "") + ")").ToArray())
                + (usable.Count < rules.TreasureChoices + 2 ? " | small eligible pool (" + usable.Count + "): deterministic order of the weighted draw" : "");
            return offer.Treasures.Count == 0 ? null : offer;
        }

        // ---- 0.35.1: mechanic-aware treasure evaluation ----------------------------------------------------------------

        private static readonly System.Text.RegularExpressions.Regex Replays = new System.Text.RegularExpressions.Regex(
            @"\bcop(y|ies)\b|\bresurrect|\b(re)?summon\b[^.]{0,40}\b(that died|died this game)\b|\bcast it again\b|\btwice\b|\breturn\b[^.]{0,30}\bto your hand\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// How realistically a treasure's condition is met in this run's matches (1 = always; lower = rarely), from its ACTUAL activators
        /// (TreasureEligibility: deck cards that provide what it needs, plus the Hero Power, Signature and owned treasures, which are always
        /// there). Deck activators become the chance to see at least one in the ~12 cards of a match; copy/replay cards in the deck count
        /// as extra activations of the activators they can repeat. Broad treasures and self-starters are 1. A deck with one incidental
        /// Dragon gets a low value for a Dragon treasure; a Dragon deck, or one Dragon that the deck copies and replays, a high one.
        /// </summary>
        public double Commitment(EligibilityResult e, RunState run)
        {
            if (e == null || e.Blocked) return 0;
            if (e.Gate == null || e.Gate.Contains("BROAD") || e.Gate == "SELF_STARTER" || e.Gate == "NO-TEXT" || (e.Gate == "HERO_POWER" && e.Needs.Length == 0)) return 1;
            // the Hero Power, Signature and owned treasures are there every match (DEPENDENT rules mark them "(source)"; the AUTO path
            // lists their plain ids)
            var own = new HashSet<string>(new[] { run.HeroPowerId, run.SignatureTreasureId }.Concat(run.PassiveTreasures).Concat(run.ActiveTreasures)
                .Where(x => !string.IsNullOrEmpty(x)), StringComparer.Ordinal);
            Func<string, bool> isSource = a => a.EndsWith("(source)", StringComparison.Ordinal) || own.Contains(a);
            if (e.Activators.Any(isSource)) return 1;
            var deckActs = e.Activators.Where(a => !isSource(a)).ToList();
            if (deckActs.Count == 0) return 0.2;
            int deck = Math.Max(10, run.Deck.Count + run.ActiveTreasures.Count + (string.IsNullOrEmpty(run.SignatureTreasureId) ? 0 : 1));
            int replays = run.Deck.Count(id => { var c = pool.Get(id); return c != null && !deckActs.Contains(id) && Replays.IsMatch(c.Text ?? ""); });
            double eff = deckActs.Count + 0.5 * Math.Min(deckActs.Count * 2, replays);
            double share = Math.Min(0.95, eff / deck);
            double p = 1 - Math.Pow(1 - share, CardsSeenPerMatch);
            return Math.Max(0.05, Math.Min(1, Math.Pow(p, 1.5)));
        }

        /// <summary>The deck's main mechanics (DeckReport, cached per deck state; 0 when Buckets 2.2 is not in use).</summary>
        private ulong MainMechanics(RunState run, int round)
        {
            try { return Hybrid != null && SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator.Use22 ? Hybrid.Report(run, round).MainMask : 0; }
            catch (Exception) { return 0; }
        }

        /// <summary>A dependent treasure whose activators belong to the deck's main mechanics supports its win condition.</summary>
        private bool SupportsWinCondition(EligibilityResult e, ulong main)
        {
            if (main == 0) return false;
            foreach (var a in e.Activators)
            {
                var c = pool.Get(a);
                if (c != null && (SoloStoneMods.Duels.Core.Buckets.Mechanics.Of(c, null).All & main) != 0) return true;
            }
            return false;
        }

        /// <summary>
        /// The offer order after the weighted draw: (1) at most one treasure per weakly supported requirement (commitment below
        /// WeakCommitment) and at most two per requirement otherwise, so one incidental Dragon never brings three Dragon treasures;
        /// (2) the first 'choices' never repeat a full screen shown before in this run when other eligible treasures exist.
        /// Treasures held back stay at the end (used only when nothing else is left), so a small pool still fills the screen.
        /// </summary>
        private List<string> Compose(List<string> drawn, Dictionary<string, EligibilityResult> judged, int choices, List<TreasureOfferRecord> history)
        {
            var front = new List<string>(); var back = new List<string>();
            var perNeed = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var id in drawn)
            {
                var e = judged[id];
                string need = e.Needs ?? "";
                if (need.Length > 0)
                {
                    int n; perNeed.TryGetValue(need, out n);
                    double c; LastCommitment.TryGetValue(id, out c);
                    if (n >= (c < WeakCommitment ? 1 : 2)) { back.Add(id); continue; }
                    perNeed[need] = n + 1;
                }
                front.Add(id);
            }
            var result = front.Concat(back).ToList();
            if (result.Count > choices && history.Count > 0)
            {
                var screens = history.Select(o => new HashSet<string>(o.Ids, StringComparer.Ordinal)).ToList();
                for (int tries = 0; tries < result.Count - choices && screens.Any(s => s.SetEquals(result.Take(choices))); tries++)
                {
                    // swap the last of the screen with the next candidate: the screen changes by one treasure
                    var next = result[choices + tries];
                    result[choices + tries] = result[choices - 1];
                    result[choices - 1] = next;
                }
            }
            return result;
        }
    }
}
