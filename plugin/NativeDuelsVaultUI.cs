using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.DataModels;
using Hearthstone.UI;
using UnityEngine;

// Mounts the client's own Duels Vault Door (PVPDRVaultDoor) and 3-heart Lives counter (PvPDungeonRun_Lives) onto
// AdventureDungeonCrawlPlayMat between matches, bound to PVPDRLobbyDataModel (Wins / Losses).
internal static class NativeDuelsVaultUI
{
    private const string VaultPrefab = "PVPDRVaultDoor.prefab:6d33d31c50810d84eaec3db6956295df";
    private const string LivesPrefab = "PvPDungeonRun_Lives.prefab:ca285cbf234cb574bb87bee65f3a74ce";
    private const string VaultFreeRoot = "PVPDR_Vault_Root_free";
    private const string VaultPaidRoot = "PVPDR_Vault_Root_paid";
    private const string VaultEntranceEvent = "fade_in";
    private static readonly Type FsmType = GameTypes.ByName("PlayMakerFSM");
    private static readonly Type AnimatorType = GameTypes.ByName("UnityEngine.Animator");

    private static ManualLogSource log;
    private static bool shown;
    private static bool laidOut;
    private static string lastWaitReason;
    private static AdventureDungeonCrawlPlayMat activeMat;
    private static GameObject activePane;
    private static GameObject activePlayButton;
    private static long activeSeed;
    private static int activeWins;
    private static int activeLosses;
    private static bool activeHeroic;
    private static RunStatus activeStatus;
    private static bool activeHasOffer;
    private static bool retireButtonHiddenForPopup;
    private static bool phoneRetireReady;
    private static int phoneRetireRetries;
    private static Camera lastVaultCam;
    private static Bounds lastVaultBounds;
    private static Vector2 lastVaultDelta;
    private static int lastScreenWidth;
    private static int lastScreenHeight;
    private static WidgetInstance vaultWidget;
    private static WidgetInstance livesWidget;
    private static GameObject livesLabelObject;
    private static UIBButton phoneRetireButton;
    private static PVPDRLobbyDataModel lobbyModel;
    private static readonly List<GameObject> hiddenDungeonObjects = new List<GameObject>();

    internal static UIBButton RetireButtonForTest => phoneRetireButton;

    internal static void SetRetireButtonVisible(bool visible)
    {
        retireButtonHiddenForPopup = !visible;
        if (phoneRetireButton != null)
            phoneRetireButton.gameObject.SetActive(visible && CanShowPhoneRetire());
    }

    internal static void Initialize(ManualLogSource logger) => log = logger;

    internal static void Clear()
    {
        shown = false;
        laidOut = false;
        lastWaitReason = null;
        activeMat = null;
        activePane = null;
        activePlayButton = null;
        activeStatus = RunStatus.Active;
        activeHasOffer = false;
        retireButtonHiddenForPopup = false;
        phoneRetireReady = false;
        phoneRetireRetries = 0;
        lastVaultCam = null;
        lastVaultBounds = default(Bounds);
        lastVaultDelta = Vector2.zero;
        lastScreenWidth = 0;
        lastScreenHeight = 0;
        lobbyModel = null;
        hiddenDungeonObjects.Clear();
        DestroyWidget(ref vaultWidget);
        DestroyWidget(ref livesWidget);
        if (livesLabelObject != null)
        {
            UnityEngine.Object.Destroy(livesLabelObject);
            livesLabelObject = null;
        }
        if (phoneRetireButton != null)
        {
            UnityEngine.Object.Destroy(phoneRetireButton.gameObject);
            phoneRetireButton = null;
        }
    }

    internal static void Update(RunState run)
    {
        bool shouldShow = NativeDuelsMode.IsDuelsAdventureActive
            && !NativeDuelsMode.IsOpening
            && run != null
            && ((run.Status == RunStatus.Active && run.Offer == null)
                || (run.Status != RunStatus.Active && !run.RunEndSeen))
            && SceneMgr.IsInitialized()
            && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE
            && !SceneMgr.Get().IsTransitionNowOrPending();

        if (!shouldShow)
        {
            if (shown) Clear();
            return;
        }

        AdventureDungeonCrawlDisplay display = AdventureDungeonCrawlDisplay.Get();
        if (display == null)
        {
            if (shown) Clear();
            return;
        }

        var mat = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat")?.GetValue(display) as AdventureDungeonCrawlPlayMat;
        bool hasOffer = run.Offer != null;
        bool resized = lastScreenWidth > 0 && lastScreenHeight > 0
            && (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight);
        if (shown && (resized || mat != activeMat || run.Seed != activeSeed || run.BossesDefeated != activeWins
            || run.Losses != activeLosses || run.Heroic != activeHeroic || run.Status != activeStatus || hasOffer != activeHasOffer))
            Clear();

        if (!shown)
            TryMount(mat, run);

        if (shown)
        {
            TryLayout();
            if (laidOut && !phoneRetireReady && phoneRetireRetries < 10 && lastVaultCam != null)
            {
                phoneRetireRetries++;
                float k = Screen.height / 1080f;
                float xOff = (Screen.width - 1920f * k) * 0.5f;
                Func<float, float, Vector2> at = (x, y) => new Vector2(xOff + x * k, Screen.height - y * k);
                phoneRetireReady = EnsurePhoneRetireButton(lastVaultCam, at, lastVaultDelta, lastVaultBounds);
            }
            SyncPhoneRetireVisibility();
        }
    }

    private static void TryMount(AdventureDungeonCrawlPlayMat mat, RunState run)
    {
        if (mat == null || GameUtils.IsAnyTransitionActive()) return;
        object transitionComplete = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_subsceneTransitionComplete")?.GetValue(mat);
        if (transitionComplete is bool done && !done) return;
        var pane = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_nextBossPane")?.GetValue(mat) as GameObject;
        if (pane == null || !pane.activeInHierarchy) return;

        activeMat = mat;
        activePane = pane;
        activeSeed = run.Seed;
        activeWins = run.BossesDefeated;
        activeLosses = run.Losses;
        activeHeroic = run.Heroic;
        activeStatus = run.Status;
        activeHasOffer = run.Offer != null;
        shown = true;
        laidOut = false;

        try
        {
            var playBtn = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_playButton")?.GetValue(mat) as PlayButton;
            activePlayButton = playBtn?.gameObject;

            CollectHiddenDungeonObjects(mat);
            HideDungeonBoss();

            lobbyModel = new PVPDRLobbyDataModel {
                HasSession = true,
                IsSessionActive = true,
                IsPaidEntry = run.Heroic,
                IsPaidUnlocked = run.Heroic,
                IsFreeUnlocked = !run.Heroic,
                Wins = run.BossesDefeated,
                Losses = run.Losses,
            };

            vaultWidget = Spawn(VaultPrefab, pane, lobbyModel, run.Heroic ? "ANIMATE_PAID" : "ANIMATE_FREE");
            livesWidget = Spawn(LivesPrefab, pane, lobbyModel, null);
            log?.LogInfo("DUELS vault UI mounted: heroic=" + run.Heroic + " wins=" + run.BossesDefeated + " losses=" + run.Losses);
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS vault UI mount failed: " + error.Message);
            Clear();
        }
    }

    private static void LogWait(string reason)
    {
        if (lastWaitReason == reason) return;
        lastWaitReason = reason;
        log?.LogInfo("DUELS vault UI wait: " + reason);
    }

    private static void TryLayout()
    {
        if (!shown) return;
        HideDungeonBoss();
        if (laidOut || vaultWidget == null || livesWidget == null || activePane == null) return;
        if (!activePane.activeInHierarchy) { LogWait("paneInactive"); return; }
        if (!vaultWidget.IsReady || !livesWidget.IsReady)
        {
            LogWait("notReady vault=" + vaultWidget.IsReady + "/" + vaultWidget.IsInitialized + " lives=" + livesWidget.IsReady + "/" + livesWidget.IsInitialized);
            return;
        }
        if (GameUtils.IsAnyTransitionActive()) { LogWait("transitionActive"); return; }

        object transitionComplete = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_subsceneTransitionComplete")?.GetValue(activeMat);
        if (transitionComplete is bool done && !done) { LogWait("subsceneTransition"); return; }

        string rootName = activeHeroic ? VaultPaidRoot : VaultFreeRoot;
        Component entrance = FsmType == null ? null
            : vaultWidget.GetComponentsInChildren(FsmType, false).FirstOrDefault(fsm => fsm != null && fsm.name == rootName);
        Component animator = entrance == null || AnimatorType == null ? null : entrance.GetComponent(AnimatorType);
        if (animator != null)
        {
            object fsmObj = AccessTools.Property(FsmType, "Fsm")?.GetValue(entrance, null);
            bool fsmStarted = fsmObj != null && (bool)(AccessTools.Property(fsmObj.GetType(), "Started")?.GetValue(fsmObj, null) ?? false);
            bool animInit = (bool)(AccessTools.Property(AnimatorType, "isInitialized")?.GetValue(animator, null) ?? false);
            if (!fsmStarted || !animInit) { LogWait("fsm=" + fsmStarted + " anim=" + animInit); return; }
        }

        try
        {
            SetLayerRecursive(vaultWidget.gameObject, activePane.layer);
            SetLayerRecursive(livesWidget.gameObject, activePane.layer);

            Camera cam = PlayMatCamera(vaultWidget.gameObject);
            if (cam == null) { LogWait("noCamera"); return; }

            vaultWidget.transform.localRotation = Quaternion.identity;
            livesWidget.transform.localRotation = Quaternion.identity;
            vaultWidget.transform.Rotate(cam.transform.forward, 180f, Space.World);
            livesWidget.transform.Rotate(cam.transform.forward, 180f, Space.World);

            bool phone = UniversalInputManager.UsePhoneUI;
            float k = Screen.height / 1080f;
            float xOff = (Screen.width - 1920f * k) * 0.5f;
            Func<float, float, Vector2> at = (x, y) => new Vector2(xOff + x * k, Screen.height - y * k);

            Vector2 delta = Vector2.zero;
            if (!phone && activePlayButton != null)
            {
                Rect playRect = ScreenRect(cam, VisibleBounds(activePlayButton));
                Vector2 expected = at(1130f, 825f);
                Vector2 d = playRect.center - expected;
                if (playRect.width > 1f && d.magnitude < Screen.height * 0.1f) delta = d;
            }

            var vaultFace = entrance == null ? null : entrance.GetComponent<MeshRenderer>();
            Bounds vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
            Rect vault0 = ScreenRect(cam, vb);
            Bounds lb = VisibleBounds(livesWidget.gameObject);
            Rect lives0 = ScreenRect(cam, lb);
            if (vault0.height <= 1f || lives0.height <= 1f)
            {
                LogWait("boundsEmpty vaultH=" + vault0.height.ToString("0.0") + " livesH=" + lives0.height.ToString("0.0") + " cam=" + cam.name);
                return;
            }

            float targetVaultHeight = (phone ? 560f : 430f) * k;
            float targetLivesHeight = (phone ? 118f : 89f) * k;
            vaultWidget.transform.localScale *= targetVaultHeight / vault0.height;
            livesWidget.transform.localScale *= targetLivesHeight / lives0.height;

            Vector2 vaultCenter = phone ? at(955f, 438f) : at(790f, 342f) + delta;
            Vector2 livesCenter = phone ? at(960f, 782f) : at(795f, 603f) + delta;
            Vector2 labelCenter = phone ? at(832f, 787f) : at(677f, 608f) + delta;

            vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
            MoveTo(cam, vaultWidget.transform, vb.center, vaultCenter);
            vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
            if (phone && activePlayButton != null)
            {
                Rect playRect = ScreenRect(cam, VisibleBounds(activePlayButton));
                Rect scaledVault = ScreenRect(cam, vb);
                float rightLimit = playRect.xMin - 8f * k;
                if (playRect.width > 1f && scaledVault.width > 1f && scaledVault.xMax > rightLimit)
                {
                    float leftLimit = 24f * k;
                    float availHalfW = rightLimit - vaultCenter.x;
                    float maxSpan = rightLimit - leftLimit;
                    float targetCenterX = vaultCenter.x;
                    float shrink = 1f;
                    if (availHalfW > 1f)
                        shrink = Mathf.Clamp(availHalfW / (scaledVault.width * 0.5f), 0.45f, 1f);
                    if (scaledVault.width * shrink > maxSpan && maxSpan > 1f)
                        shrink = Mathf.Clamp(maxSpan / scaledVault.width, 0.35f, shrink);
                    if (shrink < 0.999f)
                        vaultWidget.transform.localScale *= shrink;
                    vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
                    Rect afterScale = ScreenRect(cam, vb);
                    if (targetCenterX + afterScale.width * 0.5f > rightLimit)
                        targetCenterX = Mathf.Max(leftLimit + afterScale.width * 0.5f, rightLimit - afterScale.width * 0.5f);
                    MoveTo(cam, vaultWidget.transform, vb.center, new Vector2(targetCenterX, vaultCenter.y));
                    vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
                }
            }

            lb = VisibleBounds(livesWidget.gameObject);
            MoveTo(cam, livesWidget.transform, lb.center, livesCenter);

            lb = VisibleBounds(livesWidget.gameObject);
            ShowLivesLabel(cam, lb.center - cam.transform.forward * 0.5f, labelCenter, phone ? 0.92f : 1f);

            vaultWidget.Show();
            livesWidget.Show();
            if (entrance != null && animator != null)
            {
                AccessTools.Method(FsmType, "SendEvent", new[] { typeof(string) })?.Invoke(entrance, new object[] { VaultEntranceEvent });
                AccessTools.Method(AnimatorType, "Update", new[] { typeof(float) })?.Invoke(animator, new object[] { 0f });
            }
            lastVaultCam = cam;
            lastVaultBounds = vb;
            lastVaultDelta = delta;
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            phoneRetireReady = EnsurePhoneRetireButton(cam, at, delta, vb);
            laidOut = true;
            log?.LogInfo("DUELS vault UI laid out (wins=" + activeWins + ", losses=" + activeLosses + ")");
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS vault UI layout failed: " + error.Message);
        }
    }

    private static bool DeckTrayShown()
    {
        var display = AdventureDungeonCrawlDisplay.Get();
        var deckTray = display?.m_dungeonCrawlDeckTray;
        if (deckTray == null || !deckTray.gameObject.activeInHierarchy) return false;
        var sliding = deckTray.GetComponent<SlidingTray>();
        return sliding == null || sliding.IsShown() || sliding.TraySliderIsAnimating();
    }

    internal static bool CloseDeckTrayIfOpen()
    {
        var display = AdventureDungeonCrawlDisplay.Get();
        var sliding = display?.m_dungeonCrawlDeckTray?.GetComponent<SlidingTray>();
        if (sliding == null || !sliding.IsShown() || sliding.TraySliderIsAnimating()) return false;
        sliding.ToggleTraySlider(show: false);
        return true;
    }

    private static bool CanShowPhoneRetire() =>
        UniversalInputManager.UsePhoneUI
        && shown
        && laidOut
        && activeStatus == RunStatus.Active
        && !activeHasOffer
        && !retireButtonHiddenForPopup
        && !DeckTrayShown()
        && DialogManager.Get()?.ShowingDialog() != true;

    private static void SyncPhoneRetireVisibility()
    {
        if (phoneRetireButton == null) return;
        bool want = CanShowPhoneRetire();
        if (phoneRetireButton.gameObject.activeSelf != want)
            phoneRetireButton.gameObject.SetActive(want);
    }

    private static bool EnsurePhoneRetireButton(Camera cam, Func<float, float, Vector2> at, Vector2 delta, Bounds vaultBounds)
    {
        if (!UniversalInputManager.UsePhoneUI || activeStatus != RunStatus.Active || activeHasOffer) return true;
        if (phoneRetireButton != null) return true;
        if (activePane == null) return false;
        UIBButton clone = null;
        try
        {
            Transform parent = NativeButtonKit.UniformParent(activePane.transform) ?? activePane.transform;
            clone = NativeButtonKit.CloneTextPlank(parent);
            clone.name = "SoloStoneDuelsRetireButton";
            clone.ClearEventListeners();
            clone.BubbleUpEvent = "";
            SetLayerRecursive(clone.gameObject, activePane.layer);
            clone.gameObject.SetActive(true);
            string label = NativeStrings.Get("GLUE_ADVENTURE_DUNGEON_CRAWL_RETIRE_BUTTON", "Retire");
            Camera buttonCam = NativeUiTree.CameraOf(clone.gameObject) ?? cam;
            NativeButtonKit.FitPhonePlank(clone, buttonCam, label);
            clone.transform.position = vaultBounds.center - buttonCam.transform.forward * 1.5f;

            float k = Screen.height / 1080f;
            float targetHeight = 76f * k;
            Rect initial = ScreenRect(buttonCam, VisibleBounds(clone.gameObject));
            if (initial.height <= 0.01f)
            {
                UnityEngine.Object.Destroy(clone.gameObject);
                log?.LogWarning("DUELS phone retire button bounds empty; will retry");
                return false;
            }
            float scale = Mathf.Clamp(targetHeight / initial.height, 0.05f, 100f);
            clone.transform.localScale *= scale;

            Rect vaultRect = ScreenRect(cam, vaultBounds);
            Rect playRect = activePlayButton != null ? ScreenRect(cam, VisibleBounds(activePlayButton)) : Rect.zero;
            float margin = 8f * k;
            bool hasVault = vaultRect.width > 1f && vaultRect.height > 1f;
            bool hasPlay = playRect.width > 1f && playRect.height > 1f;

            bool TryFindSpot(out Vector2 chosen)
            {
                Rect btnRect = ScreenRect(buttonCam, VisibleBounds(clone.gameObject));
                float halfW = btnRect.width * 0.5f;
                float halfH = btnRect.height * 0.5f;
                Rect CandidateRect(Vector2 center) => new Rect(center.x - halfW, center.y - halfH, btnRect.width, btnRect.height);
                bool InViewport(Rect r) => r.xMin >= margin && r.xMax <= Screen.width - margin
                    && r.yMin >= margin && r.yMax <= Screen.height - margin;
                Vector2 ClampToViewport(Vector2 center) => new Vector2(
                    Mathf.Clamp(center.x, margin + halfW, Mathf.Max(margin + halfW, Screen.width - margin - halfW)),
                    Mathf.Clamp(center.y, margin + halfH, Mathf.Max(margin + halfH, Screen.height - margin - halfH)));

                // Anchor horizontally over the Play wheel and flush with the Vault's top edge.
                Vector2 fallbackPos = at(1545f, 215f) + delta;
                Vector2 preferred = new Vector2(
                    hasPlay ? playRect.center.x : fallbackPos.x,
                    hasVault ? vaultRect.yMax - vaultRect.height * 0.04f - halfH : fallbackPos.y);
                float minX = hasVault ? vaultRect.xMax + 18f * k + halfW : preferred.x;
                float maxX = Screen.width - 28f * k - halfW;
                if (minX <= maxX) preferred.x = Mathf.Clamp(preferred.x, minX, maxX);
                float minY = hasPlay ? playRect.yMax + 24f * k + halfH : margin + halfH;
                float maxY = Screen.height - 135f * k - halfH;
                if (minY <= maxY) preferred.y = Mathf.Clamp(preferred.y, minY, maxY);

                Vector2[] candidates = {
                    preferred,
                    new Vector2(hasVault ? vaultRect.xMin - 24f * k - halfW : preferred.x,
                        hasVault ? vaultRect.center.y : preferred.y),
                    new Vector2(Screen.width - 52f * k - halfW, Screen.height - 96f * k - halfH),
                    new Vector2(52f * k + halfW, 120f * k + halfH),
                };
                foreach (Vector2 raw in candidates)
                {
                    Rect r = CandidateRect(raw);
                    if (InViewport(r) && (!hasVault || !r.Overlaps(vaultRect)) && (!hasPlay || !r.Overlaps(playRect)))
                    {
                        chosen = raw;
                        return true;
                    }
                }
                foreach (Vector2 raw in candidates)
                {
                    Vector2 clamped = ClampToViewport(raw);
                    Rect r = CandidateRect(clamped);
                    if (InViewport(r) && (!hasVault || !r.Overlaps(vaultRect)) && (!hasPlay || !r.Overlaps(playRect)))
                    {
                        chosen = clamped;
                        return true;
                    }
                }
                chosen = Vector2.zero;
                return false;
            }

            if (!TryFindSpot(out Vector2 desired))
            {
                clone.transform.localScale *= 0.78f;
                if (!TryFindSpot(out desired))
                {
                    UnityEngine.Object.Destroy(clone.gameObject);
                    log?.LogWarning("DUELS phone retire button has no non-overlapping viewport spot; will retry");
                    return false;
                }
            }

            Bounds positioned = VisibleBounds(clone.gameObject);
            MoveTo(buttonCam, clone.transform, positioned.center, desired);
            Rect finalRect = ScreenRect(buttonCam, VisibleBounds(clone.gameObject));
            bool finalOverlapsVault = hasVault && finalRect.Overlaps(vaultRect);
            bool finalOverlapsPlay = hasPlay && finalRect.Overlaps(playRect);
            if (finalRect.width <= 1f || finalRect.height <= 1f
                || finalRect.xMin < 0f || finalRect.xMax > Screen.width
                || finalRect.yMin < 0f || finalRect.yMax > Screen.height
                || finalOverlapsVault || finalOverlapsPlay)
            {
                UnityEngine.Object.Destroy(clone.gameObject);
                log?.LogWarning("DUELS phone retire button final bounds invalid (" + finalRect.x.ToString("0") + ","
                    + finalRect.y.ToString("0") + "," + finalRect.width.ToString("0") + "x" + finalRect.height.ToString("0")
                    + " vaultOverlap=" + finalOverlapsVault + " playOverlap=" + finalOverlapsPlay + "); will retry");
                return false;
            }
            clone.SetEnabled(true);
            clone.AddEventListener(UIEventType.RELEASE, _ => NativeDuelsMode.RequestRetire());
            clone.gameObject.SetActive(false);
            phoneRetireButton = clone;
            log?.LogInfo("DUELS phone retire button created label=" + label + " rect=" + finalRect.x.ToString("0") + ","
                + finalRect.y.ToString("0") + "," + finalRect.width.ToString("0") + "x" + finalRect.height.ToString("0"));
            return true;
        }
        catch (Exception error)
        {
            if (clone != null) UnityEngine.Object.Destroy(clone.gameObject);
            log?.LogWarning("DUELS phone retire button failed: " + error.Message);
            return false;
        }
    }

    private static readonly Type UberTextType = GameTypes.ByName("UberText");

    private static void ShowLivesLabel(Camera cam, Vector3 referenceWorld, Vector2 screenPos, float scaleMultiplier = 1f)
    {
        if (livesLabelObject != null || activePane == null || UberTextType == null) return;
        Component template = activeMat.GetComponentsInChildren(UberTextType, false)
            .FirstOrDefault(t => t != null && t.gameObject.activeInHierarchy && t.transform.childCount == 0);
        if (template == null) return;

        livesLabelObject = UnityEngine.Object.Instantiate(template.gameObject, activePane.transform, false);
        livesLabelObject.name = "DuelsLivesLabel";
        SetLayerRecursive(livesLabelObject, activePane.layer);
        livesLabelObject.transform.rotation = template.transform.rotation;
        livesLabelObject.transform.position = referenceWorld;
        if (Mathf.Abs(scaleMultiplier - 1f) > 0.001f)
            livesLabelObject.transform.localScale *= scaleMultiplier;
        livesLabelObject.SetActive(true);
        try
        {
            Component label = livesLabelObject.GetComponent(UberTextType);
            if (label == null) throw new InvalidOperationException("Cloned UberText missing");
            AccessTools.Property(UberTextType, "TextColor")?.SetValue(label, new Color(1f, 0.78f, 0.1f), null);
            AccessTools.Property(UberTextType, "Outline")?.SetValue(label, true, null);
            AccessTools.Property(UberTextType, "OutlineSize")?.SetValue(label, 3f, null);
            string text = GameStrings.Get("GLUE_PVPDR_LABEL_VAULT_LIVES");
            AccessTools.Property(UberTextType, "Text")?.SetValue(label,
                string.IsNullOrEmpty(text) || text == "GLUE_PVPDR_LABEL_VAULT_LIVES" ? "Lives" : text, null);
            AccessTools.Method(UberTextType, "UpdateNow", new[] { typeof(bool) })?.Invoke(label, new object[] { false });
            MoveTo(cam, livesLabelObject.transform, livesLabelObject.transform.position, screenPos);
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS lives label failed: " + error.Message);
            UnityEngine.Object.Destroy(livesLabelObject);
            livesLabelObject = null;
        }
    }

    private static void CollectHiddenDungeonObjects(AdventureDungeonCrawlPlayMat mat)
    {
        hiddenDungeonObjects.Clear();
        if (activePane != null)
        {
            foreach (Transform child in activePane.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || child.gameObject == activePane) continue;
                string n = child.name;
                if (n.IndexOf("Banner", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Ribbon", StringComparison.OrdinalIgnoreCase) >= 0)
                    hiddenDungeonObjects.Add(child.gameObject);
            }
        }
        if (UberTextType == null) return;
        var textProp = AccessTools.Property(UberTextType, "Text");
        foreach (Component t in mat.GetComponentsInChildren(UberTextType, true))
        {
            string val = t == null ? null : textProp?.GetValue(t, null) as string;
            if (string.IsNullOrEmpty(val)) continue;
            if (val.IndexOf("Challenge", StringComparison.OrdinalIgnoreCase) >= 0 || val.Contains("/8"))
                hiddenDungeonObjects.Add(t.gameObject);
        }
    }

    private static void HideDungeonBoss()
    {
        foreach (GameObject go in hiddenDungeonObjects)
            if (go != null && go.activeSelf) go.SetActive(false);
    }

    private static WidgetInstance Spawn(string prefab, GameObject parent, PVPDRLobbyDataModel model, string stateEvent)
    {
        var widget = WidgetInstance.Create(prefab);
        if (widget == null) throw new InvalidOperationException("WidgetInstance.Create returned null for " + prefab);
        widget.transform.SetParent(parent.transform, false);
        widget.BindDataModel(model, true);
        widget.RegisterReadyListener(_ => {
            if (stateEvent != null) widget.TriggerEvent(stateEvent, default(TriggerEventParameters));
        }, null, true);
        return widget;
    }

    private static void DestroyWidget(ref WidgetInstance widget)
    {
        if (widget == null) return;
        try { widget.gameObject.SetActive(false); UnityEngine.Object.Destroy(widget.gameObject); }
        catch { }
        widget = null;
    }

    private static Camera PlayMatCamera(GameObject go)
    {
        Camera best = null;
        float bestDist = float.MaxValue;
        bool phone = UniversalInputManager.UsePhoneUI;
        float k = Screen.height / 1080f;
        float xOff = (Screen.width - 1920f * k) * 0.5f;
        Vector2 expectedPlay = phone
            ? new Vector2(xOff + 1620f * k, Screen.height - 760f * k)
            : new Vector2(xOff + 1130f * k, Screen.height - 825f * k);
        Bounds playBounds = activePlayButton != null ? VisibleBounds(activePlayButton) : default(Bounds);

        foreach (Camera cam in Camera.allCameras)
        {
            if (cam == null || !cam.enabled || (cam.cullingMask & (1 << go.layer)) == 0) continue;
            if (activePlayButton == null || playBounds.size.sqrMagnitude < 1e-6f) return cam;
            Rect r = ScreenRect(cam, playBounds);
            float dist = (r.center - expectedPlay).magnitude;
            if (dist < bestDist) { bestDist = dist; best = cam; }
        }
        return best ?? Camera.main;
    }

    internal static Bounds VisibleBounds(GameObject root)
    {
        bool any = false;
        var b = new Bounds();
        if (root == null) return b;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r.GetType().Name.Contains("Particle") || r.GetType().Name.Contains("Trail")) continue;
            if (r.bounds.size.sqrMagnitude < 1e-6f) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    internal static Rect ScreenRect(Camera cam, Bounds b)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            Vector3 p = cam.WorldToScreenPoint(corner);
            x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
        }
        return Rect.MinMaxRect(x0, y0, x1, y1);
    }

    private static void SetLayerRecursive(GameObject root, int layer)
    {
        if (root == null) return;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }

    internal static void MoveTo(Camera cam, Transform what, Vector3 current, Vector2 screen)
    {
        float depth = cam.WorldToScreenPoint(current).z;
        what.position += cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth)) - current;
    }

    private static bool IsOverlayBackdrop(Transform target, Transform stop)
    {
        for (Transform cur = target; cur != null && cur != stop; cur = cur.parent)
        {
            string n = cur.name;
            if (n.IndexOf("scrim", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("dimmed", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("clickcatcher", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("blocker", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    internal static Bounds VisiblePopupBounds(GameObject root)
    {
        bool any = false;
        var b = new Bounds();
        if (root == null) return b;
        Transform rootTransform = root.transform;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r.GetType().Name.Contains("Particle") || r.GetType().Name.Contains("Trail")) continue;
            if (r.bounds.size.sqrMagnitude < 1e-6f || IsOverlayBackdrop(r.transform, rootTransform)) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any ? b : VisibleBounds(root);
    }

    internal static bool FitPopupToScreen(GameObject root, float widthShare, float heightShare, out Rect afterRect)
    {
        afterRect = default(Rect);
        if (root == null) return false;
        Camera cam = NativeUiTree.CameraOf(root);
        if (cam == null) return false;
        Bounds b = VisiblePopupBounds(root);
        if (b.size.sqrMagnitude < 1e-6f) return false;
        Rect rect = ScreenRect(cam, b);
        if (rect.width <= 1f || rect.height <= 1f) return false;
        float scale = Mathf.Clamp(
            Mathf.Min((Screen.height * heightShare) / rect.height, (Screen.width * widthShare) / rect.width),
            0.5f, 4.0f);
        root.transform.localScale *= scale;
        b = VisiblePopupBounds(root);
        MoveTo(cam, root.transform, b.center, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
        afterRect = ScreenRect(cam, VisiblePopupBounds(root));
        return true;
    }
}
