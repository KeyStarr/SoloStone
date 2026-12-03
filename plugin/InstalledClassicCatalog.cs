#if ENGINE_SOURCE
using System;
using SabberStoneCore.Loader;

// Called once on the main thread after the client has loaded its own DBF tables.
internal static class InstalledClassicCatalog
{
    internal static void Configure()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SOLOSTONE_CLASSIC_MATCH_CACHE"))) return;
        var catalog = new InstalledClassicDefinitions();
        foreach (var card in GameDbf.Card.GetRecords())
        {
            string id = card.NoteMiniGuid;
            if (id != null && id.StartsWith("VAN_", StringComparison.Ordinal))
                catalog.AddCard(card.ID, id, card.Name?.GetString(), card.TextInHand?.GetString());
        }
        foreach (var record in GameDbf.CardTag.GetRecords())
            catalog.AddTag(record.CardId, record.TagId, record.TagValue, record.IsReferenceTag);
        catalog.Install();
    }
}
#endif
