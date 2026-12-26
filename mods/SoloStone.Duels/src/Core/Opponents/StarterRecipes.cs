using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Opponents
{
    public sealed class StarterRecipe
    {
        public string Name;
        public List<string> Cards;
    }

    public static class StarterRecipes
    {
        public static List<StarterRecipe> Build(CardPool pool, RunState run, int size, IEnumerable<OpponentArchetype> archetypes)
        {
            var result = new List<StarterRecipe>();
            var eligible = pool.EligibleSingles(run.HeroClasses);
            var eligibleIds = new HashSet<string>(eligible.Select(c => c.Id), StringComparer.Ordinal);
            foreach (var arch in archetypes.Where(a => (!a.Profile || a.Enabled)
                && (a.HeroBound ? a.HeroCardId == run.HeroCardId : run.HeroClasses.Contains(a.Class)))
                .OrderByDescending(a => a.HeroBound && a.HeroPowers.Contains(run.HeroPowerId) && a.Treasure == run.SignatureTreasureId)
                .ThenByDescending(a => a.Profile).ThenByDescending(a => a.HeroPowers.Contains(run.HeroPowerId))
                .ThenBy(a => a.Name, StringComparer.Ordinal))
            {
                if (arch.HeroBound)
                {
                    if (pool.ValidateStartingDeck(arch.Starter, run.HeroClasses, size).Count == 0)
                        result.Add(new StarterRecipe { Name = arch.Name, Cards = new List<string>(arch.Starter) });
                    continue;
                }
                var keys = arch.KeyCards.Where(eligibleIds.Contains).Distinct().ToList();
                if (keys.Count < 3) continue;
                var options = eligible;
                if (CardPool.UsesRunes(run.HeroClasses))
                {
                    var runes = CardPool.AllRuneSets().OrderByDescending(s => keys.Count(id => pool.FitsRuneSet(id, s))).First();
                    options = eligible.Where(c => pool.FitsRuneSet(c.Id, runes)).ToList();
                }
                // Match the existing archetype's core cards, then its own optional cards and compatible curve fillers.
                var allowed = new HashSet<string>(options.Select(c => c.Id), StringComparer.Ordinal);
                var deck = new List<string>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var id in keys.Concat(arch.OptionalCards).Where(allowed.Contains).Distinct())
                {
                    if (deck.Count == size) break;
                    if (names.Add(pool.Get(id).Name)) deck.Add(id);
                }
                var mechanics = new HashSet<string>(deck.SelectMany(id => pool.Get(id).Mechanics), StringComparer.Ordinal);
                while (deck.Count < size)
                {
                    int low = deck.Count(id => pool.Get(id).Cost <= 2);
                    int mid = deck.Count(id => pool.Get(id).Cost >= 3 && pool.Get(id).Cost <= 4);
                    var candidate = options.Where(c => !deck.Contains(c.Id) && !names.Contains(c.Name)
                        && !DeckConditions.StartCards.Contains(c.Id) && !c.IsQuest)
                        .OrderByDescending(c => c.Mechanics.Count(mechanics.Contains) * 2
                            + (c.Cost <= 2 && low < 5 ? 4 : c.Cost >= 3 && c.Cost <= 4 && mid < 5 ? 3 : 0)
                            + (c.Class != "NEUTRAL" ? 1 : 0))
                        .ThenBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
                    if (candidate == null) break;
                    deck.Add(candidate.Id);
                    names.Add(candidate.Name);
                }
                if (deck.Select(id => pool.Get(id).Name).Distinct(StringComparer.Ordinal).Count() != deck.Count) continue;
                if (pool.ValidateStartingDeck(deck, run.HeroClasses, size).Count != 0) continue;
                if (deck.Any(id => DeckConditions.StartCards.Contains(id) &&
                    !DeckConditions.Of(pool.Get(id)).Any(k => DeckConditions.IsMet(k, deck, new[] { run.SignatureTreasureId }, pool)))) continue;
                if (!result.Any(r => new HashSet<string>(r.Cards).SetEquals(deck)))
                    result.Add(new StarterRecipe { Name = arch.Name, Cards = deck });
            }
            return result;
        }
    }
}
