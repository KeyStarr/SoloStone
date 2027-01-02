using System;

// Text keys and the few shared labels of the in-game AI opponent deck manager. Every string lives in
// data/ui-strings/<locale>.json; the English fallbacks here keep the screen readable if a table is missing a key.
internal static class NativeNpcDeckText
{
    internal const string OptionsId = "options.ai-decks", OptionsObject = "SoloStoneAiDecksOption";

    internal static string Get(string key, string english) => LocalUiText.Get(key, english);

    internal static string Format(string key, string english, params object[] args) => LocalUiText.Format(key, english, args);

    internal static string Style(DeckArchetype style) => Get("aiDecks.style." + style, style.ToString());

    internal static string Mode(string admission) =>
        admission == "casual" ? Get("aiDecks.mode.casual", "Casual") : Get("aiDecks.mode.ranked", "Ranked");

    internal static string FormatName(NpcDeckFormat format)
    {
        switch (format)
        {
            case NpcDeckFormat.Wild: return Get("aiDecks.format.wild", "Wild");
            case NpcDeckFormat.Classic: return Get("aiDecks.format.classic", "Classic");
            default: return Get("aiDecks.format.standard", "Standard");
        }
    }

    internal static string StatusLabel(string status)
    {
        switch (status)
        {
            case "edited": return Get("aiDecks.status.edited", "Edited");
            case "custom": return Get("aiDecks.status.custom", "Custom");
            case "deleted": return Get("aiDecks.status.deleted", "Deleted");
            default: return Get("aiDecks.status.builtin", "Built-in");
        }
    }

    // A class name as the game writes it (DEMONHUNTER -> Demon Hunter) in the current game language.
    internal static string ClassLabel(string engineClass)
    {
        try { return NativeStrings.ClassName(DeckStatsText.ClassName(engineClass)); }
        catch (Exception) { return DeckStatsText.ClassName(engineClass); }
    }
}
