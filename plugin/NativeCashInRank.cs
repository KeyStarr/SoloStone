using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using MiniJSON;
using UnityEngine;

// #608 Cash in rank (lean v1). Options > SoloStone Options: a plank labelled "Cash in & Reset" (NativeOptionsPanels
// builds the row and hands it to Attach), shown while this save's ladder sits above Bronze 10. It opens one native
// confirm showing the season, the current rank and the exact chest, then resets the ladder to Bronze 10 and starts the
// next season. At Bronze 10 the plank is hidden; every path fails closed: nothing throws into Options.
// Part 2 (#615): the same cash-in from the Ranked Rewards chest popup (RankedPlayDisplay's RankedRewardList) in the
// Deck Picker: a NativeButtonKit plank cloned from the menu plank, parented inside the popup so it renders on the same
// camera, centred just below the popup's bottom edge. The popup's own format (m_currentVisualsFormatType) decides which
// ladder cashes in, not the profile preference. Every hook is a fail-closed postfix: any fault destroys the plank.
internal static class NativeCashInRank
{
    private static ManualLogSource log;
    private static UIBButton button;

    internal const string OptionsObject = "SoloStoneCashInRank", OptionsLabel = "Cash in & Reset", OptionsId = "options.cash-in-rank";
    internal const string ChestObject = "SoloStoneRankedChestCashInButton", ChestId = "cashin.chest";
    private const string PopupId = "LOCAL_SOLOSTONE_CASH_IN_RANK";
    private const string ConfirmLabel = "CASH IN";
    private const string ConfirmId = "cashin.confirm", CancelId = "cashin.cancel";

    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;

    // The chest popup's plank, while the Ranked Rewards List is on screen. NativeOptionsPanels.OnScreen is
    // Options-panel specific (PanelOf only knows the two Options panels), so the chest uses the plain picker-style
    // check NativeDeckPickerGuide.Button uses.
    internal static UIBButton ChestButton => chestButton != null && chestButton.gameObject.activeInHierarchy ? chestButton : null;

    private static readonly FieldInfo RewardListWidgetField = AccessTools.Field(typeof(RankedPlayDisplay), "m_rankedRewardListWidget");
    private static readonly FieldInfo VisualsFormatField = AccessTools.Field(typeof(RankedPlayDisplay), "m_currentVisualsFormatType");
    private static readonly MethodInfo HideRewardsList = AccessTools.Method(typeof(RankedPlayDisplay), "HideRankedRewardsList");

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "OnRankedRewardListPopupWidgetReady")
                ?? throw new MissingMethodException("RankedPlayDisplay", "OnRankedRewardListPopupWidgetReady"),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterRewardListReady)));
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "UpdateRankedRewardList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "UpdateRankedRewardList"),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterRewardListUpdated)));
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "HideRankedRewardsList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "HideRankedRewardsList"),
            prefix: new HarmonyMethod(typeof(NativeCashInRank), nameof(BeforeRewardListHidden)),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterRewardListHidden)));
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "DestroyRankedRewardsList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "DestroyRankedRewardsList"),
            prefix: new HarmonyMethod(typeof(NativeCashInRank), nameof(BeforeRewardListDestroyed)));
    }

    // Cash-ins commit from the menu scenes only: the hub, or the Deck Picker / Play screen (SceneMgr.Mode.TOURNAMENT —
    // NOT the hub; the chest popup lives there). Never from GAMEPLAY, a run fight, a loading screen or any other scene.
    internal static bool ModeAllowed(SceneMgr.Mode mode) => mode == SceneMgr.Mode.HUB || mode == SceneMgr.Mode.TOURNAMENT;

    private static bool UiOpen
    {
        get { var scene = SceneMgr.Get(); return scene != null && !scene.IsTransitioning() && ModeAllowed(scene.GetMode()); }
    }

    // The panel re-checks the ladder on every layout: the plank shows only in a menu scene, outside a match, when this
    // save can cash in (a settled season above Bronze 10).
    internal static bool Wanted(LocalProfile profile, bool inMatch) => profile != null && !inMatch && profile.CanCashInRank(ActiveFormat(profile));

    internal static bool Wanted()
    {
        var profile = NativeUIProbe.RewardProfile;
        return UiOpen && profile != null && profile.CanCashInRank(ActiveFormat(profile));
    }

    // The format the chest popup shows (Classic/Wild/Standard), or null for anything else (VFT_CASUAL) — the caller
    // falls back to the profile's preferred format.
    internal static string FormatFromVisuals(VisualsFormatType type) =>
        type == VisualsFormatType.VFT_CLASSIC ? LocalProfile.ClassicFormat
        : type == VisualsFormatType.VFT_WILD ? LocalProfile.WildFormat
        : type == VisualsFormatType.VFT_STANDARD ? LocalProfile.StandardFormat : null;

    internal static string ActiveFormat(LocalProfile profile) =>
        profile.IsClassicPreferred ? LocalProfile.ClassicFormat : profile.IsWildPreferred ? LocalProfile.WildFormat : LocalProfile.StandardFormat;

    // The panel's row, built once; it stays for the session. The panel shows it while Wanted.
    internal static void Attach(UIBButton plank)
    {
        plank.SetText(LocalUiText.Get(OptionsId, OptionsLabel));
        plank.AddEventListener(UIEventType.RELEASE, _ => Confirm());
        button = plank;
    }

    // format: the explicit ladder to cash in (the chest popup passes the format it shows); null = the profile's
    // preferred format, as the Options plank has always done.
    private static void Confirm(string format = null)
    {
        try
        {
            // Cash-ins commit only from a menu scene: never from a match, a run fight or a loading screen.
            if (!UiOpen) return;
            var profile = NativeUIProbe.RewardProfile;
            if (profile == null) return;
            format ??= ActiveFormat(profile);
            // Fail closed: show the exact block reason (pending match, run fight, Bronze 10, unsettled ladder)
            // instead of letting the cash-in throw.
            string blocked = profile.CashInBlockReason(format);
            if (blocked != null)
            {
                DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                    m_id = PopupId + "_BLOCKED", m_headerText = LocalUiText.Get(OptionsId, OptionsLabel),
                    m_text = LocalUiText.Get("cashin.blocked-body", blocked),
                    m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                    m_okText = LocalUiText.Get("cashin.ok", NativeStrings.Get("GLOBAL_OKAY", "OK")), m_keyboardEscIsCancel = true
                });
                return;
            }
            int season = profile.LadderSeason(format);
            string rank = profile.LadderRank(format);
            var (chest, packType) = profile.SeasonCashInPreview(format);
            string body = "Season " + season + " — " + rank + "\n\n" + ChestText(chest, packType)
                + "\n\nYour " + format + " rank resets to Bronze 10 and Season " + (season + 1) + " starts.";
            DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = PopupId, m_headerText = LocalUiText.Get(OptionsId, OptionsLabel), m_text = LocalUiText.Get("cashin.body", body),
                m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
                m_confirmText = LocalUiText.Get(ConfirmId, ConfirmLabel),
                m_cancelText = LocalUiText.Get(CancelId, NativeStrings.Get("GLOBAL_CANCEL", "Cancel")), m_keyboardEscIsCancel = true,
                m_responseCallback = (response, data) => { if (response == AlertPopup.Response.CONFIRM) CashIn(profile, format); }
            });
        }
        catch (Exception error) { log?.LogWarning("CASH_IN confirm unavailable: " + error.Message); }
    }

    private static string ChestText(LadderRules.SeasonChest chest, string packType)
    {
        string packs = chest.Packs > 0 ? chest.Packs.ToString(CultureInfo.InvariantCulture) + " " + packType + " pack"
            + (chest.Packs == 1 ? "" : "s") : null;
        string gold = chest.Gold > 0 ? chest.Gold.ToString(CultureInfo.InvariantCulture) + " Gold" : null;
        string dust = chest.Dust > 0 ? chest.Dust.ToString(CultureInfo.InvariantCulture) + " Dust" : null;
        return string.Join("\n", new[] { packs, gold, dust }.Where(part => part != null));
    }

    private static void CashIn(LocalProfile profile, string format)
    {
        try
        {
            if (!UiOpen) return;
            var receipt = profile.CashInRank(format);
            try { NativeUIProbe.RefreshSeasonCashIn(); }
            catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
            string body = "You received " + ChestText(receipt.PackCount > 0
                ? new LadderRules.SeasonChest { Packs = receipt.PackCount, Gold = receipt.Gold, Dust = (int)receipt.Dust, Tier = receipt.RankLabel }
                : new LadderRules.SeasonChest { Gold = receipt.Gold, Dust = (int)receipt.Dust, Tier = receipt.RankLabel }, receipt.PackType)
                + "\n\nSeason " + receipt.Season + " started!";
            DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = PopupId + "_DONE", m_headerText = LocalUiText.Get(OptionsId, OptionsLabel),
                m_text = LocalUiText.Get("cashin.done-body", body),
                m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                m_okText = LocalUiText.Get("cashin.ok", NativeStrings.Get("GLOBAL_OKAY", "OK")), m_keyboardEscIsCancel = true
            });
            log?.LogInfo("CASH_IN season=" + receipt.Season + " format=" + receipt.Format + " rank=" + receipt.RankLabel
                + " gold=" + receipt.Gold + " dust=" + receipt.Dust + " packs=" + receipt.PackCount + "x" + receipt.PackType);
        }
        catch (Exception error) { log?.LogWarning("CASH_IN not saved: " + error.Message); }
    }

    // ---- the Ranked Rewards chest popup (Deck Picker, SceneMgr.Mode.TOURNAMENT) ----------------------------------------------------------------------------------------

    private static UIBButton chestButton;
    private static RankedPlayDisplay chestDisplay;

    // Harmony callbacks (fail-closed): ready/updated place or refresh the plank; hide/destroy remove it. Any fault in
    // Place destroys the plank and shows nothing — a broken cash-in button must never break the popup itself.
    private static void AfterRewardListReady(RankedPlayDisplay __instance) { chestDisplay = __instance; Place(__instance); }
    private static void AfterRewardListUpdated(RankedPlayDisplay __instance) { chestDisplay = __instance; Place(__instance); }
    // Prefix so a stale plank can never be seen for one frame next to the dismissing popup.
    private static void BeforeRewardListHidden(RankedPlayDisplay __instance) { if (chestButton != null) chestButton.gameObject.SetActive(false); }
    private static void AfterRewardListHidden(RankedPlayDisplay __instance) => DestroyChest();
    private static void BeforeRewardListDestroyed(RankedPlayDisplay __instance) => DestroyChest();

    private static void DestroyChest()
    {
        if (chestButton != null) try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
        chestButton = null; chestDisplay = null;
    }

    // The ladder the open chest popup shows: the display's own format, falling back to the profile's preference.
    private static string ChestFormat(RankedPlayDisplay display)
    {
        var profile = NativeUIProbe.RewardProfile;
        if (profile == null) return null;
        var visuals = display == null || VisualsFormatField == null
            ? default : (VisualsFormatType)VisualsFormatField.GetValue(display);
        return FormatFromVisuals(visuals) ?? ActiveFormat(profile);
    }

    // Bounds of the Ranked Rewards popup itself, excluding our own cloned plank and particle effects so repeated
    // UpdateRankedRewardList calls never measure our button into the popup rect and drift it downward.
    private static Rect PopupScreenRect(GameObject popup, Transform exclude, Camera camera, CameraOverridePass pass)
    {
        Rect rect = Rect.zero;
        bool any = false;
        foreach (Renderer renderer in popup.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled || DeckLayout.IsEffect(renderer)) continue;
            if (exclude != null && renderer.transform.IsChildOf(exclude)) continue;
            Rect one = DeckLayout.Project(renderer.bounds, camera, pass: pass);
            rect = any ? Rect.MinMaxRect(Mathf.Min(rect.xMin, one.xMin), Mathf.Min(rect.yMin, one.yMin),
                Mathf.Max(rect.xMax, one.xMax), Mathf.Max(rect.yMax, one.yMax)) : one;
            any = true;
        }
        return rect;
    }

    // Build and place (or re-place) the plank. Fails closed: any exception destroys the clone and shows nothing.
    private static void Place(RankedPlayDisplay display)
    {
        UIBButton clone = null;
        try
        {
            if (display == null) return;
            var profile = NativeUIProbe.RewardProfile;
            var widget = RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (!UiOpen || profile == null || widget == null || !widget.gameObject.activeInHierarchy) { DestroyChest(); return; }
            string format = ChestFormat(display);
            if (format == null || !profile.CanCashInRank(format)) { DestroyChest(); return; }
            Transform popup = widget.transform;
            Transform parent = NativeButtonKit.UniformParent(popup);   // same camera as the RankedRewardList, uniform scale only
            Camera camera = parent == null ? null : NativeUiTree.CameraOf(popup.gameObject);
            if (parent == null || camera == null) { DestroyChest(); return; }
            var pass = NativeUiTree.PhoneRenderPassOf(popup.gameObject);
            Rect list = PopupScreenRect(popup.gameObject, chestButton != null ? chestButton.transform : null, camera, pass);
            if (list.width <= 0 || list.height <= 0) { DestroyChest(); return; }   // bounds not ready yet: wait for UpdateRankedRewardList
            float depth = NativeUiTree.ProjectPoint(popup.position, camera, pass).z;
            if (depth <= 0) { DestroyChest(); return; }
            if (chestButton != null && chestButton.transform.parent != parent)
            {
                try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
                chestButton = null;
            }
            if (chestButton == null)
            {
                clone = NativeButtonKit.CloneTextPlank(parent);
                clone.name = ChestObject;
                clone.ClearEventListeners();
                clone.BubbleUpEvent = "";
                ProfileFormKit.SetLayer(clone.gameObject, popup.gameObject.layer);   // match the popup's layer recursively
                chestButton = clone;
            }
            chestButton.gameObject.SetActive(true);
            NativeButtonKit.FaceCamera(chestButton, camera);
            chestButton.transform.position = NativeUiTree.UnprojectPoint(new Vector3(list.center.x, list.center.y, depth), camera, pass);
            // Fail closed: a clone that is not a 3-slice plate is not a button we can vouch for.
            if (!NativeButtonKit.FitOrThrow(chestButton, LocalUiText.Get(OptionsId, OptionsLabel)).Sliced)
                throw new InvalidOperationException(ChestObject + " chest plank is not 3-sliced");
            chestButton.SetEnabled(true);
            chestButton.ClearEventListeners();
            chestButton.AddEventListener(UIEventType.RELEASE, _ => Click());
            // Centred just below the popup's bottom edge (inside its bottom margin when the viewport ends there),
            // clamped to the screen, never overlapping the popup itself.
            Rect mine = NativeButtonKit.PlankBounds(chestButton, camera, pass);
            if (mine.width <= 0 || mine.height <= 0) throw new InvalidOperationException(ChestObject + " has no on-screen bounds");
            const float gap = 12f, safe = 24f;
            float x = Mathf.Clamp(list.center.x - mine.width / 2, safe, Screen.width - safe - mine.width);
            float y = list.yMin - gap - mine.height;
            if (y < safe) y = list.yMin + gap;
            NativeUiTree.MoveOnScreen(chestButton.transform, camera, pass, mine.center,
                new Vector2(x + mine.width / 2, y + mine.height / 2));
        }
        catch (Exception error)
        {
            if (clone != null) UnityEngine.Object.Destroy(clone.gameObject);
            if (chestButton != null) try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
            chestButton = null;
            log?.LogWarning("CASH_IN chest button unavailable: " + error.Message);
        }
    }

    private static void Click()
    {
        try
        {
            RankedPlayDisplay display = chestDisplay;
            if (ChestButton == null || display == null) return;
            string format = ChestFormat(display);
            if (format == null) return;
            // Close the chest popup first (the prefix/postfix on HideRankedRewardsList destroys this plank), then open
            // the confirm for exactly the format the popup showed.
            HideRewardsList?.Invoke(display, null);
            Confirm(format);
        }
        catch (Exception error) { log?.LogWarning("CASH_IN chest click failed: " + error.Message); }
    }

#if !SOLOSTONE_RELEASE
    // Test control (state.cashInChest): the chest plank's visibility, the format it would cash in, its rect and the
    // popup's rect, so hslive can prove it sits below the list and does not overlap it.
    internal static JsonNode ChestState()
    {
        var node = new JsonNode { { "id", ChestId }, { "visible", ChestButton != null } };
        try
        {
            node["wanted"] = Wanted();
            node["screen"] = TestControlProtocol.List(new object[] { Screen.width, Screen.height });
            RankedPlayDisplay display = chestDisplay;
            if (display == null) return node;
            node["format"] = ChestFormat(display);
            var widget = RewardListWidgetField?.GetValue(display) as Component;
            if (widget == null || ChestButton == null) return node;
            var pass = NativeUiTree.PhoneRenderPassOf(widget.gameObject);
            Camera camera = NativeUiTree.CameraOf(widget.gameObject);
            if (camera == null) return node;
            Rect list = PopupScreenRect(widget.gameObject, ChestButton.transform, camera, pass);
            Rect mine = NativeButtonKit.PlankBounds(ChestButton, camera, pass);
            node["list"] = TestControlProtocol.List(new object[] { list.x, list.y, list.width, list.height });
            node["rect"] = TestControlProtocol.List(new object[] { mine.x, mine.y, mine.width, mine.height });
            node["overlapsList"] = list.height > 0 && mine.height > 0 && mine.yMin < list.yMax && mine.yMax > list.yMin;
        }
        catch (Exception error) { node["error"] = error.Message; }
        return node;
    }
#endif
}

internal static partial class NativeUIProbe
{
    // #608 cash in rank: the ladder reset to Bronze 10 and the chest paid packs/gold/dust. Re-publish the projected
    // medal (back to the bottom rank), the pack stacks and the dust balance; the hub gold reads the ledger directly.
    // Each refresh is isolated: one failure can never suppress the others. Lives here, not in NativeShopProjection,
    // so tests/shop's standalone extraction of that file stays free of native-only dependencies.
    internal static void RefreshSeasonCashIn()
    {
        NativeTestControl.AssertMainThread();
        foreach (var refresh in new Action[] { () => NativeCrafting.RefreshProfileDust(Profile), PublishBoosters, PublishMedal })
            try { refresh(); }
            catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
    }
}
