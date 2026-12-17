using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// Plugin-only. The run modes this build ships: data/runs/*.json, embedded as SoloStone.Runs.<id>-v<n>.json and parsed with
// the strict EmbeddedJson parser once, on first use. A definition that fails to parse fails loudly: it is shipped data.
internal static class RunCatalog
{
    private const string Prefix = "SoloStone.Runs.";
    private static readonly Lazy<IReadOnlyList<RunDefinition>> all = new Lazy<IReadOnlyList<RunDefinition>>(Load);

    // Test seam (CI suites only): stands in for the shipped catalog, for example with a shipped adventure paused. Null
    // restores the embedded catalog.
    internal static IReadOnlyList<RunDefinition> TestOverride;

    internal static IReadOnlyList<RunDefinition> All => TestOverride ?? all.Value;

    // The run mode whose client scenario this is (Dungeon Run: 2663), or null.
    internal static RunDefinition ForScenario(int scenario) =>
        scenario == 0 ? null : All.FirstOrDefault(d => d.Client.Scenario == scenario || d.ChapterFor(scenario) != null);

    internal static RunDefinition ForBonusScenario(int scenario) =>
        scenario == 0 ? null : All.FirstOrDefault(definition => definition.BonusChallenge != null && definition.BonusChallenge.Scenario == scenario);

    internal static RunDefinition ForAdventure(int adventure) =>
        adventure == 0 ? null : All.FirstOrDefault(definition => definition.Client.Adventure == adventure);

    // The run mode that owns this client save key (its server or its client key), or null. Key 0 is no key.
    internal static RunDefinition ForSaveKey(int key) =>
        key == 0 ? null : All.FirstOrDefault(definition => definition.Client.ServerKey == key || definition.Client.ClientKey == key);

    // A client save batch that writes any key of a paused run mode is refused whole, before anything in it is written: the
    // client is told the batch failed, so writing its other requests first would commit part of a refused batch.
    internal static bool WritesPausedRun(IEnumerable<int> keys) =>
        keys != null && keys.Any(key => ForSaveKey(key) is { } definition && !definition.Enabled);

    private static IReadOnlyList<RunDefinition> Load()
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = EmbeddedJson.Parse;
        var assembly = Assembly.GetExecutingAssembly();
        var definitions = new List<RunDefinition>();
        var saveKeys = new HashSet<int>();
        var scenarios = new HashSet<int>();
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
        {
            using (Stream stream = assembly.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream))
            {
                RunDefinition definition = RunDefinition.Parse(reader.ReadToEnd());
                if (definition.ResourceName != name) throw new InvalidDataException(name + " holds " + definition.ResourceName);
                if (definitions.Any(d => d.Id == definition.Id || d.Client.Adventure == definition.Client.Adventure))
                    throw new InvalidDataException(name + ": duplicate adventure or run id.");
                foreach (int scenario in definition.Scenarios())
                    if (!scenarios.Add(scenario))
                        throw new InvalidDataException(name + ": scenario " + scenario + " belongs to two run modes");
                if (definition.BonusChallenge != null && !scenarios.Add(definition.BonusChallenge.Scenario))
                    throw new InvalidDataException(name + ": bonus scenario " + definition.BonusChallenge.Scenario + " belongs to two run modes");
                foreach (int key in new[] { definition.Client.ServerKey, definition.Client.ClientKey })
                    if (!saveKeys.Add(key)) throw new InvalidDataException(name + ": duplicate run save key " + key);
                definitions.Add(definition);
            }
        }
        // The reward table loads with the definitions it pays (#27): every shipped round has a row, and no row — paid under
        // any pace a save can carry — exceeds the receipt amount cap a paid receipt must fit (LocalProfile's validation).
        RunRewardTable rewards = RunRewardTable.Rewards();
        rewards.CheckPayoutBounds(GrindTiers.All, LocalProfile.MaximumRunRewardAmount);
        foreach (RunDefinition definition in definitions)
            rewards.CheckCoverage(definition.Rounds.Count);
        return definitions;
    }
}
