using System;
using System.Globalization;

// SoloStone Credits popup: copy, pages, pagination state and test-control ids. Pure logic (no Unity), so deck-ui and test-control check it on the Mac.
// Opening Blizzard/core credits followed by the six contributor roles from Discord #credits.
// Plain text only (no em-dashes, rich tags, or emojis) so the pinned enUS font renders cleanly.
internal static class NativeCreditsText
{
    internal const string ButtonObject = "SoloStoneCreditsButton";
    internal const string ButtonLabel = "Credits";
    internal const string HomeId = "home.credits";
    internal const string PopupPrefix = "LOCAL_SOLOSTONE_CREDITS_";
    internal const string NextId = "credits.next", CloseId = "credits.close";
    internal const string NextLabel = "NEXT", CloseLabel = "CLOSE";

    internal readonly struct CreditsPage
    {
        internal readonly string Key, Role, Body;
        internal CreditsPage(string key, string role, string body) { Key = key; Role = role; Body = body; }
        internal string TitleKey => "credits." + Key + ".title";
        internal string BodyKey => "credits." + Key + ".body";
    }

    internal static readonly CreditsPage[] Pages = {
        new CreditsPage("intro", "CREDITS",
            "Hearthstone is made by Blizzard Entertainment.\n" +
            "Thanks to the designers, artists, writers, composers, voice actors, and engineers who created the game.\n\n" +
            "Hearthstone's cards, art, audio, characters, and game design belong to Blizzard Entertainment, Inc.\n" +
            "SoloStone is an unofficial fan mod, not affiliated with or endorsed by Blizzard.\n\n" +
            "SoloStone is a small volunteer project to run Hearthstone offline for single-player play and community mods.\n" +
            "Built on SabberStone, BepInEx, and Harmony."),
        new CreditsPage("stonesmiths", "STONESMITHS",
            "Code, modes, tools, and fixes.\n\n" +
            "KeyStarr - Creator: engine, plugin, launcher, Wild, Arena, Duels, AI\n" +
            "Slayer - Dungeon Run, Monster Hunt, Classic, Blackrock, Duels, macOS, CI\n" +
            "bubbl3 - Deck Tracker, Stats, Linux/Wine, Options, languages, DH\n" +
            "Vladislove - Tracker locales, 37.0 fix, card flight, save/FPS, VFX audit\n" +
            "AyLmao - AI wave 1, resizable tracker, Classic UI, Feats, Sylvanas\n" +
            "blamefire - Dalaran Heist, Tombs of Terror, chapter run framework\n" +
            "HY-Kai741 - Path of Arthas, Scholomance, Barrens, Stormwind, Nathria, Tides\n" +
            "Mryicode - Turn-90 draw, mulligan order, hero triggers, taught spells\n" +
            "Ruslikisss - TITANS, March of the Lich King, Badlands and minisets\n" +
            "CR.OVER.9.8 & Tom - Catrina, Floop, buff thumbnails, weapon/hand\n" +
            "More PRs: Wiggy (Proton/Linux, UI), evelasq3 (60 FPS, loaners), Molter (Arena),\n" +
            "Zephyrus00 (synergy), Malekabokhatwa (Vek'lor), kaister1231 (zhCN), youlingse (notice)"),
        new CreditsPage("lorekeepers", "LOREKEEPERS",
            "Retail rules checks and Wild animation logs.\n\n" +
            "Zephyrus00 - Retail rules across 18+ threads, 37.2/Brawl logs, video proofs\n" +
            "Evan - 874 scrubbed retail replays (5,578 cards) powering +56 animations\n" +
            "Vladislove - 591 HSReplay diff (923 missing effects across 699 cards, #746)\n" +
            "Zercrow - 6 build 37.2 Wild log drops, 7 rules verified, 26 card animations\n" +
            "krushkavodu - Build 37.2 Acolyte of Infinity logs and Azalina proof"),
        new CreditsPage("bugbanes", "BUGBANES",
            "Bug reports, logs, and playtesting.\n\n" +
            "SteamPoweredBot (38) - Rafaam portal, Watfin, -1 HP heal, C'Thun handbuff\n" +
            "krushkavodu (38) - Dungeon heroes, Betrug, Sargeras, Tamsin, N'Zoth, logs\n" +
            "tsukii (24) - Jin'zo + Barnes, S'thara, LoE Reno HP, Origin Stone\n" +
            "From Lions (24) - Lethal lag, Classic crashes, Sylvanas AoE, Phone rewards\n" +
            "TheBathMan (18) - Titan pips, Vol'jin, Zzeraku, Kil'jaeden, Starships, VFX\n" +
            "Blaidd (11) - DK turn-end locks, Amirdrassil, Dormant Rush\n" +
            "wegg (11) - Reno glow, Corrupted Awakening\n" +
            "Zephyrus00 (10) - Wild Legacy, Morchie Rewind, Stormbrewer, outdated Wild\n" +
            "johnny tightlips (9) - Dungeon secrets, C'Thun, Legend back, Fatespinner\n\n" +
            "Also: fiambre (8), yakikorosu (7), voodoodeer (6), Queen Chrysalis (6),\n" +
            "Zercrow (5), xiebian, Sheikah, Kingleo, Decoy13, Jennifer, stevenc, Arn, Bergium, Circular, bodelaier, Flandre"),
        new CreditsPage("hearthkeepers", "HEARTHKEEPERS",
            "Player support and bug triage.\n\n" +
            "Zephyrus00 - 19+ bug threads triaged, card IDs, retail vs. mod checks\n" +
            "krushkavodu - Live support, EaseUS/Malwarebytes help, 37.2.0, starter decks\n" +
            "bubbl3 - Firewall, VPN, and antivirus help, plus fixes on 9 bug threads\n" +
            "Slayer - Android/GameNative GPU guide, Steam Deck help, engine Q&A, PRs\n" +
            "Zercrow - General Q&A, log scrubber help, match freeze repros\n" +
            "Grayenjoyer50 - Steam Deck installs, error logs, log scrubber help\n" +
            "Cristian-Lucian - Steam Link touch setup, 37.2.0 recovery, save backups\n" +
            "From Lions - GameNative/AYN Thor guide, handheld sizing, Arena feedback"),
        new CreditsPage("dreamweavers", "DREAMWEAVERS",
            "Ideas that shaped SoloStone.\n\n" +
            "Grayenjoyer50 - Crowdsourced Wild animation logs, offline HSReplay scrubber\n" +
            "Fanny Chmelar - Classic mode (2014 Hearthstone)\n" +
            "Jennifer - Wave-by-wave Wild rollout (29 expansions, 5,000+ cards), logo\n" +
            "mallery - Experimental custom cards collab (Kael'thas)\n" +
            "LetGaming - Selectable NPC difficulty tiers\n" +
            "From Lions - Random post-game drops, Phone tracker side, Arena wheel/skip\n\n" +
            "More ideas: tsukii (Ranked chest), Blaidd (AI concedes), fiambre (tracker),\n" +
            "xiebian (deck export), Liukupukki (multi-pack), Sheikah (Arena), Slayer (concede)"),
        new CreditsPage("modmancers", "MODMANCERS",
            "Community mods, plugins, and standalone experiences.\n\n" +
            "Lucho - ChronoClash: Dungeon Run roguelike with 11 classes, 250+ bosses,\n" +
            "branching map, 160+ relics, 4,600+ card smart draft, 33 HPs, Ascension\n" +
            "justincasen1 - SoloStoneCardInfo: right-click card-info overlay plugin\n" +
            "salvadorbastard - Source-only native Android port prototype (build notes)")
    };

    internal static int PageCount => Pages.Length;
    internal static bool HasNext(int page) => page >= 0 && page < Pages.Length - 1;
    internal static string PopupId(int page) => PopupPrefix + page;

    internal static bool TryGetPage(string popupId, out int page)
    {
        page = -1;
        if (popupId == null || !popupId.StartsWith(PopupPrefix, StringComparison.Ordinal)) return false;
        string suffix = popupId.Substring(PopupPrefix.Length);
        if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
            || parsed < 0 || parsed >= Pages.Length || PopupId(parsed) != popupId)
            return false;
        page = parsed;
        return true;
    }

    internal static bool IsPopupId(string popupId) => TryGetPage(popupId, out _);

    internal static string PageHeader(int page, string roleOverride = null) =>
        (roleOverride ?? Pages[page].Role) + " (" + (page + 1) + "/" + Pages.Length + ")";

    internal static string PageBody(int page) => Pages[page].Body;

    // Pages 0..N-2 show NEXT (confirm) and CLOSE (cancel); the last page shows CLOSE alone (also Escape). Other popups keep their ids (null here).
    internal static string DialogButtonId(string popupId, string button)
    {
        if (!TryGetPage(popupId, out int page)) return null;
        return button == "confirm" ? (HasNext(page) ? NextId : null) : button == "cancel" ? CloseId : null;
    }
}

// Tracks generation tokens for async Credits page transitions so stale callbacks after cancel/timeout/departure never reopen popups.
internal sealed class CreditsPaginationState
{
    private int generation;
    private bool pending;
    private float pendingAt;

    internal bool Pending => pending;

    internal int BeginSession()
    {
        pending = false;
        return ++generation;
    }

    internal bool TryBeginOpen(float now, out int token)
    {
        pending = true;
        pendingAt = now;
        token = ++generation;
        return true;
    }

    internal bool TryBeginAdvance(int expectedGeneration, int currentPage, float now, out int nextPage, out int nextToken)
    {
        nextPage = currentPage + 1;
        nextToken = 0;
        if (expectedGeneration != generation || currentPage < 0 || nextPage >= NativeCreditsText.PageCount)
            return false;
        pending = true;
        pendingAt = now;
        nextToken = ++generation;
        return true;
    }

    internal void OnScheduleRejected(int token)
    {
        if (token == generation) Cancel();
    }

    internal bool CanOpenScheduled(int token, bool hubSettled, float now)
    {
        if (token != generation || !pending) return false;
        pending = false;
        if (!hubSettled || now - pendingAt > 1f)
        {
            generation++;
            return false;
        }
        return true;
    }

    internal bool CanDisplay(int token, bool hubSettled)
    {
        if (token != generation || !hubSettled)
        {
            if (token == generation) Cancel();
            return false;
        }
        return true;
    }

    internal void Cancel()
    {
        pending = false;
        generation++;
    }

    internal void Tick(bool atHome, float now)
    {
        if (pending && (!atHome || now - pendingAt > 1f)) Cancel();
    }
}
