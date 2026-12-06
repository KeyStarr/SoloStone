using BepInEx.Configuration;

// Global setting for experimental PC touch/mobile UI mode (Off, Touch, Tablet, Phone). Read once at startup; a change
// applies from the next start. A failed save restores the previous value.
internal sealed class TouchUiSettings
{
    private readonly ConfigFile file;
    private readonly ConfigEntry<string> mode;
    internal string Mode => TouchUiMode.Parse(mode.Value);

    internal TouchUiSettings(ConfigFile file)
    {
        this.file = file;
        mode = file.Bind(TouchUiMode.Section, TouchUiMode.ConfigKey, TouchUiMode.Off,
            "Experimental PC touch/mobile UI mode for the next start: Off, Touch, Tablet, or Phone. "
            + "Off keeps the normal PC UI. Also in Options > SoloStone Options.");
    }

    internal void Set(string value)
    {
        string normalized = TouchUiMode.Parse(value);
        string previous = mode.Value;
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            mode.Value = normalized;
            try { file.Save(); }
            catch { mode.Value = previous; throw; }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }
}
