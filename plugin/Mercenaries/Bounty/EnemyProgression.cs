using System;

namespace SoloStone.Mercenaries.Bounty
{
    // Original SoloStone PvE design. An independently admitted encounter level
    // and explicit rank override take precedence; enemy ranks do not follow
    // the player's level. These brackets are a local approximation.
    internal static class MercenariesPveProgression
    {
        internal static int Rank(int level)
        {
            if (level < 1 || level > 30) throw new ArgumentOutOfRangeException(nameof(level));
            return level < 10 ? 1 : level < 16 ? 2 : level < 22 ? 3 : level < 26 ? 4 : 5;
        }
    }
}
