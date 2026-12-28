using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using MiniJSON;
using UnityEngine;

internal static class NativeReportUI
{
    internal const string RowName = "SoloStoneReportIssue";
    private const float RevealDelaySeconds = 0.35f;
    private const float BusyTimeoutSeconds = 12f;
    private static ManualLogSource log;
    private static OfflineLaunchContext launch;
    private static UIBButton menuButton;
    private static readonly object completionLock = new object();
    private static volatile string activeReportId;
    private static Completion completed;
    private static DiscordCompletion discordCompleted;
    private static RevealCompletion revealCompleted;
    private static bool dialogOpen, exporting, exportDryRun, exportOpensBrowser, discordOpened, pathCopied, pendingRevealWine;
    private static float pendingRevealAt = -1f, activeStartedAt = -1f;
    private static string pendingRevealPath, pendingRevealReportId, busyReportId;
    private static AlertPopup busyPopup;
    private static ButtonListMenuDef fittedMenu;
    private static Vector3 nativePosition, nativeScale;
    private static ReportRedaction redaction;
    private static ReportRedaction Redaction => redaction ?? (redaction = BuildRedaction());
    private static ReportRedaction BuildRedaction()
    {
        string localAppData = MacHost.IsMacOS
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var built = ReportRedaction.FromEnvironment(Environment.UserName, Environment.MachineName, localAppData, Environment.GetEnvironmentVariable);
#if SOLOSTONE_INSTALLER
        // The install root, the saves folder and the player's own Hearthstone folder can sit outside the profile (any drive, any folder name).
        try
        {
            if (launch != null && launch.InstalledRoot != null)
            {
                built.AddPath(SoloStone.PublicNames.SaveRoot(localAppData), "<saves>");
                built.AddPath(launch.InstalledRoot, "<solostone>");
                var record = SoloStone.InstallRecord.Load(launch.InstalledRoot);
                built.AddPath(record.Client, "<solostone>\\client");
                built.AddPath(record.Source, "<hearthstone>");
            }
        }
        catch (Exception failure) { log?.LogWarning("REPORT_ISSUE install paths not added to redaction: " + failure.GetType().Name); }
#endif
        return built;
    }
    private static ReportExport.Result result;
    private static string reportId, matchId, error, displayPath, revealMode, discordUrl;
    private static Dictionary<string, object> heroPowerInput;
    private sealed class Completion { internal string ReportId; internal ReportExport.Result Result; internal string Error; }
    private sealed class DiscordCompletion { internal string ReportId; internal bool AppLaunched; internal string Error; internal string RevealPath; internal bool Wine; internal bool DryRun; }
    private sealed class RevealCompletion { internal string ReportId; internal string Mode; internal string DisplayPath; internal bool Wine; internal bool Fallback; }
    internal static bool Active => dialogOpen && DialogManager.Get()?.ShowingDialog() == true;
    internal static bool Exporting => exporting;
    internal static IEnumerable<KeyValuePair<PegUIElement, string>> Controls
    {
        get
        {
            if (menuButton != null) yield return new KeyValuePair<PegUIElement, string>(menuButton, NativeReportText.MenuId);
            if (NativeBugButton.Button != null) yield return new KeyValuePair<PegUIElement, string>(NativeBugButton.Button, NativeReportText.BarButtonId);
        }
    }
    internal static JsonNode State()
    {
        var state = result?.ToJson() ?? new JsonNode();
        state["reportId"] = reportId; state["active"] = Active; state["exporting"] = exporting;
        state["includeSave"] = false; state["error"] = error; state["revealMode"] = revealMode;
        state["displayPath"] = displayPath; state["discordEnabled"] = NativeReportText.DiscordEnabled;
        state["discordOpened"] = discordOpened; state["discordUrl"] = discordUrl;
        return state;
    }
    internal static void Initialize(Harmony harmony, ManualLogSource logger, OfflineLaunchContext context)
    {
        log = logger; launch = context;
        harmony.Patch(AccessTools.Method(typeof(GameMenu), "Awake"), postfix: new HarmonyMethod(typeof(NativeReportUI), nameof(AddRow)));
        harmony.Patch(AccessTools.Method(typeof(GameMenu), "GetButtons"), postfix: new HarmonyMethod(typeof(NativeReportUI), nameof(ListRow)));
        harmony.Patch(AccessTools.Method(typeof(GameMenu), "Show"), prefix: new HarmonyMethod(typeof(NativeReportUI), nameof(PrepareMenu)));
        harmony.Patch(AccessTools.Method(typeof(GameMenu), "LayoutMenu"), postfix: new HarmonyMethod(typeof(NativeReportUI), nameof(FitMenu)) { priority = Priority.Last });
        NativeBugButton.Initialize(harmony, logger);
    }
    private static void PrepareMenu(GameMenu __instance) => Guard(() => {
        AccessTools.Field(typeof(ButtonListMenu), "NORMAL_SCALE").SetValue(__instance, Vector3.one);
        // Re-fit from the native placement on every show: a resolution change (Deck docked/handheld) keeps no old offset.
        var menu = AccessTools.Field(typeof(ButtonListMenu), "m_menu").GetValue(__instance) as ButtonListMenuDef;
        if (menu != null && menu == fittedMenu) { menu.transform.localPosition = nativePosition; menu.transform.localScale = nativeScale; }
    });
    internal static void Guard(Action action)
    {
        try { action(); } catch (Exception failure) { Failed(failure); }
    }
    internal static void Failed(Exception failure) => log?.LogWarning("REPORT_ISSUE " + Safe(failure.GetType().Name + ": " + failure.Message));
    // Worker/handler errors reach the log, the on-screen status, ui state and hslive: redact them first.
    private static string Safe(string text)
    {
        try { return Redaction.Redact(text); } catch (Exception) { return "(error text withheld: redaction failed)"; }
    }
    private static void AddRow(GameMenu __instance) => Guard(() => {
        menuButton = null;
        menuButton = __instance.CreateMenuButton(RowName, NativeReportText.MenuLabel, _ => Guard(() => {
            // Native menu hide and dialog show do not consult GameState or engine work.
            var bar = BnetBar.Get();
            if (bar != null) bar.HideGameMenu(); else __instance.GameMenuHide();
            Open();
        }));
        menuButton.SetText(NativeReportText.MenuLabel);
    });
    private static void ListRow(GameMenu __instance, ref List<UIBButton> __result)
    {
        try
        {
            if (menuButton == null || __result == null || __result.Contains(menuButton) || !menuButton.transform.IsChildOf(__instance.transform.root)) return;
            menuButton.SetText(NativeReportText.MenuLabel);
            int quit = __result.IndexOf(AccessTools.Field(typeof(GameMenu), "m_quitButton").GetValue(__instance) as UIBButton);
            __result.Insert(quit < 0 ? __result.Count : quit, menuButton);
        }
        catch (Exception failure) { log?.LogWarning("REPORT_ISSUE menu: " + failure.Message); }
    }
    private static void FitMenu(GameMenu __instance) => Guard(() => {
        if (menuButton == null || !menuButton.gameObject.activeInHierarchy) return;
        var menu = AccessTools.Field(typeof(ButtonListMenu), "m_menu").GetValue(__instance) as ButtonListMenuDef;
        if (menu == null) return;
        if (menu != fittedMenu) { fittedMenu = menu; nativePosition = menu.transform.localPosition; nativeScale = menu.transform.localScale; }
        var camera = CameraUtils.FindFirstByLayerMask(1 << menu.gameObject.layer);
        if (camera == null) return;
        Rect rect = DeckLayout.ScreenRect(menu.gameObject, camera);
        if (rect.width <= 0 || rect.height <= 0) return;
        menu.transform.localScale *= Math.Min(1f, Math.Min(Screen.width * .9f / rect.width, Screen.height * .9f / rect.height));
        // Show's native punch animation runs after LayoutMenu and otherwise restores scale=1 over this fit.
        AccessTools.Field(typeof(ButtonListMenu), "NORMAL_SCALE").SetValue(__instance, menu.transform.localScale);
        rect = DeckLayout.ScreenRect(menu.gameObject, camera);
        float x = Mathf.Clamp(rect.center.x, Screen.width * .05f + rect.width / 2, Screen.width * .95f - rect.width / 2);
        float y = Mathf.Clamp(rect.center.y, Screen.height * .05f + rect.height / 2, Screen.height * .95f - rect.height / 2);
        Vector3 at = camera.WorldToScreenPoint(menu.transform.position);
        menu.transform.position += camera.ScreenToWorldPoint(new Vector3(x, y, at.z)) - camera.ScreenToWorldPoint(new Vector3(rect.center.x, rect.center.y, at.z));
    });
    internal static void Open()
    {
        if (exporting || activeReportId != null || busyReportId != null || Active) return;
        DialogManager dialogs = DialogManager.Get();
        if (dialogs == null) return;
        DismissBusyPopup();
        matchId = ClientBridge.DiagnosticMatchId ?? LocalLadder.MatchId;
        heroPowerInput = CaptureHeroPowerInput();
        reportId = NativeReportText.ReportId(DateTime.UtcNow, matchId);
        result = null; error = displayPath = revealMode = discordUrl = null;
        discordOpened = false;
        pathCopied = false;
        bool wine = !MacHost.IsMacOS && Wine.IsWine;
        dialogOpen = dialogs.ShowUniquePopup(new AlertPopup.PopupInfo {
            m_id = NativeReportText.PopupId,
            m_headerText = NativeReportText.Header,
            m_text = NativeReportText.Body(MacHost.IsMacOS, wine),
            m_showAlertIcon = false,
            m_iconSet = AlertPopup.PopupInfo.IconSet.None,
            m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
            m_confirmText = NativeReportText.ExportLabel,
            m_cancelText = NativeStrings.Get("GLOBAL_CANCEL", "CANCEL").ToUpperInvariant(),
            m_keyboardEscIsCancel = true,
            m_responseCallback = OnDialogResponse
        });
    }
    private static void OnDialogResponse(AlertPopup.Response response, object _) => Guard(() => {
        dialogOpen = false;
        if (response != AlertPopup.Response.CONFIRM) return;
        // Snapshot dry-run / browser gating synchronously inside the native release callback so TestRelease applies to async completion.
        exportDryRun = NativeReportText.DryRun(launch.LaneId);
        exportOpensBrowser = !exportDryRun && NativeHelpText.OpensBrowser(launch.LaneId);
        if (!exportDryRun) ShowBusyPopup(reportId);
        try { BeginExport(); }
        catch (Exception failure)
        {
            exporting = false;
            error = Safe(failure.GetType().Name + ": " + failure.Message);
            Failed(failure);
            ShowResultPopup(NativeReportText.ExportError(error));
        }
    });
    private static void ShowBusyPopup(string activeId)
    {
        try
        {
            DialogManager dialogs = DialogManager.Get();
            if (dialogs == null) return;
            busyReportId = activeId;
            if (!dialogs.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = NativeReportText.BusyPopupId,
                m_headerText = NativeReportText.BusyHeader,
                m_text = NativeReportText.BusyBody,
                m_showAlertIcon = false,
                m_iconSet = AlertPopup.PopupInfo.IconSet.None,
                m_responseDisplay = AlertPopup.ResponseDisplay.NONE,
                m_keyboardEscIsCancel = false
            }, (dialog, _) => {
                if (busyReportId != activeId) return false;
                busyPopup = dialog as AlertPopup;
                return true;
            }))
            {
                busyReportId = null;
            }
        }
        catch (Exception failure)
        {
            busyReportId = null;
            Failed(failure);
        }
    }
    private static void DismissBusyPopup()
    {
        busyReportId = null;
        if (busyPopup == null)
        {
            DialogManager dialogs = DialogManager.Get();
            var current = dialogs == null ? null : AccessTools.Field(typeof(DialogManager), "m_currentDialog")?.GetValue(dialogs) as AlertPopup;
            if (current != null && current.GetInfo()?.m_id == NativeReportText.BusyPopupId)
                busyPopup = current;
        }
        if (busyPopup == null) return;
        try
        {
            if (busyPopup.GetInfo()?.m_id == NativeReportText.BusyPopupId)
                busyPopup.Hide();
            busyPopup = null;
        }
        catch (Exception failure) { Failed(failure); }
    }
    private static void ShowResultPopup(string message, string header = null)
    {
        DismissBusyPopup();
        DialogManager dialogs = DialogManager.Get();
        if (dialogs == null) return;
        dialogs.ShowUniquePopup(new AlertPopup.PopupInfo {
            m_id = NativeReportText.ResultPopupId,
            m_headerText = header ?? NativeReportText.Header,
            m_text = message,
            m_showAlertIcon = false,
            m_iconSet = AlertPopup.PopupInfo.IconSet.None,
            // AlertPopup.HandleKeyboardInput only triggers Escape when a Cancel button is active.
            m_responseDisplay = AlertPopup.ResponseDisplay.CANCEL,
            m_cancelText = NativeStrings.Get("GLOBAL_OKAY", "OK").ToUpperInvariant(),
            m_keyboardEscIsCancel = true
        });
    }

    // Sample before opening the report dialog, which can temporarily block input itself.
    private static Dictionary<string, object> CaptureHeroPowerInput()
    {
        try
        {
            var match = ClientBridge.CurrentMatch;
            if (!ClientBridge.OwnsLiveMatch || match?.ActiveEncounter == null) return null;
            var player = match.Game.Player1;
            var power = player.Hero?.HeroPower;
            if (power == null) return null;
            var front = GameState.Get();
            var packet = front?.GetOptionsPacket();
            var option = packet?.List.FirstOrDefault(row => row.Main?.ID == power.Id)?.Main;
            var displayedCard = front?.GetFriendlySidePlayer()?.GetHeroPowerCard();
            var entity = front?.GetEntity(power.Id);
            var card = entity?.GetCard();
            return new Dictionary<string, object> {
                { "turn", match.Game.Turn }, { "playerTurn", match.Game.CurrentPlayer == player },
                { "cardId", power.Card.Id }, { "entityId", power.Id }, { "mana", player.RemainingMana },
                { "cost", power.Cost }, { "exhausted", power.IsExhausted },
                { "sentOptionsId", match.HumanOptionsId }, { "sentOption", match.HasPublishedHumanOption(power.Id) },
                { "clientOptionsId", packet?.ID }, { "clientOptionValid", option?.PlayErrorInfo?.IsValid() },
                { "responseMode", front?.GetResponseMode().ToString() }, { "responseBlocked", front?.IsResponsePacketBlocked() },
                { "displayedEntityId", displayedCard?.GetEntity()?.GetEntityId() },
                { "clientExhausted", entity?.GetTag(GAME_TAG.EXHAUSTED) }, { "entityBusy", entity?.IsBusy() },
                { "queuedEntityChange", entity?.HasQueuedChangeEntity() },
                { "queuedControllerChange", entity?.HasQueuedControllerTagChange() },
                { "entityInputEnabled", front?.IsEntityInputEnabled(entity) }, { "entityHasResponse", entity == null ? null : front.HasResponse(entity) },
                { "cardInputEnabled", card?.IsInputEnabled() }, { "zoneInputEnabled", card?.GetZone()?.IsInputEnabled() },
                { "colliderEnabled", card?.GetActor()?.GetCollider()?.enabled }
            };
        }
        catch (Exception failure)
        {
            return new Dictionary<string, object> { { "captureError", failure.GetType().Name } };
        }
    }
    // Scoped to the native RELEASE, never a sticky test-mode flag affecting a player's later click.
    internal static void TestRelease(Action release) => NativeReportText.TestRelease(release);
    private static void BeginExport()
    {
        if (exporting) return;
        string profile = MacHost.IsMacOS ? Environment.GetEnvironmentVariable("HOME") : Environment.GetEnvironmentVariable("USERPROFILE");
        var request = new ReportExport.Request {
            Reports = launch.Reports, ProfilePath = ClientBridge.DiagnosticProfilePath ?? launch.ProfilePath,
            BepInExLog = Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log"),
            PlayerLog = PlayerLogPath(profile, Application.productName),
            PluginDll = typeof(OfflineProbe).Assembly.Location, EngineDll = typeof(SabberStoneCore.Model.Game).Assembly.Location,
            RuntimeManifest = Path.Combine(launch.Root, "tools", "Runtime-Manifest.json"),
            Revision = launch.Deck ? NativeReportText.DeckLabelPath(Environment.GetEnvironmentVariable("WINEHOMEDIR"), Environment.GetEnvironmentVariable("HOME"))
                : Path.Combine(launch.Root, "REVISION"),
            ReportId = reportId, MatchId = matchId, Utc = DateTime.UtcNow, IncludeSave = false, Preview = true,
            Redaction = Redaction,
            Metadata = new Dictionary<string, object> {
                { "buildVersion", typeof(OfflineProbe).Assembly.GetName().Version.ToString() },
                { "buildLabel", launch.SnapshotId ?? "SoloStone" }, { "os", Environment.OSVersion.ToString() },
                { "unityOs", SystemInfo.operatingSystem }, { "deck", launch.Deck }, { "lane", launch.LaneId }
            }
        };
        if (heroPowerInput != null) request.Metadata["heroPowerInput"] = heroPowerInput;
        exporting = true;
        activeStartedAt = Time.realtimeSinceStartup;
        string activeId = reportId;
        lock (completionLock) { activeReportId = activeId; }
        try
        {
            // Dedicated background thread, not the ThreadPool, so lethal-search Task.Run workers cannot starve it.
            var worker = new Thread(() => {
                var done = new Completion { ReportId = activeId };
                try
                {
                    bool wine = !MacHost.IsMacOS && Wine.IsWine;
                    request.Metadata["wine"] = wine; request.Metadata["wineVersion"] = wine ? Wine.Version() : null;
                    request.Metadata["wineHost"] = wine ? Wine.HostVersion() : null;
                    // Build as .preview first so a crash or failed redaction check can never leave an unverified final zip.
                    var built = ReportExport.Export(request);
                    bool stillActive;
                    lock (completionLock) { stillActive = string.Equals(activeReportId, activeId, StringComparison.Ordinal); }
                    if (!stillActive) { ReportExport.Discard(built); return; }
                    try { ReportExport.Commit(built); }
                    catch { ReportExport.Discard(built); throw; }
                    done.Result = built;
                }
                catch (Exception failure) { done.Error = Safe(failure.GetType().Name + ": " + failure.Message); }
                bool discardCommitted = false;
                lock (completionLock)
                {
                    if (string.Equals(activeReportId, activeId, StringComparison.Ordinal))
                        completed = done;
                    else
                        discardCommitted = done.Result != null;
                }
                if (discardCommitted)
                {
                    try { if (!string.IsNullOrEmpty(done.Result.ZipPath) && File.Exists(done.Result.ZipPath)) File.Delete(done.Result.ZipPath); }
                    catch (Exception) { }
                    ReportExport.Discard(done.Result);
                }
            }) { IsBackground = true, Name = "SoloStoneReportExport" };
            try { worker.Priority = System.Threading.ThreadPriority.BelowNormal; } catch (Exception) { } // best effort on Mono/Wine
            worker.Start();
        }
        catch
        {
            exporting = false;
            activeStartedAt = -1f;
            lock (completionLock) { if (string.Equals(activeReportId, activeId, StringComparison.Ordinal)) activeReportId = null; }
            throw;
        }
    }
    // Before ClientBridge.Update, so a stalled bridge never owns completion delivery.
    internal static void Update() => Guard(() => {
        NativeBugButton.Update();
        Completion done;
        DiscordCompletion discordDone;
        RevealCompletion revealDone;
        lock (completionLock)
        {
            done = completed; completed = null;
            discordDone = discordCompleted; discordCompleted = null;
            revealDone = revealCompleted; revealCompleted = null;
        }
        if (done != null)
        {
            exporting = false;
            if (done.ReportId != reportId) return;
            result = done.Result; error = done.Error;
            if (error != null)
            {
                ClearActiveReport(done.ReportId);
                log?.LogWarning("REPORT_ISSUE export failed: " + error);
                ShowResultPopup(NativeReportText.ExportError(error));
                return;
            }
            bool wine = !MacHost.IsMacOS && Wine.IsWine;
            displayPath = wine ? (ResolveWineUnixPath(result.ZipPath) ?? result.ZipPath) : result.ZipPath;
            // Copy once before launching Discord/file manager so a late write never overwrites what the user copies after switching windows.
            pathCopied = !exportDryRun && CanCopyDisplayPath(displayPath, wine) && TryCopyPath(displayPath);
            // Open Discord first so Explorer/Finder reveals the zip on top of it.
            // Always honor dry-run before platform-specific reveal/clipboard handling.
            if (!StartDiscordLaunch(done.ReportId, result.ZipPath, wine, exportDryRun))
                FinishReveal(done.ReportId, result.ZipPath, wine, exportDryRun);
        }
        if (discordDone != null)
        {
            bool current = discordDone.ReportId == reportId;
            if (discordDone.AppLaunched)
            {
                if (current) { discordOpened = true; discordUrl = NativeReportText.BugReportsAppUrl; }
                log?.LogInfo("REPORT_ISSUE OpenURL " + NativeReportText.BugReportsAppUrl);
            }
            else
            {
                if (discordDone.Error != null)
                    log?.LogWarning("REPORT_ISSUE Discord app launch failed: " + discordDone.Error);
                if (current) OpenDiscordWeb(true);
            }
            if (current) FinishReveal(discordDone.ReportId, discordDone.RevealPath, discordDone.Wine, discordDone.DryRun);
        }
        if (revealDone != null)
        {
            bool current = revealDone.ReportId == reportId;
            if (current)
            {
                if (revealDone.Fallback) FallbackCopyPath(revealDone.DisplayPath, revealDone.Wine);
                else { revealMode = revealDone.Mode; ShowReady(revealDone.DisplayPath, revealDone.Wine); }
            }
        }
        if (pendingRevealPath != null && Time.realtimeSinceStartup >= pendingRevealAt)
        {
            string target = pendingRevealPath;
            string targetId = pendingRevealReportId;
            bool wine = pendingRevealWine;
            pendingRevealPath = null; pendingRevealReportId = null; pendingRevealWine = false; pendingRevealAt = -1f;
            if (targetId == reportId) RevealZip(targetId, target, wine);
        }
        // Check timeout after consuming available completions so a finished zip is never reported as timed out.
        // Tracked independently of busyPopup so rejected/dry-run exports also unlock retries cleanly.
        if (activeReportId != null && activeStartedAt >= 0f && Time.realtimeSinceStartup - activeStartedAt >= BusyTimeoutSeconds)
        {
            string timedOutId = activeReportId;
            bool timedOut = false;
            lock (completionLock)
            {
                if (completed == null && discordCompleted == null && revealCompleted == null
                    && string.Equals(activeReportId, timedOutId, StringComparison.Ordinal))
                {
                    activeReportId = null;
                    timedOut = true;
                }
            }
            if (timedOut)
            {
                bool wine = !MacHost.IsMacOS && Wine.IsWine;
                bool savedZip = result != null && !string.IsNullOrEmpty(result.ZipPath);
                string savedPath = savedZip ? (displayPath ?? result.ZipPath) : null;
                activeStartedAt = -1f;
                exporting = false;
                pendingRevealPath = null; pendingRevealReportId = null; pendingRevealWine = false; pendingRevealAt = -1f;
                if (savedZip)
                {
                    log?.LogWarning("REPORT_ISSUE Discord/reveal timed out after " + BusyTimeoutSeconds + "s; showing saved zip fallback");
                    FallbackCopyPath(savedPath, wine);
                }
                else
                {
                    reportId = null;
                    error = "Report export timed out.";
                    log?.LogWarning("REPORT_ISSUE export timed out after " + BusyTimeoutSeconds + "s");
                    ShowResultPopup(NativeReportText.ExportTimeout);
                }
            }
        }
        else if (busyReportId == null && busyPopup != null)
        {
            DismissBusyPopup();
        }
    });
    private static void ClearActiveReport(string id)
    {
        activeStartedAt = -1f;
        lock (completionLock)
        {
            if (string.Equals(activeReportId, id, StringComparison.Ordinal))
                activeReportId = null;
        }
    }
    private static string ResolveWineUnixPath(string zipPath) =>
        NativeReportText.WinePathToUnix(zipPath, Wine.UnixPath(zipPath));
    private static void FinishReveal(string targetId, string zipPath, bool wine, bool dryRun)
    {
        if (dryRun)
        {
            ClearActiveReport(targetId);
            DismissBusyPopup();
            revealMode = "dry-run";
            log?.LogInfo("REPORT_ISSUE dry-run reveal " + zipPath);
        }
        else
        {
            pendingRevealPath = zipPath;
            pendingRevealReportId = targetId;
            pendingRevealWine = wine;
            pendingRevealAt = Time.realtimeSinceStartup + RevealDelaySeconds;
        }
    }
    // Returns true when an off-thread Discord app launch is in flight and will trigger FinishReveal via discordCompleted.
    private static bool StartDiscordLaunch(string targetId, string revealPath, bool wine, bool dryRun)
    {
        if (!NativeReportText.DiscordEnabled) return false;
        if (!exportOpensBrowser)
        {
            discordOpened = false;
            discordUrl = NativeReportText.BugReportsAppUrl;
            log?.LogInfo("REPORT_ISSUE dry-run OpenURL " + discordUrl);
            return false;
        }
        string appUrl = NativeReportText.BugReportsAppUrl;
        try
        {
            var worker = new Thread(() => {
                var status = new DiscordCompletion { ReportId = targetId, RevealPath = revealPath, Wine = wine, DryRun = dryRun };
                try { status.AppLaunched = TryOpenDiscordApp(appUrl); }
                catch (Exception failure) { status.Error = Safe(failure.GetType().Name + ": " + failure.Message); }
                lock (completionLock)
                {
                    if (string.Equals(activeReportId, targetId, StringComparison.Ordinal))
                        discordCompleted = status;
                }
            }) { IsBackground = true, Name = "SoloStoneDiscordLaunch" };
            worker.Start();
            return true;
        }
        catch (Exception failure)
        {
            log?.LogWarning("REPORT_ISSUE Discord launch thread failed: " + Safe(failure.GetType().Name + ": " + failure.Message));
            OpenDiscordWeb(true);
            return false;
        }
    }
    private static void OpenDiscordWeb(bool updateState)
    {
        try
        {
            Application.OpenURL(NativeReportText.BugReportsWebUrl);
            if (updateState) { discordOpened = true; discordUrl = NativeReportText.BugReportsWebUrl; }
            log?.LogInfo("REPORT_ISSUE OpenURL " + NativeReportText.BugReportsWebUrl);
        }
        catch (Exception failure)
        {
            if (updateState) { discordOpened = false; discordUrl = NativeReportText.BugReportsWebUrl; }
            log?.LogWarning("REPORT_ISSUE Discord open failed: " + Safe(failure.GetType().Name + ": " + failure.Message));
        }
    }
    // On Windows ShellExecute returns null when delegating to an existing protocol handler instance; treat null as launched.
    // On macOS /usr/bin/open is a fast launcher: require exit code 0 within 1500 ms or fall back to the web URL.
    // Runs on a background thread so WaitForExit never stalls Unity's main thread.
    private static bool TryOpenDiscordApp(string url)
    {
        var startInfo = MacHost.IsMacOS
            ? new ProcessStartInfo("/usr/bin/open", "\"" + NativeReportText.EscapeArg(url) + "\"") { UseShellExecute = false }
            : new ProcessStartInfo(url) { UseShellExecute = true };
        using (var process = Process.Start(startInfo))
        {
            if (process == null) return !MacHost.IsMacOS;
            if (process.WaitForExit(1500)) return process.ExitCode == 0;
            return !MacHost.IsMacOS;
        }
    }
    private static void RevealZip(string targetId, string zipPath, bool wine)
    {
        if (MacHost.IsMacOS || wine)
        {
            string fallbackPath = wine ? (ResolveWineUnixPath(zipPath) ?? zipPath) : zipPath;
            if (targetId == reportId) revealMode = MacHost.IsMacOS ? "finder" : "file-manager";
            try
            {
                var worker = new Thread(() => {
                    var done = new RevealCompletion { ReportId = targetId, Mode = MacHost.IsMacOS ? "finder" : "file-manager", DisplayPath = fallbackPath, Wine = wine, Fallback = true };
                    try
                    {
                        if (MacHost.IsMacOS)
                            done.Fallback = !TryRunProcess(new ProcessStartInfo("/usr/bin/open", "-R \"" + NativeReportText.EscapeArg(zipPath) + "\"") { UseShellExecute = false }, 2000, false);
                        else
                            done.Fallback = !TryRevealLinux(fallbackPath);
                    }
                    catch { done.Fallback = true; }
                    lock (completionLock)
                    {
                        if (string.Equals(activeReportId, targetId, StringComparison.Ordinal))
                            revealCompleted = done;
                    }
                }) { IsBackground = true, Name = "SoloStoneRevealZip" };
                worker.Start();
            }
            catch { if (targetId == reportId) FallbackCopyPath(fallbackPath, wine); }
            return;
        }
        if (targetId == reportId) revealMode = "explorer";
        try
        {
            var worker = new Thread(() => {
                var done = new RevealCompletion { ReportId = targetId, Mode = "explorer", DisplayPath = zipPath, Wine = false, Fallback = true };
                try
                {
                    var startInfo = new ProcessStartInfo("explorer.exe", "/select,\"" + zipPath + "\"") { UseShellExecute = true };
                    // explorer.exe /select normally exits 1 even on success: only an exception or no process means fallback.
                    using (var process = Process.Start(startInfo))
                        done.Fallback = process == null;
                }
                catch { done.Fallback = true; }
                lock (completionLock)
                {
                    if (string.Equals(activeReportId, targetId, StringComparison.Ordinal))
                        revealCompleted = done;
                }
            }) { IsBackground = true, Name = "SoloStoneRevealZip" };
            worker.Start();
        }
        catch { if (targetId == reportId) FallbackCopyPath(zipPath, false); }
    }
    private static void SweepStaleRevealMarkers(string tempDir)
    {
        try
        {
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-30);
            foreach (string file in Directory.GetFiles(tempDir, "solostone-reveal-*.status*"))
            {
                try { if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file); } catch { }
            }
        }
        catch { }
    }
    // Wine's start.exe /unix cannot reliably propagate Unix child exit status, so the host shell writes an explicit marker file atomically.
    private static bool TryRevealLinux(string unixZip)
    {
        if (string.IsNullOrEmpty(unixZip) || !unixZip.StartsWith("/", StringComparison.Ordinal)) return false;
        string fileUri = NativeReportText.FileUri(unixZip);
        string unixDir = NativeReportText.UnixDirectory(unixZip);
        if (fileUri == null && unixDir == null) return false;
        string tempDir = Path.GetTempPath();
        SweepStaleRevealMarkers(tempDir);
        string markerWin = Path.Combine(tempDir, "solostone-reveal-" + Guid.NewGuid().ToString("N") + ".status");
        string markerTmpWin = markerWin + ".tmp";
        string markerUnix = ResolveWineUnixPath(markerWin);
        if (string.IsNullOrEmpty(markerUnix) || !markerUnix.StartsWith("/", StringComparison.Ordinal)) return false;
        const string script = "if command -v dbus-send >/dev/null 2>&1 && dbus-send --session --print-reply --reply-timeout=1500 "
            + "--dest=org.freedesktop.FileManager1 /org/freedesktop/FileManager1 org.freedesktop.FileManager1.ShowItems "
            + "array:string:\"$1\" string:\"\" >/dev/null 2>&1; then s=ok; "
            + "elif command -v xdg-open >/dev/null 2>&1 && xdg-open \"$2\" >/dev/null 2>&1; then s=ok; "
            + "else s=fail; fi; printf %s \"$s\" > \"$3.tmp\" && mv -f \"$3.tmp\" \"$3\"";
        string args = "/unix /bin/sh -c \"" + NativeReportText.EscapeArg(script) + "\" _ \""
            + NativeReportText.EscapeArg(fileUri ?? "") + "\" \""
            + NativeReportText.EscapeArg(unixDir ?? "") + "\" \""
            + NativeReportText.EscapeArg(markerUnix) + "\"";
        try
        {
            using (var process = Process.Start(new ProcessStartInfo("start.exe", args) { UseShellExecute = false, CreateNoWindow = true })) { }
            int deadline = Environment.TickCount + 2500;
            while (unchecked(deadline - Environment.TickCount) > 0)
            {
                if (File.Exists(markerWin))
                {
                    string status = File.ReadAllText(markerWin).Trim();
                    return string.Equals(status, "ok", StringComparison.Ordinal);
                }
                Thread.Sleep(50);
            }
            return false;
        }
        catch { return false; }
        finally
        {
            try { if (File.Exists(markerWin)) File.Delete(markerWin); } catch { }
            try { if (File.Exists(markerTmpWin)) File.Delete(markerTmpWin); } catch { }
        }
    }
    private static bool TryRunProcess(ProcessStartInfo startInfo, int waitMs, bool timeoutCountsAsSuccess)
    {
        try
        {
            using (var process = Process.Start(startInfo))
            {
                if (process == null) return false;
                if (process.WaitForExit(waitMs)) return process.ExitCode == 0;
                return timeoutCountsAsSuccess;
            }
        }
        catch { return false; }
    }
    private static bool TryCopyPath(string path)
    {
        try
        {
            GUIUtility.systemCopyBuffer = path;
            return string.Equals(GUIUtility.systemCopyBuffer, path, StringComparison.Ordinal);
        }
        catch (Exception) { return false; }
    }
    private static bool CanCopyDisplayPath(string path, bool wine) =>
        !wine || (!string.IsNullOrEmpty(path) && path.StartsWith("/", StringComparison.Ordinal));
    private static void ShowReady(string path, bool wine)
    {
        ClearActiveReport(reportId);
        string resolved = path ?? displayPath ?? result?.ZipPath ?? "";
        ShowResultPopup(NativeReportText.ExportedReady(resolved, MacHost.IsMacOS, wine, pathCopied), NativeReportText.ReadyHeader);
    }
    private static void FallbackCopyPath(string path = null, bool wine = false)
    {
        ClearActiveReport(reportId);
        revealMode = "copy-path";
        string resolved = path ?? displayPath ?? result?.ZipPath ?? "";
        ShowResultPopup(NativeReportText.ExportedFallback(resolved, pathCopied), NativeReportText.ReadyHeader);
    }
    private static string PlayerLogPath(string profile, string product)
    {
        // This pinned Unity lacks consoleLogPath. Launchers use -logFile; honor it before the normal LocalLow path.
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (string.Equals(args[i], "-logFile", StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        // companyName is also absent in the reference subset; this pinned client's native company is fixed.
        if (string.IsNullOrEmpty(profile)) return null;
        return MacHost.IsMacOS
            ? Path.Combine(profile, "Library", "Logs", "Blizzard Entertainment", product, "Player.log")
            : Path.Combine(profile, "AppData", "LocalLow", "Blizzard Entertainment", product, "Player.log");
    }
    private static class Wine
    {
        [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr GetModuleHandleA(string name);
        [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32")] private static extern bool HeapFree(IntPtr heap, uint flags, IntPtr pointer);
        [DllImport("kernel32")] private static extern IntPtr GetProcessHeap();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr GetVersion();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void GetHost(out IntPtr system, out IntPtr release);
        [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)] private delegate IntPtr GetUnix([MarshalAs(UnmanagedType.LPWStr)] string path);
        private static IntPtr Find(string module, string name) { var handle = GetModuleHandleA(module); return handle == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(handle, name); }
        internal static bool IsWine { get { try { return Find("ntdll.dll", "wine_get_version") != IntPtr.Zero; } catch { return false; } } }
        internal static string Version() { try { var address = Find("ntdll.dll", "wine_get_version"); return address == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(((GetVersion)Marshal.GetDelegateForFunctionPointer(address, typeof(GetVersion)))()); } catch { return null; } }
        internal static string HostVersion()
        {
            try { var address = Find("ntdll.dll", "wine_get_host_version"); if (address == IntPtr.Zero) return null;
                ((GetHost)Marshal.GetDelegateForFunctionPointer(address, typeof(GetHost)))(out IntPtr system, out IntPtr release);
                return Marshal.PtrToStringAnsi(system) + " " + Marshal.PtrToStringAnsi(release); } catch { return null; }
        }
        internal static string UnixPath(string path)
        {
            IntPtr value = IntPtr.Zero;
            try { var address = Find("kernel32.dll", "wine_get_unix_file_name"); if (address == IntPtr.Zero) return path;
                value = ((GetUnix)Marshal.GetDelegateForFunctionPointer(address, typeof(GetUnix)))(path);
                if (value == IntPtr.Zero) return path;
                // The Unix name is UTF-8, not the ANSI code page.
                int length = 0; while (Marshal.ReadByte(value, length) != 0) length++;
                var bytes = new byte[length]; Marshal.Copy(value, bytes, 0, length);
                return Encoding.UTF8.GetString(bytes); }
            catch { return path; }
            finally { if (value != IntPtr.Zero) HeapFree(GetProcessHeap(), 0, value); }
        }
    }
}
