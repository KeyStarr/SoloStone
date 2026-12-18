using System;
using System.Collections;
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
// Deck Picker: a NativeButtonKit plank cloned from the menu plank, mounted into the popup's render pass so it renders
// on the same camera, fitted by the kit to a picker-sized slot in the first non-overlapping on-screen position beside
// the popup as the player sees it. The ladder that cashes in follows
// the client's best current rank this season (MedalInfoTranslator, like RankedRewardList.Initialize), not the profile
// preference. Every hook is fail-closed: any fault destroys the plank.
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
    private static readonly FieldInfo IsShowingRewardsListField = AccessTools.Field(typeof(RankedPlayDisplay), "m_isShowingRewardsList");
    private static readonly MethodInfo HideRewardsList = AccessTools.Method(typeof(RankedPlayDisplay), "HideRankedRewardsList");
    internal static readonly MethodInfo UpdateRewardList = AccessTools.Method(typeof(RankedPlayDisplay), "UpdateRankedRewardList");
    internal static readonly MethodInfo TournamentUpdateTourneyPage = AccessTools.Method(typeof(TournamentDisplay), "UpdateTourneyPage");

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        // The popup plank is placed only after the client's own show coroutine has finished: ShowPopup, Show(),
        // TriggerEvent("SHOW") and the 0.25 s settle must all have run, so the popup is registered with its PopupRoot
        // and its bounds are final before anything is measured or mounted into its render pass.
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "ShowRankedRewardList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "ShowRankedRewardList"),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterShowRewardList)));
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

    // The format the client's best current rank shows (Classic/Wild/Standard), or null for anything else — the caller
    // falls back to the profile's preferred format. A disabled mode falls back to Standard, like the mode picker does.
    internal static string FormatFromClient(PegasusShared.FormatType type, bool wildEnabled, bool classicEnabled)
    {
        switch (type)
        {
            case PegasusShared.FormatType.FT_CLASSIC: return classicEnabled ? LocalProfile.ClassicFormat : LocalProfile.StandardFormat;
            case PegasusShared.FormatType.FT_WILD: return wildEnabled ? LocalProfile.WildFormat : LocalProfile.StandardFormat;
            case PegasusShared.FormatType.FT_STANDARD: return LocalProfile.StandardFormat;
            default: return null;
        }
    }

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

    // Harmony callbacks (fail-closed): shown/updated place or refresh the plank; hide/destroy remove it. Any fault in
    // Place destroys the plank and shows nothing — a broken cash-in button must never break the popup itself.
    private static void AfterShowRewardList(RankedPlayDisplay __instance, ref IEnumerator __result)
    { if (__result != null) __result = WrapShowRewardList(__instance, __result); }
    private static IEnumerator WrapShowRewardList(RankedPlayDisplay display, IEnumerator original)
    {
        // Reopening reuses a cached RankedRewardList widget (OnMedalChanged never calls UpdateRankedRewardList),
        // so refresh it from the current medal before showing. On first open m_rankedRewardList is still null
        // and UpdateRankedRewardList is a safe no-op.
        try { UpdateRewardList?.Invoke(display, null); }
        catch (Exception error) { log?.LogWarning("CASH_IN chest list refresh failed: " + error.Message); }
        // Let the client's own show coroutine run to completion first (ShowPopup, Show, "SHOW", the settle), then
        // place; reopening reuses the cached widget through the same coroutine, so this covers every open.
        while (original.MoveNext()) yield return original.Current;
        if (IsShowingRewardsList(display)) { chestDisplay = display; Place(display); }
    }
    private static void AfterRewardListUpdated(RankedPlayDisplay __instance) { if (IsShowingRewardsList(__instance)) { chestDisplay = __instance; Place(__instance); } }
    // Prefix so a stale plank can never be seen for one frame next to the dismissing popup.
    private static void BeforeRewardListHidden(RankedPlayDisplay __instance) { if (chestButton != null) chestButton.gameObject.SetActive(false); }
    private static void AfterRewardListHidden(RankedPlayDisplay __instance) => DestroyChest();
    private static void BeforeRewardListDestroyed(RankedPlayDisplay __instance) => DestroyChest();

    private static bool IsShowingRewardsList(RankedPlayDisplay display) =>
        display != null && IsShowingRewardsListField != null && (bool)IsShowingRewardsListField.GetValue(display);

    private static void DestroyChest()
    {
        if (chestButton != null) try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
        chestButton = null; chestDisplay = null;
    }

    // The ladder the open chest popup shows: the client's best current rank this season (the same read
    // RankedRewardList.Initialize makes), falling back to the profile's preference.
    private static string ChestFormat(RankedPlayDisplay display)
    {
        var profile = NativeUIProbe.RewardProfile;
        if (profile == null) return null;
        var info = TournamentDisplay.Get()?.GetCurrentMedalInfo();
        if (info == null) return ActiveFormat(profile);
        var best = new MedalInfoTranslator(info).GetBestCurrentRankFormatType(true);
        return FormatFromClient(best, LocalDecks.WildEnabled, LocalDecks.ClassicStarters.Count != 0) ?? ActiveFormat(profile);
    }

    // Bounds of the Ranked Rewards popup as the player sees it: every drawn part of the popup widget except our own cloned
    // plank and particle effects, so repeated UpdateRankedRewardList calls never measure our button into the popup rect and
    // drift it downward. The reward rows scroll inside the tray and are masked by it, but their renderers run on far past the
    // frame (live at 2560x1440: a 5428 px column under a popup about 1100 px tall), which left no free slot anywhere, so a row
    // under the Scroller is left out; should nothing else be drawn, the full union stands in.
    private static Rect PopupVisibleRect(GameObject popup, Transform exclude, Camera camera, CameraOverridePass pass)
    {
        Rect frame = Rect.zero, every = Rect.zero;
        bool anyFrame = false, any = false;
        foreach (Renderer renderer in popup.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled || DeckLayout.IsEffect(renderer)) continue;
            if (exclude != null && renderer.transform.IsChildOf(exclude)) continue;
            Rect one = DeckLayout.Project(renderer.bounds, camera, pass: pass);
            every = any ? Union(every, one) : one;
            any = true;
            if (Scrolled(renderer.transform, popup.transform)) continue;
            frame = anyFrame ? Union(frame, one) : one;
            anyFrame = true;
        }
        return anyFrame ? frame : every;
    }
    private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
        Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
    // Whether a transform sits under the popup's scrolling content (the tray's Scroller node); the popup itself never does.
    private static bool Scrolled(Transform node, Transform popup)
    {
        for (Transform at = node; at != null && at != popup; at = at.parent)
            if (at.name == "Scroller") return true;
        return false;
    }

    // The plank's slot in screen pixels: the picker's own planks (Back, My Collection) are 239 wide at 720p and grow with
    // the screen, so the chest plank is that plate on every screen; a screen narrower than 4:3 scales it down by width
    // instead. Pure, so it is unit-tested in native-bindings-logic.
    internal static Vector2 ChestPlankSlot(Vector2 screen)
    {
        float scale = screen.y / 720f;
        if (screen.x / 1280f < scale) scale = screen.x / 1280f;
        return new Vector2(239f * scale, 50f * scale);
    }

    // A non-overlapping on-screen slot for the plank next to the popup's list rect: centred below, then above, then
    // right, then left, the cross axis clamped inside the safe area. Returns false when nothing fits — the plank is
    // suppressed rather than ever drawn over the list. Pure, so the layout is unit-tested in native-bindings-logic.
    internal static bool TryPlaceChestPlank(Rect list, Vector2 size, Vector2 screen, out Vector2 center, float gap = 12f, float safe = 24f)
    {
        center = default;
        if (size.x <= 0 || size.y <= 0 || size.x > screen.x - 2 * safe || size.y > screen.y - 2 * safe) return false;
        float halfWidth = size.x / 2, halfHeight = size.y / 2;
        Vector2[] candidates = {
            new(list.center.x, list.yMin - gap - halfHeight),
            new(list.center.x, list.yMax + gap + halfHeight),
            new(list.xMax + gap + halfWidth, list.center.y),
            new(list.xMin - gap - halfWidth, list.center.y),
        };
        const float eps = 0.01f;
        foreach (Vector2 candidate in candidates)
        {
            float x = Mathf.Clamp(candidate.x, safe + halfWidth, screen.x - safe - halfWidth);
            float y = Mathf.Clamp(candidate.y, safe + halfHeight, screen.y - safe - halfHeight);
            Rect rect = Rect.MinMaxRect(x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight);
            if (rect.xMin >= safe - eps && rect.xMax <= screen.x - safe + eps
                && rect.yMin >= safe - eps && rect.yMax <= screen.y - safe + eps
                && !Overlaps(rect, list))
            {
                center = new Vector2(x, y);
                return true;
            }
        }
        return false;
    }

    internal static bool Overlaps(Rect a, Rect b) =>
        !(a.xMax <= b.xMin || a.xMin >= b.xMax || a.yMax <= b.yMin || a.yMin >= b.yMax);

    // Build and place (or re-place) the plank. Fails closed: any exception destroys the clone and shows nothing.
    private static void Place(RankedPlayDisplay display)
    {
        UIBButton clone = null;
        try
        {
            if (display == null) return;
            if (!IsShowingRewardsList(display)) { DestroyChest(); return; }
            var profile = NativeUIProbe.RewardProfile;
            var widget = RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (!UiOpen || profile == null || widget == null || !widget.gameObject.activeInHierarchy) { DestroyChest(); return; }
            string format = ChestFormat(display);
            if (format == null || !profile.CanCashInRank(format)) { DestroyChest(); return; }
            Transform popup = widget.transform;
            // ShowPopup must have registered the popup with its root before we mount anything into its render pass.
            if (popup.GetComponentInParent<PopupRoot>() == null) { DestroyChest(); return; }
            Transform parent = NativeButtonKit.UniformParent(popup);   // same camera as the RankedRewardList, uniform scale only
            Camera camera = parent == null ? null : NativeUiTree.CameraOf(popup.gameObject);
            if (parent == null || camera == null) { DestroyChest(); return; }
            var pass = NativeUiTree.PhoneRenderPassOf(popup.gameObject);
            Rect list = PopupVisibleRect(popup.gameObject, chestButton != null ? chestButton.transform : null, camera, pass);
            if (list.width <= 0 || list.height <= 0) { DestroyChest(); return; }   // bounds not ready yet: wait for UpdateRankedRewardList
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
                // Mount into the popup's render pass (and match its layer recursively), so PopupRoot.ApplyPopupRendering
                // draws the clone on both desktop and Phone.
                NativeUiTree.MountInRenderPass(clone.gameObject, widget);
                chestButton = clone;
            }
            chestButton.gameObject.SetActive(true);
            // Fail closed: a clone that is not a 3-slice plate is not a button we can vouch for.
            if (!NativeButtonKit.FitOrThrow(chestButton, LocalUiText.Get(OptionsId, OptionsLabel)).Sliced)
                throw new InvalidOperationException(ChestObject + " chest plank is not 3-sliced");
            chestButton.SetEnabled(true);
            chestButton.ClearEventListeners();
            chestButton.AddEventListener(UIEventType.RELEASE, _ => Click());
            Vector2 screen = new Vector2(Screen.width, Screen.height), slot = ChestPlankSlot(screen);
            // A non-overlapping slot beside the popup, or nothing at all: never draw the plank over it.
            if (!TryPlaceChestPlank(list, slot, screen, out Vector2 target)) { DestroyChest(); return; }
            // The popup's parent chain is uniform but far smaller than the menu the plank was cloned from (live: 0.2 lossy
            // scale under a camera that draws about 10 px per unit, so a template-sized clone was 2 px wide). The kit fits
            // the plank to the slot by uniform scaling at the popup's depth, through the popup's render pass, on desktop
            // and Phone alike; a plank it cannot fit inside the slot is not shown.
            if (!NativeButtonKit.PlacePhonePlank(chestButton, camera, popup,
                new DeckRect(target.x - slot.x / 2, target.y - slot.y / 2, slot.x, slot.y), LocalUiText.Get(OptionsId, OptionsLabel)))
            { DestroyChest(); return; }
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
            var widget = display == null ? null : RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (ChestButton == null || display == null || widget == null) return;
            string format = ChestFormat(display);
            if (format == null) return;
            DestroyChest();
            // Close the chest popup through its own hide transition (which fires HideRankedRewardsList), wait for it
            // to settle, then open the confirm for exactly the format the popup showed.
            display.StartCoroutine(HideAndConfirm(display, widget, format));
        }
        catch (Exception error) { log?.LogWarning("CASH_IN chest click failed: " + error.Message); }
    }

    private static IEnumerator HideAndConfirm(RankedPlayDisplay display, WidgetInstance widget, string format)
    {
        try { widget.TriggerEvent("HIDE"); }
        catch (Exception error) { log?.LogWarning("CASH_IN chest hide failed: " + error.Message); }
        float waited = 0f;
        while (waited < 0.6f && display != null
            && (IsShowingRewardsList(display) || (widget != null && widget.IsChangingStates)))
        {
            yield return null;
            waited += Time.unscaledDeltaTime;
        }
        try
        {
            if (display != null && IsShowingRewardsList(display))
            {
                widget?.Hide();
                HideRewardsList?.Invoke(display, null);
            }
        }
        catch (Exception error) { log?.LogWarning("CASH_IN chest hide failed: " + error.Message); }
        Confirm(format);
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
            Rect list = PopupVisibleRect(widget.gameObject, ChestButton.transform, camera, pass);
            Rect mine = NativeButtonKit.PlankBounds(ChestButton, camera, pass);
            node["list"] = TestControlProtocol.List(new object[] { list.x, list.y, list.width, list.height });
            node["rect"] = TestControlProtocol.List(new object[] { mine.x, mine.y, mine.width, mine.height });
            node["overlapsList"] = list.height > 0 && mine.height > 0 && Overlaps(mine, list);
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
        foreach (var refresh in new Action[] { () => NativeCrafting.RefreshProfileDust(Profile), PublishBoosters, PublishMedal,
            // A cash-in clears any queued rematch offer (the ladder it was matched against is gone), and the open
            // TournamentDisplay must re-read its medal so the Deck Picker's chest and any cached reward list update now.
            LocalLadder.ForgetRematchOffer,
            () => {
                var tournament = TournamentDisplay.Get();
                if (tournament != null) NativeCashInRank.TournamentUpdateTourneyPage?.Invoke(tournament, null);
                var ranked = UnityEngine.Object.FindObjectOfType<RankedPlayDisplay>();
                if (ranked != null) NativeCashInRank.UpdateRewardList?.Invoke(ranked, null);
            } })
            try { refresh(); }
            catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
    }
}
