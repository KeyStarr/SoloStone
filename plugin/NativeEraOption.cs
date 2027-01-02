#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using MiniJSON;
using SabberStoneCore.Loader;

// Options > SoloStone Options > "Era": play at a past point in time (EraCatalog). Wild matches use only that time's cards,
// opponents and random effects, and a new Regular Arena run drafts from them (a run keeps the era it started in). Each press
// goes one release forward, a right click one back; after the newest come all cards again. It applies from the next match
// (LocalDecks.Era; NpcWorldBoot.UseWildEra swaps the opponents). Global, like Turn Timer; off by default.
internal static class NativeEraOption
{
    internal const string Id = "options.era", ObjectName = "SoloStoneEraOption", Label = "Era: {0}";
    private static ConfigFile file;
    private static ConfigEntry<string> saved;
    private static ManualLogSource log;
    private static UIBButton button;
    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;
    internal static bool Available => saved != null && LocalDecks.WildEnabled;
    // Choosing an era changes what the next match deals, never the running one: like Pace, the plank stays away mid-match.
    internal static bool Wanted() => NativeOptionsPace.Wanted();

    // Before the opponents are installed (ClientBridge.Initialize), so the first Wild match already meets the saved era.
    internal static void Initialize(ManualLogSource logger, ConfigFile config)
    {
        log = logger; file = config;
        saved = config.Bind("Gameplay", "Era", "",
            "Play Wild and new Regular Arena runs as they were after one release: only that time's cards, opponents and random effects. One of: "
            + string.Join(", ", EraCatalog.All.Select(era => era.Id)) + ". Empty (the default) is off. Also in Options > SoloStone Options.");
        string id = saved.Value?.Trim();
        if (!string.IsNullOrEmpty(id) && EraCatalog.Find(id) == null)
        {
            log.LogWarning("ERA unknown id in the config, playing without an era: " + id);
            id = null;
        }
        LocalDecks.Era = string.IsNullOrEmpty(id) ? null : id;
    }

    internal static void Attach(UIBButton plank)
    {
        NativeButtonKit.Fit(plank, 1f);
        plank.AddEventListener(UIEventType.RELEASE, _ => Step(1));
        plank.AddEventListener(UIEventType.RIGHTCLICK, _ => Step(-1));
        button = plank;
        Sync();
    }

    internal static void Sync()
    {
        try { if (button != null) button.SetText(LocalUiText.Format(Id, Label, Name(LocalDecks.Era))); }
        catch (Exception error) { log?.LogWarning("ERA sync: " + error.Message); }
    }

    // The era's name as the client calls its newest set, in the client's language.
    internal static string Name(string id)
    {
        var era = EraCatalog.Find(id);
        if (era == null) return LocalUiText.Get("options.era.all", "All");
        string native = GameStrings.GetCardSetName((TAG_CARD_SET)era.Sets[era.Sets.Count - 1]);
        return string.IsNullOrWhiteSpace(native) || native.StartsWith("GLOBAL_", StringComparison.Ordinal)
            || string.Equals(native, "UNKNOWN", StringComparison.OrdinalIgnoreCase) ? era.Name : native;
    }

    // All of Wild, then the eras oldest first, in a ring.
    internal static string Next(string id, int step)
    {
        int count = EraCatalog.All.Count + 1, at = (EraCatalog.Find(id)?.Index ?? -1) + 1;
        int next = ((at + step) % count + count) % count;
        return next == 0 ? null : EraCatalog.All[next - 1].Id;
    }

    private static void Step(int step)
    {
        if (Wanted()) Set(Next(LocalDecks.Era, step));
    }

    internal static void Set(string id)
    {
        string previous = saved.Value;
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            saved.Value = id ?? "";
            file.Save();
            LocalDecks.Era = id;
            NpcWorldBoot.PrepareWildEra();
            log.LogInfo("ERA_OPTION era=" + (id ?? "all") + " applies=next-match");
        }
        catch (Exception error) { saved.Value = previous; log.LogWarning("ERA_OPTION not saved: " + error.Message); }
        finally { file.SaveOnConfigSet = automatic; }
        Sync();
    }

    // Play pressed with a deck the era does not allow.
    internal const int NamedCards = 6;
    internal static string RefusedHeader => LocalUiText.Get("era.refused.header", "Not in This Era");
    internal static string RefusedBody(IReadOnlyList<string> ids)
    {
        var names = ids.Take(NamedCards).Select(id => NativeMatchTracker.ClientName(id, SabberStoneCore.Model.Cards.FromId(id)?.Name ?? id)).ToList();
        if (ids.Count > NamedCards) names.Add("…");
        return LocalUiText.Format("era.refused.body",
            "{0} does not have: {1}\nChange the deck, or the Era in Options > SoloStone Options.", Name(LocalDecks.Era), string.Join(", ", names));
    }

#if !SOLOSTONE_RELEASE
    internal static JsonNode State() => new JsonNode { { "era", LocalDecks.Era }, { "shown", OptionsButton != null }, { "plank", NativeOptionsPanels.RowState(button) } };
#endif
}
#endif
