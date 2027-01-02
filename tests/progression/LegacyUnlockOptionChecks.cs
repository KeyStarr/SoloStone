using BepInEx.Configuration;

internal static class LegacyUnlockOptionChecks
{
    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "hs-unlock-adventures-option-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "settings.cfg");
            var file = new ConfigFile(path, false);
            var option = new LegacyUnlockSettings(file);
            if (option.Enabled) throw new Exception("Unlock All Adventures must default off");
            option.Set(true);
            if (!new LegacyUnlockSettings(new ConfigFile(path, false)).Enabled) throw new Exception("Unlock All Adventures on did not persist");
            option.Set(false);
            if (new LegacyUnlockSettings(new ConfigFile(path, false)).Enabled) throw new Exception("Unlock All Adventures off did not persist");
            // A failed write restores the in-memory choice and the config policy; the previous durable setting survives.
            File.Delete(path); Directory.CreateDirectory(path);
            try { option.Set(true); throw new Exception("Expected config write failure"); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            if (option.Enabled || !file.SaveOnConfigSet) throw new Exception("Failed save changed the unlock setting or config policy");
            Console.WriteLine("PASS Unlock All Adventures default off, on/off persistence, failed save rollback");
        }
        finally { Directory.Delete(root, true); }
    }
}
