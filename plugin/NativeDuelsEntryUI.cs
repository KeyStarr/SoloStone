using System;
using System.Linq;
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

    private static ManualLogSource log;
    private static WidgetInstance widget;
    private static bool shown;
    private static bool wired;
    private static int entryFee;
    private static long availableGold;
    private static bool unlimitedGold;
    private static Action<bool> onChosen;

    internal static bool IsOpen => widget != null;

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
        if (wired || !widget.IsReady || GameUtils.IsAnyTransitionActive()) return;

        try
        {
            if (!shown)
            {
                UIContext.GetRoot()?.ShowPopup(widget.gameObject);
                widget.transform.localScale *= 1.65f;
                widget.Show();
                shown = true;
            }

            foreach (Transform t in widget.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                if (t.name == "EarlyAccessBanner")
                    t.gameObject.SetActive(false);
            }

            SetDescription(widget.gameObject, "NormalDescription", "GLUE_PVPDR_ENTRY_POPUP_DESCRIPTION_NORMAL", "Play a free run", "Free");
            SetDescription(widget.gameObject, "HeroiclDescription", "GLUE_PVPDR_ENTRY_POPUP_DESCRIPTION_HEROIC", "Play for Arena rewards", entryFee + " Gold");

            WireButton(widget.gameObject, "NormalButton", heroic: false);
            WireButton(widget.gameObject, "HeroicButton", heroic: true);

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
        onChosen = null;
        if (widget == null) return;
        try { UIContext.GetRoot()?.DismissPopup(widget.gameObject); } catch { }
        try { widget.gameObject.SetActive(false); UnityEngine.Object.Destroy(widget.gameObject); } catch { }
        widget = null;
    }

    private static void OnWidgetEvent(string eventName)
    {
        if (string.IsNullOrEmpty(eventName)) return;
        string lower = eventName.ToLowerInvariant();
        if (lower.Contains("normal") || lower.Contains("casual") || lower.Contains("free"))
            Choose(heroic: false);
        else if (lower.Contains("heroic") || lower.Contains("paid"))
            Choose(heroic: true);
    }

    private static void WireButton(GameObject root, string buttonName, bool heroic)
    {
        Transform btn = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == buttonName);
        if (btn == null) return;
        foreach (var clickable in btn.GetComponentsInChildren<Clickable>(true))
        {
            if (clickable == null) continue;
            clickable.AddEventListener(UIEventType.RELEASE, _ => Choose(heroic));
        }
        foreach (var el in btn.GetComponentsInChildren<PegUIElement>(true))
        {
            if (el == null || el is Clickable) continue;
            el.AddEventListener(UIEventType.RELEASE, _ => Choose(heroic));
        }
    }

    private static void Choose(bool heroic)
    {
        if (widget == null) return;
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
