// The client keeps one selected mission (AdventureConfig.m_SelectedMission) for all adventures, and reads it two ways: the
// chapter book's Play button asks AdventureConfig.GetMission(), which falls back to the adventure's first chapter when nothing
// is selected, while the dungeon run's final "Play" (AdventureConfig.HasValidLoadoutForSelectedAdventure) reads the raw
// field. A Dalaran Heist chapter left in it opens the Tombs of Terror book on its map page, the map page clears it, Play on that
// page still starts the first chapter, and the run then refuses the loadout: the screen stays on the starting decks (lab,
// 2026-11-24). These rules keep the two readings the same. Pure (no client types), so the client-free suites run them.
internal static class AdventureMissionRules
{
    internal static bool TombsFinaleUnlocked(System.Collections.Generic.IReadOnlyDictionary<long, long[]> subkeys)
    {
        for (long chapter = 309; chapter <= 312; chapter++)
            if (subkeys == null || !subkeys.TryGetValue(chapter, out var wins) || wins == null || wins.Length == 0) return false;
        return true;
    }

    internal static int WingProgress(int chapter, System.Collections.Generic.IReadOnlyDictionary<long, long[]> normal,
        System.Collections.Generic.IReadOnlyDictionary<long, long[]> heroic)
    {
        long key = 308 + chapter;
        if (normal == null || !normal.TryGetValue(key, out var wins) || wins.Length == 0) return 1;
        return heroic != null && heroic.TryGetValue(key, out wins) && wins.Length > 0 ? 3 : 2;
    }

    /// <summary>The mission to keep when the player selects <paramref name="adventure"/> and <paramref name="mode"/>: a mission of
    /// that adventure and mode stays, any other (another adventure's, or the same adventure's other mode) is dropped (0), as on a
    /// fresh start of the client.</summary>
    internal static int Kept(int mission, int missionAdventure, int missionMode, int adventure, int mode) =>
        mission != 0 && missionAdventure == adventure && missionMode == mode ? mission : 0;

    /// <summary>The mission the chapter book's Play button starts: the selected one, or with none selected (the book is on its
    /// map page) the one the client enabled the button for, <paramref name="shown"/> = AdventureConfig.GetMission().</summary>
    internal static int ForPlay(int selected, int shown) => selected != 0 ? selected : shown;
}
