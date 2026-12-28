using System;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// What the in-match IMGUI overlays share (NativeMatchTracker's deck tracker and attack counters, NativeTurnClock's turn
// countdown): their settings, the toggle key that hides them all, the deck tracker's stats key, when a match is on screen, and the
// drawing helpers.
internal static class MatchOverlay
{
    private static ManualLogSource log;
    private static bool toggleFailed;
    internal static MatchTrackerSettings Settings { get; private set; }
    // Flipped by the toggle key. It outlasts the match: hidden overlays stay hidden in the next one.
    internal static bool Hidden { get; private set; }
    // Flipped by the stats key: the deck tracker's card win rate columns. Outlasts the match like Hidden.
    internal static bool StatsShown { get; private set; }

    internal static void Initialize(ManualLogSource logger, ConfigFile file) { log = logger; Settings = new MatchTrackerSettings(file); }

    // Called from OfflineProbe.Update before the overlays tick. Reads the key only in a match with an overlay on.
    internal static void Tick()
    {
        if (toggleFailed || Settings == null) return;
        try
        {
            if (!Settings.AnyTracker && !Settings.TurnCountdown) return;
            if (ClientBridge.CurrentMatch?.Game == null || !InMatch()) return;
            if (InputCollection.GetKeyUp(Settings.Toggle)) Hidden = !Hidden;
            if (Settings.DeckTracker && Settings.DeckStats && InputCollection.GetKeyUp(Settings.StatsKey)) StatsShown = !StatsShown;
        }
        catch (Exception error) { toggleFailed = true; log?.LogWarning("MATCH_OVERLAY toggle key disabled for the session: " + error); }
    }

    internal static bool InMatch()
    {
        var scenes = SceneMgr.Get();
        return scenes != null && scenes.GetMode() == SceneMgr.Mode.GAMEPLAY && GameState.Get() != null && GameState.Get().IsGameOver() == false;
    }

    // A renderer's on-screen bounds in GUI coordinates (top-left origin), through the camera that draws its layer.
    // Empty when it is hidden or no camera draws it.
    internal static Rect GuiRect(Renderer renderer, int layer)
    {
        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) return Rect.zero;
        Camera view = CameraUtils.FindFirstByLayerMask(1 << layer);
        if (view == null) return Rect.zero;
        Rect screen = DeckLayout.Project(renderer.bounds, view);
        return screen.width <= 0 ? Rect.zero : new Rect(screen.xMin, Screen.height - screen.yMax, screen.width, screen.height);
    }

    internal enum Align { Left, Center, Right }
    private static readonly GUIContent content = new GUIContent();

    internal static Vector2 Measure(string text, GUIStyle style) { content.text = text; return style.CalcSize(content); }

    // Measured and placed here, vertically centred: GUIStyle.alignment would need another Unity module.
    internal static void Text(Rect area, string text, GUIStyle style, Align align)
    {
        Vector2 size = Measure(text, style);
        float width = Mathf.Min(size.x, area.width);
        float x = align == Align.Left ? area.x : align == Align.Right ? area.xMax - width : area.x + (area.width - width) / 2f;
        GUI.Label(new Rect(x, area.y + (area.height - size.y) / 2f, width, size.y), content, style);
    }

    // Text with a dark copy one step down and right under it, for text over card art. The client's IMGUI has no textColor getter,
    // so the caller passes the style's colour.
    internal static void Shadowed(Rect area, string text, GUIStyle style, Align align, Color color)
    {
        float step = Mathf.Max(1f, style.fontSize / 14f);
        style.normal.textColor = new Color(0f, 0f, 0f, color.a * .9f);
        Text(new Rect(area.x + step, area.y + step, area.width, area.height), text, style, align);
        style.normal.textColor = color;
        Text(area, text, style, align);
    }

    // Part of a texture (uv: its share of the texture, from the bottom left) stretched over an area. The client's IMGUI keeps no
    // DrawTextureWithTexCoords, so the whole texture is drawn, scaled and shifted, inside a group that clips it to the area.
    private static readonly GUIContent noContent = new GUIContent();
    private static GUIStyle clip;
    internal static void DrawPart(Rect area, Texture texture, Rect uv)
    {
        if (texture == null || uv.width <= 0 || uv.height <= 0 || area.width <= 0 || area.height <= 0) return;
        float width = area.width / uv.width, height = area.height / uv.height;
        GUI.BeginGroup(area, noContent, clip = clip ?? new GUIStyle());
        try { GUI.DrawTexture(new Rect(-uv.x * width, -(1f - uv.y - uv.height) * height, width, height), texture, ScaleMode.StretchToFill); }
        finally { GUI.EndGroup(); }
    }

    private static readonly FieldInfo BarClock = AccessTools.Field(typeof(BnetBar), "m_currentTime");
    private static readonly PropertyInfo StyleFont = AccessTools.Property(typeof(GUIStyle), "font");
    private static PropertyInfo fontDynamic;
    private static object localizedFont;
    private static int fontVersion;

    // Borrows Hearthstone's active runtime localized dynamic Font for CJK/Thai locales so IMGUI overlays render
    // cleanly even when the host/Wine prefix lacks OS CJK fallback fonts. English and Latin/Cyrillic keep the default.
    internal static int FontVersion()
    {
        if (!TrackerText.NeedsClientFont(LocalNativeText.ClientLocale())) return 0;
        if (localizedFont is UnityEngine.Object existing && existing != null) return fontVersion;
        localizedFont = null;
        if (StyleFont == null || !StyleFont.CanWrite || BarClock == null) return 0;
        try
        {
            var bar = BnetBar.Get();
            var clock = bar == null ? null : BarClock.GetValue(bar) as Component;
            object font = ProfileFormKit.Font(clock);
            if (!(font is UnityEngine.Object live) || live == null) return 0;
            if (fontDynamic == null) fontDynamic = AccessTools.Property(font.GetType(), "dynamic");
            if (fontDynamic == null || !Equals(fontDynamic.GetValue(font, null), true)) return 0;
            localizedFont = font;
            fontVersion++;
            return fontVersion;
        }
        catch (Exception) { return 0; }
    }

    // A one-line label style from the skin's label: no wrap, no padding, clipped to its area.
    internal static GUIStyle Label(int fontSize, Color color)
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(8, fontSize), wordWrap = false, clipping = TextClipping.Clip };
        if (FontVersion() > 0 && localizedFont is UnityEngine.Object live && live != null && StyleFont != null && StyleFont.CanWrite)
        {
            try { StyleFont.SetValue(style, localizedFont, null); }
            catch (Exception) { }
        }
        style.padding = new RectOffset(0, 0, 0, 0);
        style.normal.textColor = color;
        return style;
    }

    internal static Texture2D Solid(Color color)
    {
        var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixel(0, 0, color); texture.Apply();
        return texture;
    }
}
