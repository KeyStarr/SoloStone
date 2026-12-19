using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>Projects owned visual variants onto a Duels deck. Normal cards are always available to Duels.</summary>
    internal static class DeckPremiums
    {
        // SoloStone orders Diamond above Signature, then Golden.
        internal static readonly int[] Priority = { 2, 3, 1 };

        internal static int[] Resolve(RunState run, IList<string> cards, Func<string, int, int> owned)
        {
            var preferences = new Dictionary<string, int>(StringComparer.Ordinal);
            if (run.StartingDeckPremiums != null && run.StartingDeckPremiums.Count == run.StartingDeck.Count)
                for (int i = 0; i < run.StartingDeck.Count; i++)
                    preferences[run.StartingDeck[i]] = run.StartingDeckPremiums[i];

            var result = new int[cards.Count];
            foreach (var group in Enumerable.Range(0, cards.Count).Where(i => !string.IsNullOrEmpty(cards[i]))
                .GroupBy(i => cards[i], StringComparer.Ordinal))
            {
                var remaining = new int[4];
                foreach (int premium in Priority) remaining[premium] = owned(group.Key, premium);
                int chosen;
                bool explicitVersion = preferences.TryGetValue(group.Key, out chosen);
                foreach (int slot in group)
                {
                    int version = explicitVersion && chosen >= 0 && chosen < remaining.Length && (chosen == 0 || remaining[chosen] > 0)
                        ? chosen : Priority.FirstOrDefault(premium => remaining[premium] > 0);
                    if (version > 0) remaining[version]--;
                    result[slot] = version;
                    explicitVersion = false;
                }
            }
            return result;
        }
    }
}
