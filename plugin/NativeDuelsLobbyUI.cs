using System;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.DataModels;
using Hearthstone.UI;
using UnityEngine;

// Mounts the client's native Duels Lobby preview screen (PvPDungeonRunLobby_PC) when entering Duels with no active run.
// Pressing Play opens NativeDuelsEntryUI (Casual vs Heroic); pressing Back returns to Modes.
internal static class NativeDuelsLobbyUI
{
    private const string LobbyPrefab = "PvPDungeonRunLobby_PC.prefab:f1417a2acb2026342b1309e46b9232ff";
    private static readonly Type UberTextType = GameTypes.ByName("UberText");

    private static ManualLogSource log;
    private static WidgetInstance widget;
    private static bool shown;
    private static bool wired;
    private static bool phoneFitted;
    private static int phoneFitRetries;
    private static Action onPlay;
    private static Action onBack;
    private static readonly System.Reflection.FieldInfo PdvResolved = AccessTools.Field(typeof(PlatformDependentValue<bool>), "resolved");
    private static readonly System.Reflection.FieldInfo PdvResult = AccessTools.Field(typeof(PlatformDependentValue<bool>), "result");
    [ThreadStatic] private static bool forcingPcBanner;

    internal static bool IsOpen => widget != null;
    internal static GameObject RootObject => widget?.gameObject;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        if (harmony == null || PdvResolved == null || PdvResult == null) return;
        try
        {
            var getOrCreate = AccessTools.Method(typeof(WidgetInstance), "GetOrCreatePrefabInstance", Type.EmptyTypes);
            var loadPrefab = AccessTools.Method(typeof(PrefabInstance), "LoadPrefab",
                new[] { typeof(WeakAssetReference), typeof(bool) });
            if (getOrCreate != null && loadPrefab != null)
            {
                harmony.Patch(getOrCreate,
                    prefix: new HarmonyMethod(typeof(NativeDuelsLobbyUI), nameof(BeforeBannerPrefab)),
                    finalizer: new HarmonyMethod(typeof(NativeDuelsLobbyUI), nameof(AfterBannerPrefab)));
                harmony.Patch(loadPrefab,
                    prefix: new HarmonyMethod(typeof(NativeDuelsLobbyUI), nameof(ForceSyncBannerLoad)));
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS lobby PC banner patch skipped: " + error.Message);
        }
    }

    private struct BannerScopeState
    {
        internal bool Active;
        internal bool Resolved;
        internal bool Result;
    }

    private static bool IsDescendantOfLobby(Transform target)
    {
        if (target == null || widget == null) return false;
        Transform root = widget.transform;
        for (Transform cur = target; cur != null; cur = cur.parent)
            if (cur == root) return true;
        return false;
    }

    private static void BeforeBannerPrefab(WidgetInstance __instance, out BannerScopeState __state)
    {
        __state = default(BannerScopeState);
        if (!IsOpen || __instance == null || __instance.name != "PvPDungeonRunRankBanner"
            || !IsDescendantOfLobby(__instance.transform)) return;
        var pdv = UniversalInputManager.UsePhoneUI;
        if (pdv == null || !(bool)pdv) return;
        __state = new BannerScopeState {
            Active = true,
            Resolved = (bool)PdvResolved.GetValue(pdv),
            Result = (bool)PdvResult.GetValue(pdv),
        };
        PdvResolved.SetValue(pdv, true);
        PdvResult.SetValue(pdv, false);
        forcingPcBanner = true;
    }

    private static Exception AfterBannerPrefab(Exception __exception, BannerScopeState __state)
    {
        if (__state.Active)
        {
            forcingPcBanner = false;
            var pdv = UniversalInputManager.UsePhoneUI;
            if (pdv != null)
            {
                PdvResolved.SetValue(pdv, __state.Resolved);
                PdvResult.SetValue(pdv, __state.Result);
            }
        }
        return __exception;
    }

    private static void ForceSyncBannerLoad(ref bool loadSynchronously)
    {
        if (forcingPcBanner)
            loadSynchronously = true;
    }

    internal static void Show(int bestWins, int casualRating, int paidRating, Action playCallback, Action backCallback)
    {
        Dismiss();
        onPlay = playCallback;
        onBack = backCallback;
        shown = false;
        wired = false;
        phoneFitted = false;
        phoneFitRetries = 0;

        try
        {
            widget = WidgetInstance.Create(LobbyPrefab);
            if (widget == null) throw new InvalidOperationException("WidgetInstance.Create returned null for " + LobbyPrefab);
            var model = new PVPDRLobbyDataModel {
                Season = 1,
                HasSession = false,
                IsSessionActive = false,
                IsFreeUnlocked = true,
                IsPaidUnlocked = true,
                IsEarlyAccess = false,
                HighWatermark = bestWins,
                Rating = casualRating,
                PaidRating = paidRating,
                TimeRemainingString = "Season 1: Madness at the Darkmoon Faire",
            };
            widget.BindDataModel(model, true);
            log?.LogInfo("DUELS lobby spawned (bestWins=" + bestWins + ", casual=" + casualRating + ", paid=" + paidRating + ")");
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS lobby spawn failed: " + error.Message);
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
        if (wired)
        {
            if (UniversalInputManager.UsePhoneUI && !phoneFitted && phoneFitRetries < 20)
            {
                phoneFitRetries++;
                if (NativeDuelsVaultUI.FitPopupToScreen(widget.gameObject, 0.94f, 0.88f, out Rect fitted))
                {
                    phoneFitted = true;
                    log?.LogInfo("DUELS lobby phone layout rect=" + fitted.width.ToString("0") + "x" + fitted.height.ToString("0")
                        + " at (" + fitted.x.ToString("0") + "," + fitted.y.ToString("0") + ")");
                }
            }
            return;
        }
        if (!widget.IsReady || GameUtils.IsAnyTransitionActive()) return;

        try
        {
            if (!shown)
            {
                UIContext.GetRoot()?.ShowPopup(widget.gameObject);
                widget.Show();
                shown = true;
            }

            foreach (Transform t in widget.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                if (t.name == "InfoButton")
                    t.gameObject.SetActive(false);
            }

            FixFallbackText(widget.gameObject, "HeaderLabel", "GLUE_PVPDR", "Duels");
            SetText(widget.gameObject, "Expansion_Subtitle", "Wizard Duels");
            FixFallbackText(widget.gameObject, "DescriptionText", "GLUE_PVPDR_FOOTER", "Build a 15-card deck and draft treasures between matches.");

            WirePlayButton(widget.gameObject);
            WireBackButton(widget.gameObject);

            wired = true;
            log?.LogInfo("DUELS native lobby ready");
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS lobby setup failed: " + error.Message);
        }
    }

    internal static void Dismiss()
    {
        shown = false;
        wired = false;
        phoneFitted = false;
        phoneFitRetries = 0;
        onPlay = null;
        onBack = null;
        if (widget == null) return;
        try { UIContext.GetRoot()?.DismissPopup(widget.gameObject); } catch { }
        try { widget.gameObject.SetActive(false); UnityEngine.Object.Destroy(widget.gameObject); } catch { }
        widget = null;
    }

    private static void WirePlayButton(GameObject root)
    {
        Transform btn = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "Button_Play");
        if (btn == null) return;
        var playBtn = btn.GetComponentInChildren<PlayButton>(true);
        if (playBtn != null)
        {
            playBtn.Enable();
            playBtn.AddEventListener(UIEventType.RELEASE, _ => {
                if (NativeDuelsEntryUI.IsOpen) return;
                onPlay?.Invoke();
            });
            return;
        }
        foreach (var el in btn.GetComponentsInChildren<PegUIElement>(true))
        {
            if (el == null) continue;
            el.AddEventListener(UIEventType.RELEASE, _ => {
                if (NativeDuelsEntryUI.IsOpen) return;
                onPlay?.Invoke();
            });
        }
    }

    private static void WireBackButton(GameObject root)
    {
        Transform btn = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "Button_Back");
        if (btn == null) return;
        foreach (var el in btn.GetComponentsInChildren<PegUIElement>(true))
        {
            if (el == null) continue;
            el.AddEventListener(UIEventType.RELEASE, _ => {
                if (NativeDuelsEntryUI.IsOpen) return;
                var cb = onBack;
                Dismiss();
                cb?.Invoke();
            });
        }
    }

    private static void SetText(GameObject root, string objectName, string value)
    {
        if (UberTextType == null) return;
        Transform target = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == objectName);
        if (target == null) return;
        Component ut = target.GetComponent(UberTextType);
        if (ut == null) return;
        AccessTools.Property(UberTextType, "Text")?.SetValue(ut, value, null);
        AccessTools.Method(UberTextType, "UpdateNow", new[] { typeof(bool) })?.Invoke(ut, new object[] { false });
    }

    private static void FixFallbackText(GameObject root, string objectName, string locKey, string fallback)
    {
        if (UberTextType == null) return;
        Transform target = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == objectName);
        if (target == null) return;
        Component ut = target.GetComponent(UberTextType);
        if (ut == null) return;
        var prop = AccessTools.Property(UberTextType, "Text");
        string current = prop?.GetValue(ut, null) as string;
        if (!string.IsNullOrEmpty(current) && !current.StartsWith("GLUE_", StringComparison.Ordinal)) return;
        string localized = GameStrings.Get(locKey);
        string text = string.IsNullOrEmpty(localized) || localized.StartsWith("GLUE_", StringComparison.Ordinal) ? fallback : localized;
        prop?.SetValue(ut, text, null);
        AccessTools.Method(UberTextType, "UpdateNow", new[] { typeof(bool) })?.Invoke(ut, new object[] { false });
    }
}
