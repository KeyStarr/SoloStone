using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Loader;

// Opponents of a past point in time: every era's period decks are legal there and nowhere name a later card, the brewer adds
// complete decks for every class of the era, all of it installs in the Wild slot, and the same seed gives the same decks.
internal static class EraSuite
{
    private static string Cards(NpcDeckEntry deck) => string.Join(",", deck.Cards.Select(card => card.Id + card.Count));

    internal static void Run()
    {
        string json = Program.Data("era-decks-v1.json");
        int period = 0, brews = 0;
        foreach (var era in EraCatalog.All)
        {
            var known = EraDecks.Period(json, era.Id);
            var library = EraDecks.Library(json, era.Id, 11);
            period += known.Count; brews += library.Decks.Count - known.Count;
            var problems = library.Validate();
            Program.Require(problems.Count == 0, era.Id + " Validate: " + string.Join("; ", problems.Take(5)));
            Program.Require(known.Count >= 6, era.Id + " has too few period decks: " + known.Count);
            Program.Require(known.Any(deck => deck.Tags.PowerTier == 1), era.Id + " has no top deck");
            foreach (string hero in LocalCoreProgression.Heroes)
            {
                string heroClass = LocalDecks.HeroClass(hero).ToString();
                int count = library.Decks.Count(deck => deck.Class == heroClass);
                Program.Require(EraCatalog.HasClass(era.Id, LocalDecks.HeroClass(hero)) ? count >= EraDecks.BrewsPerClass + EraDecks.CasualBrewsPerClass : count == 0,
                    era.Id + " " + heroClass + " decks: " + count);
            }
            foreach (var deck in library.Decks)
            {
                Program.Require(deck.IsWild && EraDecks.IsEraDeck(deck.Id) && deck.Id.Length <= 64, "era deck id: " + deck.Id);
                Program.Require(deck.Cards.Sum(card => card.Count) == 30, deck.Id + " size");
                var outside = deck.Cards.FirstOrDefault(card => !EraCatalog.IsLegal(era.Id, card.Id));
                Program.Require(outside == null, deck.Id + " plays " + outside?.Id);
                NpcDeckLibrary.ToLocalDeck(deck, deck.Name).Build();
            }
            Program.Require(library.Decks.Select(Cards).SequenceEqual(EraDecks.Library(json, era.Id, 11).Decks.Select(Cards)), era.Id + " is not deterministic");
            Program.Require(library.Decks.Select(Cards).Distinct().Count() == library.Decks.Count, era.Id + " holds the same deck twice");
            Program.Require(library.Decks.Count(deck => deck.Admission == "casual") > 0, era.Id + " has no Casual decks");
            var other = EraDecks.Library(json, era.Id, 12);
            Program.Require(!library.Decks.Skip(known.Count).Select(Cards).SequenceEqual(other.Decks.Skip(known.Count).Select(Cards)),
                era.Id + " another seed brews the same decks");
            Program.Require(library.Decks.All(deck => other.Find(deck.Id) == null || Cards(other.Find(deck.Id)) == Cards(deck)),
                era.Id + " one id names two different decks");
        }
        Install(json);
        Console.WriteLine("npc-world eras: " + EraCatalog.All.Count + " eras, " + period + " period decks, " + brews + " home-made decks");
    }

    private static void Install(string json)
    {
        var world = NpcWorld.Generate(new NpcWorldCatalogs(NpcDeckLibrary.Parse(Program.Data("decks-v1.json")), SkillCatalog.Parse(Program.Data("skills-v1.json")),
            PersonalityCatalog.Parse(Program.Data("personalities-v1.json")), NpcNotables.Parse(Program.Data("notables-v1.json")),
            NpcNameTables.Parse(Program.Data("names-v1.json")), NpcCosmeticPool.Parse(Program.Data("cosmetics-v1.json"))));
        try
        {
            NpcWorldRuntime.Install(world, new LadderMatchmaker(world));
            foreach (string id in new[] { EraCatalog.All[0].Id, EraCatalog.All[EraCatalog.All.Count - 1].Id })
            {
                NpcWorldRuntime.InstallWild(EraDecks.Library(json, id, 11));
                var casual = NpcWorldRuntime.WildCasual.Next(new CasualRequest(11, 0, 0, 1200, Array.Empty<PastEncounter>()));
                Program.Require(casual.Deck.Id.StartsWith(EraDecks.IdPrefix(id), StringComparison.Ordinal), id + " Casual met " + casual.Deck.Id);
                for (int match = 0; match < 12; match++)
                {
                    var encounter = NpcWorldRuntime.WildRanked.Next(new MatchRequest(StableSeed.Derive(11, match), match, 2 * match, 1000 + 80 * match, null, Array.Empty<PastEncounter>()));
                    Program.Require(encounter.Deck.Id.StartsWith(EraDecks.IdPrefix(id), StringComparison.Ordinal), id + " met " + encounter.Deck.Id);
                    NpcWorldRuntime.Begin(encounter);
                    Program.Require(NpcWorldHooks.ClassicPopulation != null
                        && NpcWorldHooks.ClassicPopulation().All(deck => deck.Cards.All(card => EraCatalog.IsLegal(id, card))), id + " the NPC expects cards of another time");
                    Program.Require(NpcWorldRuntime.DeckForId(encounter.Deck.Id)?.Id == encounter.Deck.Id, id + " deck does not resolve: " + encounter.Deck.Id);
                }
            }
            NpcWorldRuntime.InstallWild(NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json")));
            Program.Require(NpcWorldRuntime.WildRanked.World.Catalogs.Decks.Decks.All(deck => !EraDecks.IsEraDeck(deck.Id)), "switching the era off restores all of Wild");
        }
        finally { NpcWorldRuntime.Uninstall(); }
    }
}
