using SabberStoneCore.Enums;
using SabberStoneCore.Model;

if (args.SequenceEqual(new[] { "--synthetic" })) { SyntheticCatalog.Run(); return; }
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SOLOSTONE_CLASSIC_MATCH_CACHE")))
    throw new InvalidOperationException("Set SOLOSTONE_CLASSIC_MATCH_CACHE to the local v2 catalog.");
if (args.SequenceEqual(new[] { "--installed-tables" })) {
    // Exercise the runtime entry point using the same two locally extracted DBF tables as the client.
    var source = System.Xml.Linq.XDocument.Load(Environment.GetEnvironmentVariable("SOLOSTONE_CLASSIC_MATCH_CACHE"));
    Environment.SetEnvironmentVariable("SOLOSTONE_CLASSIC_MATCH_CACHE", null);
    var catalog = new SabberStoneCore.Loader.InstalledClassicDefinitions();
    foreach (var e in source.Root.Elements("Entity")) {
        int dbf = (int)e.Attribute("ID");
        string id = (string)e.Attribute("CardID");
        string Text(int tag) => e.Elements("Tag").FirstOrDefault(t => (int)t.Attribute("enumID") == tag)?.Value;
        catalog.AddCard(dbf, id, Text(185), Text(184));
        foreach (var t in e.Elements().Where(t => t.Attribute("value") != null)) {
            int tag = (int)t.Attribute("enumID");
            if (tag == 183 || (tag == 363 && (id == "VAN_EX1_170" || id == "VAN_EX1_522"))) continue;
            catalog.AddTag(dbf, tag, (int)t.Attribute("value"), t.Name.LocalName == "ReferencedTag");
        }
    }
    catalog.Install();
}
var rows = Cards.All.Where(c => c.Id.StartsWith("VAN_", StringComparison.Ordinal)).OrderBy(c => c.AssetId).ToArray();
Console.WriteLine($"Classic definitions={rows.Length} collectible={rows.Count(c => c.Collectible)}");
foreach (var card in rows.Where(c => !c.Implemented)) Console.WriteLine($"Unregistered {card.Type} {card.Id} collectible={card.Collectible}");
if (rows.Length != 503 || rows.Count(c => c.Collectible) != 382 || rows.Any(c => c.Collectible && !c.Implemented))
    throw new InvalidDataException("Classic catalog registration incomplete.");

ClassicScenarios.Run();
foreach (var card in rows.Where(c => c.Collectible)) {
    try { ClassicScenarios.PlayCollectible(card); }
    catch (Exception ex) { ClassicScenarios.Results[card.Id] = ex.ToString(); Console.WriteLine("FAIL " + card.Id + " " + ex.Message); }
}
foreach (var failure in ClassicScenarios.Results) Console.Error.WriteLine(failure);
Environment.ExitCode = ClassicScenarios.Results.Count == 0 ? 0 : 1;

var originals = Cards.All.ToDictionary(c => c.Id, StringComparer.Ordinal);
if (args.Length == 2 && args[0] == "--coverage") {
    var report = new List<string> { "card_id\tdbf_id\tset\ttype\tcollectible\tregistered\tbase_id\tbinding\tlegal_play" };
    foreach (var card in rows) {
        string baseId = SabberStoneCore.Loader.ClassicMatchCatalog.BaseId(card.Id);
        originals.TryGetValue(baseId, out var source);
        bool changedStats = source != null && (source.Cost != card.Cost || source.ATK != card.ATK || source.Health != card.Health);
        bool changedRules = source == null || !source.Implemented || card.Power != source.Power ||
            card.Charge != source.Charge || card.Poisonous != source.Poisonous ||
            !card.PlayRequirements.OrderBy(r => r.Key).SequenceEqual(source.PlayRequirements.OrderBy(r => r.Key)) ||
            new[] { "VAN_CS2_103", "VAN_EX1_145", "VAN_NEW1_008" }.Contains(card.Id);
        string binding = !card.Implemented ? "definition only" : changedRules ? "Classic rules or dependency" :
            changedStats ? "inherited rules, stat change" : "inherited rules";
        string play = !card.Collectible ? "n/a" : ClassicScenarios.Results.ContainsKey(card.Id) ? "failed" : "passed";
        report.Add($"{card.Id}\t{card.AssetId}\t{(int)card.Set}\t{card.Type}\t{card.Collectible}\t{card.Implemented}\t{baseId}\t{binding}\t{play}");
    }
    File.WriteAllLines(args[1], report);
}
Console.WriteLine($"Collectible plays passed: {rows.Count(c => c.Collectible && !ClassicScenarios.Results.ContainsKey(c.Id))}/382");
