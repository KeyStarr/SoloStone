using System;
using System.Collections.Generic;
using HarmonyLib;
using Hearthstone.UI;
using UnityEngine;

// What the pad can walk to outside the board: every button the client itself says a click would reach (PegUI.FindHitElement, asked with its
// cached pointer moved to the spot, so dialogs, blockers and render passes count exactly as for a real click). Looking is spread over frames.
internal static class PadMenu
{
    private sealed class Item
    {
        internal PegUIElement Element;
        internal string Key;
        internal Rect Area;      // On the screen, y up.
        internal Vector2 Offset; // Where in it to click, from its middle.
        internal Collider Body;  // To follow it between two looks, when it has one.
        internal UIBScrollable List;
        internal bool Whole;     // Nearly the whole screen: "click anywhere".
    }

    private const int Columns = 32, Rows = 18;
    private const float Pause = .25f, WholeShare = .4f;
    private static readonly AccessTools.FieldRef<UniversalInputManager, Vector3> Asked = AccessTools.FieldRefAccess<UniversalInputManager, Vector3>("m_mousePosition");
    private static readonly AccessTools.FieldRef<UIBScrollable, GameObject> Contents = AccessTools.FieldRefAccess<UIBScrollable, GameObject>("m_ScrollObject");
    private static readonly System.Reflection.FieldInfo Bounds = AccessTools.Field(typeof(UIBScrollable), "m_ScrollBounds");
    private static readonly System.Reflection.MethodInfo Scrolled = AccessTools.Method(typeof(UIBScrollable), "AddScroll");
    private static readonly System.Reflection.MethodInfo MayTurn = AccessTools.Method(typeof(BookPageManager), "CanUserTurnPages");
    private static readonly System.Reflection.MethodInfo TurnRight = AccessTools.Method(typeof(BookPageManager), "PageRight");
    private static readonly System.Reflection.MethodInfo TurnLeft = AccessTools.Method(typeof(BookPageManager), "PageLeft");
    // The collider the client hit, as well as whose it is: a button's click area may be another object's.
    private delegate PegUIElement HitElement(PegUI peg, out RaycastHit hit);
    private static readonly HitElement UnderPointer = AccessTools.MethodDelegate<HitElement>(AccessTools.Method(typeof(PegUI), "FindHitElement", new[] { typeof(RaycastHit).MakeByRefType() }));
    private static readonly Dictionary<PegUIElement, Item> building = new Dictionary<PegUIElement, Item>();
    private static readonly Dictionary<int, Camera> cameras = new Dictionary<int, Camera>();
    private static readonly List<Collider> bodies = new List<Collider>();
    private static List<Item> items = new List<Item>();
    private static PegUIElement[] elements = new PegUIElement[0];
    private static UIBScrollable[] lists = new UIBScrollable[0];
    private static int at = -1;
    private static float next;

    internal static void Reset() { at = -1; next = 0; building.Clear(); items.Clear(); elements = new PegUIElement[0]; }

    // One frame of looking, at most `budget` ms, and the targets known so far.
    internal static void Collect(List<PadTarget> targets, float now, string focus, float budget)
    {
        Look(now, budget);
        // "Click anywhere" counts when there is nothing else but the bar at the bottom; the bar alone counts for nothing.
        bool whole = items.TrueForAll(item => item.Whole || Bar(item));
        foreach (Item item in items)
        {
            if (item.Element == null || !item.Element.gameObject.activeInHierarchy || (whole ? !item.Whole : item.Whole)) continue;
            if (item.Key == focus && item.Body != null && Project(item.Body, out Rect area)) item.Area = area;
            Vector2 point = item.Area.center + item.Offset;
            targets.Add(new PadTarget(item.Key, PadRow.Board, point.x, point.y) { Width = item.Area.width, Height = item.Area.height });
        }
    }

    private static bool Bar(Item item) => item.Element is BnetBarMenuButton || (item.Element != null && item.Element.GetComponentInParent<BnetBar>() != null);
    private static Item Find(string key) => key == null ? null : items.Find(item => item.Key == key);
    internal static PegUIElement Element(string key) => Find(key)?.Element is PegUIElement element && element != null ? element : null;
    internal static string Named(string start) { foreach (Item item in items) if (item.Element != null && item.Element.name.StartsWith(start, StringComparison.Ordinal)) return item.Key; return null; }
    // The big round Play or Choose button of a screen.
    internal static string Main() { foreach (Item item in items) if (item.Element is PlayButton || (item.Element != null && item.Element.name == "InteractionController")) return item.Key; return null; }
    // A window's own Cancel button: some windows do not listen to Escape.
    internal static string Cancel() { foreach (Item item in items) if (item.Element != null && !item.Whole && item.Element.name.IndexOf("Cancel", StringComparison.Ordinal) >= 0) return item.Key; return null; }
    internal static bool Area(string key, out Rect area) { var item = Find(key); area = item?.Area ?? default(Rect); return item != null && !item.Whole; }

    private static void Look(float now, float budget)
    {
        var peg = PegUI.Get(); var input = UniversalInputManager.Get();
        if (peg == null || input == null || input.IsTouchMode()) { Reset(); return; }
        if (at < 0)
        {
            if (now < next) return;
            elements = UnityEngine.Object.FindObjectsByType<PegUIElement>(FindObjectsSortMode.None);
            lists = UnityEngine.Object.FindObjectsByType<UIBScrollable>(FindObjectsSortMode.None);
            building.Clear(); cameras.Clear(); at = 0;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ref Vector3 pointer = ref Asked(input);
        Vector3 real = pointer;
        try
        {
            for (; at < elements.Length + Columns * Rows; at++)
            {
                if (clock.Elapsed.TotalMilliseconds > budget) return;
                if (at < elements.Length) Ask(peg, ref pointer, elements[at]);
                else
                {
                    // Some buttons are not in that list, or are only reached through another's collider: a grid over the screen finds them.
                    int i = at - elements.Length;
                    pointer = new Vector3((i % Columns + .5f) * Screen.width / Columns, (i / Columns + .5f) * Screen.height / Rows, 0);
                    Hit(peg, ref pointer);
                }
            }
        }
        finally { pointer = real; }
        items = new List<Item>(building.Values);
        building.Clear(); at = -1; next = now + Pause;
    }

    private static void Ask(PegUI peg, ref Vector3 pointer, PegUIElement element)
    {
        if (element == null || building.ContainsKey(element) || !element.gameObject.activeInHierarchy || !Clickable(element)) return;
        element.GetComponents(bodies);
        foreach (Collider body in bodies)
        {
            if (!body.enabled || !Project(body, out Rect area)) continue;
            for (int i = 0; i < 5; i++)
            {
                // The middle, then around it.
                var point = area.center + new Vector2(i == 0 ? 0 : (i % 2 == 0 ? .25f : -.25f) * area.width, i == 0 ? 0 : (i < 3 ? .25f : -.25f) * area.height);
                pointer = new Vector3(point.x, point.y, 0);
                if (UnderPointer(peg, out _) != element) continue;
                Add(element, area, point, body);
                return;
            }
        }
    }

    private static void Hit(PegUI peg, ref Vector3 pointer)
    {
        var element = UnderPointer(peg, out RaycastHit hit);
        if (element == null || !Clickable(element)) return;
        if (!building.TryGetValue(element, out Item item))
        {
            var spot = new Vector2(pointer.x, pointer.y);
            if (Project(hit.collider, out Rect area) && area.Contains(spot))
            {
                Vector3 back = pointer; pointer = new Vector3(area.center.x, area.center.y, 0);
                bool middle = UnderPointer(peg, out _) == element; pointer = back;
                Add(element, area, middle ? area.center : spot, hit.collider);
                return;
            }
            Add(element, new Rect(spot.x, spot.y, 0, 0), spot, null);
            if (!building.TryGetValue(element, out item)) return;
        }
        if (item.Body != null) return;
        // No collider of its own: its place is what the grid found of it, clicked at the spot nearest the middle.
        Vector2 click = item.Area.center + item.Offset;
        item.Area = Rect.MinMaxRect(Math.Min(item.Area.xMin, pointer.x), Math.Min(item.Area.yMin, pointer.y), Math.Max(item.Area.xMax, pointer.x), Math.Max(item.Area.yMax, pointer.y));
        if (((Vector2)pointer - item.Area.center).sqrMagnitude < (click - item.Area.center).sqrMagnitude) click = pointer;
        item.Offset = click - item.Area.center;
        item.Whole = Whole(item.Area);
    }

    private static void Add(PegUIElement element, Rect area, Vector2 point, Collider body)
    {
        var list = ListOf(element);
        // A row scrolled out of its list can still be hit behind the edge of it.
        if (list != null && Bounds?.GetValue(list) is BoxCollider window && window != null && Project(window, out Rect seen) && !seen.Contains(point)) return;
        building[element] = new Item { Element = element, Key = "ui-" + element.GetInstanceID(), Area = area, Offset = point - area.center, Body = body, List = list, Whole = Whole(area) };
    }

    private static bool Whole(Rect area) => area.width * area.height > WholeShare * Screen.width * Screen.height;
    private static bool Clickable(PegUIElement element) =>
        !(element is ScrollBarThumb) && element.name != "Socket" && element.name != "ClickBlocker" && element.name != "BigChest" && !element.name.StartsWith("AdventureBookPageContents", StringComparison.Ordinal) && !element.name.StartsWith("Scroll", StringComparison.Ordinal) && element.IsEnabled() && (element.IsEnabled(UIEventType.PRESS) || element.IsEnabled(UIEventType.TAP) || element.IsEnabled(UIEventType.RELEASE));

    private static UIBScrollable ListOf(PegUIElement element)
    {
        foreach (UIBScrollable list in lists)
            if (list != null && list.isActiveAndEnabled && Contents(list) != null && element.transform.IsChildOf(Contents(list).transform)) return list;
        return null;
    }

    private static bool Project(Collider body, out Rect area)
    {
        area = default(Rect);
        if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) return false;
        Camera camera = NativeUiTree.ProjectionCamera(body.gameObject, cameras);
        if (camera == null) return false;
        var pass = body.GetComponentInParent<PopupRoot>()?.PrimaryRenderPass;
        Bounds box = body.bounds;
        float left = float.MaxValue, right = float.MinValue, low = float.MaxValue, high = float.MinValue;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = NativeUiTree.ProjectPoint(new Vector3((corner & 1) == 0 ? box.min.x : box.max.x, (corner & 2) == 0 ? box.min.y : box.max.y,
                (corner & 4) == 0 ? box.min.z : box.max.z), camera, pass);
            if (point.z < 0) return false;
            left = Math.Min(left, point.x); right = Math.Max(right, point.x); low = Math.Min(low, point.y); high = Math.Max(high, point.y);
        }
        left = Math.Max(left, 0); low = Math.Max(low, 0); right = Math.Min(right, Screen.width); high = Math.Min(high, Screen.height);
        if (right - left < 2 || high - low < 2) return false;
        area = Rect.MinMaxRect(left, low, right, high);
        return true;
    }

    // Up or down inside a list, at the last row that shows: the list moves instead, until its end.
    internal static bool Leave(string from, string to, int dy)
    {
        Item here = Find(from), there = Find(to);
        if (here?.List == null || dy == 0 || (there != null && there != here && there.List == here.List)) return false;
        return Scroll(here.List, dy);
    }

    private static bool Scroll(UIBScrollable list, int dy)
    {
        if (list == null || !list.IsEnabledAndScrollable() || Scrolled == null) return false;
        float value = list.GetScroll();
        if (dy < 0 ? value > .999f : value < .001f) return false;
        Scrolled.Invoke(list, new object[] { dy < 0 ? .2f : -.2f });
        next = 0;
        return true;
    }

    // The shoulder buttons: the collection's pages, else the list the focus is in, else the only list there is.
    internal static void Page(string focus, int direction)
    {
        // The collection, or the chapters of an adventure; asked only when a shoulder button is pressed.
        BookPageManager pages = CollectionManager.Get()?.GetCollectibleDisplay()?.GetPageManager();
        if (pages == null) pages = UnityEngine.Object.FindObjectOfType<BookPageManager>();
        if (pages != null)
        {
            if (MayTurn?.Invoke(pages, null) is bool may && may) (direction > 0 ? TurnRight : TurnLeft)?.Invoke(pages, new object[] { null, null });
            return;
        }
        var list = Find(focus)?.List;
        if (list == null) foreach (UIBScrollable one in lists) if (one != null && one.isActiveAndEnabled && one.IsEnabledAndScrollable()) { list = one; break; }
        Scroll(list, -direction);
    }
#if !SOLOSTONE_RELEASE
    internal static string Describe()
    {
        var text = new System.Text.StringBuilder();
        foreach (Item item in items)
            text.Append(item.Key).Append('\t').Append(item.Element == null ? "gone" : item.Element.GetType().Name + "\t" + item.Element.name + "\t" + item.Element.transform.root.name)
                .Append('\t').Append((int)item.Area.x).Append(',').Append((int)item.Area.y).Append(' ').Append((int)item.Area.width).Append('x').Append((int)item.Area.height)
                .Append(item.Whole ? " whole" : "").Append(item.Body == null ? " grid" : "").Append(item.List == null ? "" : " list").Append('\n');
        return text.ToString();
    }
#endif
}
