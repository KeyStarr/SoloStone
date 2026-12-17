using System;

// The one-click bug report form (#463), without Unity: what may be submitted, what a submitted report holds, and how
// Discord opens. Pure, so tests/native-bindings-logic checks every rule. The form itself is NativeBugReportFormUI.
//
// The report is only the version/build header and the three answers: no file paths, no usernames, no machine names,
// no logs (the full zip stays the Report Issue path). The player pastes it into #bug-reports themselves; nothing uploads.
internal static class BugReportFormLogic
{
    // Shown after submit; the composed report is already on the clipboard and Discord has (tried to) open.
    internal const string ConfirmationText = "Report copied — paste it in Discord.";

    // Shown instead when the clipboard would not take the report: the player has to copy their notes by hand.
    internal const string ClipboardFallbackText = "Clipboard unavailable — copy your notes manually.";

    // The form's three questions, in order (NativeBugReportFormUI draws one multiline area per prompt).
    internal static readonly string[] Prompts = {
        "What were you doing?",
        "What did you expect to happen?",
        "What actually happened?"
    };

    // Every answer must carry text: an empty report is no report.
    internal static bool CanSubmit(string doing, string expected, string actual) =>
        !string.IsNullOrWhiteSpace(doing) && !string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(actual);

    // Discord-ready markdown: the version/build header line (already clean — the UI builds it from the release label and
    // the plugin assembly version, never a path) and the three trimmed answers under their prompts. Nothing else.
    internal static string Compose(string versionHeader, string doing, string expected, string actual)
    {
        string header = (versionHeader ?? "").Trim();
        var report = new System.Text.StringBuilder();
        if (header.Length != 0) report.Append(header).Append("\n\n");
        report.Append("**").Append(Prompts[0]).Append("**\n").Append((doing ?? "").Trim()).Append("\n\n");
        report.Append("**").Append(Prompts[1]).Append("**\n").Append((expected ?? "").Trim()).Append("\n\n");
        report.Append("**").Append(Prompts[2]).Append("**\n").Append((actual ?? "").Trim());
        return report.ToString();
    }

    // Only lane 0 (the owner's own game) opens Discord (NativeHelpText.OpensBrowser, shared with Help and Report Issue):
    // test lanes 1-3 share the owner's desktop, so they log the deeplink instead (dry run). On lane 0 the app deeplink
    // goes first and opens exactly once; a missing Discord app (the launch fails or throws) falls back to the web URL,
    // which is the only thing that opens then.
    internal static void LaunchDiscordBugReports(int lane, Action<string> openUrl, Action<string> logInfo, Func<string, bool> tryOpenApp = null)
    {
        string app = NativeHelpText.DiscordBugReportsAppUrl, web = NativeHelpText.DiscordBugReportsWebUrl;
        if (!NativeHelpText.OpensBrowser(lane)) { logInfo("BUG_REPORT dry-run OpenURL " + app + " lane=" + lane); return; }
        if (tryOpenApp == null)
        {
            try { openUrl(app); logInfo("BUG_REPORT OpenURL " + app + " lane=" + lane); }
            catch (Exception) { openUrl(web); logInfo("BUG_REPORT OpenURL " + web + " (app launch failed) lane=" + lane); }
            return;
        }
        bool opened;
        try { opened = tryOpenApp(app); }
        catch (Exception) { opened = false; }
        if (opened) { openUrl(app); logInfo("BUG_REPORT OpenURL " + app + " lane=" + lane); return; }
        openUrl(web);
        logInfo("BUG_REPORT OpenURL " + web + " (app launch failed) lane=" + lane);
    }
}
