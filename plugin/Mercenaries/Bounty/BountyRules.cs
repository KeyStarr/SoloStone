using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace SoloStone.Mercenaries.Bounty
{
    // These rules are mode-local. IDs are supplied by an independently admitted
    // catalog, never inferred from a client enumeration or a hidden encounter.
    public enum RouteKind { Combat, Elite, Boss }

    public sealed class RouteNode
    {
        public int Id { get; }
        public int Row { get; }
        public RouteKind Kind { get; }
        public int EncounterId { get; }
        public IReadOnlyList<int> Children { get; }

        internal RouteNode(int id, int row, RouteKind kind, int encounterId, IEnumerable<int> children)
        {
            Id = id; Row = row; Kind = kind; EncounterId = encounterId;
            Children = Array.AsReadOnly(children.ToArray());
        }
    }

    // Original local seeded selection, with stable output across runtime versions.
    internal sealed class BountyRandom
    {
        private uint state;
        internal BountyRandom(int seed) { state = unchecked((uint)seed); }
        internal int Next(int count)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)(((ulong)state * (uint)count) >> 32);
        }
    }

    public static class BountyMap
    {
        // Two initial fights and one final boss share a mandatory route.
        // Intermediate rows have an optional elite and coalesce forward; the
        // normal route is always present. Fail when the admitted encounter pool
        // cannot support different adjacent encounters rather than fabricate one.
        public static IReadOnlyList<RouteNode> Generate(int seed, int combatRows,
            IReadOnlyList<int> normalIds, IReadOnlyList<int> eliteIds, int bossId)
        {
            if (combatRows < 2 || combatRows > 30 || bossId <= 0)
                throw new ArgumentException("Invalid local bounty route.");
            var normal = CheckedIds(normalIds, false);
            var elite = CheckedIds(eliteIds, true);
            if (normal.Contains(bossId) || elite.Contains(bossId) || normal.Intersect(elite).Any())
                throw new ArgumentException("Encounter kinds must have disjoint identities.");
            if (normal.Length < 2) throw new ArgumentException("Two normal encounter identities are required.");
            if (combatRows > 3 && elite.Length == 1)
                throw new ArgumentException("Consecutive elite rows require distinct encounter identities.");

            var random = new BountyRandom(seed);
            var rows = new List<List<RouteNode>>();
            int nextId = 1;
            int previousNormal = 0, previousElite = 0;
            for (int row = 0; row < combatRows; row++)
            {
                int normalId = Pick(normal, previousNormal, random);
                bool branch = row >= 2 && elite.Length > 0;
                var nodes = new List<RouteNode> { new RouteNode(nextId++, row, RouteKind.Combat, normalId, new int[0]) };
                previousNormal = normalId;
                if (branch)
                {
                    int eliteId = Pick(elite, previousElite, random);
                    nodes.Add(new RouteNode(nextId++, row, RouteKind.Elite, eliteId, new int[0]));
                    previousElite = eliteId;
                }
                rows.Add(nodes);
            }
            rows.Add(new List<RouteNode> { new RouteNode(nextId, combatRows, RouteKind.Boss, bossId, new int[0]) });
            var result = new List<RouteNode>();
            for (int r = 0; r < rows.Count; r++)
            {
                var children = r == rows.Count - 1 ? new int[0] : rows[r + 1].Select(n => n.Id).ToArray();
                foreach (var node in rows[r])
                    result.Add(new RouteNode(node.Id, node.Row, node.Kind, node.EncounterId, children));
            }
            return new ReadOnlyCollection<RouteNode>(result);
        }

        private static int[] CheckedIds(IReadOnlyList<int> ids, bool allowEmpty)
        {
            if (ids == null || (!allowEmpty && ids.Count == 0) || ids.Any(i => i <= 0) || ids.Distinct().Count() != ids.Count)
                throw new ArgumentException("Unadmitted or duplicate encounter identity.");
            return ids.OrderBy(i => i).ToArray();
        }

        private static int Pick(int[] ids, int previous, BountyRandom random)
        {
            var eligible = ids.Where(id => id != previous).ToArray();
            if (eligible.Length == 0) throw new ArgumentException("No distinct adjacent encounter.");
            return eligible[random.Next(eligible.Length)];
        }
    }

    public sealed class TreasureDefinition
    {
        public int Id { get; }
        public int MaxRank { get; }
        public IReadOnlyList<int> EligibleMercenaries { get; }

        // Empty eligibility means universally eligible, not an unknown effect.
        // The caller must supply only implemented effects through catalog admission.
        public TreasureDefinition(int id, int maxRank, IEnumerable<int> eligibleMercenaries)
        {
            if (id <= 0 || maxRank < 1 || maxRank > 5 || eligibleMercenaries == null)
                throw new ArgumentException("Unknown treasure or invalid rank ceiling.");
            var ids = eligibleMercenaries.ToArray();
            if (ids.Any(i => i <= 0) || ids.Distinct().Count() != ids.Length)
                throw new ArgumentException("Invalid treasure eligibility.");
            Id = id; MaxRank = maxRank; EligibleMercenaries = Array.AsReadOnly(ids);
        }

        internal bool Eligible(int mercenaryId) => EligibleMercenaries.Count == 0 || EligibleMercenaries.Contains(mercenaryId);
    }

    public sealed class TreasureChoice
    {
        public int Id { get; }
        public int Rank { get; }
        public TreasureChoice(int id, int rank)
        {
            if (id <= 0 || rank < 1 || rank > 5) throw new ArgumentException("Invalid treasure choice.");
            Id = id; Rank = rank;
        }
    }

    public static class TreasureChoices
    {
        // Explicitly local progression bands adapted from the standalone
        // implementation, bounded by each admitted effect's own rank ceiling.
        public static int RankFor(int bountyLevel, bool elite, int maxRank)
        {
            if (bountyLevel < 1 || bountyLevel > 30 || maxRank < 1 || maxRank > 5)
                throw new ArgumentException("Invalid treasure progression band.");
            int r = maxRank <= 2 ? (elite ? 2 : 1)
                : (bountyLevel >= 20 ? 3 : bountyLevel >= 10 ? 2 : 1) + (elite ? 2 : 0);
            return Math.Min(maxRank, r);
        }

        // The held effect may be upgraded, but cannot silently downgrade.
        // Offers never duplicate an ID. A sparse eligible pool produces fewer
        // choices; an empty pool produces none rather than a fabricated treasure.
        public static IReadOnlyList<TreasureChoice> Offer(int mercenaryId, int bountyLevel, bool elite, int seed,
            IReadOnlyList<TreasureDefinition> admitted, TreasureChoice held = null)
        {
            if (mercenaryId <= 0 || bountyLevel < 1 || bountyLevel > 30 || admitted == null
                || admitted.Any(d => d == null) || admitted.Select(d => d.Id).Distinct().Count() != admitted.Count)
                throw new ArgumentException("Invalid admitted treasure pool.");
            var eligible = admitted.Where(t => t.Eligible(mercenaryId)).OrderBy(t => t.Id).ToList();
            var result = new List<TreasureChoice>();
            if (held != null)
            {
                var old = eligible.SingleOrDefault(t => t.Id == held.Id);
                if (old == null || held.Rank > old.MaxRank) throw new InvalidOperationException("Held treasure is not admitted.");
                if (held.Rank < old.MaxRank)
                    result.Add(new TreasureChoice(old.Id, Math.Max(held.Rank + 1, RankFor(bountyLevel, elite, old.MaxRank))));
                eligible.Remove(old);
            }
            var random = new BountyRandom(seed);
            while (result.Count < 3 && eligible.Count != 0)
            {
                int index = random.Next(eligible.Count);
                var selected = eligible[index]; eligible.RemoveAt(index);
                result.Add(new TreasureChoice(selected.Id, RankFor(bountyLevel, elite, selected.MaxRank)));
            }
            return new ReadOnlyCollection<TreasureChoice>(result);
        }

        // Persist the exact emitted offer before presenting it; selection
        // consumes it in the caller's transaction. No re-roll or arbitrary ID.
        public static TreasureChoice Select(IReadOnlyList<TreasureChoice> offered, int id, int rank)
        {
            if (offered == null || offered.Count > 3 || offered.Any(x => x == null)
                || offered.Select(x => x.Id).Distinct().Count() != offered.Count)
                throw new ArgumentException("Malformed saved treasure offer.");
            var chosen = offered.SingleOrDefault(x => x.Id == id && x.Rank == rank);
            if (chosen == null) throw new InvalidOperationException("Treasure is not in this offer.");
            return chosen;
        }
    }
}
