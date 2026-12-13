using System;
using UnityEngine;

// The selected deck's SlidingTray owns both the foreground render pass and the click layer.
internal static class NativePhonePicker
{
    private static readonly System.Reflection.FieldInfo PlayField =
        (System.Reflection.FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_playButton");
    private static GameObject cachedDetails;
    private static Transform cachedDepthAnchor;
    private static int cachedWidth, cachedHeight;
    private static float cachedTitleCenterX, cachedTitleY;
    private static DeckRect cachedRecord, cachedRematch, cachedGuide;

    internal static bool IsSliding(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray?.m_hierarchyDetails;
        var slider = details != null ? details.GetComponentInParent<SlidingTray>() : null;
        return slider != null && slider.TraySliderIsAnimating();
    }

    internal static bool HasSettledLayout(DeckPickerTrayDisplay tray) =>
        tray != null && tray.m_hierarchyDetails != null
        && ReferenceEquals(cachedDetails, tray.m_hierarchyDetails)
        && cachedWidth == Screen.width && cachedHeight == Screen.height;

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
        DeckRect? title = NativeDeckRecord.TextRect(name);
        if (!title.HasValue) return false;
        // Once measured at rest on this SlidingTray and screen size, shift rigidly with the deck title so
        // Play-button press animations (which change Play's collider) and tray slides never hide or jitter extras.
        if (HasSettledLayout(tray))
        {
            float dx = (title.Value.X + title.Value.Width / 2f) - cachedTitleCenterX;
            float dy = title.Value.Y - cachedTitleY;
            record = Shift(cachedRecord, dx, dy);
            rematch = Shift(cachedRematch, dx, dy);
            guide = Shift(cachedGuide, dx, dy);
            return true;
        }
        if (play == null || !play.gameObject.activeInHierarchy) return false;
        Camera camera = NativeUiTree.CameraOf(play.gameObject);
        if (camera == null || !PhonePickerLayout.Slots(title.Value, Deck(NativeRematchUI.ScreenRect(camera, play.gameObject)),
            Screen.width, Screen.height, out record, out rematch, out guide, allowOffscreen: sliding))
            return false;
        if (!sliding && tray?.m_hierarchyDetails != null)
        {
            cachedDetails = tray.m_hierarchyDetails;
            cachedWidth = Screen.width;
            cachedHeight = Screen.height;
            cachedTitleCenterX = title.Value.X + title.Value.Width / 2f;
            cachedTitleY = title.Value.Y;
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
        }
        return true;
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
        Camera camera = NativeUiTree.CameraOf(button.gameObject);
        // Use the resting Play depth plane (anchored to the sliding tray so Play's press-down Z dip never clips the frame).
        Transform depthAnchor = HasSettledLayout(tray) && cachedDepthAnchor != null
            ? cachedDepthAnchor : (play != null ? play.transform : name.transform);
        return camera != null && (sliding || (Clears(tray.m_backButton, slot) && Clears(tray.m_collectionButton, slot)))
            && NativeButtonKit.PlacePhonePlank(button, camera, depthAnchor, slot, label);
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
