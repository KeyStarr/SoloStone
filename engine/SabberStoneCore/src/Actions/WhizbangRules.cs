using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Model;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Prebuilt-deck registry and deterministic match-start expansion for Whizbang the Wonderful,
    /// Zayle, Shadow Cloak, and Splendiferous Whizbang. Card lists register from CardSets during catalog init
    /// so core engine files hold zero card-ID literals.
    /// </summary>
    public static class WhizbangRules
    {
        public sealed class RecipeDeck
        {
            public string Id { get; }
            public string SourceCardId { get; }
            public string Name { get; }
            public string HeroId { get; }
            public string HeroPowerId { get; }
            public IReadOnlyList<string> CardIds { get; }
            public string StartOfGameCardId { get; }

            internal RecipeDeck(string id, string sourceCardId, string name, string heroId,
                string[] cardIds, string startOfGameCardId = null, string heroPowerId = null)
            {
                Id = id;
                SourceCardId = sourceCardId;
                Name = name;
                HeroId = heroId;
                HeroPowerId = heroPowerId;
                CardIds = Array.AsReadOnly(cardIds);
                StartOfGameCardId = startOfGameCardId;
            }
        }

        private static readonly Dictionary<string, string> HeroOverrides = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<RecipeDeck>> PoolsBySource = new Dictionary<string, List<RecipeDeck>>(StringComparer.Ordinal);
        private static readonly List<RecipeDeck> AllList = new List<RecipeDeck>();
        private static readonly List<RecipeDeck> WhizbangList = new List<RecipeDeck>();
        private static readonly List<RecipeDeck> ZayleList = new List<RecipeDeck>();
        private static readonly List<RecipeDeck> SplendiferousList = new List<RecipeDeck>();

        private static void EnsureInitialized()
        {
            if (HeroOverrides.Count == 0) _ = Cards.All;
        }

        internal static void RegisterSource(string cardId, string heroOverrideId)
        {
            HeroOverrides[cardId] = heroOverrideId;
            if (!PoolsBySource.ContainsKey(cardId))
                PoolsBySource[cardId] = new List<RecipeDeck>();
        }

        internal static void RegisterDeck(RecipeDeck deck, int bucket)
        {
            if (!PoolsBySource.TryGetValue(deck.SourceCardId, out var pool))
            {
                pool = new List<RecipeDeck>();
                PoolsBySource[deck.SourceCardId] = pool;
            }
            pool.Add(deck);
            AllList.Add(deck);
            if (bucket == 0) WhizbangList.Add(deck);
            else if (bucket == 1) ZayleList.Add(deck);
            else if (bucket == 2) SplendiferousList.Add(deck);
        }

        public static bool IsPrebuiltDeckCard(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return false;
            EnsureInitialized();
            return HeroOverrides.ContainsKey(cardId);
        }

        public static string HeroOverride(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return null;
            EnsureInitialized();
            return HeroOverrides.TryGetValue(cardId, out string hero) ? hero : null;
        }

        public static IReadOnlyList<RecipeDeck> WhizbangDecks { get { EnsureInitialized(); return WhizbangList; } }
        public static IReadOnlyList<RecipeDeck> ZayleDecks { get { EnsureInitialized(); return ZayleList; } }
        public static IReadOnlyList<RecipeDeck> SplendiferousDecks { get { EnsureInitialized(); return SplendiferousList; } }
        public static IReadOnlyList<RecipeDeck> AllDecks { get { EnsureInitialized(); return AllList; } }

        public static IReadOnlyList<RecipeDeck> PoolFor(string prebuiltCardId)
        {
            if (string.IsNullOrEmpty(prebuiltCardId)) return Array.Empty<RecipeDeck>();
            EnsureInitialized();
            return PoolsBySource.TryGetValue(prebuiltCardId, out var pool) ? (IReadOnlyList<RecipeDeck>)pool : Array.Empty<RecipeDeck>();
        }

        public static bool TryGetPrebuiltCardId(IReadOnlyList<Card> deck, out string cardId)
        {
            if (deck != null && deck.Count == 1 && deck[0] != null && IsPrebuiltDeckCard(deck[0].Id))
            {
                cardId = deck[0].Id;
                return true;
            }
            cardId = null;
            return false;
        }

        public static RecipeDeck SelectDeck(string prebuiltCardId, long seed, int seat)
        {
            var pool = PoolFor(prebuiltCardId);
            if (pool.Count == 0)
                throw new ArgumentException("Unknown prebuilt deck card: " + prebuiltCardId, nameof(prebuiltCardId));
            unchecked
            {
                ulong h = (ulong)seed ^ ((ulong)(uint)seat * 0x9E3779B97F4A7C15UL);
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return pool[(int)(h % (ulong)pool.Count)];
            }
        }

        /// <summary>Deterministically finds a non-negative seed that rolls the requested recipe for <paramref name="seat"/>.</summary>
        public static int FindSeedForRecipe(string recipeId, int seat = 1)
        {
            EnsureInitialized();
            var recipe = AllList.Single(d => d.Id == recipeId);
            for (int seed = 0; seed < 100000; seed++)
                if (SelectDeck(recipe.SourceCardId, seed, seat).Id == recipeId)
                    return seed;
            throw new InvalidOperationException("No seed found for recipe: " + recipeId);
        }
    }
}
