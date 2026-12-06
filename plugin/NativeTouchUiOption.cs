using System;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

// Experimental PC touch/mobile UI switch (Off / Touch / Tablet / Phone).
// Runs early during OfflineProbe startup (before HearthstoneApplication.PreInitialization calls
// PlatformSettings.RecomputeDeviceSettings) so PlatformDependentValue<T> and CompositeAssetCatalog see the chosen
// screen and input categories while keeping OSCategory.PC intact for Windows/Proton paths and Data/Win bundles.
internal static class NativeTouchUiOption
{
    private static readonly FieldInfo ResolvedField = AccessTools.Field(typeof(PlatformDependentValue<bool>), "resolved");
    private static readonly MethodInfo UpdateTouchModeMethod = AccessTools.Method(typeof(UniversalInputManager), "UpdateIsTouchMode", Type.EmptyTypes);
    private static TouchUiSettings settings;
    private static ManualLogSource log;
    private static string running = TouchUiMode.Off;
    private static UIBButton button;

    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;
    internal static bool Available => settings != null;
    internal static string Running => running;

    internal static void Initialize(Harmony harmony, ManualLogSource logger, ConfigFile file)
    {
        log = logger;
        ScreenCategory previousScreen = default;
        InputCategory previousInput = default;
        bool applied = false;
        try
        {
            settings = new TouchUiSettings(file);
            running = settings.Mode;
            if (TouchUiMode.IsActive(running))
            {
                MethodInfo recompute = AccessTools.Method(typeof(PlatformSettings), "RecomputeDeviceSettings", Type.EmptyTypes)
                    ?? throw new MissingMethodException("PlatformSettings", "RecomputeDeviceSettings");
                harmony.Patch(recompute, postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterRecompute)));
                previousScreen = PlatformSettings.s_screen;
                previousInput = PlatformSettings.s_input;
                applied = true;
                Apply(running);
            }
            log?.LogInfo("TOUCH_UI mode=" + running + " screen=" + PlatformSettings.s_screen
                + " input=" + PlatformSettings.s_input + " os=" + PlatformSettings.s_os);
        }
        catch (Exception error)
        {
            if (applied)
            {
                try
                {
                    PlatformSettings.s_screen = previousScreen;
                    PlatformSettings.s_input = previousInput;
                    ResetCachedValue(UniversalInputManager.IsTouchDevice);
                    ResetCachedValue(UniversalInputManager.UsePhoneUI);
                    var input = UniversalInputManager.Get();
                    if (input != null && UpdateTouchModeMethod != null) UpdateTouchModeMethod.Invoke(input, null);
                }
                catch (Exception) { }
            }
            settings = null;
            running = TouchUiMode.Off;
            log?.LogWarning("TOUCH_UI unavailable, keeping default PC UI: " + error.Message);
        }
    }

    private static void AfterRecompute()
    {
        try
        {
            if (TouchUiMode.IsActive(running)) Apply(running);
        }
        catch (Exception error)
        {
            log?.LogWarning("TOUCH_UI reapply failed: " + error.Message);
        }
    }

    private static void Apply(string mode)
    {
        if (!TouchUiMode.IsActive(mode)) return;
        PlatformSettings.s_input = InputCategory.Touch;
        if (TouchUiMode.UsesPhoneScreen(mode)) PlatformSettings.s_screen = ScreenCategory.Phone;
        else if (TouchUiMode.UsesTabletScreen(mode)) PlatformSettings.s_screen = ScreenCategory.Tablet;
        else PlatformSettings.s_screen = ScreenCategory.PC;

        // Clear cached resolution on UniversalInputManager's static PlatformDependentValue<bool> flags in case anything
        // read them before RecomputeDeviceSettings ran.
        ResetCachedValue(UniversalInputManager.IsTouchDevice);
        ResetCachedValue(UniversalInputManager.UsePhoneUI);
        var input = UniversalInputManager.Get();
        if (input != null && UpdateTouchModeMethod != null) UpdateTouchModeMethod.Invoke(input, null);
    }

    private static void ResetCachedValue(PlatformDependentValue<bool> value)
    {
        if (value == null || ResolvedField == null) return;
        ResolvedField.SetValue(value, false);
    }

    internal static void Attach(UIBButton plank)
    {
        if (settings == null) throw new InvalidOperationException("touch UI settings unavailable");
        NativeButtonKit.Fit(plank, 1f);
        plank.AddEventListener(UIEventType.RELEASE, _ => Cycle());
        button = plank;
        Sync();
    }

    internal static void Sync()
    {
        try
        {
            if (button != null && settings != null)
                button.SetText(TouchUiMode.Label(running, settings.Mode));
        }
        catch (Exception error)
        {
            log?.LogWarning("TOUCH_UI sync: " + error.Message);
        }
    }

    private static void Cycle()
    {
        try
        {
            if (settings == null) return;
            string next = TouchUiMode.Next(settings.Mode);
            settings.Set(next);
            log?.LogInfo("TOUCH_UI next=" + next + " running=" + running + " applies=next-start");
        }
        catch (Exception error)
        {
            log?.LogWarning("TOUCH_UI not saved: " + error.Message);
        }
        Sync();
    }
}
