using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using MiniJSON;
using UnityEngine;

// Visible "Cash In" button over the ranked deck picker's reward chest. Purely a visual cue: pressing it runs
// RankedPlayDisplay.ShowRankedRewardList, the exact same entry point as clicking the chest itself.
internal static class NativeChestRewards
{
    internal const string Id = "ranked.chest.rewards";
    internal const string ObjectId = "SoloStoneChestRewardsButton";
    internal const string Label = "Cash In";
    private const float OpenCooldownSeconds = 0.75f;

    private static readonly FieldInfo RankedDisplayField = AccessTools.Field(typeof(DeckPickerTrayDisplay), "m_rankedPlayDisplay");
    private static readonly FieldInfo HeroActorField = (FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_heroActor");
    private static readonly FieldInfo PlayField = (FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_playButton");
    private static readonly FieldInfo PowerField = (FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_heroPowerContainer");
    private static readonly FieldInfo FormatField = (FieldInfo)NativeShop.UiBinding("DeckPickerTrayDisplay", "m_switchFormatButton");
    private static readonly FieldInfo RewardsContainerField = AccessTools.Field(typeof(RankedPlayDisplay), "m_rewardsContainerWidget");
    private static readonly FieldInfo RankedMedalField = AccessTools.Field(typeof(RankedPlayDisplay), "m_rankedMedalWidget");
    private static readonly FieldInfo IsShowingRewardsListField = AccessTools.Field(typeof(RankedPlayDisplay), "m_isShowingRewardsList");
    private static readonly FieldInfo DesiredHiddenField = AccessTools.Field(typeof(RankedPlayDisplay), "m_isDesiredHidden");
    private static readonly MethodInfo ShowList = AccessTools.Method(typeof(RankedPlayDisplay), "ShowRankedRewardList");
    private static readonly MethodInfo HideChestTooltip = AccessTools.Method(typeof(RankedPlayDisplay), "HideChestTooltip");

    private static ManualLogSource log;
    private static UIBButton button;
    private static Transform depthAnchor;
    private static Widget sourceWidget;
    private static DeckPickerTrayDisplay lastTray;
    private static bool disabled, blocked;
#if !SOLOSTONE_RELEASE
    private static bool placed;
#endif
    private static int failures, slot;
    private static float openingUntil;
    private static Vector3 lastAnchorScreen;
    private static bool hasAnchorScreen;
    private static string fittedLabel = "", logged = "", reason = "", warned = "";
    private static readonly List<DeckRect> obstacleBuffer = new List<DeckRect>(8);
    private static readonly List<DeckRect> fallbackObstacleBuffer = new List<DeckRect>(4);
    private struct PlacementKey : IEquatable<PlacementKey>
    {
        internal DeckPickerTrayDisplay Tray;
        internal RankedPlayDisplay Display;
        internal Widget RewardsWidget;
        internal long SelectedDeckId;
        internal string Format, Text;
        internal bool Phone;
        internal int Width, Height;
        internal Vector3 WidgetPos, WidgetScale;
        internal bool BackActive, PlayActive, CollectionActive, FormatActive, RematchActive, GuideActive;
        internal bool MedalActive, HeroActive, PowerActive;
        internal Vector3 BackPos, PlayPos, CollectionPos, FormatPos, RematchPos, GuidePos;
        internal Vector3 MedalPos, HeroPos, PowerPos;
        internal GameObject PlayGo, FormatGo, MedalGo, HeroGo, PowerGo;
        internal UIBButton RematchBtn, GuideBtn;

        public bool Equals(PlacementKey other) =>
            ReferenceEquals(Tray, other.Tray)
            && ReferenceEquals(Display, other.Display)
            && ReferenceEquals(RewardsWidget, other.RewardsWidget)
            && SelectedDeckId == other.SelectedDeckId
            && Phone == other.Phone
            && Width == other.Width && Height == other.Height
            && string.Equals(Format, other.Format, StringComparison.Ordinal)
            && string.Equals(Text, other.Text, StringComparison.Ordinal)
            && SamePose(WidgetPos, other.WidgetPos) && SamePose(WidgetScale, other.WidgetScale)
            && BackActive == other.BackActive && (!BackActive || SamePose(BackPos, other.BackPos))
            && ReferenceEquals(PlayGo, other.PlayGo) && PlayActive == other.PlayActive && (!PlayActive || SamePose(PlayPos, other.PlayPos))
            && CollectionActive == other.CollectionActive && (!CollectionActive || SamePose(CollectionPos, other.CollectionPos))
            && ReferenceEquals(FormatGo, other.FormatGo) && FormatActive == other.FormatActive && (!FormatActive || SamePose(FormatPos, other.FormatPos))
            && ReferenceEquals(RematchBtn, other.RematchBtn) && RematchActive == other.RematchActive && (!RematchActive || SamePose(RematchPos, other.RematchPos))
            && ReferenceEquals(GuideBtn, other.GuideBtn) && GuideActive == other.GuideActive && (!GuideActive || SamePose(GuidePos, other.GuidePos))
            && ReferenceEquals(MedalGo, other.MedalGo) && MedalActive == other.MedalActive && (!MedalActive || SamePose(MedalPos, other.MedalPos))
            && ReferenceEquals(HeroGo, other.HeroGo) && HeroActive == other.HeroActive && (!HeroActive || SamePose(HeroPos, other.HeroPos))
            && ReferenceEquals(PowerGo, other.PowerGo) && PowerActive == other.PowerActive && (!PowerActive || SamePose(PowerPos, other.PowerPos));

        private static bool SamePose(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= 1e-6f;
    }
    private static bool hasPlacementKey;
    private static PlacementKey lastPlacementKey;

    internal static UIBButton Button => button != null && button.gameObject.activeInHierarchy ? button : null;

    internal static void Initialize(ManualLogSource logger)
    {
        log = logger;
        UiRules.ChestRewardsControlAllowed = element =>
        {
            UIBButton live = Button;
            return live != null && ReferenceEquals(element.Handle, live);
        };
    }

    internal static void Update(DeckPickerTrayDisplay tray)
    {
        lastTray = tray;
        if (disabled) return;
        if (tray == null && blocked) blocked = false;
        if (tray == null) openingUntil = 0f;
        if (blocked) return;
        try { Tick(tray); }
        catch (Exception error)
        {
            blocked = true;
            disabled = ++failures >= 3;
            Retire();
            log?.LogError("NATIVE_CHEST_REWARDS button " + (disabled ? "disabled for the session" : "retired until the picker is left")
                + " after failure: " + error);
        }
    }

    private static void Tick(DeckPickerTrayDisplay tray)
    {
        if (tray == null || SceneMgr.Get().IsTransitioning()) { Hide("no picker"); return; }
        CollectionDeck selectedDeck = tray.GetSelectedCollectionDeck();
        if (selectedDeck == null) { Hide("no deck"); return; }
        if (!NativeUIProbe.PickerCanStart || NativeMatchmaking.Visible || tray.IsModeSwitchShowing || NativeDeckPickerGuide.Open
            || UniversalInputManager.Get()?.IsDialogActive() == true || NativeCashInRank.ShowingSeasonBoxes)
        { Hide("busy"); return; }
        bool phone = UniversalInputManager.UsePhoneUI;
        if (phone && NativePhonePicker.IsSliding(tray)) { Hide("sliding"); return; }
        if (Time.realtimeSinceStartup < openingUntil) { Hide("opening"); return; }

        string format = NativeCashInRank.SelectedFormat();
        if (format == null) { Hide("not ranked"); return; }
        LocalProfile profile = NativeUIProbe.RewardProfile;
        if (profile == null || !profile.CanCashInRank(format)) { Hide("cannot cash in"); return; }

        RankedPlayDisplay display = RankedDisplay(tray);
        if (display == null || !display.gameObject.activeInHierarchy) { Hide("no ranked display"); return; }
        if (DesiredHiddenField?.GetValue(display) is bool hidden && hidden) { Hide("hidden"); return; }
        if (IsShowingRewardsList(display)) { Hide("list open"); return; }

        Widget rewardsWidget = RewardsContainerField?.GetValue(display) as Widget;
        if (rewardsWidget == null || !rewardsWidget.gameObject.activeInHierarchy) { Hide("no chest widget"); return; }

        string text = LocalUiText.Get(Id, Label);
        bool widgetsReady = WidgetsReady(display, rewardsWidget);
        PlacementKey key = CapturePlacementKey(tray, display, rewardsWidget, selectedDeck.ID, format, text, phone);
        if (widgetsReady && hasPlacementKey && key.Equals(lastPlacementKey)
            && button != null && button.gameObject.activeInHierarchy && depthAnchor != null
            && ReferenceEquals(sourceWidget, rewardsWidget) && string.Equals(text, fittedLabel, StringComparison.Ordinal))
            return;

        Camera camera = NativeUiTree.CameraOf(rewardsWidget.gameObject);
        if (camera == null) { Hide("no camera"); return; }
        var pass = NativeUiTree.PhoneRenderPassOf(rewardsWidget.gameObject);
        if (!MeasureChest(rewardsWidget.transform, camera, pass, out Rect chestRect, out float frontDepth))
        { Hide("chest bounds unknown"); return; }

        var obstacles = GatherObstacles(tray, phone, out bool obstaclesComplete);
        var fallbackObstacles = GatherFallbackObstacles(tray, display, out bool fallbackComplete);
        bool canCache = widgetsReady && obstaclesComplete && fallbackComplete;
        DeckRect? target = ChestRewardsLayout.Place(ToDeckRect(chestRect), Screen.width, Screen.height, obstacles, out int step, fallbackObstacles);
        if (!target.HasValue)
        {
            Hide("no free slot");
            string warnKey = format + "|" + Screen.width + "x" + Screen.height;
            if (warned != warnKey)
            {
                warned = warnKey;
                log?.LogWarning("NATIVE_CHEST_REWARDS no free slot format=" + format + " screen=" + Screen.width + "x" + Screen.height
                    + " chest=" + Fmt(ToDeckRect(chestRect)));
            }
            return;
        }

        Transform parent = !phone && tray.m_backButton != null
            ? tray.m_backButton.transform.parent
            : NativeButtonKit.UniformParent(rewardsWidget.transform);
        if (parent == null) { Hide("no uniform parent"); return; }

        if (button == null || button.transform.parent != parent || sourceWidget != rewardsWidget)
        {
            Retire();
            UIBButton clone = NativeButtonKit.CloneTextPlank(parent);
            Transform anchor = null;
            try
            {
                clone.name = ObjectId;
                clone.ClearEventListeners();
                clone.BubbleUpEvent = "";
                clone.gameObject.SetActive(true);
                if (!phone)
                    ProfileFormKit.SetLayer(clone.gameObject, tray.m_backButton != null ? tray.m_backButton.gameObject.layer : rewardsWidget.gameObject.layer);
                else
                    NativeUiTree.MountInRenderPass(clone.gameObject, rewardsWidget);

                Camera buttonCamera = NativeUiTree.CameraOf(clone.gameObject)
                    ?? throw new InvalidOperationException(ObjectId + " camera unavailable");
                var buttonPass = NativeUiTree.PhoneRenderPassOf(clone.gameObject);
                float targetDepth = TargetDepth(phone, tray, camera, frontDepth, buttonCamera, buttonPass);
                var anchorScreen = new Vector3(chestRect.center.x, chestRect.center.y, targetDepth);

                anchor = new GameObject("SoloStoneChestRewardsDepthAnchor").transform;
                anchor.SetParent(parent, false);
                anchor.position = NativeUiTree.UnprojectPoint(anchorScreen, buttonCamera, buttonPass);
                // Bring the template plank to screen scale first so FitOrThrow measures real-size text.
                // Use an empty label key for the priming pass so the post-fit PlacePhonePlank invalidates the cache.
                if (!NativeButtonKit.PlacePhonePlank(clone, buttonCamera, anchor, target.Value, ""))
                    throw new InvalidOperationException(ObjectId + " initial placement failed");
                if (!NativeButtonKit.FitOrThrow(clone, text).Sliced)
                    throw new InvalidOperationException(ObjectId + " plank is not 3-sliced");
                if (!NativeButtonKit.PlacePhonePlank(clone, buttonCamera, anchor, target.Value, text))
                    throw new InvalidOperationException(ObjectId + " fitted placement failed");
                clone.SetEnabled(true);
                clone.AddEventListener(UIEventType.RELEASE, _ => Click(clone, rewardsWidget));
                button = clone;
                depthAnchor = anchor;
                sourceWidget = rewardsWidget;
                fittedLabel = text;
                lastAnchorScreen = anchorScreen;
                hasAnchorScreen = true;
                if (canCache) { lastPlacementKey = key; hasPlacementKey = true; }
                else hasPlacementKey = false;
                slot = step;
#if !SOLOSTONE_RELEASE
                placed = true;
#endif
                reason = "";
                Log("shown format=" + format + ";slot=" + step);
                return;
            }
            catch
            {
                if (clone != null) UnityEngine.Object.Destroy(clone.gameObject);
                if (anchor != null) UnityEngine.Object.Destroy(anchor.gameObject);
                throw;
            }
        }

        if (!button.gameObject.activeSelf) button.gameObject.SetActive(true);
        if (!string.Equals(text, fittedLabel, StringComparison.Ordinal))
        {
            if (!NativeButtonKit.FitOrThrow(button, text).Sliced)
                throw new InvalidOperationException(ObjectId + " plank is not 3-sliced");
            fittedLabel = text;
        }
        Camera activeCamera = NativeUiTree.CameraOf(button.gameObject);
        if (activeCamera == null) { Hide("no button camera"); return; }
        var activePass = NativeUiTree.PhoneRenderPassOf(button.gameObject);
        float activeDepth = TargetDepth(phone, tray, camera, frontDepth, activeCamera, activePass);
        var currentAnchorScreen = new Vector3(chestRect.center.x, chestRect.center.y, activeDepth);

        if (depthAnchor == null || depthAnchor.parent != parent)
        {
            if (depthAnchor != null) UnityEngine.Object.Destroy(depthAnchor.gameObject);
            depthAnchor = new GameObject("SoloStoneChestRewardsDepthAnchor").transform;
            depthAnchor.SetParent(parent, false);
            hasAnchorScreen = false;
        }
        if (!hasAnchorScreen || Math.Abs(currentAnchorScreen.x - lastAnchorScreen.x) >= 0.5f
            || Math.Abs(currentAnchorScreen.y - lastAnchorScreen.y) >= 0.5f || Math.Abs(currentAnchorScreen.z - lastAnchorScreen.z) >= 0.01f)
        {
            depthAnchor.position = NativeUiTree.UnprojectPoint(currentAnchorScreen, activeCamera, activePass);
            lastAnchorScreen = currentAnchorScreen;
            hasAnchorScreen = true;
        }
        if (!NativeButtonKit.PlacePhonePlank(button, activeCamera, depthAnchor, target.Value, text))
        {
            button.gameObject.SetActive(false);
#if !SOLOSTONE_RELEASE
            placed = false;
#endif
            slot = 0;
            reason = "placement refused";
            return;
        }
        if (canCache) { lastPlacementKey = key; hasPlacementKey = true; }
        else hasPlacementKey = false;
        slot = step;
#if !SOLOSTONE_RELEASE
        placed = true;
#endif
        reason = "";
        Log("shown format=" + format + ";slot=" + step);
    }

    private static bool WidgetsReady(RankedPlayDisplay display, Widget rewardsWidget)
    {
        if (rewardsWidget == null || !rewardsWidget.IsReady || rewardsWidget.IsChangingStates) return false;
        if (RankedMedalField?.GetValue(display) is Widget medal && medal != null && medal.gameObject.activeInHierarchy
            && (!medal.IsReady || medal.IsChangingStates))
            return false;
        return true;
    }

    private static GameObject GoOf(object item) => item as GameObject ?? (item as Component)?.gameObject;

    private static void ReadPose(object item, out GameObject go, out bool active, out Vector3 pos)
    {
        go = GoOf(item);
        if (go != null && go.activeInHierarchy) { active = true; pos = go.transform.position; }
        else { active = false; pos = Vector3.zero; }
    }

    private static PlacementKey CapturePlacementKey(DeckPickerTrayDisplay tray, RankedPlayDisplay display,
        Widget rewardsWidget, long selectedDeckId, string format, string text, bool phone)
    {
        var key = new PlacementKey
        {
            Tray = tray,
            Display = display,
            RewardsWidget = rewardsWidget,
            SelectedDeckId = selectedDeckId,
            Format = format,
            Text = text,
            Phone = phone,
            Width = Screen.width,
            Height = Screen.height,
            WidgetPos = rewardsWidget.transform.position,
            WidgetScale = rewardsWidget.transform.lossyScale,
            RematchBtn = NativeRematchUI.Button,
            GuideBtn = NativeDeckPickerGuide.Button,
        };
        ReadPose(tray.m_backButton, out _, out key.BackActive, out key.BackPos);
        ReadPose(PlayField?.GetValue(tray), out key.PlayGo, out key.PlayActive, out key.PlayPos);
        if (!phone)
        {
            ReadPose(tray.m_collectionButton, out _, out key.CollectionActive, out key.CollectionPos);
            ReadPose(FormatField?.GetValue(tray), out key.FormatGo, out key.FormatActive, out key.FormatPos);
        }
        ReadPose(key.RematchBtn, out _, out key.RematchActive, out key.RematchPos);
        ReadPose(key.GuideBtn, out _, out key.GuideActive, out key.GuidePos);
        ReadPose(RankedMedalField?.GetValue(display), out key.MedalGo, out key.MedalActive, out key.MedalPos);
        ReadPose(HeroActorField?.GetValue(tray), out key.HeroGo, out key.HeroActive, out key.HeroPos);
        ReadPose(PowerField?.GetValue(tray), out key.PowerGo, out key.PowerActive, out key.PowerPos);
        return key;
    }

    private static bool AddObstacle(List<DeckRect> list, object item)
    {
        GameObject go = GoOf(item);
        if (go == null || !go.activeInHierarchy) return true;
        Rect rect = ObstacleRect(go);
        if (rect.width > 0 && rect.height > 0) { list.Add(ToDeckRect(rect)); return true; }
        return false;
    }

    private static float TargetDepth(bool phone, DeckPickerTrayDisplay tray, Camera chestCamera, float frontDepth,
        Camera buttonCamera, CameraOverridePass buttonPass)
    {
        if (!phone)
        {
            float backDepth = tray.m_backButton != null
                ? NativeUiTree.ProjectPoint(tray.m_backButton.transform.position, buttonCamera, buttonPass).z
                : frontDepth;
            float baseDepth = ReferenceEquals(buttonCamera, chestCamera) ? Mathf.Min(frontDepth, backDepth) : backDepth;
            return Mathf.Max(buttonCamera.nearClipPlane + 0.1f, baseDepth - 0.5f);
        }
        return Mathf.Max(buttonCamera.nearClipPlane + 0.1f, frontDepth - Mathf.Clamp(frontDepth * 0.02f, 0.1f, 0.5f));
    }

    private static void Click(UIBButton clicked, Widget expectedWidget)
    {
        try
        {
            DeckPickerTrayDisplay tray = lastTray;
            if (clicked == null || !ReferenceEquals(clicked, button) || !clicked.gameObject.activeInHierarchy) return;
            if (expectedWidget == null || !ReferenceEquals(expectedWidget, sourceWidget) || !expectedWidget.gameObject.activeInHierarchy) return;
            if (tray == null || SceneMgr.Get().IsTransitioning() || tray.GetSelectedCollectionDeck() == null) return;
            if (!NativeUIProbe.PickerCanStart || NativeMatchmaking.Visible || tray.IsModeSwitchShowing || NativeDeckPickerGuide.Open
                || UniversalInputManager.Get()?.IsDialogActive() == true || NativeCashInRank.ShowingSeasonBoxes) return;
            if (UniversalInputManager.UsePhoneUI && NativePhonePicker.IsSliding(tray)) return;
            string format = NativeCashInRank.SelectedFormat();
            LocalProfile profile = NativeUIProbe.RewardProfile;
            if (format == null || profile == null || !profile.CanCashInRank(format)) return;
            RankedPlayDisplay display = RankedDisplay(tray);
            if (display == null || !display.gameObject.activeInHierarchy) return;
            if (DesiredHiddenField?.GetValue(display) is bool hidden && hidden) return;
            if (IsShowingRewardsList(display)) return;
            if (!ReferenceEquals(expectedWidget, RewardsContainerField?.GetValue(display))) return;

            clicked.gameObject.SetActive(false);
#if !SOLOSTONE_RELEASE
            placed = false;
#endif
            openingUntil = Time.realtimeSinceStartup + OpenCooldownSeconds;
            try { HideChestTooltip?.Invoke(display, null); } catch { }
            var routine = ShowList?.Invoke(display, null) as IEnumerator;
            if (routine != null) display.StartCoroutine(routine);
            log?.LogInfo("NATIVE_CHEST_REWARDS clicked format=" + format);
        }
        catch (Exception error) { log?.LogWarning("NATIVE_CHEST_REWARDS click failed: " + error.Message); }
    }

    private static RankedPlayDisplay RankedDisplay(DeckPickerTrayDisplay tray) =>
        tray == null ? null : RankedDisplayField?.GetValue(tray) as RankedPlayDisplay;

    private static bool IsShowingRewardsList(RankedPlayDisplay display) =>
        display != null && IsShowingRewardsListField != null && (bool)IsShowingRewardsListField.GetValue(display);

    private static bool MeasureChest(Transform root, Camera camera, CameraOverridePass pass, out Rect rect, out float frontDepth)
    {
        Rect combined = Rect.zero;
        float minDepth = float.MaxValue;
        bool any = false;
        void AddBounds(Bounds bounds, Rect projected)
        {
            if (projected.width <= 0 && projected.height <= 0) return;
            combined = any ? Union(combined, projected) : projected;
            any = true;
            Vector3 c = bounds.center, e = bounds.extents;
            for (int corner = 0; corner < 8; corner++)
            {
                var p = new Vector3(c.x + ((corner & 1) == 0 ? -e.x : e.x), c.y + ((corner & 2) == 0 ? -e.y : e.y), c.z + ((corner & 4) == 0 ? -e.z : e.z));
                float z = NativeUiTree.ProjectPoint(p, camera, pass).z;
                if (z > 0 && z < minDepth) minDepth = z;
            }
        }
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled || DeckLayout.IsEffect(renderer)) continue;
            if (button != null && renderer.transform.IsChildOf(button.transform)) continue;
            AddBounds(renderer.bounds, DeckLayout.Project(renderer.bounds, camera, pass: pass));
        }
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(false))
        {
            if (!collider.enabled) continue;
            if (button != null && collider.transform.IsChildOf(button.transform)) continue;
            AddBounds(collider.bounds, DeckLayout.ColliderRect(collider, camera, pass));
        }
        rect = combined;
        frontDepth = minDepth;
        return any && rect.width > 0 && rect.height > 0 && frontDepth < float.MaxValue && frontDepth > 0;
    }

    private static List<DeckRect> GatherObstacles(DeckPickerTrayDisplay tray, bool phone, out bool complete)
    {
        obstacleBuffer.Clear();
        bool ok = true;
        ok &= AddObstacle(obstacleBuffer, PlayField?.GetValue(tray));
        ok &= AddObstacle(obstacleBuffer, tray.m_backButton);
        if (!phone)
        {
            ok &= AddObstacle(obstacleBuffer, tray.m_collectionButton);
            ok &= AddObstacle(obstacleBuffer, FormatField?.GetValue(tray));
        }
        ok &= AddObstacle(obstacleBuffer, NativeRematchUI.Button);
        ok &= AddObstacle(obstacleBuffer, NativeDeckPickerGuide.Button);
        complete = ok;
        return obstacleBuffer;
    }

    // Decorative/3D widgets whose bounds can extend slightly past their visual edge:
    // excluded from slot 1 (anchored inside the chest's own caption band), enforced on fallback slots 2..5.
    private static List<DeckRect> GatherFallbackObstacles(DeckPickerTrayDisplay tray, RankedPlayDisplay display, out bool complete)
    {
        fallbackObstacleBuffer.Clear();
        bool ok = true;
        ok &= AddObstacle(fallbackObstacleBuffer, RankedMedalField?.GetValue(display));
        ok &= AddObstacle(fallbackObstacleBuffer, HeroActorField?.GetValue(tray));
        ok &= AddObstacle(fallbackObstacleBuffer, PowerField?.GetValue(tray));
        complete = ok;
        return fallbackObstacleBuffer;
    }

    private static Rect ObstacleRect(GameObject go)
    {
        Camera otherCamera = NativeUiTree.CameraOf(go);
        if (otherCamera == null) return Rect.zero;
        var otherPass = NativeUiTree.PhoneRenderPassOf(go);
        return VisibleRect(go.transform, otherCamera, otherPass);
    }

    private static Rect VisibleRect(Transform root, Camera camera, CameraOverridePass pass)
    {
        Rect rect = Rect.zero;
        bool any = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled || DeckLayout.IsEffect(renderer)) continue;
            if (button != null && renderer.transform.IsChildOf(button.transform)) continue;
            Rect one = DeckLayout.Project(renderer.bounds, camera, pass: pass);
            if (one.width <= 0 && one.height <= 0) continue;
            rect = any ? Union(rect, one) : one;
            any = true;
        }
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(false))
        {
            if (!collider.enabled) continue;
            if (button != null && collider.transform.IsChildOf(button.transform)) continue;
            Rect one = DeckLayout.ColliderRect(collider, camera, pass);
            if (one.width <= 0 && one.height <= 0) continue;
            rect = any ? Union(rect, one) : one;
            any = true;
        }
        return rect;
    }

    private static Rect Union(Rect a, Rect b) =>
        Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    private static DeckRect ToDeckRect(Rect rect) => new DeckRect(rect.x, rect.y, rect.width, rect.height);
    private static string Fmt(DeckRect r) => "[" + (int)r.X + "," + (int)r.Y + "," + (int)r.Width + "," + (int)r.Height + "]";

    private static void Hide(string why)
    {
        if (reason != why)
        {
            reason = why;
            if (why != "no picker" && why != "busy" && why != "no deck" && why != "not ranked") Log("none reason=" + why);
        }
#if !SOLOSTONE_RELEASE
        placed = false;
#endif
        hasPlacementKey = false;
        slot = 0;
        if (button != null && button.gameObject.activeSelf) button.gameObject.SetActive(false);
    }

    private static void Retire()
    {
        try { if (button != null) UnityEngine.Object.Destroy(button.gameObject); } catch { }
        try { if (depthAnchor != null) UnityEngine.Object.Destroy(depthAnchor.gameObject); } catch { }
        button = null;
        depthAnchor = null;
        sourceWidget = null;
        fittedLabel = "";
#if !SOLOSTONE_RELEASE
        placed = false;
#endif
        hasAnchorScreen = false;
        hasPlacementKey = false;
        slot = 0;
    }

    private static void Log(string message)
    {
        if (logged == message) return;
        logged = message;
        if (message.Length > 0) log?.LogInfo("NATIVE_CHEST_REWARDS " + message);
    }

#if !SOLOSTONE_RELEASE
    internal static JsonNode State()
    {
        string format = NativeCashInRank.SelectedFormat();
        bool wanted = lastTray != null && lastTray.GetSelectedCollectionDeck() != null
            && format != null && NativeUIProbe.RewardProfile?.CanCashInRank(format) == true;
        var node = new JsonNode
        {
            { "id", Id }, { "disabled", disabled }, { "blocked", blocked }, { "reason", reason },
            { "visible", Button != null }, { "wanted", wanted }, { "format", format },
            { "slot", slot }, { "placed", placed },
            { "screen", TestControlProtocol.List(new object[] { Screen.width, Screen.height }) }
        };
        try
        {
            var tray = lastTray;
            if (tray == null) return node;
            RankedPlayDisplay display = RankedDisplay(tray);
            Widget rewardsWidget = display == null ? null : RewardsContainerField?.GetValue(display) as Widget;
            if (rewardsWidget == null || !rewardsWidget.gameObject.activeInHierarchy) return node;
            Camera camera = NativeUiTree.CameraOf(rewardsWidget.gameObject);
            if (camera == null) return node;
            var pass = NativeUiTree.PhoneRenderPassOf(rewardsWidget.gameObject);
            if (MeasureChest(rewardsWidget.transform, camera, pass, out Rect chestRect, out _))
                node["chest"] = TestControlProtocol.List(new object[] { chestRect.x, chestRect.y, chestRect.width, chestRect.height });
            if (Button == null) return node;
            Camera buttonCamera = NativeUiTree.CameraOf(button.gameObject);
            if (buttonCamera == null) return node;
            var buttonPass = NativeUiTree.PhoneRenderPassOf(button.gameObject);
            Rect mine = NativeButtonKit.PlankBounds(button, buttonCamera, buttonPass);
            node["rect"] = TestControlProtocol.List(new object[] { mine.x, mine.y, mine.width, mine.height });
            var overlaps = new JsonList();
            void Against(string name, object target)
            {
                GameObject go = target as GameObject ?? (target as Component)?.gameObject;
                if (go == null || !go.activeInHierarchy) return;
                Rect other = ObstacleRect(go);
                if (other.width > 0 && other.height > 0 && mine.Overlaps(other)) overlaps.Add(name);
            }
            Against("medal", RankedMedalField?.GetValue(display));
            Against("heroActor", HeroActorField?.GetValue(tray));
            Against("play", PlayField?.GetValue(tray));
            Against("back", tray.m_backButton);
            Against("collection", tray.m_collectionButton);
            Against("format", FormatField?.GetValue(tray));
            Against("heroPower", PowerField?.GetValue(tray));
            Against("rematch", NativeRematchUI.Button);
            Against("guide", NativeDeckPickerGuide.Button);
            node["overlaps"] = overlaps;
        }
        catch (Exception error) { node["error"] = error.Message; }
        return node;
    }
#endif
}
