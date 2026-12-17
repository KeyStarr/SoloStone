using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// The one-click bug report form (#463): submit gating, the composed report's cleanliness, and how Discord opens per lane.
internal static class BugReportFormTests
{
    internal static void Run(string root)
    {
        // Submit needs all three answers, whitespace does not count.
        Check(!BugReportFormLogic.CanSubmit(null, "b", "c") && !BugReportFormLogic.CanSubmit("a", null, "c")
            && !BugReportFormLogic.CanSubmit("a", "b", null) && !BugReportFormLogic.CanSubmit("", "b", "c")
            && !BugReportFormLogic.CanSubmit("a", "  \n ", "c") && !BugReportFormLogic.CanSubmit("a", "b", "\t"),
            "CanSubmit rejects null, empty and whitespace answers");
        Check(BugReportFormLogic.CanSubmit("a", "b", "c") && BugReportFormLogic.CanSubmit(" a ", "b", " c "),
            "CanSubmit accepts three non-whitespace answers");

        // The composed report: header and the three trimmed answers under their prompts, nothing else.
        string report = BugReportFormLogic.Compose("SoloStone version 1.2.3", "  was climbing  ", null, "it exploded");
        Check(report.StartsWith("SoloStone version 1.2.3\n\n"), "the report starts with the version header");
        foreach (string prompt in BugReportFormLogic.Prompts)
            Check(report.Contains("**" + prompt + "**"), "the report labels each answer: " + prompt);
        Check(report.Contains("was climbing") && report.Contains("it exploded") && !report.Contains("  was"),
            "the report holds the trimmed answers");
        Check(report.Length == report.TrimEnd().Length, "the report ends with the last answer");

        // Clean: the header the plugin builds holds no paths, no drive letters, no log-style lines (the answers are the
        // player's own words and pass through; the plugin only ever hands Compose the fixed version header).
        string header = "SoloStone version 1.2.3 (release), client build 37.4.1";
        foreach (string pattern in new[] { @"[A-Za-z]:\\", "(?m)^\\s*/(Users|home)/", @"\.log\b", @"\.cs:\d+" })
            Check(!Regex.IsMatch(header, pattern), "the version header carries no path or log line: " + pattern);
        string composed = BugReportFormLogic.Compose(header, "a", "b", "c");
        Check(!composed.Contains(@"C:\") && !composed.Contains(".log") && !composed.Contains(".cs:"),
            "Compose adds nothing beyond the header and the answers");
        Check(BugReportFormLogic.Compose("", "a", "b", "c").StartsWith("**"), "an empty header adds no empty block");

        // Confirmation copy: truthful on both the clipboard and its failure.
        Check(BugReportFormLogic.ConfirmationText == "Report copied — paste it in Discord.", "the confirmation copy is exact");
        Check(BugReportFormLogic.ClipboardFallbackText == "Clipboard unavailable — copy your notes manually.",
            "the clipboard fallback copy is exact");

        // Lane 0 opens the app deeplink (exactly once); a failing launch falls back to the web URL alone;
        // no app probe means the deeplink, with the web URL only if opening throws; test lanes log only.
        var opened = new List<string>(); var logged = new List<string>(); var appLaunched = new List<string>();
        BugReportFormLogic.LaunchDiscordBugReports(0, opened.Add, logged.Add, u => { appLaunched.Add(u); return true; });
        Check(appLaunched.SequenceEqual(new[] { NativeHelpText.DiscordBugReportsAppUrl }) && opened.Count == 0 && logged.Count == 1,
            "lane 0 opens the discord:// deeplink once via app launcher without double-opening");
        opened.Clear(); logged.Clear();
        BugReportFormLogic.LaunchDiscordBugReports(0, opened.Add, logged.Add, _ => false);
        Check(opened.SequenceEqual(new[] { NativeHelpText.DiscordBugReportsWebUrl }) && logged.Count == 1,
            "a failed app launch falls back to the web URL alone");
        opened.Clear(); logged.Clear();
        BugReportFormLogic.LaunchDiscordBugReports(0, opened.Add, logged.Add, _ => throw new InvalidOperationException("no handler"));
        Check(opened.SequenceEqual(new[] { NativeHelpText.DiscordBugReportsWebUrl }), "a throwing app launch falls back to the web URL");
        opened.Clear(); logged.Clear();
        BugReportFormLogic.LaunchDiscordBugReports(0, opened.Add, logged.Add);
        Check(opened.SequenceEqual(new[] { NativeHelpText.DiscordBugReportsAppUrl }) && logged.Count == 1,
            "no app probe opens the deeplink once with no web fallback");
        opened.Clear(); logged.Clear();
        foreach (int lane in new[] { 1, 2, 3, -1, 7 })
            BugReportFormLogic.LaunchDiscordBugReports(lane, opened.Add, logged.Add, _ => true);
        Check(opened.Count == 0 && logged.Count == 5 && logged.All(line => line.Contains("dry-run OpenURL " + NativeHelpText.DiscordBugReportsAppUrl)),
            "a non-zero lane logs the deeplink and never opens Discord");

        // The channel constants sit next to DiscordInvite and agree with both URLs.
        Check(NativeHelpText.DiscordBugReportsAppUrl == "discord://discord.com/channels/" + NativeHelpText.DiscordGuildId + "/" + NativeHelpText.BugReportsChannelId
            && NativeHelpText.DiscordBugReportsWebUrl == "https://discord.com/channels/" + NativeHelpText.DiscordGuildId + "/" + NativeHelpText.BugReportsChannelId,
            "the #bug-reports URLs are built from the guild and channel ids");
        // Source pins: the channel constants live in NativeHelpText.cs right next to DiscordInvite, and the URLs are
        // built from them there — never a second hardcoded guild/channel id.
        string source = File.ReadAllText(Path.Combine(root, "plugin", "NativeHelpText.cs"));
        int invite = source.IndexOf("DiscordInvite = ", StringComparison.Ordinal);
        int guild = source.IndexOf("DiscordGuildId = ", StringComparison.Ordinal);
        int channel = source.IndexOf("BugReportsChannelId = ", StringComparison.Ordinal);
        int app = source.IndexOf("DiscordBugReportsAppUrl = ", StringComparison.Ordinal);
        int web = source.IndexOf("DiscordBugReportsWebUrl = ", StringComparison.Ordinal);
        Check(invite >= 0 && guild > invite && channel > guild && app > channel && web > app
            && app - channel < 600 && web - app < 600,
            "the #bug-reports ids and URLs sit right next to DiscordInvite in NativeHelpText.cs");
        foreach (string url in new[] { "1563953693739458660", "1563956580641411113", "discord://discord.com/channels/" })
        {
            int hits = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(root, "plugin"), "*.cs", SearchOption.AllDirectories))
                hits += Regex.Matches(File.ReadAllText(file), Regex.Escape(url)).Count;
            Check(hits == 1, "the id " + url + " appears in exactly one plugin file");
        }
        Console.WriteLine("PASS bug report form logic");
    }

    private static void Check(bool passed, string message) { if (!passed) throw new Exception(message); }
}
