using System;
using System.Diagnostics;
using System.Reflection;
using BepInEx.Logging;
using MiniJSON;
using UnityEngine;

// The one-click bug report form (#463): a small IMGUI modal over hidden Options with three questions. Submit copies the
// clean report (BugReportFormLogic.Compose: version header + the answers, no logs or paths) to the clipboard and opens
// Discord #bug-reports (app deeplink, web fallback), then shows where to paste it. The full zip stays the Report Issue
// path. Drawn from the plugin's OnGUI like the brand label; every path fails closed with one warning.
internal static class NativeBugReportFormUI
{
    private const int WindowId = 4761563; // Arbitrary fixed id: one window, never shown twice.
    private static readonly GUIContent[] prompts = Array.ConvertAll(BugReportFormLogic.Prompts, prompt => new GUIContent(prompt));
    private static readonly string[] answers = new string[3];
    private static ManualLogSource log;
    private static int lane = -1;
    private static string versionHeader = "";
    private static bool open, failed, submitted, copied;
    private static string composed, launchLog;
    private static Rect rect = new Rect(340, 120, 600, 440);

    internal static void Initialize(ManualLogSource logger, OfflineLaunchContext context)
    {
        log = logger;
        lane = context?.LaneId ?? NativeHelpUI.Lane;
        // Same sources as the zip's report.json metadata (NativeReportUI): the plugin assembly version, the release label
        // the launcher stamped this copy with, and the running client's build. Never a path, name or log line.
        try
        {
            string label = context?.SnapshotId;
            // The client build is read by name (a compile-time reference would inline the const, as InstallerRuntime says).
            var build = Type.GetType("Network, Assembly-CSharp")?.GetField("CosmeticVersion", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            string client = build == null ? null : (build.IsLiteral ? build.GetRawConstantValue() : build.GetValue(null)) as string;
            versionHeader = "SoloStone version " + typeof(NativeBugReportFormUI).Assembly.GetName().Version
                + (string.IsNullOrEmpty(label) || label == "SoloStone" ? "" : " (" + label + ")")
                + (string.IsNullOrEmpty(client) ? "" : ", client build " + client);
        }
        catch (Exception) { versionHeader = "SoloStone"; }
    }

    // The SoloStone Options > "Report problem" plank (NativeOptionsPanels) opens the form after hiding Options cleanly.
    internal static void Open()
    {
        if (failed) return;
        for (int i = 0; i < answers.Length; i++) answers[i] = "";
        submitted = false; composed = launchLog = null; copied = false;
        float width = Mathf.Min(600f, Screen.width * .8f), height = Mathf.Min(440f, Screen.height * .85f);
        rect = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
        open = true;
        UniversalInputManager.Get()?.SetGameDialogActive(true);
    }

    internal static void Close()
    {
        if (!open) return;
        open = false;
        UniversalInputManager.Get()?.SetGameDialogActive(false);
    }

    // While the form is up it owns the game's input (the game dialog flag), like the Options panels do.
    internal static bool Active => open;

    // Called from OfflineProbe.OnGUI. The full-screen box eats clicks behind the window (IMGUI has no modal flag here).
    internal static void Draw()
    {
        if (failed || !open) return;
        try
        {
            GUI.Box(new Rect(0, 0, Screen.width, Screen.height), GUIContent.none);
            rect = GUI.Window(WindowId, rect, Body, "REPORT A PROBLEM");
            // Whatever the window did not take (clicks and releases on the backdrop) never reaches the board.
            if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp) Event.current.Use();
        }
        catch (Exception error)
        {
            GUI.enabled = true;
            Close();
            failed = true;
            log?.LogWarning("BUG_REPORT form disabled for the session: " + error.Message);
        }
    }

    private static void Body(int id)
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { Close(); return; }
        for (int i = 0; i < prompts.Length; i++)
        {
            GUILayout.Label(prompts[i]);
            // After submit keep the TextArea selectable (for manual copy on clipboard failure) while freezing its text.
            string drawn = GUILayout.TextArea(answers[i] ?? "", GUILayout.MinHeight(52f));
            if (!submitted) answers[i] = drawn;
        }
        GUILayout.FlexibleSpace();
        if (submitted)
        {
            GUILayout.Label(copied ? BugReportFormLogic.ConfirmationText : BugReportFormLogic.ClipboardFallbackText);
            if (copied && launchLog != null) GUILayout.Label(launchLog.StartsWith("BUG_REPORT dry-run") ? "Discord is not opened on a test lane; the link is in the game log." : "");
            if (GUILayout.Button("Close", GUILayout.Height(32f))) Close();
        }
        else
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Cancel", GUILayout.Height(32f), GUILayout.Width(120f))) Close();
            GUILayout.FlexibleSpace();
            GUI.enabled = BugReportFormLogic.CanSubmit(answers[0], answers[1], answers[2]);
            if (GUILayout.Button("Report bug", GUILayout.Height(32f), GUILayout.Width(160f))) Submit();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }
        GUI.DragWindow();
    }

    private static void Submit()
    {
        if (!BugReportFormLogic.CanSubmit(answers[0], answers[1], answers[2])) return;
        composed = BugReportFormLogic.Compose(versionHeader, answers[0], answers[1], answers[2]);
        try { GUIUtility.systemCopyBuffer = composed; copied = true; }
        catch (Exception error) { log?.LogWarning("BUG_REPORT clipboard unavailable: " + error.Message); }
        BugReportFormLogic.LaunchDiscordBugReports(lane,
            url => { try { Application.OpenURL(url); } catch (Exception error) { log?.LogWarning("BUG_REPORT open failed: " + error.Message); } },
            message => { log?.LogInfo(message); launchLog = message; },
            TryOpenApp);
        submitted = true;
    }

    // The installed Discord client: a shell launch of the discord:// deeplink. On Windows ShellExecute returns null
    // when delegating to an existing protocol handler instance; treat null as launched to avoid double-opening the browser.
    // A missing handler throws Win32Exception (caught by caller -> web fallback), or exits non-zero on macOS/Linux.
    private static bool TryOpenApp(string url)
    {
        using (var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }))
        {
            if (process == null) return true;
            if (process.WaitForExit(250)) return process.ExitCode == 0;
            return true;
        }
    }

#if !SOLOSTONE_RELEASE
    // Test control (NativeTestControlBugReport): the fields and the submit, without touching IMGUI focus.
    internal static void SetAnswerForTest(int index, string value)
    {
        if (index < 0 || index >= answers.Length) throw new ArgumentOutOfRangeException(nameof(index));
        answers[index] = value ?? "";
    }

    internal static void SubmitForTest() => Submit();
#endif

#if !SOLOSTONE_RELEASE
    // Test control (state.bugReport): the form's fields, whether submit is allowed, the composed report, what the clipboard
    // holds and what the Discord launch logged. The clipboard text is the proof the submit copied the report.
    internal static JsonNode State()
    {
        var node = new JsonNode {
            { "open", open }, { "failed", failed }, { "submitted", submitted },
            { "doing", answers[0] }, { "expected", answers[1] }, { "actual", answers[2] },
            { "canSubmit", BugReportFormLogic.CanSubmit(answers[0], answers[1], answers[2]) },
            { "confirmation", submitted ? BugReportFormLogic.ConfirmationText : null },
            { "versionHeader", versionHeader }, { "composed", composed }, { "launchLog", launchLog }
        };
        try { node["clipboard"] = GUIUtility.systemCopyBuffer; } catch (Exception error) { node["clipboardError"] = error.Message; }
        return node;
    }
#endif
}
