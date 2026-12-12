using UnityEngine;

// The selected deck's SlidingTray owns both the foreground render pass and the click layer.
internal static class NativePhonePicker
{
    private static readonly System.Reflection.FieldInfo PlayField =
        (System.Reflection.FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_playButton");

    internal static Component ReadyName(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray.m_hierarchyDetails;
        if (details == null || !details.activeInHierarchy) return null;
        var slider = details.GetComponentInParent<SlidingTray>();
        Component name = NativeDeckRecord.NameOf(tray);
        return slider != null && slider.IsShown() && !slider.TraySliderIsAnimating() &&
            name != null && name.gameObject.activeInHierarchy && name.transform.IsChildOf(details.transform) ? name : null;
    }

    internal static UIBButton CloneButton(UIBButton collection, Transform details, Component name)
    {
        UIBButton clone = NativeButtonKit.CloneTextPlank(collection, details);
        try
        {
            clone.transform.position = name.transform.position;
            if (collection != null && NativeButtonKit.LabelOf(collection) != null)
                clone.transform.rotation = collection.transform.rotation;
            clone.gameObject.SetActive(true);
            clone.Flip(true, true);
            NativeUiTree.MountInRenderPass(clone.gameObject, name);
            return clone;
        }
        catch
        {
            Object.Destroy(clone.gameObject);
            throw;
        }
    }

    internal static bool Slots(DeckPickerTrayDisplay tray, Component name,
        out DeckRect record, out DeckRect rematch, out DeckRect guide)
        => Slots(PlayField?.GetValue(tray) as Component, name, out record, out rematch, out guide);

    private static bool Slots(Component play, Component name, out DeckRect record, out DeckRect rematch, out DeckRect guide)
    {
        record = rematch = guide = default;
        if (play == null || !play.gameObject.activeInHierarchy) return false;
        DeckRect? title = NativeDeckRecord.TextRect(name);
        Camera camera = NativeUiTree.CameraOf(play.gameObject);
        return title.HasValue && camera != null && PhonePickerLayout.Slots(title.Value, Deck(NativeRematchUI.ScreenRect(camera, play.gameObject)),
            Screen.width, Screen.height, out record, out rematch, out guide);
    }

    internal static bool PlaceButton(DeckPickerTrayDisplay tray, Component name, UIBButton button, bool isRematch)
    {
        var play = PlayField?.GetValue(tray) as Component;
        if (!Slots(play, name, out _, out DeckRect rematch, out DeckRect guide)) return false;
        DeckRect slot = isRematch ? rematch : guide;
        Camera camera = NativeUiTree.CameraOf(button.gameObject);
        if (camera == null) return false;
        // Use the Play control's depth plane, inside the popup's hit layer and in front of its OffClickCatcher.
        return NativeButtonKit.PlacePhonePlank(button, camera, play.transform.position, slot, out DeckRect placed)
            && Clears(tray.m_backButton, placed) && Clears(tray.m_collectionButton, placed);
    }

    private static bool Clears(UIBButton native, DeckRect placed)
    {
        if (native == null || !native.gameObject.activeInHierarchy) return true;
        Camera camera = NativeUiTree.CameraOf(native.gameObject);
        return camera != null && !OptionsPaceLayout.Overlap(placed, Deck(NativeButtonKit.PlankBounds(native, camera,
            NativeUiTree.PhoneRenderPassOf(native.gameObject))));
    }

    private static DeckRect Deck(Rect rect) => new DeckRect(rect.x, rect.y, rect.width, rect.height);
}
