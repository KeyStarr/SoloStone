// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the run's data (boss pools per chapter and level, boss decks, the Plague Lords' phases, the explorers' loot
// buckets, reward pools, the run's numbers) from data/adventure/uldum-pools.txt and data/adventure/uldum/*.json, which were made
// from the public wiki (hearthstone.wiki.gg, Tombs of Terror and its boss pages). Same layout as the Dalaran Heist's HeistCatalog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;

namespace SabberStoneCore.Adventure
{
    internal sealed class TombsCatalog
    {
        private sealed class Entry
        {
            public string Id { get; set; }
            public int Count { get; set; }
        }

        private sealed class Quantity
        {
            public bool Normal { get; set; }
            public bool Heroic { get; set; }
        }

        private sealed class Phase
        {
            public Entry[] Normal { get; set; }
            public Entry[] Heroic { get; set; }
            public Entry[] NormalExtra { get; set; }
            public Entry[] HeroicExtra { get; set; }
        }

        private sealed class BossDeck
        {
            public string Id { get; set; }
            public Quantity HasQuantity { get; set; }
            public Entry[] Normal { get; set; }
            public Entry[] Heroic { get; set; }
            public Phase[] Phases { get; set; }
            public Dictionary<string, Entry[]> PlayerDecks { get; set; }
        }

        private sealed class Bundle
        {
            public string Class { get; set; }
            public string Id { get; set; }
            public string[] Cards { get; set; }
        }

        internal const int Levels = 8, PlagueLordHealth = 300;
        /// <summary>A Plague Lord enters its second phase at 200 Health or less and its third at 100 or less (wiki Plague Lords).</summary>
        internal static readonly int[] PhaseThresholds = { 200, 100 };

        private static Stream Open(string directory, string file)
        {
            var path = Path.Combine(directory, file);
            return File.Exists(path) ? File.OpenRead(path) :
                typeof(TombsCatalog).Assembly.GetManifestResourceStream("Uldum." + file) ??
                throw new FileNotFoundException("Missing Tombs of Terror data", path);
        }

        // AdventureJson, not DataContractJsonSerializer: the game's Mono cannot run the latter (see AdventureJson). A member the
        // file leaves out reads as null, as the data contract reader left it.
        private static List<Dictionary<string, object>> Read(string directory, string file)
        {
            using var stream = Open(directory, file);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return AdventureJson.Array(AdventureJson.Parse(reader.ReadToEnd())).Select(AdventureJson.Object).ToList();
        }

        private static Entry[] Entries(Dictionary<string, object> row, string name) =>
            AdventureJson.Member(row, name) is object list ? AdventureJson.Array(list).Select(AdventureJson.Object).Select(entry => new Entry
            {
                Id = AdventureJson.String(AdventureJson.Member(entry, "id")),
                Count = AdventureJson.IntOr(entry, "count")
            }).ToArray() : null;

        private static BossDeck ReadBoss(Dictionary<string, object> row) => new BossDeck
        {
            Id = AdventureJson.String(AdventureJson.Member(row, "id")),
            HasQuantity = AdventureJson.Member(row, "hasQuantity") is object has ? new Quantity
            {
                Normal = AdventureJson.BoolOr(AdventureJson.Object(has), "normal"),
                Heroic = AdventureJson.BoolOr(AdventureJson.Object(has), "heroic")
            } : null,
            Normal = Entries(row, "normal"),
            Heroic = Entries(row, "heroic"),
            Phases = AdventureJson.Member(row, "phases") is object phases ? AdventureJson.Array(phases).Select(AdventureJson.Object).Select(phase => new Phase
            {
                Normal = Entries(phase, "normal"),
                Heroic = Entries(phase, "heroic"),
                NormalExtra = Entries(phase, "normalExtra"),
                HeroicExtra = Entries(phase, "heroicExtra")
            }).ToArray() : null,
            PlayerDecks = AdventureJson.ArrayOr(row, "playerDecks").Select(AdventureJson.Object).ToDictionary(
                deck => AdventureJson.String(AdventureJson.Member(deck, "hero")), deck => Entries(deck, "cards"))
        };

        private static Bundle ReadBundle(Dictionary<string, object> row) => new Bundle
        {
            Class = AdventureJson.String(AdventureJson.Member(row, "class")),
            Id = AdventureJson.String(AdventureJson.Member(row, "id")),
            Cards = AdventureJson.ArrayOr(row, "cards").Select(AdventureJson.String).ToArray()
        };

        private readonly Dictionary<string, string[]> rows = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private readonly Dictionary<int, SortedDictionary<int, string[]>> chapters = new Dictionary<int, SortedDictionary<int, string[]>>();
        private readonly Dictionary<string, BossDeck> decks;
        private readonly Dictionary<CardClass, List<long[]>> bundles = new Dictionary<CardClass, List<long[]>>();

        internal TombsCatalog(string directory)
        {
            using (var reader = new StreamReader(Open(directory, "uldum-pools.txt")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length == 0 || fields[0].StartsWith("#", StringComparison.Ordinal)) continue;
                    if (fields[0] == "boss" && fields.Length >= 4)
                    {
                        int chapter = int.Parse(fields[1]);
                        if (!chapters.TryGetValue(chapter, out var levels))
                            chapters.Add(chapter, levels = new SortedDictionary<int, string[]>());
                        levels.Add(int.Parse(fields[2]), fields.Skip(3).Distinct().ToArray());
                    }
                    else if (fields[0] == "health" && fields.Length >= 3) rows.Add("health " + fields[1], fields.Skip(2).ToArray());
                    else rows.Add(fields[0], fields.Skip(1).ToArray());
                }
            }
            decks = Read(directory, "uldum/boss-decks.json").Select(ReadBoss).ToDictionary(b => b.Id);
            foreach (var bundle in Read(directory, "uldum/loot-bundles.json").Select(ReadBundle))
            {
                if (!Enum.TryParse(bundle.Class, true, out CardClass cls) || !Cards.TryGetById(bundle.Id, out var title)) continue;
                var ids = bundle.Cards.Select(id => Cards.TryGetById(id, out var c) ? c : null)
                    .Where(c => c != null && c.Implemented && !(c.Type == CardType.HERO && c.Cost == 0))
                    .Distinct(CardIdentity.Comparer).Select(c => (long)c.AssetId).ToArray();
                if (ids.Length < 3) continue;
                if (!bundles.TryGetValue(cls, out var list)) bundles.Add(cls, list = new List<long[]>());
                list.Add(new[] { (long)title.AssetId }.Concat(ids).ToArray());
            }
        }

        // ---------------------------------------------------------------- numbers

        private int[] Numbers(string row, params int[] fallback) =>
            rows.TryGetValue(row, out var values) ? values.Select(int.Parse).ToArray() : fallback;

        internal int HeroStartHealth => Numbers("hero-health", 15, 5)[0];
        internal int HeroHealthPerWin => Numbers("hero-health", 15, 5)[1];
        /// <summary>An ordinary boss's Health on levels 1 to 7.</summary>
        internal int BossHealth(int level, bool heroic)
        {
            var table = Numbers(heroic ? "health heroic" : "health normal", 10, 15, 20, 30, 40, 50, 60);
            return table[Math.Max(0, Math.Min(level, table.Length) - 1)];
        }
        private int DeckSize(int level)
        {
            var table = Numbers("deck-size", 10, 15, 20, 25, 25, 30, 30);
            return table[Math.Max(0, Math.Min(level, table.Length) - 1)];
        }
        /// <summary>The gold of a tavern visit: the first value before the fifth boss is beaten, the second from then on.</summary>
        internal int TavernGold(int bossesDefeated)
        {
            var table = Numbers("tavern-gold", 2, 3);
            return table[bossesDefeated >= 5 && table.Length > 1 ? 1 : 0];
        }

        internal IReadOnlyList<string> Row(string name) => rows.TryGetValue(name, out var values) ? values : Array.Empty<string>();

        internal List<string> FinaleDeck(string hero) => Usable(decks[TombsFinale.BossId].PlayerDecks[hero], hero).ToList();

        // ---------------------------------------------------------------- bosses

        internal bool HasChapter(int chapter) => chapters.TryGetValue(chapter, out var levels) && levels.Count == Levels;

        private static bool Playable(string heroId, bool heroic) => HeistPools.BossPower(heroId, heroic)?.Implemented == true;

        /// <summary>The chapter's Plague Lord: its first-phase hero card.</summary>
        internal string PlagueLord(int chapter) => chapters[chapter][Levels].First();

        /// <summary>The hero card of a Plague Lord's phase (0-based): "…h", "…h2", "…h3".</summary>
        internal static string PhaseHero(string plagueLord, int phase) => phase == 0 ? plagueLord : plagueLord + (phase + 1);

        internal static int PhaseOf(int health) => health > PhaseThresholds[0] ? 0 : health > PhaseThresholds[1] ? 1 : 2;

        /// <summary>A Plague Lord can be fought when the Hero Powers of all three phases work.</summary>
        internal bool PlagueLordPlayable(int chapter, bool heroic)
        {
            string lord = PlagueLord(chapter);
            return Enumerable.Range(0, 3).All(phase => Playable(PhaseHero(lord, phase), heroic));
        }

        // After a wing is cleared its ordinary bosses can appear at the same level in the other wings.
        // See the original developer interview at gamesbeat.com/how-hearthstones-team-made-tomb-of-terrors-a-fun-and-distinct-solo-mode/.
        private IEnumerable<string> OrdinaryBosses(int chapter, int level, IReadOnlyList<int> completed) =>
            new[] { chapter }.Concat(completed).Distinct().SelectMany(wing => chapters[wing][level]).Distinct();

        internal string Preview(int chapter, bool heroic, Random random, IReadOnlyList<int> completed)
        {
            if (!chapters.TryGetValue(chapter, out var levels)) return null;
            if (levels.Count == 1) return levels.Values.First().First(); // the final chapter: its one boss
            var eligible = OrdinaryBosses(chapter, 1, completed).Where(id => Playable(id, heroic)).ToArray();
            return eligible.Length == 0 ? null : eligible[random.Next(eligible.Length)];
        }

        /// <summary>A boss for levels 1 to 7, each different, followed by the chapter's Plague Lord; empty when a level has no boss
        /// whose Hero Power works. <paramref name="preview"/>, when it is one of level 1's, is the first boss.</summary>
        internal IReadOnlyList<string> BossSequence(int chapter, bool heroic, Random random, string preview, IReadOnlyList<int> completed)
        {
            if (!HasChapter(chapter) || !PlagueLordPlayable(chapter, heroic)) return Array.Empty<string>();
            var candidates = Enumerable.Range(1, Levels - 1).Select(level =>
            {
                var eligible = OrdinaryBosses(chapter, level, completed).Where(id => Playable(id, heroic)).ToArray();
                Shuffle(eligible, random);
                return eligible;
            }).ToArray();
            if (preview != null && candidates[0].Contains(preview)) candidates[0] = new[] { preview };
            var sequence = new string[candidates.Length];
            var assigned = new Dictionary<string, int>();
            bool Assign(int level, HashSet<string> visited)
            {
                foreach (var id in candidates[level])
                {
                    if (!visited.Add(id)) continue;
                    if (assigned.TryGetValue(id, out int previous) && previous != level && !Assign(previous, visited)) continue;
                    assigned[id] = level;
                    sequence[level] = id;
                    return true;
                }
                return false;
            }
            for (int i = 0; i < sequence.Length; i++)
                if (!Assign(i, new HashSet<string>())) return Array.Empty<string>();
            return sequence.Concat(new[] { PlagueLord(chapter) }).ToArray();
        }

        /// <summary>Another boss for a level (1 to 7) that is none of <paramref name="used"/>; null when the level has no other.</summary>
        internal string Replacement(int chapter, int level, bool heroic, Random random, ISet<string> used, IReadOnlyList<int> completed)
        {
            if (!HasChapter(chapter) || level < 1 || level >= Levels) return null;
            var eligible = OrdinaryBosses(chapter, level, completed).Where(id => Playable(id, heroic) && !used.Contains(id)).ToArray();
            return eligible.Length == 0 ? null : eligible[random.Next(eligible.Length)];
        }

        // ---------------------------------------------------------------- decks

        private static IEnumerable<string> Usable(IEnumerable<Entry> entries, string owner)
        {
            foreach (var entry in entries ?? Array.Empty<Entry>())
            {
                // A boss-only card of an older adventure the engine has no script for is left out of the deck.
                if (!Cards.TryGetById(entry.Id, out var card) || !card.Implemented)
                {
                    Console.Error.WriteLine($"[adventure] Leaving {entry.Id} out of {owner}'s deck: the engine has no working script for it.");
                    continue;
                }
                for (int i = 0; i < Math.Max(1, entry.Count); i++) yield return entry.Id;
            }
        }

        /// <summary>An ordinary boss's deck at this level: the page's list with its quantities (trimmed at random to the level's
        /// deck size, as the wiki says of a boss met one level early), or, for a page that only lists the possible cards, that many
        /// cards dealt from the list.</summary>
        internal List<string> OpponentDeck(string boss, int level, bool heroic, Random random)
        {
            int size = DeckSize(level);
            if (!decks.TryGetValue(boss, out var deck) || deck.Phases != null)
                return Fallback(boss, size, random);
            bool quantities = heroic ? deck.HasQuantity?.Heroic == true : deck.HasQuantity?.Normal == true;
            var cards = Usable(heroic ? deck.Heroic : deck.Normal, boss).ToList();
            if (cards.Count == 0) return Fallback(boss, size, random);
            if (quantities)
            {
                while (cards.Count > size) cards.RemoveAt(random.Next(cards.Count));
                return cards;
            }
            var dealt = new List<string>(size);
            while (dealt.Count < size)
            {
                var round = cards.ToArray();
                Shuffle(round, random);
                dealt.AddRange(round.Take(size - dealt.Count));
            }
            return dealt;
        }

        private static List<string> Fallback(string boss, int size, Random random)
        {
            Console.Error.WriteLine($"[adventure] Using a class deck for {boss}, whose deck list is missing.");
            var cls = Cards.FromId(boss).Class;
            var pool = Cards.All.Where(c => c.Collectible && c.Implemented && !c.Id.StartsWith("VAN_", StringComparison.Ordinal) &&
                (c.Class == cls || c.Class == CardClass.NEUTRAL) && (c.Type == CardType.MINION || c.Type == CardType.SPELL))
                .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).Select(c => c.Id).ToArray();
            Shuffle(pool, random);
            return pool.Take(size).ToList();
        }

        /// <summary>The deck of a Plague Lord's phase (0-based) and the extra cards it draws when it enters that phase in a game.</summary>
        internal (List<string> Deck, List<string> Extra) PhaseDeck(string plagueLord, int phase, bool heroic, Random random)
        {
            if (!decks.TryGetValue(plagueLord, out var deck) || deck.Phases == null || phase >= deck.Phases.Length)
                return (Fallback(plagueLord, 30, random), new List<string>());
            var data = deck.Phases[phase];
            string owner = PhaseHero(plagueLord, phase);
            var cards = Usable(heroic ? data.Heroic : data.Normal, owner).ToList();
            if (cards.Count == 0) cards = Fallback(plagueLord, 30, random);
            return (cards, Usable(heroic ? data.HeroicExtra : data.NormalExtra, owner).ToList());
        }

        // ---------------------------------------------------------------- rewards

        internal bool HasLoot(CardClass cls) => bundles.TryGetValue(cls, out var list) && list.Count >= 3;

        /// <summary>Three different buckets, three cards of each (a title card id followed by the three cards).</summary>
        internal long[][] Loot(CardClass cls, Random random)
        {
            var all = bundles[cls].ToArray();
            Shuffle(all, random);
            return all.Take(3).Select(b =>
            {
                var cards = b.Skip(1).ToArray();
                Shuffle(cards, random);
                return new[] { b[0] }.Concat(cards.Take(3)).ToArray();
            }).ToArray();
        }

        /// <summary>After bosses 1 and 5 three passives, after 3 and 7 three treasures (wiki Tombs of Terror, Progressions); only cards
        /// that work and that the deck does not already hold.</summary>
        internal IReadOnlyList<string> TreasureOffer(int bossesDefeated, IEnumerable<string> owned, Random random)
        {
            string kind;
            switch (bossesDefeated)
            {
                case 1: case 5: kind = "passive"; break;
                case 3: case 7: kind = "treasure"; break;
                default: return Array.Empty<string>();
            }
            var picked = new HashSet<string>(owned ?? Array.Empty<string>());
            var eligible = Row(kind).Distinct().Where(id => !picked.Contains(id) && Cards.TryGetById(id, out var card) && card.Implemented).ToArray();
            Shuffle(eligible, random);
            return eligible.Take(3).ToArray();
        }

        /// <summary>A random starting deck for an explorer (the "random deck" choice): six cards of the hero's two classes and four
        /// neutral ones, as the Dalaran Heist's random deck deals six class cards and four neutral.</summary>
        internal static long[] RandomStart(IReadOnlyCollection<CardClass> classes, Random random)
        {
            var cards = Cards.All.Where(c => c.Collectible && c.Implemented && !c.Id.StartsWith("VAN_", StringComparison.Ordinal) &&
                (c.Type == CardType.MINION || c.Type == CardType.SPELL || c.Type == CardType.WEAPON))
                .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToArray();
            var own = cards.Where(c => classes.Contains(c.Class)).ToArray();
            var neutral = cards.Where(c => c.Class == CardClass.NEUTRAL).ToArray();
            Shuffle(own, random);
            Shuffle(neutral, random);
            var chosen = own.Take(6).Concat(neutral.Take(4)).Select(c => (long)c.AssetId).ToArray();
            Shuffle(chosen, random);
            return chosen;
        }

        private static void Shuffle<T>(T[] items, Random random)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }
    }
}
