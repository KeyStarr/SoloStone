using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;

// Matches at a past point in time: the Arena queue drafts from the era's cards, the NPC expects the era's cards, and its
// guesses at hidden Secrets name only Secrets the era had.
internal static class EraOpponentTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception("EraOpponent: " + message); }
    private static string Data(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "npc", name));

    internal static void Run()
    {
        var world = NpcWorld.Generate(new NpcWorldCatalogs(NpcDeckLibrary.Parse(Data("decks-v1.json")), SkillCatalog.Parse(Data("skills-v1.json")),
            PersonalityCatalog.Parse(Data("personalities-v1.json")), NpcNotables.Parse(Data("notables-v1.json")),
            NpcNameTables.Parse(Data("names-v1.json")), NpcCosmeticPool.Parse(Data("cosmetics-v1.json"))));
        long slowest = 0;
        try
        {
            NpcWorldRuntime.Install(world, new LadderMatchmaker(world));
            foreach (var era in EraCatalog.All)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var catalog = EraArenaDecks.Catalog(era.Id, world.WorldSeed);
                slowest = Math.Max(slowest, clock.ElapsedMilliseconds);
                Check(catalog.Decks.Count == EraArenaDecks.DeckCount, era.Id + " catalog size " + catalog.Decks.Count);
                foreach (var deck in catalog.Decks)
                    Check(deck.Id.Length <= 64 && deck.Cards.All(card => EraCatalog.IsLegal(era.Id, card.Id)), deck.Id);
                int classes = catalog.Decks.Select(deck => deck.Class).Distinct().Count();
                Check(classes == DraftRules.For(ArenaMode.Regular, DraftRules.CurrentVersion, era.Id).Heroes.Count, era.Id + " classes " + classes);
                NpcWorldRuntime.InstallEraArena(catalog);
                var used = new List<string>();
                for (int wins = 0; wins < 5; wins++)
                {
                    var encounter = NpcWorldRuntime.EraArena.Next(new ArenaRequest(era.Index, wins, wins, 0, used, Array.Empty<string>()));
                    Check(!used.Contains(encounter.Deck.Id), era.Id + " repeats " + encounter.Deck.Id);
                    used.Add(encounter.Deck.Id);
                    NpcWorldRuntime.Begin(encounter);
                    Check(NpcWorldRuntime.DeckForId(encounter.Deck.Id)?.Build().Count == 30, encounter.Deck.Id + " does not build");
                    var expected = NpcWorldHooks.ClassicPopulation?.Invoke();
                    Check(expected != null && expected.Count != 0 && expected.All(deck => deck.Cards.All(card => EraCatalog.IsLegal(era.Id, card))), era.Id + " the NPC expects cards of another time");
                }
                foreach (var heroClass in new[] { CardClass.MAGE, CardClass.HUNTER, CardClass.PALADIN })
                {
                    string hero = EraDecks.HeroFor(heroClass);
                    var secrets = FairBotState.TrackerSecretPool(GenerationFormat.Standard, heroClass, hero, era.Id).Select(card => card.Id).ToArray();
                    Check(secrets.Length >= 3 && secrets.All(id => EraCatalog.IsLegal(era.Id, id)), era.Id + " " + heroClass + " secrets: " + string.Join(",", secrets));
                }
            }
        }
        finally { NpcWorldRuntime.Uninstall(); }
        Console.WriteLine("PASS era opponents: " + EraCatalog.All.Count + " Arena queues, population and Secrets of the era; slowest catalog " + slowest + " ms");
    }
}
