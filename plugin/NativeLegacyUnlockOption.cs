using System;
using BepInEx.Configuration;
using BepInEx.Logging;

// Options > SoloStone Options > "Unlock All Adventures" (NativeOptionsPanels builds the row and hands it to Attach). Off by default:
// the classic adventures open boss by boss (LegacyLocks). An open adventure map follows it the next time it is entered.
internal static class NativeLegacyUnlockOption
{
    internal const string Id = "options.unlock-adventures", ObjectName = "SoloStoneUnlockAdventuresCheckbox", Label = "Unlock All Adventures";
    private static LegacyUnlockSettings settings;
    private static ManualLogSource log;
    internal static CheckBox Checkbox { get; private set; }
    internal static bool Enabled => settings?.Enabled == true;
    // Only where there is an adventure to unlock.
    internal static bool Available => NativeLegacyAdventure.Enabled;

    internal static void Initialize(ManualLogSource logger, ConfigFile file) { settings = new LegacyUnlockSettings(file); log = logger; }

    internal static void Attach(CheckBox box)
    {
        if (settings == null) throw new InvalidOperationException("Unlock All Adventures not initialized");
        box.AddEventListener(UIEventType.RELEASE, _ => {
            try { settings.Set(box.IsChecked()); log.LogInfo("UNLOCK_ADVENTURES_OPTION enabled=" + Enabled); }
            catch (Exception error) { log.LogWarning("UNLOCK_ADVENTURES_OPTION not saved: " + error.Message); }
            box.SetChecked(Enabled);
        });
        Checkbox = box;
        box.SetChecked(Enabled);
    }

    internal static void Sync() { try { if (Checkbox != null) Checkbox.SetChecked(Enabled); } catch (Exception error) { log?.LogWarning("UNLOCK_ADVENTURES_OPTION sync: " + error.Message); } }
}
