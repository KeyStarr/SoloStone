using System;
using System.Collections.Generic;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>Deterministic RNG (SplitMix64). Every draw in a run derives from the run seed + a purpose + an index,
    /// so a saved run reproduces the same offers after a restart.</summary>
    public sealed class DuelsRandom
    {
        private ulong state;

        public DuelsRandom(ulong seed) { state = seed; }

        public static DuelsRandom For(long runSeed, string purpose, int index)
        {
            ulong h = 1469598103934665603UL;
            foreach (char ch in purpose) { h ^= ch; h *= 1099511628211UL; }
            return new DuelsRandom((ulong)runSeed ^ h ^ ((ulong)(uint)index * 0x9E3779B97F4A7C15UL));
        }

        public ulong NextULong()
        {
            ulong z = (state += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int Next(int maxExclusive)
        {
            if (maxExclusive <= 0) throw new ArgumentOutOfRangeException("maxExclusive");
            return (int)(NextULong() % (ulong)maxExclusive);
        }

        public double NextDouble() { return (NextULong() >> 11) * (1.0 / 9007199254740992.0); }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Next(i + 1);
                T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
            }
        }

        /// <summary>Picks up to count distinct items, each chance proportional to its weight (weights &lt;= 0 never chosen).</summary>
        public List<T> WeightedDistinct<T>(IList<T> items, Func<T, double> weight, int count)
        {
            var pool = new List<T>(items);
            var result = new List<T>();
            while (result.Count < count && pool.Count > 0)
            {
                double total = 0;
                foreach (var item in pool) total += Math.Max(0, weight(item));
                if (total <= 0) break;
                double roll = NextDouble() * total;
                int pick = pool.Count - 1;
                for (int i = 0; i < pool.Count; i++)
                {
                    roll -= Math.Max(0, weight(pool[i]));
                    if (roll < 0) { pick = i; break; }
                }
                if (weight(pool[pick]) <= 0) break;
                result.Add(pool[pick]);
                pool.RemoveAt(pick);
            }
            return result;
        }
    }
}
