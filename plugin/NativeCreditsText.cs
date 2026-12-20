using System;

// SoloStone Credits popup (Hall of Fame): copy, pages and test-control ids. Pure text (no Unity), so deck-ui and test-control check it on the Mac.
// Mirrors the opening Blizzard/core credits followed by the five contributor roles from Discord #credits.
// Uses only <b>...</b> tags and ASCII-safe names so the pinned enUS font renders cleanly.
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
        internal readonly string Role, Body;
        internal CreditsPage(string role, string body) { Role = role; Body = body; }
    }

    internal static readonly CreditsPage[] Pages = {
        new CreditsPage("CREDITS",
            "<b>Hearthstone & Blizzard Entertainment</b>\n" +
            "First and foremost, thank you to the original Hearthstone designers, artists, composers, voice actors, writers, and engineers at Blizzard.\n\n" +
            "Hearthstone — its cards, characters, art, audio, and game designs — is the intellectual property of Blizzard Entertainment, Inc.\n" +
            "SoloStone is an unofficial fan project, not affiliated with, endorsed by, or sponsored by Blizzard Entertainment.\n\n" +
            "<b>What SoloStone is</b>\n" +
            "We are a humble few volunteers making Hearthstone work offline, adapting it into a native single-player experience and modding framework.\n" +
            "Built with open-source foundations including SabberStone, BepInEx, and Harmony.\n\n" +
            "The following pages celebrate the community contributors keeping the offline tavern alive."),
        new CreditsPage("STONESMITHS",
            "Merged code, modes, tools, and engine fixes.\n\n" +
            "<b>KeyStarr</b> — Project creator & innkeeper: built SoloStone from scratch (engine, plugin, launcher, ladder, Wild, Arena, AI & releases)\n" +
            "<b>Slayer</b> — Dungeon Run, Classic Mode, Monster Hunt, macOS support, Zephrys, Phone/Tablet UI, Arena drafts & CI\n" +
            "<b>bubbl3</b> — First external contributor: Deck Tracker & Stats, Linux/Wine launcher, Options, language switcher & Demon Hunter\n" +
            "<b>Molter</b> — Arena NPC difficulty scaling & Classic Arena's 200-deck opponent pool\n" +
            "<b>AndreiIauchuk</b> — Classic card descriptions, Houndmaster & powered-up glows\n" +
            "<b>kaister1231</b> — Simplified Chinese save picker & Sandbox options"),
        new CreditsPage("LOREKEEPERS",
            "Retail Hearthstone rules proof and scrubbed Wild animation logs.\n\n" +
            "<b>Zephyrus00</b> — First Lorekeeper! Confirmed retail rules across 12+ threads, dropped 5+ build 37.2 logs & caught 5 engine bugs\n" +
            "<b>Zercrow</b> — 6 retail build 37.2 Wild log drops: fixed G'huun, confirmed 7 rules & pinned 26 card animations\n\n" +
            "Verify retail rules or share scrubbed Wild logs on Discord to join the Lorekeepers."),
        new CreditsPage("BUGBANES",
            "Sharp bug reports, logs, and playtesting that squash real issues.\n\n" +
            "<b>SteamPoweredBot</b> (28 reports) — Rafaam quest portal, Watfin puzzle, -1 HP heal & Herald Soldier scaling\n" +
            "<b>krushkavodu</b> (17 reports) — Heroes dealt in Dungeon Run, Jaraxxus freeze & double Deathwing Hero Powers\n" +
            "<b>tsukii</b> (11/11 fixed) — Jin'zo + Barnes softlock, Zombeasts, Fabled drafts & Stone Sentinel\n" +
            "<b>Blaidd</b> (11 reports) — DK turn-end deadlocks, Amirdrassil board locks & dormant Rush\n" +
            "<b>johnny tightlips</b> (6 reports) — Dungeon Run secrets, C'Thun rituals, Twin Emperor & Fatespinner\n" +
            "<b>voodoodeer</b> (6 reports) — Missing Animations mega-thread & Wild cards in Standard\n" +
            "<b>yakikorosu</b> (5/5 fixed) — Time Warp & Futuristic Forefather softlocks & newbie tooltips\n" +
            "<b>Zephyrus00</b> (4+ reports) — Recipe picker cap, Classic loaners, Mirror Entity & Arena stalls\n\n" +
            "<b>Also squashing bugs:</b> xiebian, stevenc, fiambre, Zercrow, Bergium, From Lions, Arn, bodelaier, Circular, Sheikah, Flandre, TheBathMan"),
        new CreditsPage("HEARTHKEEPERS",
            "Helping players troubleshoot installs, answering questions, and triaging bugs.\n\n" +
            "<b>Zephyrus00</b> — 19 bug threads triaged; resident rules & card ID encyclopedia\n" +
            "<b>krushkavodu</b> — 8 bug threads & live tech support (EaseUS root cause, 37.2.0 fixes & starter tips)\n" +
            "<b>bubbl3</b> — 9 bug threads triaged; firewall/VPN & antivirus troubleshooting with fix PRs\n" +
            "<b>Slayer</b> — Android/GameNative Turnip GPU guide, deep engine answers & instant PR fixes\n" +
            "<b>Zercrow</b> — Always-on #general helper, mulligan/scrubber guidance & match freeze corroboration\n" +
            "<b>Grayenjoyer50</b> — #help regular: Steam Deck installs, error logs & log-scrubber onboarding\n" +
            "<b>Cristian-Lucian</b> — Day-one tavern regular: Steam Link touch setup, 37.2.0 recovery & save backups"),
        new CreditsPage("DREAMWEAVERS",
            "Standout ideas that shipped or shaped SoloStone.\n\n" +
            "<b>Grayenjoyer50</b> — Crowdsourced retail animation logs & offline HSReplay privacy scrubber\n" +
            "<b>Fanny Chmelar</b> — Classic HS mode (2014 Hearthstone, Ranked & Casual)\n" +
            "<b>Jennifer</b> — Gradual wave-by-wave Wild format rollout\n" +
            "<b>mallery</b> — Blututh custom cards & expansions collab (experimental Kael'thas)\n" +
            "<b>LetGaming</b> — Selectable AI difficulty ranks\n\n" +
            "<b>QoL & mode tweaks:</b> xiebian (deck export), Liukupukki (multi-pack buying), Sheikah (Arena NPC difficulty),\n" +
            "Slayer (turn-scaled concede rewards), From Lions (Arena popup skip)\n\n" +
            "Every contributor role is permanent and open to all on Discord.")
    };

    internal static int PageCount => Pages.Length;
    internal static string PopupId(int page) => PopupPrefix + page;
    internal static bool IsPopupId(string popupId) => popupId != null && popupId.StartsWith(PopupPrefix, StringComparison.Ordinal);
    internal static string PageHeader(int page) => Pages[page].Role + " (" + (page + 1) + "/" + Pages.Length + ")";
    internal static string PageBody(int page) => Pages[page].Body;

    // Pages 1..N-1 show NEXT (confirm) and CLOSE (cancel); the last page shows CLOSE alone (also Escape). Other popups keep their ids (null here).
    internal static string DialogButtonId(string popupId, string button) =>
        !IsPopupId(popupId) ? null : button == "confirm" ? NextId : button == "cancel" ? CloseId : null;

    internal static bool IsDialogButtonId(string id) => id == NextId || id == CloseId;
}
