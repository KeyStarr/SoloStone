using BepInEx.Configuration;

// Global, like Show Opponents' Pets. A failed save restores the previous value.
internal sealed class LegacyUnlockSettings
{
    private readonly ConfigFile file;
    private readonly ConfigEntry<bool> enabled;
    internal bool Enabled => enabled.Value;

    internal LegacyUnlockSettings(ConfigFile file)
    {
        this.file = file;
        enabled = file.Bind("Gameplay", "UnlockAdventures", false,
            "Open every wing, boss, Heroic fight and class challenge of the classic adventures at once. Off, they open as you beat bosses, as in the original. The bosses you have beaten are kept either way. Off by default. Also in Options > SoloStone Options.");
    }

    internal void Set(bool value)
    {
        bool previous = Enabled, automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            enabled.Value = value;
            try { file.Save(); }
            catch { enabled.Value = previous; throw; }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }
}
