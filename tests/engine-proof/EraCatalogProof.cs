using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;

// Past points in time (Loader.EraCatalog): which cards each holds, and that a match set in one rolls nothing else.
internal static class EraCatalogProof
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("era catalog: " + message);
    }

    internal static void Run()
    {
        Membership();
        KnownCards();
        Classes();
        MatchPool();
        Snapshot();
        Console.WriteLine("PASS era catalog: " + EraCatalog.All.Count + " eras, membership by date, known cards by name, match pools, snapshots");
    }

    private static Game NewGame(string era, GenerationFormat format = GenerationFormat.Standard)
    {
        var game = new Game(new GameConfig {
            RandomSeed = 5, StartPlayer = 1, Shuffle = false, SkipMulligan = true, Logging = false, History = true,
            FormatType = FormatType.FT_WILD, PoolFormat = format, Era = era,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_179"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_179"), 30).ToList() });
        game.StartGame();
        return game;
    }

    private static void Membership()
    {
        Check(EraCatalog.All.Select(e => e.Id).Distinct().Count() == EraCatalog.All.Count, "ids are unique");
        Check(EraCatalog.All.Select(e => e.Released).SequenceEqual(EraCatalog.All.Select(e => e.Released).OrderBy(d => d, StringComparer.Ordinal)),
            "eras are in release order");
        foreach (var era in EraCatalog.All)
        {
            var cards = EraCatalog.CardsOf(era.Id);
            Check(cards.All(c => c.Collectible && c.Implemented), era.Id + ": collectible and implemented");
            Check(cards.Select(c => c.Id).Distinct().Count() == cards.Count, era.Id + ": no duplicates");
            // No card may share its name with another: a Core or anniversary reprint would be a second copy of an old card.
            // (Other proofs in this process install test copies of real cards, with negative dbf ids.)
            var twice = cards.Where(c => c.AssetId > 0).GroupBy(c => c.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            Check(twice.Length == 0, era.Id + ": one printing per card, twice: " + string.Join(", ", twice));
            foreach (int set in era.Sets) Check(cards.Any(c => (int)c.Set == set), era.Id + ": set " + set + " has cards");
            Check(cards.Count > 380, era.Id + ": holds the launch sets, " + cards.Count);
        }
    }

    private static void KnownCards()
    {
        void Span(string name, string first, string last)
        {
            int from = EraCatalog.Required(first).Index, to = EraCatalog.Required(last).Index;
            foreach (var era in EraCatalog.All)
                Check(EraCatalog.CardsOf(era.Id).Any(c => c.Name == name) == (era.Index >= from && era.Index <= to),
                    name + " in " + era.Id + " should be " + (era.Index >= from && era.Index <= to));
        }
        Span("Fireball", "naxxramas", "darkmoon");
        Span("Zombie Chow", "naxxramas", "explorers");
        Span("Dr. Boom", "gvg", "explorers");
        Span("Emperor Thaurissan", "blackrock", "gadgetzan");
        Span("Reno Jackson", "explorers", "gadgetzan");
        Span("N'Zoth, the Corruptor", "old-gods", "kobolds");
        Span("Raza the Chained", "gadgetzan", "kobolds");
        Span("Shudderwock", "witchwood", "awakening");
        Span("Zephrys the Great", "uldum", "darkmoon");
        // Hall of Fame departures and the cards that replaced them.
        Span("Sylvanas Windrunner", "naxxramas", "gadgetzan");
        Span("Ragnaros the Firelord", "naxxramas", "gadgetzan");
        Span("Ice Block", "naxxramas", "kobolds");
        Span("Doomguard", "naxxramas", "rastakhan");
        Span("Mind Blast", "naxxramas", "shadows");
        Span("Leeroy Jenkins", "naxxramas", "awakening");
        Span("Baku the Mooneater", "witchwood", "rastakhan");
        Span("Icicle", "rastakhan", "darkmoon");
        Span("Siegebreaker", "uldum", "darkmoon");
        Span("Psychic Conjurer", "outland", "darkmoon");
        Span("Chaos Strike", "outland", "darkmoon");
    }

    private static void Classes()
    {
        foreach (var era in EraCatalog.All)
        {
            Check(EraCatalog.HasClass(era.Id, CardClass.MAGE) && !EraCatalog.HasClass(era.Id, CardClass.DEATHKNIGHT)
                && !EraCatalog.HasClass(era.Id, CardClass.NEUTRAL), era.Id + ": classes");
            Check(EraCatalog.HasClass(era.Id, CardClass.DEMONHUNTER) == EraCatalog.CardsOf(era.Id).Any(c => c.Class == CardClass.DEMONHUNTER),
                era.Id + ": Demon Hunter has cards exactly when it is playable");
        }
        foreach (string bad in new[] { null, "", "classic", "GVG" })
            try { EraCatalog.CardsOf(bad); throw new Exception("era catalog: accepted unknown era " + bad); }
            catch (ArgumentException) { }
    }

    private static void MatchPool()
    {
        foreach (var era in EraCatalog.All)
        {
            var game = NewGame(era.Id);
            foreach (PoolDestination destination in Enum.GetValues<PoolDestination>())
            {
                var pool = Cards.RandomPool(game, destination);
                Check(pool.All.Count > 350 && pool.All.All(c => EraCatalog.IsLegal(era.Id, c.Id)), era.Id + ": random pool stays in the era");
            }
            foreach (PoolScope scope in Enum.GetValues<PoolScope>())
            {
                var offered = OfflineCardPools.Candidates(game, CardClass.MAGE, new OfflinePoolFilter(scope: scope), 0);
                Check(offered.All(c => EraCatalog.IsLegal(era.Id, c.Id)), era.Id + ": " + scope + " Discover stays in the era");
            }
        }
        // The frozen lists older effects draw from are cut down to the era (Build-A-Beast).
        foreach (string id in new[] { "frozen-throne", "rastakhan" })
            foreach (string list in new[] { "Wild/Beasts/First", "Wild/Beasts/Second" })
            {
                var beasts = LegacyGenerationV1.Get(list, NewGame(id));
                Check(beasts.Count >= 3 && beasts.All(c => EraCatalog.IsLegal(id, c.Id)), id + ": " + list + " stays in the era");
                Check(LegacyGenerationV1.Get(list, NewGame(null)) == LegacyGenerationV1.Get(list), list + " is untouched without an era");
            }
        // Toki's "from the past" is what had rotated by then: Loatheb in the Witchwood, nothing before the first rotation.
        Check(EraCatalog.IsPlayable("naxxramas", "EX1_029") && EraCatalog.IsPlayable("naxxramas", "CORE_CS2_029") && !EraCatalog.IsLegal("naxxramas", "CORE_CS2_029"),
            "a deck may hold the Core printing of an era card; the match's own pool has one printing");
        Check(!EraCatalog.IsPlayable("naxxramas", "CORE_EX1_323"), "today's Lord Jaraxxus is another card");
        Check(!EraCatalog.IsPlayable("naxxramas", "CORE_LOOT_101") && EraCatalog.IsPlayable("kobolds", "CORE_LOOT_101"), "a Core printing follows its card's era");
        Check(!EraCatalog.IsPlayable("naxxramas", "no-such-card") && !EraCatalog.IsPlayable("naxxramas", null), "unknown cards are not playable");
        Check(EraCatalog.PastOf("explorers").Count == 0, "nothing had rotated before Standard");
        var past = EraCatalog.PastOf("witchwood");
        Check(past.Any(c => c.Name == "Loatheb") && past.All(c => !EraCatalog.IsLegal("witchwood", c.Id))
            && past.All(c => EraCatalog.All.Any(e => e.Index < EraCatalog.Find("witchwood").Index && EraCatalog.IsLegal(e.Id, c.Id))), "the Witchwood's past");
        try { NewGame("gvg", GenerationFormat.Wild); throw new Exception("era catalog: an era accepted the Wild pool"); }
        catch (InvalidOperationException) { }
        Check(NewGame(null).OfflinePools == OfflinePoolManifest.Installed, "no era keeps the installed pool");
    }

    private static void Snapshot()
    {
        var game = NewGame("gvg");
        var restored = Game.LoadSnapshot(game.SaveSnapshot());
        Check(restored.OfflinePools == OfflinePoolManifest.ForEra("gvg"), "a snapshot restores the era's pool");
        Check(game.Clone().OfflinePools == game.OfflinePools, "a clone keeps the era's pool");
        Check(OfflinePoolManifest.ForEra("gvg").Hash != OfflinePoolManifest.ForEra("naxxramas").Hash, "each era has its own hash");
    }
}
