using System;
using UnityEngine;

// The selected deck's SlidingTray owns both the foreground render pass and the click layer.
internal static class NativePhonePicker
{
    private static readonly System.Reflection.FieldInfo PlayField =
        (System.Reflection.FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_playButton");

    internal static bool IsSliding(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray?.m_hierarchyDetails;
        var slider = details != null ? details.GetComponentInParent<SlidingTray>() : null;
        return slider != null && slider.TraySliderIsAnimating();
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
        => Slots(PlayField?.GetValue(tray) as Component, name, IsSliding(tray), out record, out rematch, out guide);

    private static bool Slots(Component play, Component name, bool sliding, out DeckRect record, out DeckRect rematch, out DeckRect guide)
    {
        record = rematch = guide = default;
        if (play == null || !play.gameObject.activeInHierarchy) return false;
        DeckRect? title = NativeDeckRecord.TextRect(name);
        Camera camera = NativeUiTree.CameraOf(play.gameObject);
        return title.HasValue && camera != null && PhonePickerLayout.Slots(title.Value, Deck(NativeRematchUI.ScreenRect(camera, play.gameObject)),
            Screen.width, Screen.height, out record, out rematch, out guide, allowOffscreen: sliding);
    }

    internal static bool PlaceButton(DeckPickerTrayDisplay tray, Component name, UIBButton button, string label, bool isRematch)
    {
        var play = PlayField?.GetValue(tray) as Component;
        bool sliding = IsSliding(tray);
        if (!Slots(play, name, sliding, out _, out DeckRect rematch, out DeckRect guide)) return false;
        bool paired = isRematch ? NativeDeckPickerGuide.ShowsOnPhone(tray) : NativeRematchUI.ShowsOnPhone(tray);
        DeckRect slot = paired ? (isRematch ? rematch : guide) : PhonePickerLayout.Centered(rematch, guide);
        Camera camera = NativeUiTree.CameraOf(button.gameObject);
        // Use the Play control's depth plane, inside the popup's hit layer and in front of its OffClickCatcher.
        return camera != null && (sliding || (Clears(tray.m_backButton, slot) && Clears(tray.m_collectionButton, slot)))
            && NativeButtonKit.PlacePhonePlank(button, camera, play.transform, slot, label);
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
