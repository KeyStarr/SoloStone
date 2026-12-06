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
            if (option.Mode != TouchUiMode.Off) throw new Exception("Touch UI must default to Off");
            option.Set("phone");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Phone)
                throw new Exception("Touch UI Phone setting did not persist");
            option.Set(" TABLET ");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Tablet)
                throw new Exception("Touch UI Tablet setting did not persist");
            option.Set("bogus");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Off)
                throw new Exception("Unknown Touch UI value did not normalize to Off");
            // A failed write restores the in-memory choice and the config policy; the previous durable setting survives.
            File.Delete(path); Directory.CreateDirectory(path);
            try { option.Set(TouchUiMode.Phone); throw new Exception("Expected config write failure"); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            if (option.Mode != TouchUiMode.Off || !file.SaveOnConfigSet)
                throw new Exception("Failed save changed Touch UI setting or config policy");
            Console.WriteLine("PASS Touch UI default Off, mode persistence, normalization, failed save rollback");
        }
        finally { Directory.Delete(root, true); }
    }
}
