using System.Xml.Linq;
using System.Xml.Serialization;

// V37 carries the player's AI opponent deck book as an opaque, bounded XML string. It must round-trip, survive a
// worker commit, and older V36 saves must upgrade with their .v36.bak before any book exists.
internal static class NpcDeckBookProfileChecks
{
    private const string Book = "<NpcDeckBook><Version>1</Version><Changes><Change><Id>npc-pure-paladin</Id><Format>Standard</Format>"
        + "<Kind>edit</Kind><MatchWeight>7</MatchWeight></Change></Changes></NpcDeckBook>";

    private static LocalProfileData ReadData(string path)
    {
        using var stream = File.OpenRead(path);
        return (LocalProfileData)new XmlSerializer(typeof(LocalProfileData)).Deserialize(stream);
    }

    private static void WriteData(string path, LocalProfileData data)
    {
        using var stream = File.Create(path);
        new XmlSerializer(typeof(LocalProfileData)).Serialize(stream, data);
    }

    internal static void Run(string root)
    {
        string path = Path.Combine(root, "npc-deck-book.xml");
        using (var p = new LocalProfile(path))
        {
            p.CommitNpcDeckBookNow(Book);
            Check(p.NpcDeckBookXml == Book, "AI deck book committed");
            string second = Book.Replace("<MatchWeight>7</MatchWeight>", "<MatchWeight>9</MatchWeight>");
            var prepared = p.PrepareNpcDeckBook(second);
            var task = p.BeginPreparedNpcDeckBookCommit(prepared);
            var written = task.GetAwaiter().GetResult();
            p.CompletePreparedNpcDeckBook(prepared, written);
            Check(p.NpcDeckBookXml == second, "AI deck book background commit applies on completion");
            string huge = new string('x', LocalProfile.MaximumNpcDeckBookCharacters + 1);
            bool rejected = false;
            try { p.PrepareNpcDeckBook(huge); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && p.NpcDeckBookXml == second, "oversized AI deck book is rejected without changing the save");
        }
        using (var reopened = new LocalProfile(path))
            Check(reopened.NpcDeckBookXml.StartsWith("<NpcDeckBook>"), "AI deck book survives reopening the profile");

        // Turn that same save into a valid V36 save (the only V37 field is the book), then upgrade it.
        XDocument parsed = XDocument.Load(path);
        parsed.Root.Elements("NpcDeckBookXml").Remove();
        parsed.Root.Element("Version").Value = "36";
        parsed.Save(path);
        using (var upgraded = new LocalProfile(path))
        {
            Check(upgraded.NpcDeckBookXml == null && ReadData(path).Version == LocalProfile.SaveVersion,
                "V36 upgrades to V37 with an empty AI deck book");
            Check(File.Exists(path + ".v36.bak"), "V36 upgrade keeps the .v36.bak rollback copy");
        }
        Console.WriteLine("PASS AI deck book profile: V37 round-trip, background commit and V36 backup");
    }

    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
