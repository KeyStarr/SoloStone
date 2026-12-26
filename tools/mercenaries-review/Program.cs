using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using SoloStone.Mercenaries.Content;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 2 && args[0] == "inventory")
            {
                using var input = File.OpenRead(args[1]);
                var catalog = MercenariesContentCatalog.Read(input);
                // Deliberately not a review ledger. A reviewer must inspect
                // independent evidence and explicitly approve each digest.
                var candidates = new XElement("mercenariesReviewCandidates", new XAttribute("schema", "1"),
                    catalog.Rows.OrderBy(r => r.Kind).ThenBy(r => r.Id).Select(r => new XElement("candidate",
                        new XAttribute("kind", r.Kind), new XAttribute("id", r.Id),
                        new XAttribute("origin", r.Origin), new XAttribute("fidelity", r.Fidelity),
                        new XAttribute("review", r.ReviewKey),
                        new XAttribute("digest", MercenariesProvenanceLedger.Fingerprint(r)))));
                Console.WriteLine(candidates);
                return 0;
            }
            if (args.Length == 4 && args[0] == "verify")
            {
                using var input = File.OpenRead(args[1]);
                using var ledgerInput = File.OpenRead(args[2]);
                var ledger = MercenariesProvenanceLedger.Read(ledgerInput, args[3]);
                return Verify(MercenariesContentCatalog.Read(input), ledger) ? 0 : 2;
            }
            if (args.Length >= 5 && args[0] == "assemble")
            {
                using var ledgerInput = File.OpenRead(args[1]);
                var ledger = MercenariesProvenanceLedger.Read(ledgerInput, args[2]);
                string destination = args[3];
                if (File.Exists(destination)) throw new IOException("Destination already exists.");
                // Assemble only manually normalized schema-1 XML fragments.
                // No original C# is executed or parsed, and no client data is imported.
                var root = new XElement("mercenaries", new XAttribute("schema", "1"));
                long bytes = 0;
                foreach (string fragment in args.Skip(4))
                {
                    using var source = File.OpenRead(fragment);
                    bytes += source.Length;
                    if (bytes > 4_000_000) throw new FormatException("Candidate fragments exceed size limit.");
                    using var reader = XmlReader.Create(source, new XmlReaderSettings {
                        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4_000_000,
                        IgnoreComments = true, IgnoreProcessingInstructions = false
                    });
                    var document = XDocument.Load(reader);
                    var part = document.Root;
                    if (part == null || part.Name != "mercenaries" || document.Nodes().Any(n => n != part && (!(n is XText outside) || n is XCData || !string.IsNullOrWhiteSpace(outside.Value)))
                        || part.Attributes().Count() != 1 || (string)part.Attribute("schema") != "1"
                        || part.Nodes().Any(n => !(n is XElement) && (!(n is XText t) || n is XCData || !string.IsNullOrWhiteSpace(t.Value))))
                        throw new FormatException("Invalid normalized candidate fragment.");
                    root.Add(part.Elements());
                }
                using var combined = new MemoryStream();
                root.Save(combined);
                combined.Position = 0;
                if (!Verify(MercenariesContentCatalog.Read(combined), ledger)) return 2;
                combined.Position = 0;
                using var output = File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                combined.CopyTo(output);
                return 0;
            }
            Console.Error.WriteLine("Usage: inventory <manifest> | verify <manifest> <trusted-ledger> <trusted-sha256> | assemble <trusted-ledger> <trusted-sha256> <new-output> <normalized-fragments...>");
            return 1;
        }
        catch (Exception e) when (e is FormatException || e is IOException || e is XmlException || e is UnauthorizedAccessException)
        {
            // Avoid echoing arbitrary private paths or source content.
            Console.Error.WriteLine("Unable to process the local Mercenaries review input (" + e.GetType().Name + ").");
            return 1;
        }
    }

    private static bool Verify(MercenariesContentCatalog catalog, MercenariesProvenanceLedger ledger)
    {
        var blocked = catalog.Rows.Where(r => !ledger.IsApproved(r)).ToArray();
        foreach (var row in blocked) Console.Error.WriteLine("Blocked " + row.Kind + " " + row.Id + ": not independently reviewed for these exact values.");
        Console.Error.WriteLine((catalog.Rows.Count - blocked.Length) + " of " + catalog.Rows.Count
            + " rows have pinned provenance. Gameplay effect admission remains separate.");
        // Empty manifests do not represent an approved playable catalog.
        return catalog.Rows.Count > 0 && blocked.Length == 0;
    }
}
