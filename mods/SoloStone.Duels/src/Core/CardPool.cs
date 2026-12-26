using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>Engine-independent view of one card, filled by the engine adapter (Engine\EnginePool.cs).</summary>
    public sealed class PoolCard
    {
        public string Id;
        public string Name;
        public string Text;
        public string Class;                                   // engine CardClass name, NEUTRAL for neutrals
        public int Cost;
        /// <summary>0.33: printed Attack and Health (minions; weapons: Attack).</summary>
        public int Attack, Health;
        public string Type;                                    // MINION, SPELL, WEAPON, LOCATION, HERO
        public string Rarity;                                  // COMMON, RARE, EPIC, LEGENDARY, FREE
        public string SpellSchool = "";                        // ARCANE, FIRE, FROST, NATURE, HOLY, SHADOW, FEL ("" none)
        public readonly List<string> Races = new List<string>();
        public readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> AllowedFor = new HashSet<string>(StringComparer.Ordinal); // hero classes that may include it
        public bool StandardLegal;                             // Duels format: SoloStone's Standard list (StandardSets.CollectibleIds) and, 0.32, the admitted expansions (Engine\ExtraSets)
        public bool Implemented;                               // engine Card.Implemented
        public bool Collectible;
        /// <summary>0.16: Death Knight rune costs (client COST_BLOOD / COST_FROST / COST_UNHOLY).</summary>
        public int RuneBlood, RuneFrost, RuneUnholy;

        /// <summary>Hybrid Buckets: the card's set (engine CardSet name: expansion identity) and Quest/Questline flag.</summary>
        public string Set = "";
        public bool IsQuest;
        public bool IsLegendary { get { return Rarity == "LEGENDARY"; } }
        /// <summary>0.26 treasure eligibility: mechanics the card itself USES (engine tags and the bold keyword of its own ability,
        /// not a word in a sentence): kindred, herald, shatter, colossal, prepare, assemble, imbue, darkgift, rewind, fabled, quest,
        /// chooseone, discover, discover_minion, corpse_spend, dredge, bribe, secret. Filled by EnginePool.Describe.</summary>
        public readonly HashSet<string> Mechanics = new HashSet<string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// The Duels card-pool format: SoloStone's installed Standard list, filtered to implemented collectible cards,
    /// minus the Duels deny list. Independent of the normal Standard/Wild rules (nothing there is modified).
    /// Versioned so a future rotation can ship a new format without breaking saved runs.
    /// </summary>
    public sealed class DuelsFormat
    {
        public string Version = "duels-standard-1";
        public string Baseline = "SoloStone StandardSets.CollectibleIds";
        public readonly HashSet<string> Deny = new HashSet<string>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> DenyReasons = new Dictionary<string, string>(StringComparer.Ordinal);

        public void AddDeny(string id, string reason) { Deny.Add(id); DenyReasons[id] = reason; }

        /// <summary>Lines "CARD_ID<TAB>reason"; '#' comments.</summary>
        public static DuelsFormat Parse(string text, string version)
        {
            var f = new DuelsFormat();
            if (!string.IsNullOrEmpty(version)) f.Version = version;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var parts = line.Split('\t');
                f.AddDeny(parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : "deny list");
            }
            return f;
        }
    }

    public sealed class CardPool
    {
        public readonly DuelsFormat Format;
        private readonly Dictionary<string, PoolCard> cards = new Dictionary<string, PoolCard>(StringComparer.Ordinal);
        /// <summary>Base hero card id per class (opponents without a Duels hero).</summary>
        public readonly Dictionary<string, string> ClassHeroes = new Dictionary<string, string>(StringComparer.Ordinal);

        public CardPool(IEnumerable<PoolCard> all, DuelsFormat format)
        {
            Format = format ?? new DuelsFormat();
            foreach (var c in all) cards[c.Id] = c;
        }

        public IEnumerable<PoolCard> All { get { return cards.Values; } }

        // ---- 0.16: Death Knight runes ------------------------------------------------------------------------------------
        // A deck's runes are the per-type maxima of its cards' rune costs (copies never add); a Death Knight deck may use at
        // most 3 runes in total. RuneCounter is the ENGINE's own rule (SabberStoneCore RuneRules.FromCards, set by
        // EnginePool.Build), so the Duels checks and SoloStone's deckbuilding never disagree; without it (engine-free unit
        // use) the same maxima are taken from the pool's card data.
        public Func<IEnumerable<string>, int[]> RuneCounter;

        // 0.19: Fabled packages. The ENGINE's own rule (SabberStoneCore FabledRules, injected by EnginePool.Build): a Fabled
        // card comes with its companions (non-collectible, so not in this pool), each companion exactly once per Fabled
        // copy, and the companions take deck slots (the Collection Manager adds them and counts them: 3 of the 15).
        /// <summary>Companions of a Fabled card (empty for other cards).</summary>
        public Func<string, IList<string>> FabledBundle;
        /// <summary>The engine's Fabled deck errors for a deck (companion counts, Fabled+ rules).</summary>
        public Func<IEnumerable<string>, IEnumerable<string>> FabledErrors;

        public bool IsFabled(string id) { return FabledBundle != null && FabledBundle(id).Count > 0; }

        /// <summary>Companions brought by the Fabled cards of this deck.</summary>
        public HashSet<string> CompanionsIn(IEnumerable<string> deck)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (FabledBundle != null && deck != null) foreach (var id in deck) foreach (var c in FabledBundle(id)) set.Add(c);
            return set;
        }

        /// <summary>Cards for generated decks and buckets (one card at a time): no Fabled cards, whose companions could not
        /// come along. Players can still build a Fabled package into their starting deck.</summary>
        public List<PoolCard> EligibleSingles(IList<string> heroClasses)
        {
            return Eligible(heroClasses).Where(c => !IsFabled(c.Id)).ToList();
        }
        public const int MaxRunes = 3;

        public static bool UsesRunes(IList<string> heroClasses) { return heroClasses != null && heroClasses.Contains("DEATHKNIGHT"); }

        /// <summary>Blood, Frost, Unholy needed by these cards.</summary>
        public int[] Runes(IEnumerable<string> ids)
        {
            var list = (ids ?? new string[0]).Where(id => Get(id) != null).ToList();
            if (RuneCounter != null) return RuneCounter(list);
            var r = new int[3];
            foreach (var c in list.Select(Get)) { r[0] = Math.Max(r[0], c.RuneBlood); r[1] = Math.Max(r[1], c.RuneFrost); r[2] = Math.Max(r[2], c.RuneUnholy); }
            return r;
        }

        public static int Total(int[] runes) { return runes[0] + runes[1] + runes[2]; }

        /// <summary>"BBU", "FFF", "" (no rune needed).</summary>
        public static string Describe(int[] runes)
        {
            return new string('B', runes[0]) + new string('F', runes[1]) + new string('U', runes[2]);
        }

        /// <summary>True when adding 'card' to 'deck' keeps a Death Knight deck within 3 runes.</summary>
        public bool FitsRunes(IEnumerable<string> deck, string card)
        {
            return Total(Runes((deck ?? new string[0]).Concat(new[] { card }))) <= MaxRunes;
        }

        /// <summary>True when the card's rune costs fit inside a chosen rune set (b, f, u).</summary>
        public bool FitsRuneSet(string card, int[] set)
        {
            var r = Runes(new[] { card });
            return r[0] <= set[0] && r[1] <= set[1] && r[2] <= set[2];
        }

        /// <summary>The ten legal three-rune sets (BBB, BBF, BBU, BFF, BFU, BUU, FFF, FFU, FUU, UUU).</summary>
        public static List<int[]> AllRuneSets()
        {
            var sets = new List<int[]>();
            for (int b = 0; b <= MaxRunes; b++)
                for (int f = 0; f <= MaxRunes - b; f++)
                    sets.Add(new[] { b, f, MaxRunes - b - f });
            return sets;
        }

        /// <summary>Rune problems of a deck for these hero classes (none for non-Death Knights).</summary>
        public List<string> RuneProblems(IList<string> deck, IList<string> heroClasses)
        {
            var problems = new List<string>();
            if (!UsesRunes(heroClasses) || deck == null) return problems;
            var runes = Runes(deck);
            if (Total(runes) <= MaxRunes) return problems;
            var needy = deck.Distinct().Where(id => Get(id) != null && Total(Runes(new[] { id })) > 0)
                .Select(id => Get(id).Name + " " + Describe(Runes(new[] { id }))).ToList();
            problems.Add("Death Knight runes: these cards need " + Describe(runes) + " (" + Total(runes) + " runes), a deck may use only "
                + MaxRunes + ". Cards with runes: " + string.Join(", ", needy.ToArray()));
            return problems;
        }

        public PoolCard Get(string id)
        {
            PoolCard c;
            return id != null && cards.TryGetValue(id, out c) ? c : null;
        }

        /// <summary>Why a card may not start in a Duels deck for these hero classes; null when it may.</summary>
        public string Ineligible(string id, IList<string> heroClasses)
        {
            var c = Get(id);
            if (c == null) return "unknown card";
            if (!c.Collectible) return "not collectible (generated cards are never deck cards)";
            if (!c.StandardLegal) return "not in SoloStone Standard or an admitted expansion";
            if (!c.Implemented) return "gameplay not implemented in the engine";
            if (c.Type == "HERO" && c.Cost == 0) return "hero portrait";
            if (Format.Deny.Contains(id)) return "Duels deny list: " + Format.DenyReasons[id];
            if (!heroClasses.Any(cls => c.AllowedFor.Contains(cls))) return "not usable by " + string.Join("/", heroClasses.ToArray());
            return null;
        }

        public List<PoolCard> Eligible(IList<string> heroClasses)
        {
            return cards.Values.Where(c => Ineligible(c.Id, heroClasses) == null)
                .OrderBy(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();
        }

        /// <summary>Starting-deck validation (original ruleset 468: 15 cards, one copy each, class or neutral). The Duels
        /// collection shows a card's copies, but the deck takes only one of each.</summary>
        public List<string> ValidateStartingDeck(IList<string> deck, IList<string> heroClasses, int size)
        {
            var problems = new List<string>();
            if (deck == null) { problems.Add("no deck"); return problems; }
            if (deck.Count != size) problems.Add("deck has " + deck.Count + " cards, needs exactly " + size);
            foreach (var dup in deck.GroupBy(id => id).Where(g => g.Count() > 1))
                problems.Add("duplicate " + dup.Key + " (Duels starting decks hold one copy of each card)");
            var companions = CompanionsIn(deck);   // 0.19: a Fabled card's companions are legal with it
            foreach (var id in deck.Distinct())
            {
                if (companions.Contains(id)) continue;
                string why = Ineligible(id, heroClasses);
                if (why != null) problems.Add(id + ": " + why);
            }
            if (FabledErrors != null)
                foreach (var e in FabledErrors(deck)) problems.Add(e);
            problems.AddRange(RuneProblems(deck, heroClasses));   // 0.16: Death Knight runes
            return problems;
        }
    }
}
