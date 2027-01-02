using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// The adventures this build ships, embedded as SoloStone.Legacy.<id>-v<n>.json and parsed once, on first use.
internal static class LegacyCatalog
{
    private const string Prefix = "SoloStone.Legacy.";
    private static readonly Lazy<IReadOnlyList<LegacyAdventure>> all = new Lazy<IReadOnlyList<LegacyAdventure>>(Load);

    internal static IReadOnlyList<LegacyAdventure> All => all.Value;
    internal static LegacyAdventure ForAdventure(int adventure) => All.FirstOrDefault(a => a.Adventure == adventure);
    internal static LegacyAdventure ForWing(int wing) => All.FirstOrDefault(a => a.Wings.Contains(wing));
    internal static LegacyAdventure ForScenario(int scenario) => All.FirstOrDefault(a => a.Find(scenario) != null);

    private static IReadOnlyList<LegacyAdventure> Load()
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = EmbeddedJson.Parse;
        var assembly = Assembly.GetExecutingAssembly();
        var adventures = new List<LegacyAdventure>();
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
            using (Stream stream = assembly.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream))
            {
                var adventure = LegacyAdventure.Parse(reader.ReadToEnd());
                if (adventure.ResourceName != name) throw new InvalidDataException(name + " holds " + adventure.ResourceName);
                adventures.Add(adventure);
            }
        return adventures;
    }
}
