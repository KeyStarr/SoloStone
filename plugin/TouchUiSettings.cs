using BepInEx.Configuration;

internal sealed class TouchUiSettings
{
    private readonly ConfigFile file;
    private readonly ConfigEntry<string> mode;
    internal string Mode => TouchUiMode.Parse(mode.Value);

    internal TouchUiSettings(ConfigFile file)
    {
        this.file = file;
        mode = file.Bind(TouchUiMode.Section, TouchUiMode.ConfigKey, TouchUiMode.Desktop,
            "Choose Desktop, Tablet, or Phone layout for the next start. All layouts support mouse and touch.");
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
