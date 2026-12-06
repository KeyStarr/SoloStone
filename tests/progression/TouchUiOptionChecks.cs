using BepInEx.Configuration;

internal static class TouchUiOptionChecks
{
    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "hs-touch-ui-option-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "settings.cfg");
            var file = new ConfigFile(path, false);
            var option = new TouchUiSettings(file);
            if (option.Mode != TouchUiMode.Desktop) throw new Exception("UI Mode must default to Desktop");
            option.Set("phone");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Phone)
                throw new Exception("UI Mode Phone setting did not persist");
            option.Set(" TABLET ");
            if (new ConfigFile(path, false).Bind("Display", "UiMode", "", "").Value != "Tablet")
                throw new Exception("Expected normalized Tablet in [Display] UiMode");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Tablet)
                throw new Exception("UI Mode Tablet setting did not persist");
            option.Set("bogus");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Desktop)
                throw new Exception("Unknown UI Mode value did not normalize to Desktop");
            option.Set("Tablet");
            // A directory at the config path forces Save to fail.
            File.Delete(path); Directory.CreateDirectory(path);
            try { option.Set(TouchUiMode.Phone); throw new Exception("Expected config write failure"); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            if (option.Mode != TouchUiMode.Tablet || !file.SaveOnConfigSet)
                throw new Exception("Failed save changed UI Mode setting or config policy");
            Console.WriteLine("PASS UI Mode default Desktop, mode persistence, normalization, failed save rollback");
        }
        finally { Directory.Delete(root, true); }
    }
}
