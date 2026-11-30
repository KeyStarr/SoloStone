using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal static class BoardCornerLists
{
    internal enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
    internal static readonly Corner[] Corners = (Corner[])Enum.GetValues(typeof(Corner));

    internal sealed class Node
    {
        internal readonly int Id;
        internal readonly string Name;
        internal readonly Corner? AncestorCorner, SpatialCorner;
        internal readonly Corner? ExplicitCorner, DirectCorner;
        internal readonly bool Interactive, OwnGeometry;
        internal readonly IReadOnlyList<Node> Children;

        internal Node(int id, string name, Corner? ancestorCorner = null, Corner? spatialCorner = null,
            bool interactive = false, bool ownGeometry = false, params Node[] children)
        {
            Id = id;
            Name = name;
            AncestorCorner = ancestorCorner;
            SpatialCorner = spatialCorner;
            Interactive = interactive;
            OwnGeometry = ownGeometry;
            Children = children;
            ExplicitCorner = Token(name) ?? ancestorCorner;
            DirectCorner = ExplicitCorner ?? (interactive ? spatialCorner : null);
        }
    }

    internal sealed class Result
    {
        internal readonly IReadOnlyList<Node>[] Lists;
        internal readonly bool Changed;
        internal readonly int Expanded, Moved;

        internal Result(IReadOnlyList<Node>[] lists, bool changed, int expanded, int moved)
        { Lists = lists; Changed = changed; Expanded = expanded; Moved = moved; }
    }

    private static readonly Regex CornerTokens = new Regex(
        @"(?:^|(?<=[_ -]))(TL|TR|BL|BR|Top[_ -]?Left|Top[_ -]?Right|Bottom[_ -]?Left|Bottom[_ -]?Right)(?=$|[_ -])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Corner? Token(string name)
    {
        Corner? corner = null;
        foreach (Match match in CornerTokens.Matches(name ?? ""))
        {
            Corner found;
            switch (match.Value.Replace("_", "").Replace("-", "").Replace(" ", "").ToUpperInvariant())
            {
                case "TL": case "TOPLEFT": found = Corner.TopLeft; break;
                case "TR": case "TOPRIGHT": found = Corner.TopRight; break;
                case "BL": case "BOTTOMLEFT": found = Corner.BottomLeft; break;
                default: found = Corner.BottomRight; break;
            }
            if (corner.HasValue && corner.Value != found) return null;
            corner = found;
        }
        return corner;
    }

    private static int Bit(Corner corner) => 1 << (int)corner;
    private static int Mask(Corner? corner) => corner.HasValue ? Bit(corner.Value) : 0;
    private static bool Multiple(int mask) => (mask & (mask - 1)) != 0;

    internal static Result Normalize(IReadOnlyList<Node>[] lists)
    {
        var expanded = new HashSet<int>();
        var current = lists;
        int moved = 0;
        // A transfer can expose a newly cross-corner ancestor. Each expansion replaces a node with descendants.
        while (true)
        {
            var next = NormalizePass(current, expanded, ref moved);
            if (ReferenceEquals(next, current))
                return new Result(current, !ReferenceEquals(current, lists), expanded.Count, moved);
            current = next;
        }
    }

    private static IReadOnlyList<Node>[] NormalizePass(IReadOnlyList<Node>[] lists, HashSet<int> expanded, ref int moved)
    {
        var claims = new Dictionary<int, int>();
        foreach (var corner in Corners)
            foreach (var node in lists[(int)corner])
                if (node != null) claims[node.Id] = Claims(node) | Bit(corner);

        var parents = new Dictionary<int, Node>();
        var branches = new Dictionary<int, (int Claims, int Classified)>();
        foreach (var corner in Corners)
            foreach (var node in lists[(int)corner])
                if (node != null) Inspect(node);

        // Relocate direct cross-corner entries before expanding ancestors so a misassigned descendant
        // (e.g. Darkmoon BL Eyeball listed in TR) does not force its true corner container (Board_DMF/BL) to expand.
        var relocated = Corners.Select(_ => new List<Node>()).ToArray();
        var relocatedRetained = Corners.Select(_ => new HashSet<int>()).ToArray();
        var relocatedTransfers = Corners.Select(_ => new List<Node>()).ToArray();
        bool anyMoved = false;

        foreach (var corner in Corners)
        {
            var seen = new HashSet<int>();
            foreach (var node in lists[(int)corner])
            {
                if (node == null || !seen.Add(node.Id)) continue;
                var branch = branches[node.Id];
                bool multiCornerContainer = node.Children.Count != 0 && (Multiple(Claims(node))
                    || !node.OwnGeometry && Multiple(branch.Classified));
                if (!multiCornerContainer && node.DirectCorner is Corner target && target != corner)
                {
                    moved++;
                    anyMoved = true;
                    relocatedTransfers[(int)target].Add(node);
                }
                else
                {
                    relocatedRetained[(int)corner].Add(node.Id);
                    relocated[(int)corner].Add(node);
                }
            }
        }

        if (anyMoved)
            return FinalizePass(lists, relocated, relocatedRetained, relocatedTransfers, parents);

        var output = Corners.Select(_ => new List<Node>()).ToArray();
        var retained = Corners.Select(_ => new HashSet<int>()).ToArray();
        var transfers = Corners.Select(_ => new List<Node>()).ToArray();

        foreach (var corner in Corners)
        {
            var seen = new HashSet<int>();
            foreach (var node in lists[(int)corner])
            {
                if (node == null || !seen.Add(node.Id)) continue;
                if (MustExpand(node, corner)) Expand(node, corner);
                else
                {
                    retained[(int)corner].Add(node.Id);
                    output[(int)corner].Add(node);
                }
            }
        }

        return FinalizePass(lists, output, retained, transfers, parents);

        int Claims(Node node) => claims.TryGetValue(node.Id, out int mask) ? mask : 0;

        Corner? Resolve(Node node)
        {
            if (node.DirectCorner is Corner direct) return direct;
            int mask = Claims(node);
            foreach (var corner in Corners)
                if (mask == Bit(corner)) return corner;
            return node.SpatialCorner;
        }

        (int Claims, int Classified) Inspect(Node node)
        {
            if (branches.TryGetValue(node.Id, out var branch)) return branch;
            foreach (var child in node.Children)
            {
                parents[child.Id] = node;
                var below = Inspect(child);
                branch.Claims |= below.Claims | Claims(child);
                int classified = Mask(Resolve(child));
                if (classified == 0 || !child.OwnGeometry && Multiple(below.Classified)) classified |= below.Classified;
                branch.Classified |= classified;
            }
            branches.Add(node.Id, branch);
            return branch;
        }

        bool MustExpand(Node node, Corner corner)
        {
            var branch = branches[node.Id];
            return node.Children.Count != 0 && (Multiple(Claims(node)) || (branch.Claims & ~Bit(corner)) != 0
                || !node.OwnGeometry && Multiple(branch.Classified) && (branch.Classified & ~Bit(corner)) != 0);
        }

        void Expand(Node node, Corner source)
        {
            expanded.Add(node.Id);
            foreach (var child in node.Children)
            {
                Corner? owner = Resolve(child);
                if (MustExpand(child, owner ?? source) || !owner.HasValue && branches[child.Id].Classified != 0) Expand(child, source);
                else if (owner.HasValue)
                {
                    Corner target = owner.Value;
                    if ((Claims(child) & Bit(target)) != 0) continue;
                    // A shared container can own props for a corner that never listed it.
                    if (target == source) output[(int)target].Add(child);
                    else transfers[(int)target].Add(child);
                }
            }
        }
    }

    private static IReadOnlyList<Node>[] FinalizePass(IReadOnlyList<Node>[] lists, List<Node>[] output,
        HashSet<int>[] retained, List<Node>[] transfers, Dictionary<int, Node> parents)
    {
        bool Covered(Node node, HashSet<int> present)
        {
            while (parents.TryGetValue(node.Id, out node))
                if (present.Contains(node.Id)) return true;
            return false;
        }

        foreach (var corner in Corners)
        {
            var entries = output[(int)corner];
            var present = new HashSet<int>(entries.Select(node => node.Id));
            var arriving = transfers[(int)corner];
            present.UnionWith(arriving.Select(node => node.Id));
            entries.AddRange(arriving);
            var seen = new HashSet<int>();
            entries.RemoveAll(node => (!retained[(int)corner].Contains(node.Id) && Covered(node, present)) || !seen.Add(node.Id));
        }

        var result = new IReadOnlyList<Node>[Corners.Length];
        bool changed = false;
        foreach (var corner in Corners)
        {
            int i = (int)corner;
            bool same = lists[i].Select(node => (int?)node?.Id).SequenceEqual(output[i].Select(node => (int?)node.Id));
            result[i] = same ? lists[i] : output[i];
            changed |= !same;
        }
        return changed ? result : lists;
    }
}
