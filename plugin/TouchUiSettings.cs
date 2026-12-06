using BepInEx.Configuration;

internal sealed class TouchUiSettings
{
    private readonly ConfigFile file;
    private readonly ConfigEntry<string> mode;
    private readonly ConfigEntry<bool> touchControls;
    internal bool TouchControls => touchControls.Value;
    internal string Mode => TouchUiMode.Parse(mode.Value);

    internal TouchUiSettings(ConfigFile file)
    {
        this.file = file;
        mode = file.Bind(TouchUiMode.Section, TouchUiMode.ConfigKey, TouchUiMode.Desktop,
            "Choose Desktop, Tablet, or Phone layout for the next start.");
        touchControls = file.Bind(TouchUiMode.Section, TouchUiMode.TouchConfigKey, false,
            "Use touch controls instead of mouse controls. Applies immediately.");
    }

    internal void Set(string value) => Save(mode, TouchUiMode.Parse(value));
    internal void SetTouchControls(bool value) => Save(touchControls, value);

    private void Save<T>(ConfigEntry<T> entry, T value)
    {
        T previous = entry.Value;
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            entry.Value = value;
            try { file.Save(); }
            catch { entry.Value = previous; throw; }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }
}
