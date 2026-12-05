// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.Adventure
{
    /// <summary>Seeded reward offers and boss sequences from data/adventure/heist-pools.txt.</summary>
    public sealed class HeistPools
    {
        private readonly Dictionary<string, string[]> rewards = new Dictionary<string, string[]>();
        private readonly Dictionary<int, SortedDictionary<int, string[]>> chapters = new Dictionary<int, SortedDictionary<int, string[]>>();

        public HeistPools(string dataDirectory)
        {
            using var reader = new StreamReader(HeistCatalog.Open(dataDirectory, "heist-pools.txt"));
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var fields = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 0 || fields[0].StartsWith("#", StringComparison.Ordinal)) continue;
                if (fields[0] == "treasure" || fields[0] == "passive")
                    rewards.Add(fields[0], fields.Skip(1).Distinct().ToArray());
                else if (fields[0] == "boss" && fields.Length >= 4)
                {
                    int chapter = int.Parse(fields[1]);
                    if (!chapters.TryGetValue(chapter, out var levels))
                        chapters.Add(chapter, levels = new SortedDictionary<int, string[]>());
                    levels.Add(int.Parse(fields[2]), fields.Skip(3).Distinct().ToArray());
                }
                else throw new InvalidDataException($"Unexpected Heist pool row: {line}");
            }
        }

        public IReadOnlyList<string> TreasureOffer(int bossesDefeated, IEnumerable<string> owned, Random random)
        {
            string kind;
            switch (bossesDefeated)
            {
                case 1: case 5: kind = "passive"; break;
                case 3: case 7: kind = "treasure"; break;
                default: return Array.Empty<string>();
            }
            var picked = new HashSet<string>(owned ?? Array.Empty<string>());
            var eligible = rewards[kind].Where(id => !picked.Contains(id) &&
                Cards.TryGetById(id, out var card) && card.Implemented).ToArray();
            Shuffle(eligible, random);
            return eligible.Take(3).ToArray();
        }

        public static Card BossPower(string heroId, bool heroic)
        {
            if (!Cards.TryGetById(heroId, out var hero) || hero.Type != CardType.HERO) return null;
            int powerId = heroic ? hero[GameTag.HEROIC_HERO_POWER] : 0;
            if (powerId == 0) powerId = hero[GameTag.HERO_POWER];
            var power = powerId > 0 ? Cards.FromAssetId(powerId) : null;
            return power?.Type == CardType.HERO_POWER ? power : null;
        }

        /// <summary>Each level keeps its own pool. An unavailable mandatory boss makes the chapter unavailable.</summary>
        public IReadOnlyList<string> BossSequence(int chapter, bool heroic, Random random) =>
            BossSequence(chapter, heroic, random, null);

        internal string Preview(int chapter, bool heroic, Random random)
        {
            var eligible = chapters[chapter][1].Where(id => BossPower(id, heroic)?.Implemented == true).ToArray();
            return eligible.Length == 0 ? null : eligible[random.Next(eligible.Length)];
        }

        internal bool IsLowerLevel(string boss, int chapter, int level)
        {
            var levels = chapters[chapter].Where(pair => pair.Value.Contains(boss)).Select(pair => pair.Key).ToArray();
            return levels.Length > 1 && levels[0] == level;
        }

        internal IReadOnlyList<string> BossSequence(int chapter, bool heroic, Random random, string preview)
        {
            var candidates = chapters[chapter].Values.Select(pool =>
            {
                var eligible = pool.Where(id => BossPower(id, heroic)?.Implemented == true).ToArray();
                Shuffle(eligible, random);
                return eligible;
            }).ToArray();
            if (preview != null && candidates[0].Contains(preview)) candidates[0] = new[] { preview };
            var sequence = new string[candidates.Length];
            var assigned = new Dictionary<string, int>();
            // Match a unique, implemented boss to each level. If the final level needs one assigned
            // earlier, move that earlier level to another candidate rather than repeating the boss.
            bool Assign(int level, HashSet<string> visited)
            {
                foreach (var id in candidates[level])
                {
                    if (!visited.Add(id)) continue;
                    if (assigned.TryGetValue(id, out int previous) && !Assign(previous, visited)) continue;
                    assigned[id] = level;
                    sequence[level] = id;
                    return true;
                }
                return false;
            }
            for (int i = 0; i < sequence.Length; i++)
                if (!Assign(i, new HashSet<string>())) return Array.Empty<string>();
            return sequence;
        }

        private static void Shuffle(string[] items, Random random)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }
    }
}
