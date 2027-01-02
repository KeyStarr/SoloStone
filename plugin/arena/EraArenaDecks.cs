#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SabberStoneCore.Loader;

public static class EraArenaDecks
{
    private const string IdPrefix = "npc-arena-era-";
    public const int DeckCount = 75;
    private static readonly double[] Skills = { 0.15, 0.35, 0.55, 0.75, 0.95 };

    // Arena opponents of an era: decks the draft bot makes under the same rules and card pool as the player's run, at mixed
    // skill and spread over the era's classes. Deterministic per (era, seed).
    public static ArenaDeckCatalog Catalog(string eraId, long seed)
    {
        var era = EraCatalog.Required(eraId);
        var rules = DraftRules.For(ArenaMode.Regular, DraftRules.CurrentVersion, eraId);
        var decks = new NpcDeckEntry[DeckCount];
        var quality = new Dictionary<string, double>(StringComparer.Ordinal);
        for (int i = 0; i < decks.Length; i++)
        {
            string hero = rules.Heroes[i / Skills.Length % rules.Heroes.Count];
            var draft = DraftBot.DraftPlain(rules, StableSeed.Derive(seed, 0x415245 /* ARE */, era.Index, i), Skills[i % Skills.Length], hero);
            string id = IdPrefix + eraId + "-" + (i + 1).ToString("000", CultureInfo.InvariantCulture);
            var curve = draft.LegendaryGroup.Synergy.Curve;
            decks[i] = new NpcDeckEntry(id, 1, "Arena Draft " + (i + 1), LocalDecks.HeroClass(hero).ToString(), hero, "arena-drafted", ArenaDeckCatalog.Admission, null,
                new NpcDeckTags(curve == ArenaDraftCurve.Aggro ? DeckArchetype.Aggro : curve == ArenaDraftCurve.Control ? DeckArchetype.Control : DeckArchetype.Midrange,
                    3, 3, 0, 3, LadderBand.Bronze, LadderBand.Legend),
                null, draft.Deck.GroupBy(card => card, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => new NpcDeckCard(group.Key, group.Count())).ToArray(), Array.Empty<NpcDeckSideboard>());
            quality[id] = draft.Quality;
        }
        return new ArenaDeckCatalog(new NpcDeckLibrary(1, 1, eraId, decks), quality);
    }
}
#endif
