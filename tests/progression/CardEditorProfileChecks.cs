using SabberStoneCore.Model;

// Card editor edits belong to the save. The profile's Snapshot must carry them through every unrelated commit:
// before this check, any later commit silently dropped the rows.
internal static class CardEditorProfileChecks
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    internal static void Run(string root)
    {
        string dir = Path.Combine(root, "card-editor-profile");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "profile.xml");
        CardOverrides.Load(null);

        using (var profile = new LocalProfile(path))
        {
            profile.PersistNewProfile(new ProfileOptions());
            Check(CardOverrides.Set("CS2_182", 1, null, null), "changing Yeti's cost");
            Check(CardOverrides.SetEffect("CS2_182", "damage:4", 6, 4), "changing an actual effect slot");
            profile.SaveCardEdits(CardOverrides.Snapshot());
            Check(profile.CardEdits.Count == 1 && profile.CardEdits[0].Cost == 1
                && profile.CardEdits[0].Effects.Count == 1 && profile.CardEdits[0].Effects[0].Key == "damage:4"
                && profile.CardEdits[0].Effects[0].Value == 6,
                "saved edits are on the open profile");

            // Any ordinary profile change takes Snapshot() and commits it. It must not erase the card edits.
            profile.SetNpcDifficulty("easy");
            Check(profile.CardEdits.Count == 1 && profile.CardEdits[0].Cost == 1
                && profile.CardEdits[0].Effects.Count == 1 && profile.CardEdits[0].Effects[0].Key == "damage:4"
                && profile.CardEdits[0].Effects[0].Value == 6,
                "an unrelated profile commit keeps the card edits in memory");
        }

        string xml = File.ReadAllText(path);
        Check(xml.Contains("<CardOverrides>") && xml.Contains("<Key>damage:4</Key>") && xml.Contains("<Value>6</Value>"),
            "the card row and its actual effect slot are written into the save file");
        Check(!xml.Contains("<Text>") && !xml.Contains("<TextLocale>"),
            "the save holds no separately editable description text");

        using (var reopened = new LocalProfile(path))
        {
            Check(reopened.CardEdits.Count == 1 && reopened.CardEdits[0].Cost == 1
                && reopened.CardEdits[0].Effects.Count == 1 && reopened.CardEdits[0].Effects[0].Key == "damage:4"
                && reopened.CardEdits[0].Effects[0].Value == 6,
                "card edits survive a restart");
            CardOverrides.Load(reopened.CardEdits);
            Check(Cards.FromId("CS2_182").EffectValue("damage:4", 4) == 6,
                "the reopened actual effect slot is live on the engine card definition");
        }
        CardOverrides.Load(null);
        Console.WriteLine("PASS card editor edits on the save: effect slots survived an unrelated commit and reopened");
    }
}
