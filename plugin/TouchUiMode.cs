using System;

// The client caches its screen layout during startup, so a saved layout applies on the next launch.
internal static class TouchUiMode
{
    internal const string Desktop = "Desktop";
    internal const string Tablet = "Tablet";
    internal const string Phone = "Phone";

    internal static readonly string[] Modes = { Desktop, Tablet, Phone };

    internal const string Section = "Display";
    internal const string ConfigKey = "UiMode";
    internal const string Id = "options.ui-mode";
    internal const string ObjectName = "SoloStoneUiModeOption";

    internal static string Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Desktop;
        string trimmed = value.Trim();
        foreach (string mode in Modes)
            if (string.Equals(trimmed, mode, StringComparison.OrdinalIgnoreCase)) return mode;
        return Desktop;
    }

    internal static string Next(string current)
    {
        string normalized = Parse(current);
        int index = Array.IndexOf(Modes, normalized);
        return Modes[(index + 1) % Modes.Length];
    }

    internal static bool IsActive(string mode) => Parse(mode) != Desktop;
    internal static bool UsesTabletScreen(string mode) => Parse(mode) == Tablet;
    internal static bool UsesPhoneScreen(string mode) => Parse(mode) == Phone;

    internal static string Label(string running, string saved)
    {
        string current = Parse(running), next = Parse(saved);
        return "UI Mode: " + next + (next == current ? "" : " (restart)");
    }
}

internal sealed class TouchInputSwitch
{
    private const float TouchReleaseGraceSeconds = 0.15f;
    private const float MouseMoveThresholdSq = 16f;
    private float lastTouchAt = float.NegativeInfinity;
    private float lastTouchX, lastTouchY;
    private bool hasLastTouchPos;
    internal bool TouchMode { get; private set; }

    internal bool Update(int touchCount, bool anyMouseDown, bool anyMouseHeld, float mouseX, float mouseY, float scrollY, float now)
    {
        if (touchCount > 0)
        {
            TouchMode = true;
            lastTouchAt = now;
            lastTouchX = mouseX;
            lastTouchY = mouseY;
            hasLastTouchPos = true;
            return true;
        }

        if (TouchMode)
        {
            float dx = mouseX - lastTouchX, dy = mouseY - lastTouchY;
            bool moved = hasLastTouchPos && dx * dx + dy * dy > MouseMoveThresholdSq;
            // Unity can report a tap as a mouse click during and just after contact.
            if ((!anyMouseHeld && moved) || (anyMouseDown && now - lastTouchAt > TouchReleaseGraceSeconds) || Math.Abs(scrollY) > 0.01f)
                TouchMode = false;
        }
        return TouchMode;
    }
}
