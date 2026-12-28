using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Native bottom-bar Report Bug icon button placed directly left of the gear (BnetBarMenuButton) on Desktop/Tablet/Deck.
// Clones the gear button, reads its slice from the atlas at runtime, and paints the procedural beetle icon (BugButtonIcon).
// Phone UI hides this icon and keeps Report Bug on the HUB stack; Esc -> Report Bug remains available everywhere.
internal static class NativeBugButton
{
    private static readonly FieldInfo Face = AccessTools.Field(typeof(BnetBarMenuButton), "m_defaultBackground");
    private static ManualLogSource log;
    private static BnetBarMenuButton button, gear;
    private static Material ownedMaterial;
    private static Texture2D drawn;
    private static bool failed;

    internal static BnetBarMenuButton Button => !failed && button != null && button.gameObject.activeInHierarchy ? button : null;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            harmony.Patch(
                AccessTools.DeclaredMethod(typeof(BnetBar), "PositionBGGuideAndCurrencyFrame")
                    ?? throw new MissingMethodException("BnetBar", "PositionBGGuideAndCurrencyFrame"),
                prefix: new HarmonyMethod(typeof(NativeBugButton), nameof(BesideTheGear)));
            harmony.Patch(
                AccessTools.DeclaredMethod(typeof(BnetBarMenuButton), "ShowGameMenuTooltip")
                    ?? throw new MissingMethodException("BnetBarMenuButton", "ShowGameMenuTooltip"),
                prefix: new HarmonyMethod(typeof(NativeBugButton), nameof(Tooltip)) { priority = Priority.First });
            harmony.Patch(
                AccessTools.DeclaredMethod(typeof(BnetBarMenuButton), "Update")
                    ?? throw new MissingMethodException("BnetBarMenuButton", "Update"),
                prefix: new HarmonyMethod(typeof(NativeBugButton), nameof(SuppressCloneUpdate)));
        }
        catch (Exception error) { Fail(error); }
    }

    private static bool SuppressCloneUpdate(BnetBarMenuButton __instance) =>
        button == null || __instance != button;

    private static void BesideTheGear(BnetBar __instance, ref GameObject anchorObject)
    {
        if (UniversalInputManager.UsePhoneUI || failed) return;
        try
        {
            BnetBarMenuButton now = __instance.m_menuButton;
            if (now == null || anchorObject != now.gameObject || !now.gameObject.activeInHierarchy) return;
            if (button == null || gear != now) Create(now);
            if (!button.gameObject.activeSelf) button.gameObject.SetActive(true);
            var face = Face?.GetValue(now) as MeshRenderer;
            if (face == null) throw new MissingFieldException("BnetBarMenuButton", "m_defaultBackground");
            button.transform.localScale = now.transform.localScale;
            button.transform.localRotation = now.transform.localRotation;
            button.transform.position = now.transform.position + new Vector3(-(face.bounds.size.x * 1.08f), 0f, 0f);
            anchorObject = button.gameObject;
        }
        catch (Exception error) { Fail(error); }
    }

    private static void DestroyOwnedMaterial()
    {
        if (ownedMaterial != null) { UnityEngine.Object.Destroy(ownedMaterial); ownedMaterial = null; }
    }

    private static void Create(BnetBarMenuButton source)
    {
        if (button != null) UnityEngine.Object.Destroy(button.gameObject);
        button = null;
        DestroyOwnedMaterial();
        BnetBarMenuButton copy = UnityEngine.Object.Instantiate(source, source.transform.parent);
        try
        {
            copy.name = "SoloStoneBugButton";
            copy.ClearEventListeners();
            copy.LockHighlight(false);
            Paint(Face?.GetValue(copy) as MeshRenderer ?? throw new MissingFieldException("BnetBarMenuButton", "m_defaultBackground"));
            copy.AddEventListener(UIEventType.RELEASE, _ => Press());
            copy.SetEnabled(true);
        }
        catch { DestroyOwnedMaterial(); UnityEngine.Object.Destroy(copy.gameObject); throw; }
        button = copy;
        gear = source;
        log?.LogInfo("BUG_BUTTON created beside the gear");
    }

    private static void Paint(MeshRenderer face)
    {
        DestroyOwnedMaterial();
        Material material = face.material;
        ownedMaterial = material;
        if (drawn == null)
        {
            Texture sheet = material.mainTexture;
            if (sheet == null || sheet.width != BugButtonIcon.Sheet || sheet.height != BugButtonIcon.Sheet)
                throw new InvalidOperationException("unexpected gear texture: " + (sheet == null ? "null" : sheet.name + " " + sheet.width + "x" + sheet.height));
            const int wide = BugButtonIcon.PixelsWide, high = BugButtonIcon.PixelsHigh;
            RenderTexture target = null, previous = RenderTexture.active;
            Texture2D made = null;
            try
            {
                target = RenderTexture.GetTemporary(wide, high, 0, RenderTextureFormat.ARGB32);
                made = new Texture2D(wide, high, TextureFormat.RGBA32, true) { name = "SoloStoneBugButton", wrapMode = TextureWrapMode.Clamp };
                Graphics.Blit(sheet, target, Part, From);
                RenderTexture.active = target;
                made.ReadPixels(new Rect(0, 0, wide, high), 0, 0);
                Color32[] pixels = made.GetPixels32();
                var bytes = new byte[pixels.Length * 4];
                for (int i = 0; i < pixels.Length; i++)
                {
                    bytes[i * 4] = pixels[i].r;
                    bytes[i * 4 + 1] = pixels[i].g;
                    bytes[i * 4 + 2] = pixels[i].b;
                    bytes[i * 4 + 3] = pixels[i].a;
                }
                BugButtonIcon.Compose(bytes);
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]);
                made.SetPixels32(pixels);
                made.Apply(true, false);
                drawn = made;
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (made != null && drawn != made) UnityEngine.Object.Destroy(made);
            }
        }
        material.mainTexture = drawn;
        material.mainTextureScale = new Vector2(1f / Part.x, 1f / Part.y);
        material.mainTextureOffset = new Vector2(-From.x / Part.x, -From.y / Part.y);
    }

    private static Vector2 Part => new Vector2((float)BugButtonIcon.Wide / BugButtonIcon.Sheet, (float)BugButtonIcon.High / BugButtonIcon.Sheet);
    private static Vector2 From => new Vector2((float)BugButtonIcon.Left / BugButtonIcon.Sheet, (float)BugButtonIcon.Bottom / BugButtonIcon.Sheet);

    private static void Tooltip(BnetBarMenuButton __instance, ref string tooltipHeader, ref string tooltipDescription)
    {
        if (button == null || __instance != button) return;
        tooltipHeader = NativeReportText.MenuLabel;
        tooltipDescription = NativeReportText.BarTooltip;
    }

    internal static void Update()
    {
        if (UniversalInputManager.UsePhoneUI || button == null || failed) return;
        try
        {
            bool there = gear != null && gear.gameObject.activeInHierarchy;
            if (button.gameObject.activeSelf != there) button.gameObject.SetActive(there);
            if (!there) return;
            if (button.IsEnabled() != gear.IsEnabled()) button.SetEnabled(gear.IsEnabled());
            button.LockHighlight(button.GetInteractionState() == PegUIElement.InteractionState.Over);
        }
        catch (Exception error) { Fail(error); }
    }

    private static void Press()
    {
        try
        {
            if (button != null) button.GetComponent<TooltipZone>()?.HideTooltip();
            BnetBar.Get()?.HideGameMenu();
            NativeReportUI.Open();
        }
        catch (Exception error) { log?.LogWarning("BUG_BUTTON press: " + error.Message); }
    }

    private static void Fail(Exception error)
    {
        failed = true;
        log?.LogWarning("BUG_BUTTON disabled until restart (Esc -> Report Bug stays available): " + error.Message);
        DestroyOwnedMaterial();
        try { if (button != null) UnityEngine.Object.Destroy(button.gameObject); } catch { }
        button = null;
    }
}
