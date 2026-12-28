using System;
using System.Text.RegularExpressions;

internal static class NativeReportText
{
    internal const string PopupId = "LOCAL_SOLOSTONE_REPORT";
    internal const string BusyPopupId = "LOCAL_SOLOSTONE_REPORT_BUSY";
    internal const string ResultPopupId = "LOCAL_SOLOSTONE_REPORT_RESULT";
    internal const string MenuId = "menu.report-issue", BarButtonId = "bar.report-bug", HomeButtonId = "home.report-bug",
        ExportId = "report.export", CloseId = "report.close", ResultOkId = "report.result.ok";

    internal const string BugReportsAppUrl = NativeHelpText.DiscordBugReportsAppUrl;
    internal const string BugReportsWebUrl = NativeHelpText.DiscordBugReportsWebUrl;
    internal const string BugReportsUrl = NativeHelpText.DiscordBugReportsWebUrl;
    internal static bool DiscordEnabled => !string.IsNullOrEmpty(BugReportsWebUrl);

    internal static string MenuLabel => LocalUiText.Get("menu.report-issue", "Report Bug");
    internal static string BarTooltip => LocalUiText.Get("report.bar.tip", "Save game logs and report a bug on Discord.");
    internal static string Header => LocalUiText.Get("report.title", "REPORT A BUG");
    internal static string BusyHeader => LocalUiText.Get("report.busy.title", "EXPORTING LOGS");
    internal static string BusyBody => LocalUiText.Get("report.busy.body", "Saving your log zip (known usernames & common paths redacted)\nand opening Discord...");
    internal static string ReadyHeader => LocalUiText.Get("report.ready.title", "REPORT READY");
    internal static string ExportLabel => LocalUiText.Get("report.export", "EXPORT LOGS");
    internal static string ExportTimeout => LocalUiText.Get("report.timeout", "Export timed out. You can try Report Bug again.");

    internal const string BodyWindowsFormat =
        "Clicking <b>Export Logs</b> will:\n" +
        "1. Save a zip of your game logs (known usernames & common paths redacted, nothing uploaded).\n" +
        "2. Open #bug-reports on Discord.\n" +
        "3. Highlight the zip in Explorer.\n\n" +
        "Make a new post, describe the bug, and attach the zip.\n" +
        "Need an invite? {0}";
    internal const string BodyMacFormat =
        "Clicking <b>Export Logs</b> will:\n" +
        "1. Save a zip of your game logs (known usernames & common paths redacted, nothing uploaded).\n" +
        "2. Open #bug-reports on Discord.\n" +
        "3. Highlight the zip in Finder.\n\n" +
        "Make a new post, describe the bug, and attach the zip.\n" +
        "Need an invite? {0}";
    internal const string BodyFallbackFormat =
        "Clicking <b>Export Logs</b> will:\n" +
        "1. Save a zip of your game logs (known usernames & common paths redacted, nothing uploaded).\n" +
        "2. Open #bug-reports on Discord.\n" +
        "3. Show the zip in your file manager (or copy its path).\n\n" +
        "Make a new post, describe the bug, and attach the zip.\n" +
        "Need an invite? {0}";

    internal static string Body(bool isMacOs, bool isWine) =>
        isMacOs ? LocalUiText.Format("report.body.macos", BodyMacFormat, NativeHelpText.DiscordInvite)
        : isWine ? LocalUiText.Format("report.body.fallback", BodyFallbackFormat, NativeHelpText.DiscordInvite)
        : LocalUiText.Format("report.body.windows", BodyWindowsFormat, NativeHelpText.DiscordInvite);

    internal static string FileManagerName(bool isMacOs, bool isWine) =>
        isMacOs ? LocalUiText.Get("report.app.macos", "Finder")
        : isWine ? LocalUiText.Get("report.app.fallback", "your file manager")
        : LocalUiText.Get("report.app.windows", "Explorer");

    internal static string ExportedReady(string path, bool isMacOs, bool isWine, bool copied = true)
    {
        string app = FileManagerName(isMacOs, isWine);
        string wrapped = WrapPath(path);
        return copied
            ? LocalUiText.Format("report.exported.ready", "Log zip saved (path already copied to clipboard).\nTried to open Discord and {0}.\nIf they're behind the game, switch windows, or press Paste in Discord's file picker.\n\nSaved at:\n{1}", app, wrapped)
            : LocalUiText.Format("report.exported.ready.manual", "Log zip saved (could not copy path automatically).\nTried to open Discord and {0}.\nIf they're behind the game, switch windows or attach this file in #bug-reports.\n\nSaved at:\n{1}", app, wrapped);
    }

    internal static string ExportedFallback(string path, bool copied = true) =>
        copied
            ? LocalUiText.Format("report.exported.fallback", "Log zip saved (path already copied to clipboard).\nPress Paste in Discord's file picker to attach it.\n\nSaved at:\n{0}", WrapPath(path))
            : LocalUiText.Format("report.exported.manual", "Log zip saved (could not copy path automatically).\nAttach this file in #bug-reports on Discord.\n\nSaved at:\n{0}", WrapPath(path));

    internal static string ExportError(string message) =>
        LocalUiText.Format("report.error", "Export failed: {0}", message);

    internal static bool IsPopupId(string id) => id == PopupId || id == BusyPopupId || id == ResultPopupId;

    internal static string DialogButtonId(string popupId, string button) =>
        popupId == PopupId ? (button == "confirm" ? ExportId : button == "cancel" ? CloseId : null)
        : popupId == ResultPopupId ? (button == "okay" || button == "cancel" ? ResultOkId : null)
        : null;

    internal static bool IsDialogButtonId(string id) => id == ExportId || id == CloseId || id == ResultOkId;

    internal static bool IsControl(string id) => id == MenuId || id == BarButtonId || id == HomeButtonId || IsDialogButtonId(id);

    internal static string ReportId(DateTime utc, string matchId) => "SR-" + utc.ToUniversalTime().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-"
        + (string.IsNullOrEmpty(matchId) ? "nomatch" : Regex.Replace(matchId, "[^A-Za-z0-9]", "").PadRight(6, '0').Substring(0, 6))
        + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);

    // Wine hides the Unix HOME: WINEHOMEDIR ("\??\Z:\home\deck") first, then HOME. Deployment keeps the release label beside compat/.
    internal static string DeckLabelPath(string wineHomeDir, string home)
    {
        string root = ReportRedaction.StripNtPrefix(wineHomeDir);
        if (string.IsNullOrEmpty(root)) root = home;
        if (string.IsNullOrEmpty(root)) return null;
        if (root.StartsWith("/", StringComparison.Ordinal)) root = "Z:" + root.Replace('/', '\\');
        return root.TrimEnd('\\', '/') + @"\Games\SoloStone\state\current";
    }

    // Test-control presses run their native release inside this scope: the export started there never opens Explorer/Discord.
    // Scoped to the release, never a sticky flag affecting a player's later click.
    private static bool testPress;
    internal static void TestRelease(Action release)
    {
        testPress = true; try { release(); } finally { testPress = false; }
    }
    internal static bool DryRun(int lane) => testPress || lane != 0;

    internal static string WrapPath(string path)
    {
        path = path ?? "";
        const int width = 48, maxPreferredLines = 7;
        var lines = new System.Collections.Generic.List<string>();
        int start = 0;
        while (start < path.Length)
        {
            int remaining = path.Length - start;
            if (remaining <= width)
            {
                lines.Add(path.Substring(start));
                break;
            }
            int end = start + width;
            int cut = -1;
            for (int i = end - 1; i >= start + width / 3; i--)
            {
                char c = path[i];
                if (c == '\\' || c == '/' || c == '-') { cut = i + 1; break; }
            }
            if (cut <= start) cut = end;
            lines.Add(path.Substring(start, cut - start));
            start = cut;
        }
        if (lines.Count > maxPreferredLines)
        {
            lines.Clear();
            for (int i = 0; i < path.Length; i += width)
                lines.Add(path.Substring(i, Math.Min(width, path.Length - i)));
        }
        return string.Join("\n", lines);
    }

    internal static string EscapeArg(string value) =>
        (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    internal static string UnixDirectory(string unixPath)
    {
        if (string.IsNullOrEmpty(unixPath) || !unixPath.StartsWith("/", StringComparison.Ordinal)) return null;
        string trimmed = unixPath.Length > 1 ? unixPath.TrimEnd('/') : unixPath;
        if (trimmed.Length <= 1) return "/";
        int slash = trimmed.LastIndexOf('/');
        return slash <= 0 ? "/" : trimmed.Substring(0, slash);
    }

    internal static string WinePathToUnix(string winePath, string unixFromWine)
    {
        if (!string.IsNullOrEmpty(unixFromWine) && unixFromWine.StartsWith("/", StringComparison.Ordinal))
            return unixFromWine;
        string cleaned = ReportRedaction.StripNtPrefix(winePath);
        if (string.IsNullOrEmpty(cleaned)) return null;
        if (cleaned.StartsWith("/", StringComparison.Ordinal)) return cleaned;
        if (cleaned.Length >= 3 && (cleaned[0] == 'Z' || cleaned[0] == 'z') && cleaned[1] == ':' && (cleaned[2] == '\\' || cleaned[2] == '/'))
            return "/" + cleaned.Substring(3).Replace('\\', '/');
        return null;
    }

    internal static string FileUri(string unixPath)
    {
        if (string.IsNullOrEmpty(unixPath) || !unixPath.StartsWith("/", StringComparison.Ordinal)) return null;
        string[] parts = unixPath.Split('/');
        var encoded = new string[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            encoded[i] = i == 0 ? "" : Uri.EscapeDataString(parts[i]);
        return "file://" + string.Join("/", encoded);
    }
}
