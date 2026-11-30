using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Corner = BoardCornerLists.Corner;
using Node = BoardCornerLists.Node;
#if !SOLOSTONE_RELEASE
using MiniJSON;
#endif

internal static class NativeBoardCorners
{
    private sealed class Summary
    {
        internal bool Normalized, Changed;
        internal int Expanded, Moved;
    }

    private static readonly ConditionalWeakTable<Board, Summary> Boards = new ConditionalWeakTable<Board, Summary>();
    private static ManualLogSource log;

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        harmony.Patch(AccessTools.Method(typeof(Board), "SetCornerEnabled", new[] { typeof(CornerReplacementPosition), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(NativeBoardCorners), nameof(BeforeSetCornerEnabled)));
    }

    private static void BeforeSetCornerEnabled(Board __instance)
    {
        try
        {
            if (__instance == null || Boards.TryGetValue(__instance, out _)) return;
            var summary = new Summary();
            Boards.Add(__instance, summary);
            var scene = new BoardScene(__instance);
            var lists = ReadLists(__instance);
            var nodes = lists.Select(list => (IReadOnlyList<Node>)(list == null ? Array.Empty<Node>() : list.Select(scene.Describe).ToArray())).ToArray();
            var result = BoardCornerLists.Normalize(nodes);
            if (result.Changed)
            {
                var next = result.Lists.Select((list, i) => ReferenceEquals(list, nodes[i]) ? lists[i]
                    : list.Select(node => scene.Objects[node.Id]).ToList()).ToArray();
                __instance.m_TopLeftBoardAssets = next[(int)Corner.TopLeft];
                __instance.m_TopRightBoardAssets = next[(int)Corner.TopRight];
                __instance.m_BottomLeftBoardAssets = next[(int)Corner.BottomLeft];
                __instance.m_BottomRightBoardAssets = next[(int)Corner.BottomRight];
            }
            summary.Normalized = true;
            summary.Changed = result.Changed;
            summary.Expanded = result.Expanded;
            summary.Moved = result.Moved;
            if (result.Changed)
                log.LogInfo($"boards: normalized corners board={BoardId()} expanded={result.Expanded} moved={result.Moved}"
                    + $" counts={string.Join(",", ReadLists(__instance).Select(list => list?.Count ?? 0))}");
        }
        catch (Exception error) { log?.LogWarning("boards: corner normalization failed: " + error.GetBaseException().Message); }
    }

    private static int BoardId() => GameMgr.Get()?.GetGameSetup()?.Board ?? 0;

    private static List<GameObject>[] ReadLists(Board board) => new[] {
        board.m_TopLeftBoardAssets, board.m_TopRightBoardAssets, board.m_BottomLeftBoardAssets, board.m_BottomRightBoardAssets
    };

    private sealed class BoardScene
    {
        private readonly Transform root;
        private readonly Vector3 origin;
        internal readonly Camera Camera;
        internal readonly Dictionary<int, GameObject> Objects = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, (Node Node, Geometry Geometry)> nodes = new Dictionary<int, (Node, Geometry)>();

        internal BoardScene(Board board)
        {
            root = board.transform;
            Camera = Camera.main;
            var plane = board.FindCollider("DragPlane");
            origin = root.InverseTransformPoint(plane == null ? root.position : plane.bounds.center);
        }

        internal Node Describe(GameObject obj)
        {
            if (obj == null) return null;
            int id = obj.GetInstanceID();
            if (nodes.TryGetValue(id, out var saved)) return saved.Node;

            bool interactive = false, ownGeometry = false;
            var geometry = new Geometry();
            foreach (var component in obj.GetComponents<Component>())
            {
                switch (component)
                {
                    case Collider collider:
                        interactive = ownGeometry = true;
                        var bounds = collider.bounds;
                        if (collider.enabled) Include(ref geometry.Colliders, bounds);
                        else Include(ref geometry.DisabledColliders, bounds);
                        break;
                    case Renderer renderer:
                        ownGeometry |= renderer is MeshRenderer || renderer is SkinnedMeshRenderer;
                        var renderBounds = renderer.bounds;
                        Include(ref geometry.Renderers, renderBounds);
                        if (renderer.enabled && renderer.GetType().Name != "ParticleSystemRenderer")
                            Include(ref geometry.EnabledRenderers, renderBounds);
                        break;
                    default:
                        interactive |= IsFsm(component);
                        break;
                }
            }

            var transform = obj.transform;
            var children = new Node[transform.childCount];
            for (int i = 0; i < children.Length; i++)
            {
                var child = Describe(transform.GetChild(i).gameObject);
                children[i] = child;
                interactive |= child.Interactive;
                var childGeometry = nodes[child.Id].Geometry;
                Include(ref geometry.Colliders, childGeometry.Colliders);
                Include(ref geometry.EnabledRenderers, childGeometry.EnabledRenderers);
                Include(ref geometry.Renderers, childGeometry.Renderers);
                Include(ref geometry.DisabledColliders, childGeometry.DisabledColliders);
            }

            var extent = geometry.Colliders ?? geometry.EnabledRenderers ?? geometry.Renderers ?? geometry.DisabledColliders;
            var center = extent?.center ?? transform.position;
            Corner? spatial = extent.HasValue || (center - root.position).sqrMagnitude > 0.000001f ? Quadrant(center) : null;
            var result = new Node(id, obj.name, AncestorCorner(transform), spatial, interactive, ownGeometry, children);
            Objects.Add(id, obj);
            nodes.Add(id, (result, geometry));
            return result;
        }

        private struct Geometry
        {
            internal Bounds? Colliders, EnabledRenderers, Renderers, DisabledColliders;
        }

        private static void Include(ref Bounds? aggregate, Bounds? next)
        {
            if (!next.HasValue || next.Value.size.sqrMagnitude == 0) return;
            if (!aggregate.HasValue) { aggregate = next; return; }
            var bounds = aggregate.Value;
            bounds.Encapsulate(next.Value);
            aggregate = bounds;
        }

        internal Corner? Quadrant(Vector3 center)
        {
            if (Camera != null)
            {
                var viewport = Camera.WorldToViewportPoint(center);
                if (viewport.z > 0) return Quadrant(viewport.x - 0.5f, viewport.y - 0.5f, 0.04f);
            }
            Vector3 local = root.InverseTransformPoint(center) - origin;
            return Quadrant(local.x, local.z, 0.001f);
        }

        private static Corner? Quadrant(float x, float y, float deadzone)
        {
            if (Math.Abs(x) < deadzone || Math.Abs(y) < deadzone) return null;
            if (x < 0) return y > 0 ? Corner.TopLeft : Corner.BottomLeft;
            return y > 0 ? Corner.TopRight : Corner.BottomRight;
        }

        internal Corner? AncestorCorner(Transform transform)
        {
            for (var parent = transform.parent; parent != null && parent != root; parent = parent.parent)
                if (BoardCornerLists.Token(parent.name) is Corner hint) return hint;
            return null;
        }
    }

    private static bool IsFsm(Component component) => component != null && component.GetType().Name == "PlayMakerFSM";

#if !SOLOSTONE_RELEASE
    internal static JsonNode ReadSummary(Board board)
    {
        Summary summary = null;
        if (board != null) Boards.TryGetValue(board, out summary);
        return new JsonNode {
            { "boardId", board == null ? 0 : BoardId() }, { "normalized", summary?.Normalized ?? false },
            { "changed", summary?.Changed ?? false }, { "expanded", summary?.Expanded ?? 0 }, { "moved", summary?.Moved ?? 0 }
        };
    }

    internal static JsonNode ReadProps(Board board)
    {
        var result = ReadSummary(board);
        var counts = new JsonNode();
        var assets = new JsonNode();
        var props = new JsonList();
        result.Add("cornerCounts", counts);
        result.Add("cornerAssets", assets);
        result.Add("props", props);
        if (board == null) return result;

        var lists = ReadLists(board);
        foreach (var corner in BoardCornerLists.Corners)
        {
            var list = lists[(int)corner];
            counts.Add(corner.ToString(), list?.Count ?? 0);
            assets.Add(corner.ToString(), list == null ? new JsonList() : TestControlProtocol.List(list.Select(obj => obj == null ? null : Path(obj.transform))));
        }

        var scene = new BoardScene(board);
        foreach (var transform in board.GetComponentsInChildren<Transform>(true))
        {
            var colliders = transform.GetComponents<Collider>();
            var fsms = transform.GetComponents<Behaviour>().Where(IsFsm).ToArray();
            foreach (var collider in colliders) props.Add(Prop(scene, transform, collider, fsms));
            if (colliders.Length == 0 && fsms.Length != 0) props.Add(Prop(scene, transform, null, fsms));
        }
        return result;
    }

    private static JsonNode Prop(BoardScene scene, Transform transform, Collider collider, Behaviour[] fsms)
    {
        var bounds = collider == null ? default : collider.bounds;
        var center = bounds.size.sqrMagnitude > 0 ? bounds.center : transform.position;
        var corner = BoardCornerLists.Token(transform.name) ?? scene.AncestorCorner(transform) ?? scene.Quadrant(center);
        int? x = null, y = null;
        Collider hitTop = null;
        var camera = scene.Camera;
        if (camera != null && Screen.width > 0 && Screen.height > 0)
        {
            var screen = camera.WorldToScreenPoint(center);
            if (screen.z > 0)
            {
                x = Mathf.RoundToInt(screen.x * 1280f / Screen.width);
                y = Mathf.RoundToInt((1f - screen.y / Screen.height) * 720f);
                var pixel = new Vector3(x.Value * Screen.width / 1280f, (720 - y.Value) * Screen.height / 720f, 0);
                if (Physics.Raycast(camera.ScreenPointToRay(pixel), out var hit, camera.farClipPlane, camera.eventMask & camera.cullingMask))
                    hitTop = hit.collider;
            }
        }
        return new JsonNode {
            { "path", Path(transform) }, { "quadrant", corner?.ToString() }, { "x", x }, { "y", y },
            { "active", transform.gameObject.activeInHierarchy }, { "enabled", collider == null ? fsms.Any(fsm => fsm.enabled) : collider.enabled },
            { "hitTop", hitTop == null ? null : Path(hitTop.transform) }, { "hitsThis", collider != null && hitTop == collider },
            { "fsmCount", fsms.Length }, { "activeFsms", fsms.Count(fsm => fsm.isActiveAndEnabled) }
        };
    }

    private static string Path(Transform transform)
    {
        var names = new Stack<string>();
        for (var at = transform; at != null; at = at.parent) names.Push(at.name);
        return string.Join("/", names);
    }
#endif
}
