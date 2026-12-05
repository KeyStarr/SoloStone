using System.Collections.Generic;
using SabberStoneCore.Model;

namespace SabberStoneCore.Loader
{
    /// <summary>
    /// The client's order of a Choose One card's options. The engine numbers branches by option card, "a" = 1 and "b" = 2
    /// (ChooseOneOptions.Resolve). The client keeps each card's per-option effects, and shows the options, in the printed
    /// order, and a few cards name their option cards against it: their "a" is the text's second option. For those the
    /// index sent in history and the order the options are offered in are reversed. Before this, Starfall's 5-damage option
    /// started the client's all-enemy-minions effect (seen in a live test).
    /// </summary>
    public static class ChooseOneOrder
    {
        private static readonly HashSet<string> Reversed = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "NEW1_007", "VAN_NEW1_007",                  // Starfall: 5 damage to a minion (b); or 2 to all enemy minions (a)
            "EX1_160", "CORE_EX1_160", "VAN_EX1_160",    // Power of the Wild: +1/+1 (b); or a Panther (a)
            "EX1_178", "VAN_EX1_178",                    // Ancient of War: +5 Attack (b); or +5 Health and Taunt (a)
        };

        /// <summary>True when the card's option "a" is the printed second option.</summary>
        public static bool IsReversed(Card parent) => parent != null && Reversed.Contains(parent.Id);

        /// <summary>The client's 0-based option index of engine branch <paramref name="branch"/> (1-based).</summary>
        public static int ClientIndex(Card parent, int branch) => IsReversed(parent) && (branch == 1 || branch == 2) ? 2 - branch : branch - 1;

        /// <summary>Engine branches (1-based) in the client's printed order.</summary>
        public static IReadOnlyList<int> Branches(Card parent) => IsReversed(parent) ? new[] { 2, 1 } : new[] { 1, 2 };
    }
}
