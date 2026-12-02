// SPDX-License-Identifier: AGPL-3.0-only
// Deck sizes and reward bundle layout follow OpenHS Server, Lobby/HeistRuns.cs.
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
    internal sealed class HeistCatalog
    {
        [DataContract]
        private sealed class BossDeck
        {
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "pool")] public bool Pool { get; set; }
            [DataMember(Name = "sizes")] public int[] Sizes { get; set; }
            [DataMember(Name = "missing")] public int Missing { get; set; }
            [DataMember(Name = "cards")] public Entry[] Cards { get; set; }
            [DataMember(Name = "heroicCards")] public Entry[] HeroicCards { get; set; }
        }

        [DataContract]
        private sealed class Entry
        {
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "count")] public int Count { get; set; }
        }

        [DataContract]
        private sealed class Bundle
        {
            [DataMember(Name = "class")] public string Class { get; set; }
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "cards")] public string[] Cards { get; set; }
        }

        internal static Stream Open(string directory, string file)
        {
            var path = Path.Combine(directory, file);
            return File.Exists(path) ? File.OpenRead(path) :
                typeof(HeistCatalog).Assembly.GetManifestResourceStream("Heist." + file) ??
                throw new FileNotFoundException("Missing Heist data", path);
        }

        // AdventureJson, not DataContractJsonSerializer: the game's Mono cannot run the latter (see AdventureJson).
        private static List<Dictionary<string, object>> Read(string directory, string file)
        {
            using var stream = Open(directory, file);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return AdventureJson.Array(AdventureJson.Parse(reader.ReadToEnd())).Select(AdventureJson.Object).ToList();
        }

        private static string[] Strings(Dictionary<string, object> row, string name) =>
            AdventureJson.ArrayOr(row, name).Select(AdventureJson.String).ToArray();

        private static BossDeck ReadBoss(Dictionary<string, object> row) => new BossDeck
        {
            Id = AdventureJson.String(AdventureJson.Member(row, "id")),
            Pool = AdventureJson.BoolOr(row, "pool"),
            Sizes = AdventureJson.ArrayOr(row, "sizes").Select(AdventureJson.Int).ToArray(),
            Missing = AdventureJson.IntOr(row, "missing"),
            Cards = Entries(row, "cards"),
            HeroicCards = Entries(row, "heroicCards")
        };

        private static Entry[] Entries(Dictionary<string, object> row, string name) =>
            AdventureJson.ArrayOr(row, name).Select(AdventureJson.Object).Select(entry => new Entry
            {
                Id = AdventureJson.String(AdventureJson.Member(entry, "id")),
                Count = AdventureJson.IntOr(entry, "count")
            }).ToArray();

        private static Bundle ReadBundle(Dictionary<string, object> row) => new Bundle
        {
            Class = AdventureJson.String(AdventureJson.Member(row, "class")),
            Id = AdventureJson.String(AdventureJson.Member(row, "id")),
            Cards = Strings(row, "cards")
        };

        private readonly Dictionary<string, BossDeck> bosses;
        private readonly Dictionary<CardClass, List<long[]>> bundles = new Dictionary<CardClass, List<long[]>>();
        internal readonly HeistPools Pools;

        internal HeistCatalog(string directory)
        {
            Pools = new HeistPools(directory);
            bosses = Read(directory, "heist/boss-decks.json").Select(ReadBoss).ToDictionary(b => b.Id);
            foreach (var boss in bosses.Values)
            {
                foreach (var card in boss.Cards.Concat(boss.HeroicCards).Where(e => !Cards.TryGetById(e.Id, out _)))
                    Console.Error.WriteLine($"[adventure] Skipping unknown card {card.Id} in {boss.Id}.");
                boss.Cards = boss.Cards.Where(e => e.Count > 0 && Cards.TryGetById(e.Id, out _)).ToArray();
                boss.HeroicCards = boss.HeroicCards.Where(e => e.Count > 0 && Cards.TryGetById(e.Id, out _)).ToArray();
            }
            foreach (var bundle in Read(directory, "heist/loot-bundles.json").Select(ReadBundle))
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

        private static T[] Shuffled<T>(IEnumerable<T> source, Random random)
        {
            var array = source.ToArray();
            for (int i = array.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (array[i], array[j]) = (array[j], array[i]);
            }
            return array;
        }

        internal List<string> OpponentDeck(string boss, int chapter, int level, Random random, bool heroic = false)
        {
            bosses.TryGetValue(boss, out var deck);
            var cards = heroic && deck?.HeroicCards.Length > 0 ? deck.HeroicCards : deck?.Cards;
            if (cards == null || cards.Length == 0)
            {
                Console.Error.WriteLine($"[adventure] Using a class deck for {boss}, whose deck list is missing.");
                return RandomStart(Cards.FromId(boss).Class, random).Select(id => Cards.FromAssetId((int)id).Id).ToList();
            }
            bool lower = Pools.IsLowerLevel(boss, chapter, level);
            if (!deck.Pool)
            {
                var fixedDeck = cards.SelectMany(c => Enumerable.Repeat(c.Id, c.Count)).ToList();
                for (int i = 0; lower && i < deck.Missing && fixedDeck.Count > 0; i++) fixedDeck.RemoveAt(random.Next(fixedDeck.Count));
                return fixedDeck;
            }
            int size = deck.Sizes.Length == 0 ? cards.Length : lower ? deck.Sizes[0] : deck.Sizes[deck.Sizes.Length - 1];
            var drawn = new List<string>(size);
            while (drawn.Count < size)
                drawn.AddRange(Shuffled(cards, random).Take(size - drawn.Count).Select(e => e.Id));
            return drawn;
        }

        internal bool HasLoot(CardClass cls) => bundles.TryGetValue(cls, out var list) && list.Count >= 3;

        internal long[][] Loot(CardClass cls, Random random) =>
            Shuffled(bundles[cls], random).Take(3)
                .Select(b => new[] { b[0] }.Concat(Shuffled(b.Skip(1), random).Take(3)).ToArray()).ToArray();

        internal static long[] RandomStart(CardClass cls, Random random)
        {
            var cards = Cards.All.Where(c => c.Collectible && c.Implemented &&
                !c.Id.StartsWith("VAN_", StringComparison.Ordinal) &&
                (c.Type == CardType.MINION || c.Type == CardType.SPELL || c.Type == CardType.WEAPON))
                .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToArray();
            var chosen = Shuffled(cards.Where(c => c.Class == cls), random).Take(6)
                .Concat(Shuffled(cards.Where(c => c.Class == CardClass.NEUTRAL), random).Take(4));
            return Shuffled(chosen.Select(c => (long)c.AssetId), random);
        }
    }
}
