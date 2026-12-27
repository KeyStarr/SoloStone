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
        string upper = eventName.ToUpperInvariant();
        if (upper.Contains("CLOSE") || upper.Contains("BACK") || upper.Contains("CANCEL") || upper.Contains("DISMISS") || upper.Contains("HIDE"))
            Dismiss();
    }

    private static void WireDismiss(GameObject root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == null) continue;
            string n = t.name;
            if (n.IndexOf("Close", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("Back", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("Cancel", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("Dismiss", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("Scrim", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("ClickCatcher", StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("Dimmed", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            foreach (var clickable in t.GetComponents<Clickable>())
                clickable.AddEventListener(UIEventType.RELEASE, _ => Dismiss());
            foreach (var el in t.GetComponents<PegUIElement>())
                el.AddEventListener(UIEventType.RELEASE, _ => Dismiss());
        }
    }

    private static void WireButton(GameObject root, string buttonName, bool heroic)
    {
        Transform btn = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == buttonName);
        if (btn == null) return;
        var clickables = btn.GetComponentsInChildren<Clickable>(true).Where(c => c != null).ToList();
        foreach (var clickable in clickables)
        {
            clickable.Active = true;
            clickable.AddEventListener(UIEventType.RELEASE, _ => Choose(heroic));
        }
        var pegs = btn.GetComponentsInChildren<PegUIElement>(true).Where(e => e != null).ToList();
        foreach (var el in pegs)
            el.AddEventListener(UIEventType.RELEASE, _ => Choose(heroic));
        log?.LogInfo("DUELS entry wired " + buttonName + ": clickables=" + clickables.Count + " pegs=" + pegs.Count);
    }

    private static void Choose(bool heroic)
    {
        if (widget == null || lastChooseFrame == Time.frameCount) return;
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
