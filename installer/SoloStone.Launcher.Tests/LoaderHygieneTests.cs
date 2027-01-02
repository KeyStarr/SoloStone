using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoloStone;

static partial class Program
{
    static void LoaderHygieneTests(string temp)
    {
        string root = Path.Combine(temp, "loader-hygiene");
        Directory.CreateDirectory(root);

        // 1. Cache cleanup preserves SoloStoneBoardArt and removes stale loader cache entries (files + dirs).
        string client = Path.Combine(root, "cache-client");
        string cacheDir = Path.Combine(client, "BepInEx", "cache");
        string boardArtDir = Path.Combine(cacheDir, "SoloStoneBoardArt");
        string harmonyDir = Path.Combine(cacheDir, "harmony_cache");
        Directory.CreateDirectory(boardArtDir);
        Directory.CreateDirectory(harmonyDir);
        File.WriteAllText(Path.Combine(boardArtDir, "board_1.png"), "plate");
        File.WriteAllText(Path.Combine(harmonyDir, "patch.bin"), "stale");
        File.WriteAllText(Path.Combine(cacheDir, "chainloader_typeloader.dat"), "stale-types");
        File.SetAttributes(Path.Combine(cacheDir, "chainloader_typeloader.dat"), FileAttributes.ReadOnly);
        string logRoot = Path.Combine(root, "cache-log-root");
        int removed = LoaderHygiene.ClearLoaderCache(client, logRoot);
        Check(removed == 2, "cache cleanup removes stale file and directory");
        Check(Directory.Exists(boardArtDir) && File.ReadAllText(Path.Combine(boardArtDir, "board_1.png")) == "plate",
            "cache cleanup preserves SoloStoneBoardArt app data");
        Check(!Directory.Exists(harmonyDir) && !File.Exists(Path.Combine(cacheDir, "chainloader_typeloader.dat")),
            "cache cleanup deletes stale loader cache dir and read-only file");
        Check(File.Exists(InstallerLog.PathOf(logRoot)) && File.ReadAllText(InstallerLog.PathOf(logRoot)).Contains("Cleared 2 stale loader cache entries"),
            "cache cleanup records summary to installer.log");
        Check(LoaderHygiene.ClearLoaderCache(Path.Combine(root, "missing-client")) == 0,
            "cache cleanup handles missing client/cache gracefully");

        // Symlink inside BepInEx/cache is skipped without deleting target or throwing.
        string victimFile = Path.Combine(root, "victim.txt");
        File.WriteAllText(victimFile, "keep");
        string cacheLink = Path.Combine(cacheDir, "linked-cache.dat");
        if (LinkFile(cacheLink, victimFile, "cache cleanup skips symlinked entry"))
        {
            LoaderHygiene.ClearLoaderCache(client, logRoot);
            Check(File.Exists(victimFile) && File.ReadAllText(victimFile) == "keep",
                "cache cleanup never deletes through symlinked cache entry");
            File.Delete(cacheLink);
        }

        // 2. Stray loader detection.
        string strayClient = Path.Combine(root, "stray-client");
        foreach (string rel in CorePayload) WriteRel(strayClient, rel, "expected");
        WriteRel(strayClient, ".doorstop_version", "4.5.0");
        var expectedWithVersion = CorePayload.Concat(new[] { ".doorstop_version" }).ToArray();
        Check(LoaderHygiene.FindStrayFiles(strayClient, expectedWithVersion).Length == 0,
            "clean client with expected .doorstop_version has no stray files");

        // Custom plugins are allowed and ignored.
        WriteRel(strayClient, "BepInEx/plugins/Custom/MyMod.dll", "user mod");
        Check(LoaderHygiene.FindStrayFiles(strayClient, expectedWithVersion).Length == 0,
            "plugins under BepInEx/plugins/Custom are not flagged as stray");

        // Unexpected files in core, unstripped_corlib, plugins (outside Custom), patchers, and root proxy DLLs are flagged.
        WriteRel(strayClient, "BepInEx/core/OldHarmony.dll", "stray");
        WriteRel(strayClient, "BepInEx/unstripped_corlib/ExtraLib.dll", "stray");
        WriteRel(strayClient, "BepInEx/plugins/OldPlugin.dll", "stray");
        WriteRel(strayClient, "BepInEx/patchers/OldPatcher.dll", "stray");
        WriteRel(strayClient, "version.dll", "proxy");
        WriteRel(strayClient, "winmm.dll", "proxy");
        WriteRel(strayClient, "dwmapi.dll", "proxy");
        string[] stray = LoaderHygiene.FindStrayFiles(strayClient, CorePayload);
        Check(stray.Contains("BepInEx/core/OldHarmony.dll"), "flags stray file in BepInEx/core");
        Check(stray.Contains("BepInEx/unstripped_corlib/ExtraLib.dll"), "flags stray file in BepInEx/unstripped_corlib");
        Check(stray.Contains("BepInEx/plugins/OldPlugin.dll"), "flags stray file in BepInEx/plugins outside Custom");
        Check(stray.Contains("BepInEx/patchers/OldPatcher.dll"), "flags stray file in BepInEx/patchers");
        Check(stray.Contains("version.dll") && stray.Contains("winmm.dll") && stray.Contains("dwmapi.dll"),
            "flags stray root proxy DLLs");
        Check(stray.Contains(".doorstop_version"),
            "flags .doorstop_version when not in expected payload");
        Check(!stray.Any(s => s.Contains("Custom")), "never flags files inside Custom plugins");

        string strayLogRoot = Path.Combine(root, "stray-log-root");
        string warned = null;
        LoaderHygiene.WarnStrayFiles(strayClient, CorePayload, strayLogRoot, m => warned = m);
        Check(warned != null && warned.Contains("Unexpected loader files found") && File.ReadAllText(InstallerLog.PathOf(strayLogRoot)).Contains("OldHarmony.dll"),
            "WarnStrayFiles logs to installer.log and invokes progress warning");

        // 3. NoConfirm diagnostic formatting.
        DateTime launched = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
        string diagClient = Path.Combine(root, "diag-client");
        WriteRel(diagClient, "winhttp.dll", "doorstop");
        WriteRel(diagClient, "BepInEx/plugins/SoloStone.Plugin.dll", "plugin");
        WriteRel(diagClient, "BepInEx/core/BepInEx.dll", "core");
        WriteRel(diagClient, "BepInEx/patchers/Extra.dll", "patcher");
        WriteRel(diagClient, "BepInEx/cache/chainloader.dat", "cache");
        WriteRel(diagClient, "winmm.dll", "stray-proxy");
        string diagLog = Path.Combine(diagClient, "BepInEx", "LogOutput.log");
        File.WriteAllText(diagLog, "Info: boot\nError: loader boom\nInfo: exiting\n");
        File.SetLastWriteTimeUtc(diagLog, launched.AddSeconds(-30));
        string diag = LoaderHygiene.FormatNoConfirmDiagnostics(diagClient, launched, CorePayload);
        Check(diag.Contains("winhttp.dll=present"), "NoConfirm diagnostics reports winhttp.dll present");
        Check(diag.Contains("doorstop_config.ini=missing"), "NoConfirm diagnostics reports missing doorstop_config.ini");
        Check(diag.Contains("LogOutput.log=stale"), "NoConfirm diagnostics marks stale LogOutput.log");
        Check(diag.Contains("loader boom") && diag.Contains("exiting"), "NoConfirm diagnostics includes error and tail lines");
        Check(diag.Contains("plugins=[SoloStone.Plugin.dll]") && diag.Contains("core=[BepInEx.dll]")
            && diag.Contains("patchers=[Extra.dll]") && diag.Contains("cache=[chainloader.dat]"),
            "NoConfirm diagnostics lists loader directories");
        Check(diag.Contains("strayRootProxies=[winmm.dll]"), "NoConfirm diagnostics lists stray root proxy DLLs");
        Check(diag.Contains("strayLoader=[") && diag.Contains("Extra.dll"), "NoConfirm diagnostics reports stray loader files");

        // Fresh LogOutput.log & capped output for huge logs/dirs.
        File.WriteAllText(diagLog, string.Join("\n", Enumerable.Range(0, 100).Select(i => "line-" + i + " " + new string('x', 80))));
        File.SetLastWriteTimeUtc(diagLog, launched.AddSeconds(5));
        for (int i = 0; i < 30; i++) WriteRel(diagClient, "BepInEx/cache/item_" + i.ToString("D2") + ".dat", "c");
        string diagFresh = LoaderHygiene.FormatNoConfirmDiagnostics(diagClient, launched, CorePayload);
        Check(diagFresh.Contains("LogOutput.log=fresh"), "NoConfirm diagnostics marks fresh LogOutput.log");
        Check(diagFresh.Length < 4096, "NoConfirm diagnostics caps log snippet and listings safely");
        Check(diagFresh.Contains("more)"), "NoConfirm diagnostics truncates large directory listings");

        // 4. Integration with UpdateEngine FinishForward and Undo: clears stale loader cache, preserves board art, warns on stray.
        var f = NewFixture(temp);
        string staleCacheFile = Path.Combine(f.Client, "BepInEx", "cache", "chainloader.dat");
        string boardArtFile = Path.Combine(f.Client, "BepInEx", "cache", "SoloStoneBoardArt", "board_7.png");
        WriteRel(f.Client, "BepInEx/cache/chainloader.dat", "stale");
        WriteRel(f.Client, "BepInEx/cache/SoloStoneBoardArt/board_7.png", "keep-plate");
        WriteRel(f.Client, "BepInEx/plugins/StrayMod.dll", "stray");
        var v2 = BuildRelease(f, "2.0.0");
        var eng = f.Engine();
        string staged = eng.Stage(ZipOf(f, "2.0.0"), v2);
        Check(Directory.Exists(staged), "staged 2.0.0 for hygiene test");
        var swap = eng.Apply(v2, false);
        Check(swap.Outcome == UpdateOutcome.Swapped, "upgrade to 2.0.0 swapped");
        Check(!File.Exists(staleCacheFile), "FinishForward cleared stale BepInEx/cache loader file");
        Check(File.ReadAllText(boardArtFile) == "keep-plate", "FinishForward preserved SoloStoneBoardArt");
        Check(File.ReadAllText(InstallerLog.PathOf(f.Root)).Contains("StrayMod.dll"), "FinishForward warned about stray loader file");

        // 5. Unconfirmed post-upgrade exit 0 handling (no false auto-rollback, actionable guidance when loader never started).
        Check(Health.Classify(false, false, 0) == HealthOutcome.NoEvidence, "exit 0 remains NoEvidence without auto-rollback");
        string reports = Path.Combine(f.Root, "reports");
        Directory.CreateDirectory(reports);
        DateTime startUtc = DateTime.UtcNow;
        string runId = "run-hygiene-1";
        string clientLog = Path.Combine(f.Client, "BepInEx", "LogOutput.log");
        WriteRel(f.Client, "BepInEx/LogOutput.log", "old run");
        File.SetLastWriteTimeUtc(clientLog, startUtc.AddMinutes(-5));
        string guidance = eng.UnconfirmedUpgradeMessage(reports, runId, f.Client, startUtc);
        Check(guidance != null && guidance.Contains("Roll back to 1.0.0") && guidance.Contains("2.0.0") && guidance.Contains("installer.log"),
            "unconfirmed post-upgrade exit 0 with stale log and missing stage surfaces rollback guidance");
        // Fresh LogOutput.log suppresses the loader-never-started rollback nudge.
        File.SetLastWriteTimeUtc(clientLog, startUtc.AddSeconds(1));
        Check(eng.UnconfirmedUpgradeMessage(reports, runId, f.Client, startUtc) == null,
            "fresh LogOutput.log suppresses unconfirmed-upgrade loader nudge");
        // Stale log but valid startup-stage.txt for this run suppresses the nudge.
        File.SetLastWriteTimeUtc(clientLog, startUtc.AddMinutes(-5));
        File.WriteAllLines(Path.Combine(reports, StartupStage.FileName), new[] { runId, StartupStage.Cards });
        Check(eng.UnconfirmedUpgradeMessage(reports, runId, f.Client, startUtc) == null,
            "matching startup-stage.txt suppresses unconfirmed-upgrade loader nudge");
        // Mismatched runId in startup-stage.txt does NOT suppress the nudge.
        File.WriteAllLines(Path.Combine(reports, StartupStage.FileName), new[] { "other-run", StartupStage.Cards });
        Check(eng.UnconfirmedUpgradeMessage(reports, runId, f.Client, startUtc) != null,
            "stale startup-stage.txt from another run does not suppress rollback guidance");

        // Undo also clears stale loader cache and preserves SoloStoneBoardArt.
        WriteRel(f.Client, "BepInEx/cache/undo_stale.dat", "stale-after-swap");
        var hr = eng.ReportHealth(HealthOutcome.Failed, "boom");
        Check(hr.Restored, "Undo restored 1.0.0 after failed health");
        Check(!File.Exists(Path.Combine(f.Client, "BepInEx", "cache", "undo_stale.dat")), "Undo cleared stale BepInEx/cache loader file");
        Check(File.ReadAllText(boardArtFile) == "keep-plate", "Undo preserved SoloStoneBoardArt");
        // After confirmation/undo (no Swapped journal), unconfirmed-upgrade message is null.
        Check(eng.UnconfirmedUpgradeMessage(reports, runId, f.Client, startUtc) == null,
            "no unconfirmed-upgrade guidance when no Swapped journal is active");

        // 6. StageFromDirectory flushes and CopyFresh strips read-only attributes.
        var f2 = NewFixture(temp);
        string srcApp = Path.Combine(f2.Base, "dir-stage-2.0.0");
        WriteAppTree(srcApp, "2.0.0", 15, "plugin 2.0.0", new[] { "NewOnly.dll" }, null);
        File.SetAttributes(Path.Combine(srcApp, "SoloStone.exe"), FileAttributes.ReadOnly);
        var relDir = new LatestRelease { Version = "2.0.0", SaveSchema = 15 };
        var eng2 = f2.Engine();
        string stagedDir = eng2.StageFromDirectory(srcApp, relDir);
        Check(Directory.Exists(stagedDir), "StageFromDirectory staged app cleanly");
        File.SetAttributes(Path.Combine(stagedDir, "payload", "BepInEx", "plugins", "SoloStone.Plugin.dll"), FileAttributes.ReadOnly);
        var swap2 = eng2.Apply(relDir, false);
        Check(swap2.Outcome == UpdateOutcome.Swapped, "upgrade from StageFromDirectory succeeded");
        string installedPlugin = Path.Combine(f2.Client, "BepInEx", "plugins", "SoloStone.Plugin.dll");
        Check((File.GetAttributes(installedPlugin) & FileAttributes.ReadOnly) == 0,
            "CopyFresh stream-copy strips read-only attribute from installed payload");
        Check((File.GetAttributes(Path.Combine(f2.App, "SoloStone.exe")) & FileAttributes.ReadOnly) == 0,
            "CopyFresh stream-copy strips read-only attribute from installed launcher");
        // Reset read-only attributes in temp so fixture cleanup always succeeds.
        File.SetAttributes(Path.Combine(srcApp, "SoloStone.exe"), FileAttributes.Normal);

        // 7. OfflineProbe.Awake wraps StartupTiming.Begin inside try so any failure routes to Fatal().
        string probePath = Path.Combine(AppContext.BaseDirectory, "plugin-source", "OfflineProbe.cs");
        string probe = File.ReadAllText(probePath);
        int awakeAt = probe.IndexOf("private void Awake()", StringComparison.Ordinal);
        string awakeBody = probe.Substring(awakeAt, probe.IndexOf("private void Fatal", awakeAt, StringComparison.Ordinal) - awakeAt);
        Check(awakeBody.IndexOf("try", StringComparison.Ordinal) < awakeBody.IndexOf("StartupTiming.Begin", StringComparison.Ordinal),
            "OfflineProbe.Awake calls StartupTiming.Begin inside try block");
        Check(awakeBody.Contains("catch (Exception error) { Fatal(error); }"),
            "OfflineProbe.Awake routes exceptions to Fatal()");

        // 8. FormatNoConfirmDiagnostics includes Unity.log freshness/tail/missing/symlink handling.
        string unityLog = Path.Combine(root, "reports", "Unity.log");
        Directory.CreateDirectory(Path.GetDirectoryName(unityLog));
        File.WriteAllText(unityLog, "Initialize engine version\nDirect3D 11\nCrash or quit line\n");
        File.SetLastWriteTimeUtc(unityLog, launched.AddSeconds(2));
        string diagWithUnity = LoaderHygiene.FormatNoConfirmDiagnostics(diagClient, launched, CorePayload, unityLog);
        Check(diagWithUnity.Contains("Unity.log=fresh") && diagWithUnity.Contains("Crash or quit line"),
            "NoConfirm diagnostics includes fresh Unity.log tail");
        File.SetLastWriteTimeUtc(unityLog, launched.AddHours(-2));
        string diagStaleUnity = LoaderHygiene.FormatNoConfirmDiagnostics(diagClient, launched, CorePayload, unityLog);
        Check(diagStaleUnity.Contains("Unity.log=stale"),
            "NoConfirm diagnostics marks stale Unity.log");
        string diagMissingUnity = LoaderHygiene.FormatNoConfirmDiagnostics(diagClient, launched, CorePayload, Path.Combine(root, "no-such-unity.log"));
        Check(diagMissingUnity.Contains("Unity.log=missing"),
            "NoConfirm diagnostics marks missing Unity.log");
        string unityLink = Path.Combine(root, "linked-unity.log");
        if (LinkFile(unityLink, unityLog, "NoConfirm diagnostics skips symlinked Unity.log"))
        {
            string diagLinkedUnity = LoaderHygiene.FormatNoConfirmDiagnostics(diagClient, launched, CorePayload, unityLink);
            Check(diagLinkedUnity.Contains("Unity.log=unreadable("),
                "NoConfirm diagnostics refuses symlinked Unity.log");
            File.Delete(unityLink);
        }

        // 9. DiagnosticLogExport: collects expected logs, newest 2 game log folders, truncates, redacts short username safely, excludes saves, works without install.json.
        string expRoot = Safety.Canonical(Path.Combine(root, "export-root"));
        string expClient = Safety.Canonical(Path.Combine(root, "export-client"));
        WriteRel(expRoot, "app/release.json", "{\"schema\":1,\"version\":\"0.9.0\",\"saveSchema\":35,\"sourceRevision\":\"abc123\"}");
        string usersPrefix = "C:\\" + "Users\\1";
        // Seed valid install.json referencing expClient (before writing Unity.log/installer.log so we can also verify InstallId + -hs-appcontainer redaction).
        var expRecord = new InstallRecord {
            Schema = InstallRecord.CurrentSchema, InstallId = Guid.NewGuid().ToString("N"), Root = expRoot, ClientPath = expClient,
            Source = Safety.Canonical(Path.Combine(root, "source-hs")), ClientVersion = "37.0.0", ReleaseVersion = "0.9.0",
            Files = new System.Collections.Generic.Dictionary<string, string> { ["Hearthstone.exe"] = new string('A', 64) },
            IdentityFiles = new System.Collections.Generic.Dictionary<string, string>(),
            Payload = new Payload { Schema = 1, DoorstopVersion = "4.5.0", BepInExVersion = "5.4.23.5", SourceRevision = "abc123", Files = new System.Collections.Generic.Dictionary<string, string>() }
        };
        WriteRel(expRoot, "reports/installer.log", "2026-12-30 19:13:11Z  Started " + usersPrefix + "\\AppData\\Local\\SoloStone count=198 id=123 PC=LABBOX1 rule=SoloStone-" + expRecord.InstallId + "-out\n");
        WriteRel(expRoot, "reports/Unity.log", new string('U', 5 * 1024 * 1024) + "\nargs: -hs-appcontainer " + expRecord.InstallId + " END_UNITY_LINE\n");
        WriteRel(expRoot, "reports/startup-stage.txt", "12345678-1234-1234-1234-1234567890ab\nchecking client bindings\n");
        WriteRel(expRoot, "reports/client-check.txt", "ok runId=abcdef-1234 -hs-native-ui-run tok999 -hs-profile-relaunch-token rt888\n");
        WriteRel(expRoot, "saves/profile.xml", "<Secret>do-not-export</Secret>");
        WriteRel(expClient, "winhttp.dll", "loader");
        WriteRel(expClient, "doorstop_config.ini", "[General]\nenabled=true\n");
        WriteRel(expClient, "BepInEx/LogOutput.log", "loaded plugin for " + usersPrefix + "\\Desktop\n");
        WriteRel(expClient, "BepInEx/config/BepInEx.cfg", "[Logging]\n");
        WriteRel(expClient, "BepInEx/plugins/SoloStone.Plugin.dll", "binary");
        WriteRel(expClient, "BepInEx/plugins/LABBOX1_extra.dll", "binary");
        string oldLogDir = Path.Combine(expClient, "Logs", "Hearthstone_2026_12_01_00_00_00");
        string midLogDir = Path.Combine(expClient, "Logs", "Hearthstone_2026_12_29_00_00_00");
        string newLogDir = Path.Combine(expClient, "Logs", "Hearthstone_2026_12_30_00_00_00");
        string oddLogDir = Path.Combine(expClient, "Logs", "Hearthstone_LABBOX1_custom");
        WriteRel(oldLogDir, "Hearthstone.log", "old-game-log");
        WriteRel(midLogDir, "Hearthstone.log", "mid-game-log");
        WriteRel(newLogDir, "Hearthstone.log", "new-game-log");
        WriteRel(oddLogDir, "Hearthstone.log", "odd-game-log");
        Directory.SetLastWriteTimeUtc(oldLogDir, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        Directory.SetLastWriteTimeUtc(midLogDir, new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc));
        Directory.SetLastWriteTimeUtc(newLogDir, new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc));
        Directory.SetLastWriteTimeUtc(oddLogDir, new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));

        Atomic.Save(Path.Combine(expRoot, "install.json"), expRecord);
        WriteRel(expClient, InstallRecord.Marker, expRecord.InstallId);

        // Symlinked client-check.txt must be skipped safely.
        string checkPath = Path.Combine(expRoot, "reports", "client-check.txt");
        File.Delete(checkPath);
        string realCheck = Path.Combine(root, "real-check.txt");
        File.WriteAllText(realCheck, "outside");
        bool linkedCheck = LinkFile(checkPath, realCheck, "DiagnosticLogExport skips symlinked log");

        string zipOut = Path.Combine(root, "exported-logs.zip");
        var exported = DiagnosticLogExport.Export(expRoot, zipOut, usersPrefix, usersPrefix + "\\AppData\\Local", "1", "LABBOX1");
        Check(File.Exists(exported.ZipPath) && exported.EntryCount >= 8, "DiagnosticLogExport creates zip with expected entries");
        using (var za = System.IO.Compression.ZipFile.OpenRead(exported.ZipPath))
        {
            Check(za.GetEntry("summary.json") != null, "export zip includes summary.json");
            Check(za.GetEntry("saves/profile.xml") == null && za.Entries.All(e => !e.FullName.Contains("profile.xml") && !e.FullName.EndsWith(".dll")),
                "export zip excludes saves and binaries");
            Check(za.GetEntry("game/Hearthstone_2026_12_30_00_00_00/Hearthstone.log") != null
                && za.GetEntry("game/Hearthstone_2026_12_29_00_00_00/Hearthstone.log") != null
                && za.GetEntry("game/Hearthstone_2026_12_01_00_00_00/Hearthstone.log") == null
                && za.GetEntry("game/Hearthstone_LABBOX1_custom/Hearthstone.log") == null,
                "export zip includes only the 2 newest timestamped game log folders");
            using (var sr = new StreamReader(za.GetEntry("launcher/startup-stage.txt").Open()))
            {
                string stTxt = sr.ReadToEnd();
                Check(stTxt.Contains("<RUN_ID>") && !stTxt.Contains("12345678-1234-1234-1234-1234567890ab"),
                    "export redacts GUID run ID in startup-stage.txt");
            }
            using (var sr = new StreamReader(za.GetEntry("launcher/installer.log").Open()))
            {
                string logTxt = sr.ReadToEnd();
                Check(logTxt.Contains("<LOCALAPPDATA>") && logTxt.Contains("count=198") && logTxt.Contains("id=123") && logTxt.Contains("PC=<MACHINE>") && !logTxt.Contains("LABBOX1") && !logTxt.Contains(expRecord.InstallId) && logTxt.Contains("<INSTALL_ID>"),
                    "short username redaction preserves numbers while redacting paths, machine name, and installId");
            }
            using (var sr = new StreamReader(za.GetEntry("launcher/Unity.log").Open()))
            {
                string uTxt = sr.ReadToEnd();
                Check(uTxt.Contains("truncated to last") && uTxt.Contains("END_UNITY_LINE") && !uTxt.Contains(expRecord.InstallId) && uTxt.Contains("-hs-appcontainer <REDACTED>"),
                    "oversized Unity.log keeps tail with truncation marker and redacts -hs-appcontainer installId");
            }
            using (var sr = new StreamReader(za.GetEntry("summary.json").Open()))
            {
                string sTxt = sr.ReadToEnd();
                Check(!sTxt.Contains(expRecord.InstallId) && !sTxt.Contains("LABBOX1") && sTxt.Contains("<MACHINE>_extra.dll")
                    && sTxt.Contains("\"protectionMode\":\"WindowsFirewall\"") && sTxt.Contains("Hearthstone_2026_12_30_00_00_00"),
                    "summary.json omits installId, redacts layout names, and records protectionMode and entries");
                if (linkedCheck) Check(za.GetEntry("launcher/client-check.txt") == null && sTxt.Contains("skipped_link"),
                    "export skips symlinked file and records skipped_link status");
            }
        }

        // Redaction unit checks: 1-char Windows user path (raw & JSON-escaped), MACHINE\user, -hs-appcontainer, and >=4 char username.
        string redShort = DiagnosticLogExport.RedactText(usersPrefix + "\\foo C:\\\\Users\\\\1\\\\bar LABBOX1\\1 bar=1 baz=1234", null, null, "1", "LABBOX1");
        Check(redShort == "C:\\" + "Users\\<USER>\\foo C:\\\\Users\\\\<USER>\\\\bar <MACHINE>\\<USER> bar=1 baz=1234",
            "RedactText redacts 1-char username in raw/JSON Users paths and MACHINE\\user without corrupting numbers");
        string redLong = DiagnosticLogExport.RedactText(@"Hello Alice from ALICE on MYPC-01 -hs-native-ui-run abc-123 -hs-profile-relaunch-token tok-99 -hs-appcontainer inst-42 runId=r-77", null, null, "alice", "mypc-01", "inst-42");
        Check(redLong == "Hello <USER> from <USER> on <MACHINE> -hs-native-ui-run <REDACTED> -hs-profile-relaunch-token <REDACTED> -hs-appcontainer <REDACTED> runId=<REDACTED>",
            "RedactText redacts long username, machine name, launch tokens, and appcontainer installId");

        // Destination inside saves/app/client (including non-existent subdirectories) is refused.
        bool refused = false;
        try { DiagnosticLogExport.Export(expRoot, Path.Combine(expRoot, "saves", "bad.zip")); }
        catch (InvalidOperationException) { refused = true; }
        Check(refused, "DiagnosticLogExport refuses writing zip inside saves folder");
        bool refusedSub = false;
        string forbiddenSub = Path.Combine(expRoot, "saves", "nested-not-created");
        try { DiagnosticLogExport.Export(expRoot, Path.Combine(forbiddenSub, "bad.zip")); }
        catch (InvalidOperationException) { refusedSub = true; }
        Check(refusedSub && !Directory.Exists(forbiddenSub), "DiagnosticLogExport refuses writing zip into non-existent subdirectory inside saves folder");

        // Export still works cleanly when install.json is missing.
        string bareRoot = Path.Combine(root, "bare-root");
        WriteRel(bareRoot, "reports/installer.log", "preflight failed before install\n");
        string bareZip = Path.Combine(root, "bare-logs.zip");
        var bareResult = DiagnosticLogExport.Export(bareRoot, bareZip);
        Check(File.Exists(bareResult.ZipPath), "DiagnosticLogExport works without install.json");
        using (var za = System.IO.Compression.ZipFile.OpenRead(bareResult.ZipPath))
        using (var sr = new StreamReader(za.GetEntry("summary.json").Open()))
            Check(sr.ReadToEnd().Contains("install.json missing") && za.GetEntry("launcher/installer.log") != null,
                "export without install.json still includes installer.log and records installError");

        // 10. #975: Unchanged clean loader files (winhttp.dll, doorstop_config.ini, core/*, unstripped_corlib/*) stay
        // untouched on disk across plugin-only upgrades and rollbacks, while changed or read-only loader files still update.
        var keepFix = NewFixture(temp);
        string keepWinhttp = Path.Combine(keepFix.Client, "winhttp.dll");
        string keepDoorstop = Path.Combine(keepFix.Client, "doorstop_config.ini");
        DateTime oldStamp = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(keepWinhttp, oldStamp);
        File.SetLastWriteTimeUtc(keepDoorstop, oldStamp);
        var keepV2 = BuildRelease(keepFix, "2.0.0");
        var keepEng = keepFix.Engine();
        keepEng.Stage(ZipOf(keepFix, "2.0.0"), keepV2);
        var keepSwap = keepEng.Apply(keepV2, false);
        Check(keepSwap.Outcome == UpdateOutcome.Swapped, "#975 upgrade with unchanged loader files succeeds");
        Check(File.GetLastWriteTimeUtc(keepWinhttp) == oldStamp && File.GetLastWriteTimeUtc(keepDoorstop) == oldStamp,
            "#975 unchanged clean winhttp.dll and doorstop_config.ini stay untouched in place across upgrade");
        Check(!keepEng.Journal.Moves.Any(m => Safety.Same(m.Dst, keepWinhttp) || (m.Op == "move" && Safety.Same(m.Src, keepWinhttp))),
            "#975 swap journal keeps unchanged winhttp.dll read-only without moving or rewriting client copy");
        Check(File.ReadAllText(Path.Combine(keepFix.Client, "BepInEx", "plugins", "SoloStone.Plugin.dll")) == "plugin 2.0.0",
            "#975 changed plugin DLL is still updated");
        // Tampering with an untouched in-place winhttp.dll must still block rollback cleanly.
        string savedWinhttp = File.ReadAllText(keepWinhttp);
        File.WriteAllText(keepWinhttp, "tampered winhttp");
        var tamperedRb = keepEng.Rollback();
        Check(tamperedRb.Outcome == RollbackOutcome.NoPrevious,
            "#975 rollback refuses when an in-place loader file was tampered with");
        File.WriteAllText(keepWinhttp, savedWinhttp);
        File.SetLastWriteTimeUtc(keepWinhttp, oldStamp);
        var goodRb = keepEng.Rollback();
        Check(goodRb.Outcome == RollbackOutcome.Done && File.GetLastWriteTimeUtc(keepWinhttp) == oldStamp,
            "#975 rollback restores previous plugin while keeping unchanged winhttp.dll untouched");
        FsOps.DeleteTree(keepFix.Base);

        // When winhttp.dll IS changed in a new release, the swap replaces it cleanly and leaves it writable.
        var changeFix = NewFixture(temp);
        string chWinhttp = Path.Combine(changeFix.Client, "winhttp.dll");
        File.SetAttributes(chWinhttp, FileAttributes.ReadOnly);
        var chV2 = BuildRelease(changeFix, "2.0.0", tamper: dir => {
            string pWin = Path.Combine(dir, "payload", "winhttp.dll");
            File.WriteAllText(pWin, "new doorstop 4.6");
            string pjPath = Path.Combine(dir, "payload.json");
            var pj = Json.Read<Payload>(pjPath);
            pj.Files["winhttp.dll"] = Hashes.FileHash(pWin);
            Json.Save(pjPath, pj);
        });
        var chEng = changeFix.Engine();
        chEng.Stage(ZipOf(changeFix, "2.0.0"), chV2);
        var chSwap = chEng.Apply(chV2, false);
        Check(chSwap.Outcome == UpdateOutcome.Swapped && File.ReadAllText(chWinhttp) == "new doorstop 4.6"
            && (File.GetAttributes(chWinhttp) & FileAttributes.ReadOnly) == 0,
            "#975 changed winhttp.dll is replaced cleanly and becomes writable");
        FsOps.DeleteTree(changeFix.Base);

        // Read-only unchanged winhttp.dll is NOT kept in place: it is rewritten writable via CopyFresh.
        var roWinFix = NewFixture(temp);
        string roWinhttp = Path.Combine(roWinFix.Client, "winhttp.dll");
        File.SetAttributes(roWinhttp, FileAttributes.ReadOnly);
        Check(!LoaderHygiene.CanKeepClientFileInPlace(roWinFix.Client, "winhttp.dll", Hashes.FileHash(roWinhttp), Hashes.FileHash(roWinhttp)),
            "#975 read-only winhttp.dll is not kept in place");
        var roV2 = BuildRelease(roWinFix, "2.0.0");
        var roEng = roWinFix.Engine();
        roEng.Stage(ZipOf(roWinFix, "2.0.0"), roV2);
        var roSwap = roEng.Apply(roV2, false);
        Check(roSwap.Outcome == UpdateOutcome.Swapped && (File.GetAttributes(roWinhttp) & FileAttributes.ReadOnly) == 0,
            "#975 read-only winhttp.dll is replaced cleanly and becomes writable");
        FsOps.DeleteTree(roWinFix.Base);

        // 11. #975: LogFailure during phase moved (ReplaceExe) reports committing record / replacing SoloStone.exe, not last move.
        var logFix = NewFixture(temp);
        var logV2 = BuildRelease(logFix, "2.0.0");
        var logEng = logFix.Engine(label => { if (label == "exe:replace") throw new IOException("Could not put SoloStone.exe in place (Windows error 5)."); });
        logEng.Stage(ZipOf(logFix, "2.0.0"), logV2);
        logFix.Host.HelperResult = null;
        var logRes = logEng.Apply(logV2, false);
        logRes = logFix.Host.HelperResult ?? logRes;
        Check(logRes.Outcome == UpdateOutcome.Failed, "simulated ReplaceExe failure fails swap and undoes cleanly");
        string failLog = File.ReadAllText(InstallerLog.PathOf(logFix.Root));
        Check(failLog.Contains("phase moved, committing record / replacing SoloStone.exe") && !failLog.Contains("-> " + Path.Combine(logFix.Client, "winhttp.dll")),
            "#975 LogFailure at ReplaceExe blames SoloStone.exe replace instead of the last move");
        FsOps.DeleteTree(logFix.Base);

        // 12. #975: SanitizeLoaderFiles, ScrubDoorstopEnvironment, and enhanced NoConfirm / export crash log collection.
        string sanClient = Path.Combine(root, "sanitize-client");
        string sanLogRoot = Path.Combine(root, "sanitize-log");
        WriteRel(sanClient, "winhttp.dll", "doorstop");
        WriteRel(sanClient, "doorstop_config.ini", "[General]\nenabled=true\n");
        WriteRel(sanClient, "BepInEx/plugins/SoloStone.Plugin.dll", "plugin");
        WriteRel(sanClient, "doorstop_20261230.log", "Doorstop error: failed to load target assembly\n");
        File.SetAttributes(Path.Combine(sanClient, "winhttp.dll"), FileAttributes.ReadOnly);
        File.SetAttributes(Path.Combine(sanClient, "BepInEx", "plugins", "SoloStone.Plugin.dll"), FileAttributes.ReadOnly);
        int sanCount = LoaderHygiene.SanitizeLoaderFiles(sanClient, new[] { "winhttp.dll", "doorstop_config.ini", "BepInEx/plugins/SoloStone.Plugin.dll" }, sanLogRoot);
        Check(sanCount == 2 && (File.GetAttributes(Path.Combine(sanClient, "winhttp.dll")) & FileAttributes.ReadOnly) == 0,
            "#975 SanitizeLoaderFiles clears ReadOnly attributes on loader/plugin files");
        Check(File.ReadAllText(InstallerLog.PathOf(sanLogRoot)).Contains("Sanitized 2 loader files"),
            "#975 SanitizeLoaderFiles logs summary to installer.log");

        var env = new System.Collections.Specialized.StringDictionary {
            ["DOORSTOP_DISABLE"] = "1",
            ["DOORSTOP_ENABLED"] = "FALSE",
            ["DOORSTOP_TARGET_ASSEMBLY"] = "evil.dll",
            ["PATH"] = "/usr/bin"
        };
        int scrubbed = LoaderHygiene.ScrubDoorstopEnvironment(env);
        Check(scrubbed == 3 && !env.ContainsKey("DOORSTOP_DISABLE") && !env.ContainsKey("DOORSTOP_ENABLED")
            && !env.ContainsKey("DOORSTOP_TARGET_ASSEMBLY") && env["PATH"] == "/usr/bin",
            "#975 ScrubDoorstopEnvironment removes Doorstop overrides without touching other vars");

        string sanDiag = LoaderHygiene.FormatNoConfirmDiagnostics(sanClient, launched, CorePayload);
        Check(sanDiag.Contains("winhttp.dll=present(bytes=") && sanDiag.Contains("motw=no)")
            && sanDiag.Contains("doorstop_config.ini=present(bytes=") && sanDiag.Contains("enabled=true)")
            && sanDiag.Contains("doorstop_20261230.log=") && sanDiag.Contains("failed to load target assembly"),
            "#975 FormatNoConfirmDiagnostics reports winhttp attrs/motw, doorstop enabled flag, and doorstop_*.log");

        // Export collects recognized doorstop_*.log / preloader_*.log under sanitized entry names, rejects stray/username logs,
        // and records winhttpAttributes/winhttpMotw in summary.json.
        WriteRel(expClient, "doorstop_20261230.log", "Error on LABBOX1 for " + usersPrefix + "\\doorstop\n");
        WriteRel(expClient, "preloader_20261230_191515_123.log", "Preloader boom on LABBOX1\n");
        WriteRel(expClient, "doorstop_LABBOX1_Alice.log", "should-not-be-exported\n");
        WriteRel(expClient, "doorstop_20261230.log.bak", "should-not-be-exported\n");
        WriteRel(expClient, "doorstop_20261230.log2", "should-not-be-exported\n");
        Check(LoaderHygiene.IsRecognizedLoaderCrashLogName("doorstop_20261230.log")
            && LoaderHygiene.IsRecognizedLoaderCrashLogName("doorstop_00001a2b.log")
            && LoaderHygiene.IsRecognizedLoaderCrashLogName("preloader_20261230_191515_123.log")
            && !LoaderHygiene.IsRecognizedLoaderCrashLogName("doorstop_LABBOX1_Alice.log")
            && !LoaderHygiene.IsRecognizedLoaderCrashLogName("doorstop_20261230.log.bak")
            && !LoaderHygiene.IsRecognizedLoaderCrashLogName("doorstop_20261230.log2"),
            "Finding 6: loader crash log filter accepts only strict recognized doorstop_/preloader_ names with exact .log extension");
        string zipOut2 = Path.Combine(root, "exported-logs-2.zip");
        var exported2 = DiagnosticLogExport.Export(expRoot, zipOut2, usersPrefix, usersPrefix + "\\AppData\\Local", "1", "LABBOX1");
        using (var za = System.IO.Compression.ZipFile.OpenRead(exported2.ZipPath))
        {
            var dEntry = za.GetEntry("bepinex/doorstop-1.log");
            var pEntry = za.GetEntry("bepinex/preloader-1.log");
            Check(dEntry != null && pEntry != null, "Finding 6: DiagnosticLogExport writes recognized loader logs to sanitized archive entry names");
            Check(za.Entries.All(e => !e.FullName.Contains("LABBOX1") && !e.FullName.Contains("Alice") && !e.FullName.Contains(".bak") && !e.FullName.Contains(".log2")),
                "Finding 6: DiagnosticLogExport never exports unrecognized/arbitrary loader log filenames into archive paths");
            using (var sr = new StreamReader(dEntry.Open()))
            {
                string dTxt = sr.ReadToEnd();
                Check(!dTxt.Contains("LABBOX1") && dTxt.Contains("<MACHINE>") && dTxt.Contains("<USER_PROFILE>"),
                    "#975 DiagnosticLogExport redacts doorstop log content");
            }
            using (var sr = new StreamReader(za.GetEntry("summary.json").Open()))
            {
                string sTxt = sr.ReadToEnd();
                string normalized = sTxt.Replace("\\/", "/");
                Check(normalized.Contains("\"winhttpMotw\":false") && normalized.Contains("\"winhttpAttributes\":")
                    && normalized.Contains("bepinex/doorstop-1.log") && normalized.Contains("bepinex/preloader-1.log")
                    && !normalized.Contains("doorstop_LABBOX1"),
                    "#975 summary.json records winhttpMotw, winhttpAttributes, and sanitized loader log entry names");
            }
        }

        // 13. #747 & Findings 3, 7: LauncherProcess.StartApp / TryStartAfterCommit / StartUninstaller & Messages.Friendly(Win32Exception).
        int savedDelay = LauncherProcess.RetryDelayMs;
        LauncherProcess.RetryDelayMs = 1;
        try
        {
            string missingRoot = Path.Combine(root, "missing-app-root");
            Directory.CreateDirectory(Path.Combine(missingRoot, "app"));
            var logs = new System.Collections.Generic.List<string>();
            int sleeps = 0;
            bool threwMissing = false;
            try { LauncherProcess.StartApp(missingRoot, "launch", _ => { }, _ => sleeps++, logs.Add); }
            catch (InvalidOperationException e) { threwMissing = e.Message.Contains("SoloStone.exe is missing") && e.Message.Contains("antivirus quarantine"); }
            Check(threwMissing && sleeps == 5 && logs.Any(l => l.Contains("missing")),
                "#747 missing SoloStone.exe retries briefly then throws friendly antivirus-quarantine guidance");

            // Finding 7: TryStartAfterCommit reports warning and returns false without throwing so post-commit exit code stays 0.
            logs.Clear();
            bool reopened = LauncherProcess.TryStartAfterCommit(missingRoot, "launch --after-helper", _ => { }, out string reopenWarn, _ => { }, logs.Add);
            Check(!reopened && reopenWarn != null && reopenWarn.Contains("finished updating") && logs.Any(l => l.Contains("update remains installed")),
                "Finding 7: TryStartAfterCommit separates post-commit launch failure from installation failure");

            string presentRoot = Path.Combine(root, "present-app-root");
            WriteRel(presentRoot, "app/SoloStone.exe", "launcher");
            int attempts = 0;
            LauncherProcess.StartApp(presentRoot, "launch --after-helper", _ => {
                attempts++;
                if (attempts < 3) throw new System.ComponentModel.Win32Exception(32, "sharing violation");
            }, _ => { }, logs.Add);
            Check(attempts == 3, "#747 transient Win32Exception (error 32) retries and succeeds");

            // Finding 3: if SoloStone.exe is replaced with a symlink between retries, StartApp fails closed before invoking start.
            string linkRoot = Path.Combine(root, "link-retry-root");
            string linkExe = Path.Combine(linkRoot, "app", "SoloStone.exe");
            string outsideTarget = Path.Combine(root, "outside-exe.bin");
            WriteRel(linkRoot, "app/SoloStone.exe", "real launcher");
            File.WriteAllText(outsideTarget, "planted binary");
            int linkStartCalls = 0;
            bool linkBlocked = false;
            bool linkPlanted = false;
            try
            {
                LauncherProcess.StartApp(linkRoot, "launch", _ => {
                    linkStartCalls++;
                    if (linkStartCalls == 1)
                    {
                        File.Delete(linkExe);
                        linkPlanted = LinkFile(linkExe, outsideTarget, "plant symlink between StartApp retries");
                        throw new System.ComponentModel.Win32Exception(32, "sharing violation");
                    }
                }, _ => { }, logs.Add);
            }
            catch (InvalidOperationException) { linkBlocked = true; }
            if (linkPlanted)
            {
                Check(linkBlocked && linkStartCalls == 1,
                    "Finding 3: StartApp revalidates links before every retry and fails closed without launching planted symlink");
                File.Delete(linkExe);
            }

            // Finding 3: expectedSha mismatch fails closed without launching.
            bool shaBlocked = false;
            int shaStartCalls = 0;
            try { LauncherProcess.StartApp(presentRoot, "launch", _ => shaStartCalls++, _ => { }, logs.Add, expectedSha: new string('0', 64)); }
            catch (InvalidOperationException e) { shaBlocked = e.Message.Contains("changed unexpectedly"); }
            Check(shaBlocked && shaStartCalls == 0, "Finding 3: StartApp fails closed when expectedSha mismatches");

            // Finding 2 & 5: PrepareOwnedFile and SanitizeLoaderFiles fail closed on symlinks and normalize attributes before unblocking.
            string symClient = Path.Combine(root, "sym-sanitize-client");
            WriteRel(symClient, "winhttp.dll", "real");
            File.Delete(Path.Combine(symClient, "winhttp.dll"));
            if (LinkFile(Path.Combine(symClient, "winhttp.dll"), outsideTarget, "symlinked winhttp fails closed in SanitizeLoaderFiles"))
            {
                bool symThrew = false;
                try { LoaderHygiene.SanitizeLoaderFiles(symClient, new[] { "winhttp.dll" }); }
                catch (InvalidOperationException) { symThrew = true; }
                Check(symThrew, "Finding 2: SanitizeLoaderFiles fails closed on symlinked loader file instead of swallowing link rejection");
                File.Delete(Path.Combine(symClient, "winhttp.dll"));
            }

            bool threwNotFound = false;
            logs.Clear();
            try { LauncherProcess.StartApp(presentRoot, "launch", _ => throw new System.ComponentModel.Win32Exception(2, "file not found"), _ => { }, logs.Add); }
            catch (InvalidOperationException e) { threwNotFound = e.Message.Contains("was not found") && e.Message.Contains("antivirus"); }
            Check(threwNotFound && logs.Any(l => l.Contains("Win32 error 2")),
                "#747 persistent Win32Exception error 2 produces friendly message and logs Win32 error code");

            bool threwBlocked = false;
            try { LauncherProcess.StartApp(presentRoot, "launch", _ => throw new System.ComponentModel.Win32Exception(225, "virus"), _ => { }, logs.Add); }
            catch (InvalidOperationException e) { threwBlocked = e.Message.Contains("blocked") && e.Message.Contains("225"); }
            Check(threwBlocked, "#747 Win32Exception error 225 produces clear antivirus-blocked guidance");

            bool threwUnins = false;
            try { LauncherProcess.StartUninstaller(Path.Combine(presentRoot, "app", "unins000.exe"), false, _ => { }, logs.Add); }
            catch (InvalidOperationException e) { threwUnins = e.Message.Contains("unins000.exe") && e.Message.Contains("missing"); }
            Check(threwUnins, "#747 StartUninstaller handles missing unins000.exe cleanly");

            Check(Messages.Friendly(new System.ComponentModel.Win32Exception(2)).Contains("could not be found")
                && !Messages.Friendly(new System.ComponentModel.Win32Exception(2)).Contains("SoloStone-error.log"),
                "#747 Messages.Friendly turns Win32 error 2 into friendly guidance without raw error-log fallback");
            Check(Messages.Friendly(new System.ComponentModel.Win32Exception(225)).Contains("blocked"),
                "#747 Messages.Friendly turns Win32 error 225 into friendly blocked guidance");
        }
        finally { LauncherProcess.RetryDelayMs = savedDelay; }

        // 14. Finding 1: Automatic rollback (ReportHealth Failed) validates retained keep loader files and restores
        // missing/damaged ones from releases\ backup; if both live and backup are damaged, Undo fails closed without deleting recovery state.
        var autoUndoFix = NewFixture(temp);
        string autoWinhttp = Path.Combine(autoUndoFix.Client, "winhttp.dll");
        string origWinhttpText = File.ReadAllText(autoWinhttp);
        var autoV2 = BuildRelease(autoUndoFix, "2.0.0");
        var autoEng = autoUndoFix.Engine();
        autoEng.Stage(ZipOf(autoUndoFix, "2.0.0"), autoV2);
        Check(autoEng.Apply(autoV2, false).Outcome == UpdateOutcome.Swapped, "Finding 1 setup swap succeeds");
        // Corrupt live retained winhttp.dll after swap, then trigger automatic health failure rollback.
        File.WriteAllText(autoWinhttp, "corrupted during play");
        var autoHr = autoEng.ReportHealth(HealthOutcome.Failed, "loader crash");
        Check(autoHr.Restored && File.ReadAllText(autoWinhttp) == origWinhttpText && !autoEng.JournalActive,
            "Finding 1: automatic rollback restores corrupted retained winhttp.dll from verified releases backup");
        FsOps.DeleteTree(autoUndoFix.Base);

        var deadUndoFix = NewFixture(temp);
        string deadWinhttp = Path.Combine(deadUndoFix.Client, "winhttp.dll");
        var deadV2 = BuildRelease(deadUndoFix, "2.0.0");
        var deadEng = deadUndoFix.Engine();
        deadEng.Stage(ZipOf(deadUndoFix, "2.0.0"), deadV2);
        Check(deadEng.Apply(deadV2, false).Outcome == UpdateOutcome.Swapped, "Finding 1 fail-closed setup swap succeeds");
        File.Delete(deadWinhttp);
        File.WriteAllText(Path.Combine(deadUndoFix.Root, "releases", "1.0.0", "client", "winhttp.dll"), "corrupted backup too");
        bool undoFailedClosed = false;
        try { deadEng.ReportHealth(HealthOutcome.Failed, "loader crash"); }
        catch (InvalidOperationException) { undoFailedClosed = true; }
        Check(undoFailedClosed && deadEng.JournalActive && Directory.Exists(Path.Combine(deadUndoFix.Root, "releases", "1.0.0")),
            "Finding 1: when both live retained winhttp.dll and backup are damaged, Undo fails closed without deleting journal or releases");
        FsOps.DeleteTree(deadUndoFix.Base);

        // 15. Pass 2 Finding 1: Hardlinked files rejected during Plan() BEFORE journal creation or any moves,
        // post-Plan hardlink race undoes cleanly without stranding journal, and post-swap hardlink blocks Rollback cleanly.
        var hlPlanFix = NewFixture(temp);
        string hlPlanWinhttp = Path.Combine(hlPlanFix.Client, "winhttp.dll");
        string hlPlanOrigExe = File.ReadAllText(Path.Combine(hlPlanFix.App, "SoloStone.exe"));
        var hlPlanV2 = BuildRelease(hlPlanFix, "2.0.0", tamper: work => {
            string w = Path.Combine(work, "payload", "winhttp.dll");
            File.WriteAllText(w, "new winhttp bytes");
            var p = Json.Read<Payload>(Path.Combine(work, "payload.json"));
            p.Files["winhttp.dll"] = Hashes.FileHash(w);
            Atomic.Save(Path.Combine(work, "payload.json"), p);
        });
        var hlPlanEng = hlPlanFix.Engine();
        hlPlanEng.Stage(ZipOf(hlPlanFix, "2.0.0"), hlPlanV2);
        try {
            ConfigRepair.LinkCountOverride = p => Safety.Same(Path.GetFullPath(p), Path.GetFullPath(hlPlanWinhttp)) ? 2 : 1;
            var hlPlanApply = hlPlanEng.Apply(hlPlanV2, false);
            var hlPlanRes = hlPlanFix.Host.HelperResult ?? hlPlanApply;
            Check(hlPlanRes.Outcome == UpdateOutcome.Failed
                && !hlPlanEng.JournalActive
                && !File.Exists(Path.Combine(hlPlanFix.Root, "journal.json"))
                && !Directory.Exists(Path.Combine(hlPlanFix.Root, "releases", "1.0.0"))
                && File.ReadAllText(Path.Combine(hlPlanFix.App, "SoloStone.exe")) == hlPlanOrigExe,
                "Pass 2 Finding 1: hardlinked winhttp.dll is rejected in Plan() before journal creation, releases cleanup, or any moves");
        }
        finally { ConfigRepair.LinkCountOverride = null; }
        FsOps.DeleteTree(hlPlanFix.Base);

        // Post-Plan hardlink race on a moved file: MoveFile rejects before renaming, Undo restores cleanly without stranding journal.
        var hlRaceFix = NewFixture(temp);
        string hlRaceWinhttp = Path.Combine(hlRaceFix.Client, "winhttp.dll");
        string hlRaceOrigWinhttp = File.ReadAllText(hlRaceWinhttp);
        var hlRaceV2 = BuildRelease(hlRaceFix, "2.0.0", tamper: work => {
            string w = Path.Combine(work, "payload", "winhttp.dll");
            File.WriteAllText(w, "changed winhttp bytes");
            var p = Json.Read<Payload>(Path.Combine(work, "payload.json"));
            p.Files["winhttp.dll"] = Hashes.FileHash(w);
            Atomic.Save(Path.Combine(work, "payload.json"), p);
        });
        bool raceActive = false;
        var hlRaceEng = hlRaceFix.Engine(point => { if (point == "phase:planned") raceActive = true; });
        hlRaceEng.Stage(ZipOf(hlRaceFix, "2.0.0"), hlRaceV2);
        try {
            ConfigRepair.LinkCountOverride = p => raceActive && Safety.Same(Path.GetFullPath(p), Path.GetFullPath(hlRaceWinhttp)) ? 2 : 1;
            var hlRaceApply = hlRaceEng.Apply(hlRaceV2, false);
            var hlRaceRes = hlRaceFix.Host.HelperResult ?? hlRaceApply;
            Check(raceActive
                && hlRaceRes.Outcome == UpdateOutcome.Failed
                && !hlRaceEng.JournalActive
                && !File.Exists(Path.Combine(hlRaceFix.Root, "journal.json"))
                && File.ReadAllText(hlRaceWinhttp) == hlRaceOrigWinhttp
                && InstallRecord.Load(hlRaceFix.Root).ReleaseVersion == "1.0.0",
                "Pass 2 Finding 1: post-Plan hardlink race fails before rename and Undo cleans up journal without getting stuck");
        }
        finally { ConfigRepair.LinkCountOverride = null; }
        FsOps.DeleteTree(hlRaceFix.Base);

        // Post-swap hardlink before manual Rollback(): refused cleanly with NoPrevious instead of stranding an Undo journal.
        var hlRbFix = NewFixture(temp);
        string hlRbWinhttp = Path.Combine(hlRbFix.Client, "winhttp.dll");
        var hlRbV2 = BuildRelease(hlRbFix, "2.0.0");
        var hlRbEng = hlRbFix.Engine();
        hlRbEng.Stage(ZipOf(hlRbFix, "2.0.0"), hlRbV2);
        Check(hlRbEng.Apply(hlRbV2, false).Outcome == UpdateOutcome.Swapped, "Pass 2 Finding 1 rollback setup succeeds");
        try {
            ConfigRepair.LinkCountOverride = p => Safety.Same(Path.GetFullPath(p), Path.GetFullPath(hlRbWinhttp)) ? 2 : 1;
            var hlRb = hlRbEng.Rollback();
            Check(hlRb.Outcome == RollbackOutcome.NoPrevious && hlRbEng.Journal?.Phase == SwapJournal.Swapped,
                "Pass 2 Finding 1: manual Rollback refuses hardlinked loader cleanly without entering a stuck Undoing state");
        }
        finally { ConfigRepair.LinkCountOverride = null; }
        FsOps.DeleteTree(hlRbFix.Base);

        // 16. Pass 2 Finding 2: Atomic.DeleteWritable and FsOps.CopyFresh enforce RequireSingleLink before mutating attributes (including on retries).
        string dwDir = Path.Combine(temp, "delete-writable-hardlink");
        Directory.CreateDirectory(dwDir);
        string dwVictim = Path.Combine(dwDir, "victim.dll");
        string dwSrc = Path.Combine(dwDir, "src.dll");
        File.WriteAllText(dwVictim, "external-protected-bytes");
        File.WriteAllText(dwSrc, "replacement-bytes");
        File.SetAttributes(dwVictim, FileAttributes.ReadOnly);
        int savedAtomicDelay = Atomic.RetryDelayMs;
        Atomic.RetryDelayMs = 1;
        try {
            ConfigRepair.LinkCountOverride = p => Safety.Same(Path.GetFullPath(p), Path.GetFullPath(dwVictim)) ? 2 : 1;
            bool dwThrew = false;
            try { Atomic.DeleteWritable(dwVictim); }
            catch (InvalidOperationException) { dwThrew = true; }
            Check(dwThrew && File.Exists(dwVictim) && (File.GetAttributes(dwVictim) & FileAttributes.ReadOnly) != 0,
                "Pass 2 Finding 2: Atomic.DeleteWritable rejects hardlink before clearing ReadOnly attribute or deleting");

            bool cfThrew = false;
            try { FsOps.CopyFresh(dwSrc, dwVictim); }
            catch (InvalidOperationException) { cfThrew = true; }
            Check(cfThrew && File.Exists(dwVictim) && File.ReadAllText(dwVictim) == "external-protected-bytes"
                && (File.GetAttributes(dwVictim) & FileAttributes.ReadOnly) != 0,
                "Pass 2 Finding 2: FsOps.CopyFresh rejects hardlinked destination before mutating attributes or overwriting");

            // Retry path: transient IO error on attempt 1, hardlink detected on attempt 2 -> still fails closed without mutating ReadOnly.
            int retryChecks = 0;
            ConfigRepair.LinkCountOverride = p => {
                if (!Safety.Same(Path.GetFullPath(p), Path.GetFullPath(dwVictim))) return 1;
                if (++retryChecks == 1) throw new IOException("transient busy during metadata check");
                return 2;
            };
            bool retryThrew = false;
            try { Atomic.DeleteWritable(dwVictim); }
            catch (InvalidOperationException) { retryThrew = true; }
            Check(retryThrew && retryChecks == 2 && File.Exists(dwVictim)
                && (File.GetAttributes(dwVictim) & FileAttributes.ReadOnly) != 0,
                "Pass 2 Finding 2: Atomic.DeleteWritable re-checks RequireSingleLink on retry before clearing attributes");
        }
        finally {
            ConfigRepair.LinkCountOverride = null;
            Atomic.RetryDelayMs = savedAtomicDelay;
            if (File.Exists(dwVictim)) File.SetAttributes(dwVictim, FileAttributes.Normal);
        }

        // 17. Pass 2 Finding 3: Regular-file replacement between retries fails closed when expectedSha is validated (and via attempt-0 pinning),
        // and UpdateEngine.ExpectedAppExeSha tracks committed launcher hashes across swaps and undos.
        int savedDelay2 = LauncherProcess.RetryDelayMs;
        LauncherProcess.RetryDelayMs = 1;
        try {
            string swapRetryRoot = Path.Combine(temp, "start-app-regular-swap");
            Directory.CreateDirectory(Path.Combine(swapRetryRoot, "app"));
            string swapExe = Path.Combine(swapRetryRoot, "app", "SoloStone.exe");
            File.WriteAllText(swapExe, "legit-launcher-v2");
            string legitSha = Hashes.FileHash(swapExe);

            int swapStartCalls = 0;
            bool swapThrew = false;
            try {
                LauncherProcess.StartApp(swapRetryRoot, "launch", _ => {
                    swapStartCalls++;
                    throw new System.ComponentModel.Win32Exception(32, "sharing violation");
                }, _ => {
                    // Replace with a DIFFERENT regular file of the EXACT SAME BYTE LENGTH between retries!
                    File.WriteAllText(swapExe, "evil!-launcher-v2");
                }, expectedSha: legitSha);
            }
            catch (InvalidOperationException e) { swapThrew = e.Message.Contains("changed unexpectedly"); }
            Check(swapThrew && swapStartCalls == 1,
                "Pass 2 Finding 3: regular-file replacement of identical length between retries fails closed with expectedSha and never executes swapped binary");

            // Also verify attempt-0 hash pinning catches regular-file swap between retries even when expectedSha is omitted.
            File.WriteAllText(swapExe, "legit-launcher-v3");
            int pinnedStartCalls = 0;
            bool pinnedThrew = false;
            try {
                LauncherProcess.StartApp(swapRetryRoot, "launch", _ => {
                    pinnedStartCalls++;
                    throw new System.ComponentModel.Win32Exception(32, "sharing violation");
                }, _ => {
                    File.WriteAllText(swapExe, "swapp-launcher-v3");
                });
            }
            catch (InvalidOperationException e) { pinnedThrew = e.Message.Contains("changed unexpectedly"); }
            Check(pinnedThrew && pinnedStartCalls == 1,
                "Pass 2 Finding 3: regular-file replacement between retries also fails closed via attempt-0 SHA pinning");
        }
        finally { LauncherProcess.RetryDelayMs = savedDelay2; }

        // Verify UpdateEngine.ExpectedAppExeSha returns committed ExeNew after swap and ExeOld after rollback/undo.
        var shaFix = NewFixture(temp);
        shaFix.Host.InApp = false;
        string v1ExeSha = Hashes.FileHash(Path.Combine(shaFix.App, "SoloStone.exe"));
        var shaV2 = BuildRelease(shaFix, "2.0.0");
        var shaEng = shaFix.Engine();
        shaEng.Stage(ZipOf(shaFix, "2.0.0"), shaV2);
        string v2ExeSha = Hashes.FileHash(Path.Combine(shaFix.Root, "updates", "2.0.0", "app", "SoloStone.exe"));
        Check(shaEng.FinishSwap("2.0.0").Outcome == UpdateOutcome.Swapped
            && Safety.Same(shaEng.ExpectedAppExeSha(), v2ExeSha),
            "Pass 2 Finding 3: ExpectedAppExeSha returns verified ExeNew after FinishSwap");
        Check(shaEng.Rollback().Outcome == RollbackOutcome.Done
            && Safety.Same(shaEng.ExpectedAppExeSha(), v1ExeSha),
            "Pass 2 Finding 3: ExpectedAppExeSha returns verified ExeOld after undo/rollback");
        FsOps.DeleteTree(shaFix.Base);

        // Source-level checks for #747, #975, Pass 1 (Findings 2/4/5/7), and Pass 2 (Findings 1/2/3).
        string programSrc = Source("Program.cs");
        string opsSrc = Source("Gui/WindowsOps.cs");
        string fsSrc = Source("Fs.cs");
        Check(programSrc.Contains("if(code==0 && options.StartAppAfter)")
            && programSrc.Contains("LauncherProcess.TryStartAfterCommit(")
            && programSrc.Contains("expectedSha:options.StartAppExpectedSha")
            && programSrc.Contains("o.StartAppExpectedSha=helperEngine.ExpectedAppExeSha();")
            && programSrc.Contains("o.StartAppExpectedSha=loggedEngine.ExpectedAppExeSha();"),
            "#747, Pass 1 Finding 7 & Pass 2 Finding 3: Program.Finish passes verified StartAppExpectedSha from helper and staged install");
        Check(opsSrc.Contains("expectedExeSha ?? Engine().ExpectedAppExeSha()")
            && opsSrc.Contains("expectedSha: sha"),
            "Pass 2 Finding 3: WindowsLauncherOps.Restart passes verified expectedSha to LauncherProcess.StartApp");
        Check(programSrc.Contains("if(options.Command==\"install-staged\") return Finish(options,GuiHost.RunStagedInstall(options));")
            && programSrc.Contains("options.Command==\"install-staged\"?GuiHost.RunStagedInstallQuiet(options)"),
            "#975 & Finding 4: both GUI and --quiet silent install-staged run under shared helper guard");
        Check(programSrc.Contains("SingleInstance.HelperRunning(o.Root)") && programSrc.Contains("WindowsHost.RunningInstallGame(o.Root)"),
            "#975 preflight --allow-upgrade checks active helper and running Hearthstone game");
        Check(fsSrc.IndexOf("attrsCleared=NormalizeAttributes(path);", StringComparison.Ordinal) > 0
            && fsSrc.IndexOf("attrsCleared=NormalizeAttributes(path);", StringComparison.Ordinal) < fsSrc.IndexOf("unblocked=UnblockFile(path);", StringComparison.Ordinal)
            && fsSrc.Contains("ConfigRepair.RequireSingleLink(path);"),
            "Findings 2 & 5: PrepareOwnedFile enforces RequireSingleLink and normalizes attributes BEFORE unblocking");
        Check(!Source("Install.cs").Contains("File.Copy(Safety.Child(Path.Combine(bundle,\"payload\")")
            && !Source("ClientUpgrade.cs").Contains("File.Copy(Safety.Child(Path.Combine(bundle, \"payload\")"),
            "#975 fresh setup and client upgrade use FsOps.CopyFresh instead of File.Copy for payload files");
    }
}
