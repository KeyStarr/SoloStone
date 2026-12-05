// The adventures' selected chapter (plugin/adventure/AdventureMissionRules.cs). Lab 2026-11-24: a Dalaran Heist chapter (3005)
// was still selected when Tombs of Terror was chosen, the book opened on its map page and cleared it, Play there started the
// first chapter, and the run's final Play refused the loadout because the selected chapter was empty.
internal static class AdventureMissionRulesTests
{
    // AdventureDbId DALARAN 438 / ULDUM 513; AdventureModeDbId DUNGEON_CRAWL 5 / DUNGEON_CRAWL_HEROIC 7 (the client's enums);
    // ScenarioDbId DALA_01_BANK 3005, ULDA_CITY 3428, ULDA_DESERT 3429.
    private const int Heist = 438, Tombs = 513, Normal = 5, Heroic = 7, Bank = 3005, City = 3428, Desert = 3429;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("TEST: adventure chapter: " + message);
    }

    internal static void Run()
    {
        var wins = new Dictionary<long, long[]>();
        for (long chapter = 309; chapter <= 312; chapter++)
        {
            Check(!AdventureMissionRules.TombsFinaleUnlocked(wins), "finale awaits all four chapters");
            wins[chapter] = new long[] { 1 };
        }
        Check(AdventureMissionRules.TombsFinaleUnlocked(wins), "four Plague Lords unlock the finale");
        var heroicWins = new Dictionary<long, long[]> { [309] = new long[] { 1 } };
        Check(AdventureMissionRules.WingProgress(1, wins, heroicWins) == 3, "both difficulties completed in the first wing");
        Check(AdventureMissionRules.WingProgress(2, wins, heroicWins) == 2, "normal completion opens heroic in that wing");
        Check(AdventureMissionRules.WingProgress(5, wins, heroicWins) == 1, "other wings do not grant heroic access to the finale");
        Check(!AdventureMissionRules.TombsFinaleUnlocked(heroicWins), "the heroic finale requires four heroic wins");

        // Choosing an adventure.
        Check(AdventureMissionRules.Kept(Bank, Heist, Normal, Tombs, Normal) == 0, "a Heist chapter is dropped when Tombs is chosen");
        Check(AdventureMissionRules.Kept(City, Tombs, Normal, Heist, Normal) == 0, "a Tombs chapter is dropped when the Heist is chosen");
        Check(AdventureMissionRules.Kept(City, Tombs, Normal, Tombs, Heroic) == 0, "a Normal chapter is dropped for the same adventure's Heroic");
        Check(AdventureMissionRules.Kept(Desert, Tombs, Normal, Tombs, Normal) == Desert, "a chapter of the chosen adventure and mode stays");
        Check(AdventureMissionRules.Kept(Bank, Heist, Normal, Heist, Normal) == Bank, "the Endless Dungeon's entry keeps the bank");
        Check(AdventureMissionRules.Kept(Bank, 0, 0, Heist, Normal) == 0, "a chapter the client has no record of is dropped");
        Check(AdventureMissionRules.Kept(0, 0, 0, Tombs, Normal) == 0, "no chapter stays none");

        // The book's Play.
        Check(AdventureMissionRules.ForPlay(0, City) == City, "Play on the map page selects the chapter the button was enabled for");
        Check(AdventureMissionRules.ForPlay(Desert, City) == Desert, "Play on a chapter page keeps that chapter");
        Check(AdventureMissionRules.ForPlay(0, 0) == 0, "nothing to start stays nothing");

        // The lab sequence end to end: the Heist's bank chapter, then Tombs chosen, the map page, Play.
        int selected = AdventureMissionRules.Kept(Bank, Heist, Normal, Tombs, Normal);
        int locked = AdventureMissionRules.ForPlay(selected, City);
        Check(locked == City, "the run locks in the chapter the book started, not an empty one");
        Console.WriteLine("PASS adventure chapter: another adventure's chapter dropped, the map page's Play selects its chapter");
    }
}
