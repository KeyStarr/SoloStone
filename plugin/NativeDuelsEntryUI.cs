using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.DataModels;
using Hearthstone.UI;
using UnityEngine;

// Mounts the client's native Casual Duel / Heroic Duel entry picker (PVPDREntryPopup) when starting a new Duels run.
internal static class NativeDuelsEntryUI
{
    private const string EntryPrefab = "PVPDREntryPopup.prefab:190ff07332827704098c58ab20d566a8";
    private static readonly Type UberTextType = GameTypes.ByName("UberText");

    private static readonly string[] DescriptionStyleProperties = {
        "FontSize", "CharacterSize", "MinCharacterSize", "LineSpacing",
        "Width", "Height", "ResizeToFit", "ResizeToFitAndGrow",
        "WordWrap", "Outline", "OutlineSize",
    };

    private static ManualLogSource log;
    private static WidgetInstance widget;
    private static bool shown;
    private static bool wired;
    private static bool phoneFitted;
    private static int phoneFitRetries;
    private static bool descriptionFitDone;
    private static int descriptionFitRetries;
    private static readonly HashSet<int> wiredIds = new HashSet<int>();
    private static bool normalClickableWired;
    private static bool heroicClickableWired;
    private static float nextWireAt;
    private static int entryFee;
    private static long availableGold;
    private static bool unlimitedGold;
    private static Action<bool> onChosen;
    private static int lastChooseFrame = -1;

    internal static bool IsOpen => widget != null;
    internal static GameObject RootObject => widget?.gameObject;

    internal static void Initialize(ManualLogSource logger) => log = logger;

    internal static void Show(int heroicFee, long gold, bool infiniteGold, Action<bool> callback)
    {
        Dismiss();
        entryFee = heroicFee;
        availableGold = gold;
        unlimitedGold = infiniteGold;
        onChosen = callback;
        shown = false;
        wired = false;
        phoneFitted = false;
        phoneFitRetries = 0;
        descriptionFitDone = false;
        descriptionFitRetries = 0;
        wiredIds.Clear();
        normalClickableWired = false;
        heroicClickableWired = false;
        nextWireAt = 0f;
        lastChooseFrame = -1;

        try
        {
            widget = WidgetInstance.Create(EntryPrefab);
            if (widget == null) throw new InvalidOperationException("WidgetInstance.Create returned null for " + EntryPrefab);
            var model = new PVPDRLobbyDataModel {
                IsFreeUnlocked = true,
                IsPaidUnlocked = true,
                IsEarlyAccess = false,
            };
            widget.BindDataModel(model, true);
            widget.RegisterEventListener(OnWidgetEvent);
            log?.LogInfo("DUELS entry picker spawned (fee=" + heroicFee + "g, gold=" + (infiniteGold ? "unlimited" : gold.ToString()) + ")");
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS entry picker spawn failed: " + error.Message);
            Dismiss();
        }
    }

    internal static void Update()
    {
        if (widget == null) return;
        if (!NativeDuelsMode.IsDuelsAdventureActive || !SceneMgr.IsInitialized() || SceneMgr.Get().GetMode() != SceneMgr.Mode.ADVENTURE)
        {
            Dismiss();
            return;
        }
        if (shown && (!normalClickableWired || !heroicClickableWired) && Time.realtimeSinceStartup >= nextWireAt)
        {
            nextWireAt = Time.realtimeSinceStartup + 0.25f;
            if (!normalClickableWired) normalClickableWired = WireButton(widget.gameObject, "NormalButton", heroic: false);
            if (!heroicClickableWired) heroicClickableWired = WireButton(widget.gameObject, "HeroicButton", heroic: true);
        }
        if (wired)
        {
            if (UniversalInputManager.UsePhoneUI && !phoneFitted && phoneFitRetries < 20)
            {
                phoneFitRetries++;
                if (NativeDuelsVaultUI.FitPopupToScreen(widget.gameObject, 0.92f, 0.84f, out Rect fitted))
                {
                    phoneFitted = true;
                    log?.LogInfo("DUELS entry layout rect=" + fitted.width.ToString("0") + "x" + fitted.height.ToString("0")
                        + " at (" + fitted.x.ToString("0") + "," + fitted.y.ToString("0") + ")");
                }
                else if (phoneFitRetries == 20)
                {
                    widget.transform.localScale *= 1.65f;
                    log?.LogWarning("DUELS entry phone layout fell back to fixed 1.65x scale");
                }
            }
            if (!descriptionFitDone && descriptionFitRetries < 20)
            {
                descriptionFitRetries++;
                if (EqualizeDescriptionFit(widget.gameObject, "HeroiclDescription", "NormalDescription"))
                    descriptionFitDone = true;
            }
            return;
        }
        if (!widget.IsReady || GameUtils.IsAnyTransitionActive()) return;

        try
        {
            if (!shown)
            {
                UIContext.GetRoot()?.ShowPopup(widget.gameObject);
                if (!UniversalInputManager.UsePhoneUI)
                    widget.transform.localScale *= 1.65f;
                widget.Show();
                shown = true;
                if (UniversalInputManager.UsePhoneUI && NativeDuelsVaultUI.FitPopupToScreen(widget.gameObject, 0.92f, 0.84f, out Rect fitted))
                {
                    phoneFitted = true;
                    log?.LogInfo("DUELS entry layout rect=" + fitted.width.ToString("0") + "x" + fitted.height.ToString("0")
                        + " at (" + fitted.x.ToString("0") + "," + fitted.y.ToString("0") + ")");
                }
            }

            foreach (Transform t in widget.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                if (t.name == "EarlyAccessBanner")
                    t.gameObject.SetActive(false);
            }

            MatchDescriptionStyle(widget.gameObject, "HeroiclDescription", "NormalDescription");
            SetDescription(widget.gameObject, "NormalDescription", "GLUE_PVPDR_ENTRY_POPUP_DESCRIPTION_NORMAL", "Play a free run", "Free");
            SetDescription(widget.gameObject, "HeroiclDescription", "GLUE_PVPDR_ENTRY_POPUP_DESCRIPTION_HEROIC", "Play for Arena rewards", entryFee + " Gold");
            descriptionFitDone = EqualizeDescriptionFit(widget.gameObject, "HeroiclDescription", "NormalDescription");

            normalClickableWired = WireButton(widget.gameObject, "NormalButton", heroic: false);
            heroicClickableWired = WireButton(widget.gameObject, "HeroicButton", heroic: true);
            WireDismiss(widget.gameObject);

            wired = true;
            log?.LogInfo("DUELS native entry picker ready");
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS entry picker setup failed: " + error.Message);
        }
    }

    internal static void Dismiss()
    {
        shown = false;
        wired = false;
        phoneFitted = false;
        phoneFitRetries = 0;
        descriptionFitDone = false;
        descriptionFitRetries = 0;
        wiredIds.Clear();
        normalClickableWired = false;
        heroicClickableWired = false;
        nextWireAt = 0f;
        onChosen = null;
        lastChooseFrame = -1;
        if (widget == null) return;
        try { UIContext.GetRoot()?.DismissPopup(widget.gameObject); } catch { }
        try { widget.gameObject.SetActive(false); UnityEngine.Object.Destroy(widget.gameObject); } catch { }
        widget = null;
    }

    private static void OnWidgetEvent(string eventName)
    {
        if (string.IsNullOrEmpty(eventName)) return;
        log?.LogInfo("DUELS entry event: " + eventName);
        string lower = eventName.ToLowerInvariant();
        if (lower == "heroic_store_opened")
        {
            Choose(heroic: true);
            return;
        }
        if (lower.Contains("close") || lower.Contains("back") || lower.Contains("cancel") || lower.Contains("dismiss") || lower.Contains("hide"))
            Dismiss();
    }

    private static void WireDismiss(GameObject root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == null) continue;
            string n = t.name;
            if (n.IndexOf("close", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("back", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("dismiss", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("scrim", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("clickcatcher", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("dimmed", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            foreach (var clickable in t.GetComponents<Clickable>())
                clickable.AddEventListener(UIEventType.RELEASE, _ => Dismiss());
            foreach (var el in t.GetComponents<PegUIElement>())
                el.AddEventListener(UIEventType.RELEASE, _ => Dismiss());
        }
    }

    private static bool WireButton(GameObject root, string buttonName, bool heroic)
    {
        var matches = root.GetComponentsInChildren<Transform>(true)
            .Where(t => t != null && t.name == buttonName)
            .ToList();
        if (matches.Count == 0) return false;
        string otherName = heroic ? "NormalButton" : "HeroicButton";
        bool activeHasClickable = false;
        int addedClickables = 0;
        int addedPegs = 0;
        int totalClickables = 0;
        int totalPegs = 0;
        bool anyActive = false;

        bool UnderOther(Transform t, Transform stop)
        {
            for (Transform cur = t; cur != null && cur != stop; cur = cur.parent)
                if (cur.name == otherName) return true;
            return false;
        }

        foreach (Transform btn in matches)
        {
            if (btn.gameObject.activeInHierarchy) anyActive = true;
            var clickables = btn.GetComponentsInChildren<Clickable>(true)
                .Where(c => c != null && !UnderOther(c.transform, btn)).ToList();
            totalClickables += clickables.Count;
            if (btn.gameObject.activeInHierarchy && clickables.Any(c => c.gameObject.activeInHierarchy)) activeHasClickable = true;
            foreach (var clickable in clickables)
            {
                clickable.Active = true;
                if (wiredIds.Add(clickable.GetInstanceID()))
                {
                    clickable.AddEventListener(UIEventType.RELEASE, _ => Choose(heroic));
                    addedClickables++;
                }
            }
            var pegs = btn.GetComponentsInChildren<PegUIElement>(true)
                .Where(e => e != null && !UnderOther(e.transform, btn)).ToList();
            totalPegs += pegs.Count;
            foreach (var el in pegs)
            {
                if (wiredIds.Add(el.GetInstanceID()))
                {
                    el.AddEventListener(UIEventType.RELEASE, _ => Choose(heroic));
                    addedPegs++;
                }
            }
        }
        if (addedClickables > 0 || addedPegs > 0)
            log?.LogInfo("DUELS entry wired " + buttonName + ": matches=" + matches.Count + " active=" + anyActive
                + " +clickables=" + addedClickables + " (total=" + totalClickables + ") +pegs=" + addedPegs + " (total=" + totalPegs + ")");
        return activeHasClickable;
    }

    private static void Choose(bool heroic)
    {
        if (widget == null || lastChooseFrame == Time.frameCount || DialogManager.Get()?.ShowingDialog() == true) return;
        lastChooseFrame = Time.frameCount;
        log?.LogInfo("DUELS entry chosen heroic=" + heroic + " gold=" + availableGold + " fee=" + entryFee);
        if (heroic && !unlimitedGold && availableGold < entryFee)
        {
            DialogManager.Get()?.ShowPopup(new AlertPopup.PopupInfo {
                m_headerText = "Not Enough Gold",
                m_text = "Heroic Duel requires " + entryFee + " Gold (you have " + availableGold + " Gold).",
                m_responseDisplay = AlertPopup.ResponseDisplay.OK,
            });
            return;
        }
        var callback = onChosen;
        Dismiss();
        callback?.Invoke(heroic);
    }

    private static void MatchDescriptionStyle(GameObject root, string sourceName, string targetName)
    {
        if (UberTextType == null || root == null) return;
        Transform source = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == sourceName);
        Transform target = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == targetName);
        if (source == null || target == null) return;
        Component sourceUt = source.GetComponent(UberTextType);
        Component targetUt = target.GetComponent(UberTextType);
        if (sourceUt == null || targetUt == null) return;

        try
        {
            target.localScale = source.localScale;
            WidgetTransform sourceWt = source.GetComponent<WidgetTransform>();
            WidgetTransform targetWt = target.GetComponent<WidgetTransform>();
            if (sourceWt != null && targetWt != null)
            {
                Rect srcRect = sourceWt.Rect;
                Rect dstRect = targetWt.Rect;
                Vector2 center = dstRect.center;
                targetWt.Rect = new Rect(center.x - srcRect.width * 0.5f, center.y - srcRect.height * 0.5f, srcRect.width, srcRect.height);
            }

            foreach (string propName in DescriptionStyleProperties)
            {
                var prop = AccessTools.Property(UberTextType, propName);
                if (prop != null && prop.CanRead && prop.CanWrite)
                    prop.SetValue(targetUt, prop.GetValue(sourceUt, null), null);
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS entry description style sync skipped: " + error.Message);
        }
    }

    private static bool EqualizeDescriptionFit(GameObject root, string firstName, string secondName)
    {
        if (UberTextType == null || root == null) return true;
        Transform first = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == firstName);
        Transform second = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == secondName);
        if (first == null || second == null) return true;
        Component firstUt = first.GetComponent(UberTextType);
        Component secondUt = second.GetComponent(UberTextType);
        if (firstUt == null || secondUt == null) return true;

        PropertyInfo charSizeProp = null;
        PropertyInfo resizeProp = null;
        PropertyInfo growProp = null;
        MethodInfo updateNow = null;
        bool origResize = false;
        bool hasGrow = false;
        bool origGrow = false;
        float maxSize = 0f;
        bool canRestore = false;

        void UpdateBoth()
        {
            updateNow.Invoke(firstUt, new object[] { false });
            updateNow.Invoke(secondUt, new object[] { false });
        }

        void Restore()
        {
            resizeProp.SetValue(firstUt, origResize, null);
            resizeProp.SetValue(secondUt, origResize, null);
            if (hasGrow)
            {
                growProp.SetValue(firstUt, origGrow, null);
                growProp.SetValue(secondUt, origGrow, null);
            }
            charSizeProp.SetValue(firstUt, maxSize, null);
            charSizeProp.SetValue(secondUt, maxSize, null);
            UpdateBoth();
        }

        static bool AxisFits(float glyphMin, float glyphMax, float boxMin, float boxMax, float boxSize)
        {
            if (boxSize <= 0.001f) return true;
            float tol = boxSize * 0.01f;
            return glyphMin >= boxMin - tol && glyphMax <= boxMax + tol;
        }

        bool? FitsBoth(float size)
        {
            charSizeProp.SetValue(firstUt, size, null);
            charSizeProp.SetValue(secondUt, size, null);
            UpdateBoth();
            foreach (Component ut in new[] { firstUt, secondUt })
            {
                Bounds? box = ProfileFormKit.RectBounds(ut);
                Bounds? glyph = ProfileFormKit.GlyphBounds(ut) ?? ProfileFormKit.RenderedBounds(ut, drawnOnly: true);
                if (!box.HasValue || !glyph.HasValue) return null;
                Bounds b = box.Value;
                Bounds g = glyph.Value;
                if (b.size.x <= 0.001f && b.size.y <= 0.001f && b.size.z <= 0.001f) return null;
                bool ok = AxisFits(g.min.x, g.max.x, b.min.x, b.max.x, b.size.x)
                    && AxisFits(g.min.y, g.max.y, b.min.y, b.max.y, b.size.y)
                    && AxisFits(g.min.z, g.max.z, b.min.z, b.max.z, b.size.z);
                if (!ok) return false;
            }
            return true;
        }

        try
        {
            charSizeProp = AccessTools.Property(UberTextType, "CharacterSize");
            PropertyInfo minCharSizeProp = AccessTools.Property(UberTextType, "MinCharacterSize");
            resizeProp = AccessTools.Property(UberTextType, "ResizeToFit");
            growProp = AccessTools.Property(UberTextType, "ResizeToFitAndGrow");
            updateNow = AccessTools.Method(UberTextType, "UpdateNow", new[] { typeof(bool) });
            if (charSizeProp == null || !charSizeProp.CanRead || !charSizeProp.CanWrite
                || resizeProp == null || !resizeProp.CanRead || !resizeProp.CanWrite
                || updateNow == null)
                return true;

            origResize = (bool)resizeProp.GetValue(firstUt, null);
            hasGrow = growProp != null && growProp.CanRead && growProp.CanWrite;
            origGrow = hasGrow && (bool)growProp.GetValue(firstUt, null);
            if (!origResize && !origGrow) return true;

            maxSize = Convert.ToSingle(charSizeProp.GetValue(firstUt, null));
            if (maxSize <= 0f) return true;
            float rawMin = (minCharSizeProp != null && minCharSizeProp.CanRead) ? Convert.ToSingle(minCharSizeProp.GetValue(firstUt, null)) : 0f;
            float minSize = rawMin > 0f ? Math.Min(rawMin, maxSize) : maxSize * 0.25f;
            canRestore = true;

            resizeProp.SetValue(firstUt, false, null);
            resizeProp.SetValue(secondUt, false, null);
            if (hasGrow)
            {
                growProp.SetValue(firstUt, false, null);
                growProp.SetValue(secondUt, false, null);
            }

            bool? atMax = FitsBoth(maxSize);
            if (atMax == null) { Restore(); return false; }
            if (atMax == true) return true;

            bool? atMin = FitsBoth(minSize);
            if (atMin == null) { Restore(); return false; }
            if (atMin == false)
            {
                charSizeProp.SetValue(firstUt, minSize, null);
                charSizeProp.SetValue(secondUt, minSize, null);
                resizeProp.SetValue(firstUt, true, null);
                resizeProp.SetValue(secondUt, true, null);
                if (hasGrow)
                {
                    growProp.SetValue(firstUt, false, null);
                    growProp.SetValue(secondUt, false, null);
                }
                UpdateBoth();
                return true;
            }

            float lo = minSize;
            float hi = maxSize;
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + hi) * 0.5f;
                bool? fits = FitsBoth(mid);
                if (fits == null) { Restore(); return false; }
                if (fits == true) lo = mid;
                else hi = mid;
            }

            charSizeProp.SetValue(firstUt, lo, null);
            charSizeProp.SetValue(secondUt, lo, null);
            UpdateBoth();
            return true;
        }
        catch (Exception error)
        {
            if (canRestore)
            {
                try { Restore(); } catch { }
            }
            log?.LogWarning("DUELS entry description fit skipped: " + error.Message);
            return true;
        }
    }

    private static void SetDescription(GameObject root, string objectName, string locKey, string fallback, string costLine)
    {
        if (UberTextType == null) return;
        Transform target = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == objectName);
        if (target == null) return;
        Component ut = target.GetComponent(UberTextType);
        if (ut == null) return;
        string localized = GameStrings.Get(locKey);
        string baseText = string.IsNullOrEmpty(localized) || localized.StartsWith("GLUE_", StringComparison.Ordinal)
            ? fallback : localized;
        var prop = AccessTools.Property(UberTextType, "Text");
        prop?.SetValue(ut, baseText + "\n" + costLine, null);
        AccessTools.Method(UberTextType, "UpdateNow", new[] { typeof(bool) })?.Invoke(ut, new object[] { false });
    }
}
