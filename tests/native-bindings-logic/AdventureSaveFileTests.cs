using System.Text;

// The profile's adventure save (plugin/adventure/AdventureSaveFile.cs): the service's state and the client's own adventure keys
// survive a restart, a write is atomic, and a broken file is kept aside and never stops the client.
internal static class AdventureSaveFileTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("TEST: adventure save: " + message);
    }

    internal static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "solostone-adventure-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string profile = Path.Combine(dir, "profile.json");
            string path = AdventureSaveFile.PathFor(profile);
            Check(path == profile + ".dungeon.json", "the file sits next to the profile");
            var warnings = new List<string>();

            var save = new AdventureSaveFile(path, warnings.Add);
            Check(save.ServiceState == "" && save.ClientSubkeys(56).Count == 0 && !File.Exists(path), "a new profile starts empty, nothing written");
            Check(save.ClientWrote(56, 186, new long[] { 1 }), "a client write is kept");
            Check(!save.ClientWrote(56, 186, new long[] { 1 }), "the same write again changes nothing");
            save.ClientWrote(532, 7, new long[] { -3, 0, 9_000_000_000 });
            save.ClientWrote(56, 384, new long[0]);
            string state = "{\"run\":\"a \\\"quoted\\\" \\ line\nnext\ttab\"}";
            save.SaveServiceState(state);
            Check(!File.Exists(path + ".tmp"), "the temp file is gone after the write");

            var again = new AdventureSaveFile(path, warnings.Add);
            Check(again.ServiceState == state, "the service state comes back byte for byte");
            Check(again.ClientSubkeys(56)[186].SequenceEqual(new long[] { 1 }), "client key 56 comes back");
            Check(again.ClientSubkeys(56)[384].Length == 0, "an empty value comes back empty");
            Check(again.ClientSubkeys(532)[7].SequenceEqual(new long[] { -3, 0, 9_000_000_000 }), "negative and large values come back");
            Check(again.ClientSubkeys(55).Count == 0, "server keys are never stored here");
            Check(warnings.Count == 0, "no warning for a good file");

            Directory.CreateDirectory(path + ".tmp");
            static void Refused(Action write)
            {
                try { write(); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return; }
                throw new InvalidOperationException("A blocked save unexpectedly succeeded.");
            }
            Refused(() => again.SaveServiceState("replacement"));
            Refused(() => again.ClientWrote(90, 9, new long[] { 42 }));
            Check(again.ServiceState == state && again.ClientSubkeys(90).Count == 0, "a failed write preserves the previous state");
            Directory.Delete(path + ".tmp");
            again.SaveServiceState("replacement");
            Check(again.ClientWrote(90, 9, new long[] { 42 }), "the same refused choice can be saved on retry");
            var retried = new AdventureSaveFile(path);
            Check(retried.ServiceState == "replacement" && retried.ClientSubkeys(90)[9].Single() == 42, "retry survives restart");

            File.WriteAllText(path, "{\"version\":1,\"service\":\"x\",\"client\":{\"56\":{\"1\":[1,}}}", Encoding.UTF8);
            var broken = new AdventureSaveFile(path, warnings.Add);
            Check(broken.ServiceState == "" && broken.ClientSubkeys(56).Count == 0, "a broken file starts empty");
            Check(warnings.Count == 1 && !File.Exists(path) && Directory.GetFiles(dir, "profile.json.dungeon.json.bad-*").Length == 1,
                "it is kept aside, with a warning");
            File.WriteAllText(path, "{\"version\":2,\"service\":\"\",\"client\":{}}", Encoding.UTF8);
            new AdventureSaveFile(path, warnings.Add);
            Check(warnings.Count == 2, "an unknown version is not read");
        }
        finally { Directory.Delete(dir, true); }
        Console.WriteLine("PASS adventure save file: per-profile file, round trip, atomic write, broken file kept aside");
    }
}
