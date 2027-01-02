#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;

// Opponents of a past point in time (EraCatalog): the era's known archetypes from data/npc/era-decks-v1.json, plus decks
// EraBrewer builds from the same card pool. They play in the Wild slot, so their ids start with npc-wild-.
public static class EraDecks
{
    public const string ResourceName = "SoloStone.Npc.era-decks-v1.json";
    public const int BrewsPerClass = 3, CasualBrewsPerClass = 2;
    // The home-made half of the field changes after this many Wild matches; the period decks stay.
    public const int MatchesPerBrew = 10;

    public static string IdPrefix(string eraId) => "npc-wild-era-" + EraCatalog.Required(eraId).Id + "-";

    public static bool IsEraDeck(string deckId) => deckId != null && deckId.StartsWith("npc-wild-era-", StringComparison.Ordinal);

    // The period decks of one era. Lists are written for the cards of their own eras only, so every card must be legal there.
    public static IReadOnlyList<NpcDeckEntry> Period(string json, string eraId)
    {
        string prefix = IdPrefix(eraId);
        var decks = new List<NpcDeckEntry>();
        foreach (object value in NpcWorldJson.List(NpcWorldJson.Object(NpcWorldJson.Parse(json)), "decks"))
        {
            var row = NpcWorldJson.Object(value);
            if (!NpcWorldJson.Strings(row, "eras", true).Contains(eraId)) continue;
            string name = NpcWorldJson.Text(row, "name");
            var heroClass = ParseClass(NpcWorldJson.Text(row, "class"));
            var archetype = (DeckArchetype)Enum.Parse(typeof(DeckArchetype), NpcWorldJson.Text(row, "archetype"), true);
            int tier = NpcWorldJson.Integer(row, "tier");
            if (tier < 1 || tier > 3) throw new InvalidDataException("Era deck tier out of range: " + name);
            var cards = NpcWorldJson.Object(row["cards"]).Select(pair => new NpcDeckCard(pair.Key, checked((int)(long)pair.Value))).ToArray();
            var outside = cards.FirstOrDefault(card => !EraCatalog.IsLegal(eraId, card.Id));
            if (outside != null) throw new InvalidDataException(name + " plays " + outside.Id + ", which " + eraId + " does not have.");
            decks.Add(new NpcDeckEntry(prefix + Slug(name), 1, name, heroClass.ToString(), HeroFor(heroClass), "recipe:era-" + Slug(name), "admitted", null,
                new NpcDeckTags(archetype, tier, archetype == DeckArchetype.Combo ? 4 : archetype == DeckArchetype.Control ? 3 : 2,
                    archetype == DeckArchetype.Combo ? 2 : archetype == DeckArchetype.Control ? 1 : 0, 3,
                    tier == 1 ? LadderBand.Silver : LadderBand.Bronze, tier == 3 ? LadderBand.Diamond : LadderBand.Legend),
                null, cards, Array.Empty<NpcDeckSideboard>()));
        }
        return decks;
    }

    // Everything an era's opponents play. Deterministic per (era, seed).
    public static NpcDeckLibrary Library(string json, string eraId, long seed)
    {
        var era = EraCatalog.Required(eraId);
        var decks = Period(json, eraId).ToList();
        var staples = EraBrewer.Staples(json, eraId);
        foreach (string hero in LocalCoreProgression.Heroes)
        {
            var heroClass = LocalDecks.HeroClass(hero);
            if (!EraCatalog.HasClass(eraId, heroClass)) continue;
            decks.AddRange(EraBrewer.Brew(eraId, hero, BrewsPerClass, CasualBrewsPerClass, StableSeed.Derive(seed, era.Index, (int)heroClass), staples));
        }
        return new NpcDeckLibrary(1, 1, "wild", decks);
    }

    internal static CardClass ParseClass(string name) => (CardClass)Enum.Parse(typeof(CardClass), name);
    internal static string HeroFor(CardClass heroClass) => LocalCoreProgression.Heroes.First(hero => LocalDecks.HeroClass(hero) == heroClass);

    internal static string Slug(string text)
    {
        var slug = new StringBuilder();
        foreach (char c in text.ToLowerInvariant())
            if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') slug.Append(c);
            else if (c != '\'' && slug.Length != 0 && slug[slug.Length - 1] != '-') slug.Append('-');
        return slug.ToString().TrimEnd('-');
    }
}
#endif
