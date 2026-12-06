using System;

// Experimental PC touch/mobile UI mode (Options > SoloStone Options > Touch UI). Pure (no Unity or client types), so
// unit tests can run it without the game client.
//
// Modes:
// - Off: normal PC desktop layout and mouse input.
// - Touch: PC layout with native touch input (InputCategory.Touch -> UniversalInputManager.IsTouchMode() = true).
// - Tablet: Tablet screen category with touch input (ScreenCategory.Tablet, UsePhoneUI = false).
// - Phone: Full mobile Phone UI (ScreenCategory.Phone, UsePhoneUI = true, loads asset_catalog_platform_phone).
//
// PlatformSettings is read once during early startup and cached by PlatformDependentValue<T>, so changes saved in
// Options apply on the next launch.
internal static class TouchUiMode
{
    internal const string Off = "Off";
    internal const string Touch = "Touch";
    internal const string Tablet = "Tablet";
    internal const string Phone = "Phone";

    internal static readonly string[] Modes = { Off, Touch, Tablet, Phone };

    internal const string Section = "Display";
    internal const string ConfigKey = "TouchUi";
    internal const string Id = "options.touch-ui";
    internal const string ObjectName = "SoloStoneTouchUiOption";

    internal static string Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Off;
        string trimmed = value.Trim();
        foreach (string mode in Modes)
            if (string.Equals(trimmed, mode, StringComparison.OrdinalIgnoreCase)) return mode;
        return Off;
    }

    internal static string Next(string current)
    {
        string normalized = Parse(current);
        int index = Array.IndexOf(Modes, normalized);
        return Modes[(index + 1) % Modes.Length];
    }

    internal static bool IsActive(string mode) => Parse(mode) != Off;
    internal static bool UsesTouchInput(string mode) => Parse(mode) != Off;
    internal static bool UsesTabletScreen(string mode) => Parse(mode) == Tablet;
    internal static bool UsesPhoneScreen(string mode) => Parse(mode) == Phone;

    internal static string Label(string running, string saved)
    {
        string current = Parse(running), next = Parse(saved);
        return "Touch UI: " + next + (next == current ? "" : " (restart)");
    }
}
