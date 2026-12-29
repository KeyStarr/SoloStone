using System;
using UnityEngine;

// The selected deck's SlidingTray owns both the foreground render pass and the click layer.
internal static class NativePhonePicker
{
    private static readonly System.Reflection.FieldInfo PlayField =
        (System.Reflection.FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_playButton");
    private static GameObject cachedDetails;
    private static Component cachedPlay, cachedName;
    private static Transform cachedDepthAnchor;
    private static int cachedWidth, cachedHeight;
    private static float cachedTitleCenterX, cachedTitleY;
    private static Vector3 cachedPlayPosition;
    private static DeckRect cachedRecord, cachedRematch, cachedGuide;
    private struct ButtonPlacementKey : IEquatable<ButtonPlacementKey>
    {
        internal UIBButton Button;
        internal Transform DepthAnchor;
        internal Vector3 DepthPos;
        internal DeckRect Slot;
        internal string Label;
        internal bool BackActive, CollectionActive;
        internal Vector3 BackPos, CollectionPos;
        internal int Width, Height;

        public bool Equals(ButtonPlacementKey other) =>
            ReferenceEquals(Button, other.Button)
            && ReferenceEquals(DepthAnchor, other.DepthAnchor)
            && (DepthPos - other.DepthPos).sqrMagnitude <= 1e-6f
            && string.Equals(Label, other.Label, StringComparison.Ordinal)
            && Width == other.Width && Height == other.Height
            && Math.Abs(Slot.X - other.Slot.X) < 0.5f && Math.Abs(Slot.Y - other.Slot.Y) < 0.5f
            && Math.Abs(Slot.Width - other.Slot.Width) < 0.5f && Math.Abs(Slot.Height - other.Slot.Height) < 0.5f
            && BackActive == other.BackActive && (!BackActive || (BackPos - other.BackPos).sqrMagnitude <= 1e-6f)
            && CollectionActive == other.CollectionActive && (!CollectionActive || (CollectionPos - other.CollectionPos).sqrMagnitude <= 1e-6f);
    }
    private static readonly bool[] hasButtonPlacement = new bool[2];
    private static readonly ButtonPlacementKey[] lastButtonPlacement = new ButtonPlacementKey[2];
    internal static bool UsedCachedSlots { get; private set; }

    internal static bool IsSliding(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray?.m_hierarchyDetails;
        var slider = details != null ? details.GetComponentInParent<SlidingTray>() : null;
        return slider != null && slider.TraySliderIsAnimating();
    }

    private static bool CacheMatches(DeckPickerTrayDisplay tray, Component play, Component name) =>
        tray != null && tray.m_hierarchyDetails != null
        && ReferenceEquals(cachedDetails, tray.m_hierarchyDetails)
        && ReferenceEquals(cachedPlay, play) && ReferenceEquals(cachedName, name)
        && cachedWidth == Screen.width && cachedHeight == Screen.height;

    private static void ClearCache()
    {
        cachedDetails = null;
        cachedPlay = cachedName = null;
        cachedWidth = cachedHeight = 0;
        hasButtonPlacement[0] = hasButtonPlacement[1] = false;
    }

    internal static Component ReadyName(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray.m_hierarchyDetails;
        if (details == null || !details.activeInHierarchy) return null;
        var slider = details.GetComponentInParent<SlidingTray>();
        Component name = NativeDeckRecord.NameOf(tray);
        return slider != null && (slider.IsShown() || slider.TraySliderIsAnimating()) &&
            name != null && name.gameObject.activeInHierarchy && name.transform.IsChildOf(details.transform) ? name : null;
    }

    internal static UIBButton CloneButton(Transform details, Component name, string label)
    {
        UIBButton clone = NativeButtonKit.CloneTextPlank(details);
        try
        {
            clone.transform.position = name.transform.position;
            clone.gameObject.SetActive(true);
            clone.Flip(true, true);
            NativeUiTree.MountInRenderPass(clone.gameObject, name);
            Camera camera = NativeUiTree.CameraOf(clone.gameObject)
                ?? throw new InvalidOperationException("Phone picker button camera unavailable");
            NativeButtonKit.FitPhonePlank(clone, camera, label);
            return clone;
        }
        catch
        {
            UnityEngine.Object.Destroy(clone.gameObject);
            throw;
        }
    }

    internal static bool Slots(DeckPickerTrayDisplay tray, Component name,
        out DeckRect record, out DeckRect rematch, out DeckRect guide)
        => Slots(tray, PlayField?.GetValue(tray) as Component, name, IsSliding(tray), out record, out rematch, out guide);

    private static bool Slots(DeckPickerTrayDisplay tray, Component play, Component name, bool sliding,
        out DeckRect record, out DeckRect rematch, out DeckRect guide)
    {
        record = rematch = guide = default;
        UsedCachedSlots = false;
        DeckRect? title = NativeDeckRecord.TextRect(name);
        if (!title.HasValue) return false;
        float titleCenterX = title.Value.X + title.Value.Width / 2f, titleY = title.Value.Y;
        bool hasCache = CacheMatches(tray, play, name);
        bool titleStationary = hasCache
            && Math.Abs(titleCenterX - cachedTitleCenterX) < 1f && Math.Abs(titleY - cachedTitleY) < 1f;

        // While the SlidingTray slides rigidly, shift the settled slots with the deck title.
        if (sliding && hasCache)
        {
            float dx = titleCenterX - cachedTitleCenterX, dy = titleY - cachedTitleY;
            record = Shift(cachedRecord, dx, dy);
            rematch = Shift(cachedRematch, dx, dy);
            guide = Shift(cachedGuide, dx, dy);
            UsedCachedSlots = true;
            return true;
        }

        // At rest, reuse cached slots when both title and Play pose are unchanged.
        if (!sliding && titleStationary && play != null && play.gameObject.activeInHierarchy
            && (play.transform.position - cachedPlayPosition).sqrMagnitude <= 1e-6f)
        {
            record = cachedRecord;
            rematch = cachedRematch;
            guide = cachedGuide;
            UsedCachedSlots = true;
            return true;
        }

        // Otherwise check live layout so mode switches (e.g. Ranked/Casual moving title) re-verify Play clearance.
        bool liveOk = false;
        if (play != null && play.gameObject.activeInHierarchy)
        {
            Camera camera = NativeUiTree.CameraOf(play.gameObject);
            liveOk = camera != null && PhonePickerLayout.Slots(title.Value, Deck(NativeRematchUI.ScreenRect(camera, play.gameObject)),
                Screen.width, Screen.height, out record, out rematch, out guide, allowOffscreen: sliding);
        }

        if (liveOk)
        {
            // If title did not move at all while Play jittered during a press, keep the settled slots and depth anchor steady.
            if (!sliding && titleStationary)
            {
                record = cachedRecord;
                rematch = cachedRematch;
                guide = cachedGuide;
                UsedCachedSlots = true;
                return true;
            }
            if (!sliding && tray?.m_hierarchyDetails != null)
            {
                cachedDetails = tray.m_hierarchyDetails;
                cachedPlay = play;
                cachedName = name;
                cachedWidth = Screen.width;
                cachedHeight = Screen.height;
                cachedTitleCenterX = titleCenterX;
                cachedTitleY = titleY;
                cachedPlayPosition = play.transform.position;
                cachedRecord = record;
                cachedRematch = rematch;
                cachedGuide = guide;
                if (cachedDepthAnchor == null || cachedDepthAnchor.parent != tray.m_hierarchyDetails.transform)
                {
                    var anchor = new GameObject("SoloStonePhoneDepthAnchor");
                    anchor.transform.SetParent(tray.m_hierarchyDetails.transform, false);
                    cachedDepthAnchor = anchor.transform;
                }
                cachedDepthAnchor.position = play.transform.position;
                hasButtonPlacement[0] = hasButtonPlacement[1] = false;
            }
            return true;
        }

        // Live layout failed while Play was held down (title stationary): keep the settled slots steady.
        // If title moved (e.g. mode switch), invalidate cache so we never place buttons over Play.
        if (!sliding && titleStationary)
        {
            record = cachedRecord;
            rematch = cachedRematch;
            guide = cachedGuide;
            UsedCachedSlots = true;
            return true;
        }
        if (!sliding && hasCache) ClearCache();
        return false;
    }

    private static DeckRect Shift(DeckRect rect, float dx, float dy) =>
        new DeckRect(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);

    internal static bool PlaceButton(DeckPickerTrayDisplay tray, Component name, UIBButton button, string label, bool isRematch)
    {
        var play = PlayField?.GetValue(tray) as Component;
        bool sliding = IsSliding(tray);
        if (!Slots(tray, play, name, sliding, out _, out DeckRect rematch, out DeckRect guide)) return false;
        bool paired = isRematch ? NativeDeckPickerGuide.ShowsOnPhone(tray) : NativeRematchUI.ShowsOnPhone(tray);
        DeckRect slot = paired ? (isRematch ? rematch : guide) : PhonePickerLayout.Centered(rematch, guide);
        // Use the resting Play depth plane (anchored to the sliding tray so Play's press-down Z dip never clips the frame).
        Transform depthAnchor = CacheMatches(tray, play, name) && cachedDepthAnchor != null
            ? cachedDepthAnchor : (play != null ? play.transform : name.transform);
        int slotIndex = isRematch ? 0 : 1;
        if (!sliding && UsedCachedSlots && button != null && button.gameObject.activeSelf)
        {
            bool backActive = tray.m_backButton != null && tray.m_backButton.gameObject.activeInHierarchy;
            bool colActive = tray.m_collectionButton != null && tray.m_collectionButton.gameObject.activeInHierarchy;
            var key = new ButtonPlacementKey
            {
                Button = button,
                DepthAnchor = depthAnchor,
                DepthPos = depthAnchor != null ? depthAnchor.position : Vector3.zero,
                Slot = slot,
                Label = label,
                BackActive = backActive,
                BackPos = backActive ? tray.m_backButton.transform.position : Vector3.zero,
                CollectionActive = colActive,
                CollectionPos = colActive ? tray.m_collectionButton.transform.position : Vector3.zero,
                Width = Screen.width,
                Height = Screen.height
            };
            if (hasButtonPlacement[slotIndex] && key.Equals(lastButtonPlacement[slotIndex]))
                return true;
        }
        Camera camera = NativeUiTree.CameraOf(button.gameObject);
        bool placed = camera != null && (sliding || (Clears(tray.m_backButton, slot) && Clears(tray.m_collectionButton, slot)))
            && NativeButtonKit.PlacePhonePlank(button, camera, depthAnchor, slot, label);
        if (placed && !sliding)
        {
            bool backActive = tray.m_backButton != null && tray.m_backButton.gameObject.activeInHierarchy;
            bool colActive = tray.m_collectionButton != null && tray.m_collectionButton.gameObject.activeInHierarchy;
            hasButtonPlacement[slotIndex] = true;
            lastButtonPlacement[slotIndex] = new ButtonPlacementKey
            {
                Button = button,
                DepthAnchor = depthAnchor,
                DepthPos = depthAnchor != null ? depthAnchor.position : Vector3.zero,
                Slot = slot,
                Label = label,
                BackActive = backActive,
                BackPos = backActive ? tray.m_backButton.transform.position : Vector3.zero,
                CollectionActive = colActive,
                CollectionPos = colActive ? tray.m_collectionButton.transform.position : Vector3.zero,
                Width = Screen.width,
                Height = Screen.height
            };
        }
        else
        {
            hasButtonPlacement[slotIndex] = false;
        }
        return placed;
    }

    private static bool Clears(UIBButton native, DeckRect slot)
    {
        if (native == null || !native.gameObject.activeInHierarchy) return true;
        Camera camera = NativeUiTree.CameraOf(native.gameObject);
        return camera != null && !OptionsPaceLayout.Overlap(slot, Deck(NativeButtonKit.PlankBounds(native, camera,
            NativeUiTree.PhoneRenderPassOf(native.gameObject))));
    }

    private static DeckRect Deck(Rect rect) => new DeckRect(rect.x, rect.y, rect.width, rect.height);
}
