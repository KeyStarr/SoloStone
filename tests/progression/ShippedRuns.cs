// The shipped run definitions (data/runs/*.json, embedded in this assembly as RunCatalog loads them) as the behaviour
// checks need them. A definition carries an authored pause switch, "enabled": a maintainer sets it to false to pause a
// shipped adventure in a release. Checks of what an adventure does take a copy with the switch forced on (or off, for
// the pause checks), so pausing a shipped adventure leaves these suites green. Catalog routing checks still read
// RunCatalog itself, and none of them assumes the authored value.
internal static class ShippedRuns
{
    // The shipped adventure with this id, switched on whatever its file says.
    internal static RunDefinition Enabled(string id) =>
        Switched(RunCatalog.All.SingleOrDefault(definition => definition.Id == id) ?? throw new InvalidOperationException("no shipped run " + id), true);

    internal static RunDefinition Enabled(RunDefinition definition) => Switched(definition, true);

    internal static RunDefinition Paused(RunDefinition definition) => Switched(definition, false);

    // Re-reads the definition's own embedded file and overrides only the switch.
    private static RunDefinition Switched(RunDefinition definition, bool enabled)
    {
        using var resource = typeof(RunCatalog).Assembly.GetManifestResourceStream(definition.ResourceName)
            ?? throw new InvalidOperationException(definition.ResourceName + " is not embedded in the progression tests");
        var json = System.Text.Json.Nodes.JsonNode.Parse(resource);
        json["enabled"] = enabled;
        return RunDefinition.Parse(json.ToJsonString());
    }
}
