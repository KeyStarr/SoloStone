using System;

// The match trackers' own lines, in the client's language when SoloStone has it (LocalUiText). Card and class names come from the client.
internal static class TrackerText
{
    internal static string Deck => LocalUiText.Get("tracker.deck", "Deck");
    internal static string Opponent => LocalUiText.Get("tracker.opponent", "Opponent");
    internal static string UnknownCard => LocalUiText.Get("tracker.unknown-card", "Unknown card");
    internal static string NoCardsSeen => LocalUiText.Get("tracker.no-cards-seen", "No cards seen yet");
    internal static string Created => LocalUiText.Get("tracker.created", "Created");
    internal static string NoGames => LocalUiText.Get("tracker.no-games", "No games yet");

    private static (string Locale, string[] Columns) statsColumnsCache;

    // The headings over a card's three win rates, in the order they are drawn.
    internal static string[] StatsColumns
    {
        get
        {
            string locale = LocalUiText.LocaleProvider?.Invoke() ?? "";
            var cached = statsColumnsCache;
            if (cached.Columns != null && cached.Locale == locale) return cached.Columns;
            var columns = new[] {
                LocalUiText.Get("tracker.stats.mulligan", "Mulligan"),
                LocalUiText.Get("tracker.stats.drawn", "Drawn"),
                LocalUiText.Get("tracker.stats.played", "Played"),
            };
            statsColumnsCache = (locale, columns);
            return columns;
        }
    }

    // A tracker's last line: "4 cards in hand  ·  25 in deck".
    internal static string Counts(int hand, int deck) =>
        Counted("tracker.hand", hand, "{0} card in hand", "{0} cards in hand") + "  ·  " + LocalUiText.Format("tracker.in-deck", "{0} in deck", deck);

    internal static string LeftUnseen(int cards) =>
        Counted("tracker.left-unseen", cards, "{0} card left unseen", "{0} cards left unseen");

    // key: the stats key, which hides the rates.
    internal static string WinRates(int games, string key) => games == 0
        ? LocalUiText.Get("tracker.win-rates.none", "Win rates start with your next game")
        : Counted("tracker.win-rates", games, "Win rates over {0} game ({1} hides them)", "Win rates over {0} games ({1} hides them)", key);

    // "vs Mage 3–1"; null without a class.
    internal static string Against(string className, int wins, int losses) =>
        string.IsNullOrEmpty(className) ? null : LocalUiText.Format("tracker.against", "vs {0} {1}–{2}", className, wins, losses);

    internal static string Kept(int kept, int offered) => offered == 0
        ? LocalUiText.Get("tracker.kept.none", "Kept: never offered")
        : LocalUiText.Format("tracker.kept", "Kept {0} of {1}", kept, offered);

    internal static string MulliganWinRate(string rate) =>
        LocalUiText.Format("tracker.mulligan-win-rate", "Mulligan win rate {0}", rate);

    // Locales whose scripts (CJK, Thai) are absent from Unity's default / Wine LiberationSans IMGUI font.
    internal static bool NeedsClientFont(string locale) =>
        locale == "zhCN" || locale == "zhTW" || locale == "jaJP" || locale == "koKR" || locale == "thTH";

    // A line that starts from a count, {0}: its ".one" text for exactly 1, its ".other" text for the rest.
    private static string Counted(string key, int count, string one, string other, object detail = null) =>
        LocalUiText.Format(key + (count == 1 ? ".one" : ".other"), count == 1 ? one : other, count, detail);
}

// Stateful, Unity-free font borrow lifecycle for IMGUI overlays (MatchOverlay): resolves a dynamic client font on
// CJK/Thai locales, caches while live, recovers if destroyed, and scopes GUISkin.font swaps without leaking state.
internal sealed class OverlayFontState
{
    private object font;
    private int version;
    private int depth;

    internal bool InScope => depth > 0;

    internal int Version(string locale, Func<object> fetch, Func<object, bool> isLive, Func<object, bool> isDynamic, bool canApply)
    {
        if (!TrackerText.NeedsClientFont(locale)) { font = null; return 0; }
        if (font != null && isLive(font)) return version;
        font = null;
        if (!canApply) return 0;
        object candidate;
        try { candidate = fetch(); }
        catch (Exception) { return 0; }
        if (candidate == null || !isLive(candidate)) return 0;
        bool dynamic;
        try { dynamic = isDynamic(candidate); }
        catch (Exception) { return 0; }
        if (!dynamic) return 0;
        font = candidate;
        version++;
        return version;
    }

    internal void WithFont(string locale, Func<object> fetch, Func<object, bool> isLive, Func<object, bool> isDynamic,
        Func<object> getSkinFont, Action<object> setSkinFont, Action action)
    {
        bool restore = false;
        object previous = null;
        if (depth == 0 && getSkinFont != null && setSkinFont != null
            && Version(locale, fetch, isLive, isDynamic, true) > 0 && font != null)
        {
            try
            {
                previous = getSkinFont();
                if (!ReferenceEquals(previous, font))
                {
                    restore = true;
                    setSkinFont(font);
                }
            }
            catch (Exception)
            {
                if (restore)
                {
                    restore = false;
                    try { setSkinFont(previous); }
                    catch (Exception) { }
                }
            }
        }
        depth++;
        try { action(); }
        finally
        {
            depth--;
            if (restore)
            {
                try { setSkinFont(previous); }
                catch (Exception) { }
            }
        }
    }
}
