using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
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
    private static readonly FieldInfo WidgetTemplateField = AccessTools.Field(typeof(WidgetInstance), "m_widgetTemplate");
    private static FieldInfo assetRefGuidField;
    private static volatile string lobbyBannerGuid;

    internal static bool IsOpen => widget != null;
    internal static GameObject RootObject => widget?.gameObject;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        if (harmony == null || WidgetTemplateField == null) return;
        MethodInfo getVariant = null;
        MethodInfo getOrCreate = null;
        MethodInfo transpiler = AccessTools.Method(typeof(NativeDuelsLobbyUI), nameof(ForcePcBannerVariant));
        MethodInfo prefix = AccessTools.Method(typeof(NativeDuelsLobbyUI), nameof(BeforeBannerPrefab));
        bool attemptedVariant = false;
        bool attemptedGetOrCreate = false;
        try
        {
            getVariant = typeof(AssetLoader).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                .SingleOrDefault(m => m.Name == "GetRuntimeAssetVariant"
                    && m.GetParameters().Length == 3
                    && m.GetParameters()[0].ParameterType.FullName == "AssetReference"
                    && m.GetParameters()[1].ParameterType.FullName == "Hearthstone.AssetVariantTags+Quality"
                    && m.GetParameters()[2].ParameterType == typeof(bool));
            assetRefGuidField = getVariant != null ? AccessTools.Field(getVariant.GetParameters()[0].ParameterType, "guid") : null;
            getOrCreate = AccessTools.Method(typeof(WidgetInstance), "GetOrCreatePrefabInstance", Type.EmptyTypes);
            if (getVariant == null || assetRefGuidField == null || getOrCreate == null || transpiler == null || prefix == null)
            {
                log?.LogWarning("DUELS lobby PC banner patch skipped: required method or field not found");
                return;
            }
            attemptedVariant = true;
            harmony.Patch(getVariant, transpiler: new HarmonyMethod(transpiler));
            attemptedGetOrCreate = true;
            harmony.Patch(getOrCreate, prefix: new HarmonyMethod(prefix));
        }
        catch (Exception error)
        {
            if (attemptedGetOrCreate && getOrCreate != null && prefix != null)
            {
                try { harmony.Unpatch(getOrCreate, prefix); }
                catch (Exception unpatchError) { log?.LogWarning("DUELS lobby PC banner prefix rollback failed: " + unpatchError.Message); }
            }
            if (attemptedVariant && getVariant != null && transpiler != null)
            {
                try { harmony.Unpatch(getVariant, transpiler); }
                catch (Exception unpatchError) { log?.LogWarning("DUELS lobby PC banner transpiler rollback failed: " + unpatchError.Message); }
            }
            log?.LogWarning("DUELS lobby PC banner patch skipped: " + error.Message);
        }
    }

    private static bool IsDescendantOfLobby(Transform target)
    {
        if (target == null || widget == null) return false;
        Transform root = widget.transform;
        for (Transform cur = target; cur != null; cur = cur.parent)
            if (cur == root) return true;
        return false;
    }

    private static string ExtractAssetGuid(string assetString)
    {
        if (string.IsNullOrWhiteSpace(assetString)) return null;
        string trimmed = assetString.Trim();
        int sep = trimmed.LastIndexOf(':');
        return sep >= 0 ? trimmed.Substring(sep + 1).Trim() : trimmed;
    }

    private static void BeforeBannerPrefab(WidgetInstance __instance)
    {
        if (!IsOpen || __instance == null || __instance.name != "PvPDungeonRunRankBanner"
            || !IsDescendantOfLobby(__instance.transform)) return;
        if (!UniversalInputManager.UsePhoneUI) return;
        WeakAssetReference template = (WeakAssetReference)WidgetTemplateField.GetValue(__instance);
        string guid = ExtractAssetGuid(template.AssetString);
        if (!string.IsNullOrEmpty(guid))
            lobbyBannerGuid = guid;
    }

    private static IEnumerable<CodeInstruction> ForcePcBannerVariant(IEnumerable<CodeInstruction> instructions)
    {
        FieldInfo usePhoneField = AccessTools.Field(typeof(UniversalInputManager), "UsePhoneUI");
        MethodInfo overrideMethod = AccessTools.Method(typeof(NativeDuelsLobbyUI), nameof(UsePhoneVariantFor));
        if (usePhoneField == null || overrideMethod == null)
            throw new InvalidOperationException("Missing UsePhoneUI field or UsePhoneVariantFor method");

        var code = new List<CodeInstruction>(instructions);
        int matches = 0;
        for (int i = 0; i < code.Count - 1; i++)
        {
            if (code[i].opcode == OpCodes.Ldsfld
                && code[i].operand is FieldInfo field && field == usePhoneField
                && code[i + 1].opcode == OpCodes.Call
                && code[i + 1].operand is MethodInfo method
                && method.Name == "op_Implicit"
                && method.DeclaringType == typeof(PlatformDependentValue<bool>))
            {
                code.Insert(i + 2, new CodeInstruction(OpCodes.Ldarg_1));
                code.Insert(i + 3, new CodeInstruction(OpCodes.Call, overrideMethod));
                matches++;
                i += 3;
            }
        }
        if (matches != 1)
            throw new InvalidOperationException("Expected 1 UsePhoneUI read in AssetLoader.GetRuntimeAssetVariant, found " + matches);
        return code;
    }

    private static bool UsePhoneVariantFor(bool usePhone, object assetRef)
    {
        if (!usePhone || assetRef == null) return usePhone;
        string targetGuid = lobbyBannerGuid;
        if (string.IsNullOrEmpty(targetGuid)) return true;
        string guid = assetRefGuidField?.GetValue(assetRef) as string;
        return !string.Equals(guid, targetGuid, StringComparison.OrdinalIgnoreCase);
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
        if (widget == null)
        {
            if (lobbyBannerGuid != null) lobbyBannerGuid = null;
            return;
        }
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
        lobbyBannerGuid = null;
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
