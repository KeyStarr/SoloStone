using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SoloStone
{
    // The real calls behind the wizard. Reads never write; every write happens inside the step 5 runner, under the lifecycle lease.
    internal sealed class WindowsWizardOps : IWizardOps
    {
        readonly string root, bundle;
        string cachedSource; long cachedRequired; int cachedLongest;
        internal WindowsWizardOps(string root) { this.root = root; bundle = AppDomain.CurrentDomain.BaseDirectory; }
        public string[] FindClients() {
            string[] found = WindowsHost.FindClients(true);
            if (KeptClient.HasMarker(DefaultTarget)) {
                // If no retail client was found, or none of the found retail clients is allowed, prefer the verified kept copy.
                if (found.Length == 0) return new[] { DefaultTarget };
                bool anyAllowed = found.Any(path => {
                    try { return CheckClient(path).Kind == VerdictKind.Allow; }
                    catch (Exception) { return false; }
                });
                if (!anyAllowed && CheckClient(DefaultTarget).Kind != VerdictKind.Block)
                    return new[] { DefaultTarget }.Concat(found).ToArray();
            }
            return found;
        }
        public string DefaultTarget => Installer.DefaultClient(root);
        public bool UpdatesConfigured => UpdateConfig.Compiled().Configured;
        public Verdict CheckClient(string folder) {
            if (KeptClient.HasMarker(folder))
                return global::SoloStone.CheckClient.RunKept(root, folder, TestedClient.Compiled(), UpdateConfig.Compiled(), new ReleaseBindingCheck(), WindowsHost.IdleFailures(root));
            return global::SoloStone.CheckClient.Run(root, folder, TestedClient.Compiled(), UpdateConfig.Compiled(), new ReleaseBindingCheck(), WindowsHost.IdleFailures(root));
        }
        public TargetResult CheckTarget(string target, string source) {
            bool sourceIsKept = !string.IsNullOrWhiteSpace(source) && KeptClient.HasMarker(source);
            if (sourceIsKept && !string.IsNullOrWhiteSpace(target)) {
                try {
                    if (Safety.Same(Safety.Canonical(target), Safety.Canonical(DefaultTarget)) && !KeptClient.HasMarker(target))
                        target = source;
                } catch (InvalidOperationException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            string ownerId = File.Exists(Path.Combine(root, "install.json")) ? InstallRecord.Load(root).InstallId : null;
            target = TargetCheck.SuggestedFolder(target, ownerId);
            // The source tree is walked once per folder, not once per keystroke in the location box.
            var facts = TargetCheck.Gather(target, root, sourceIsKept ? source : null, WindowsHost.RegisteredFolders(), WindowsHost.SaveRoot);
            bool sameAsKept = false;
            if (facts.KeptCopyFound && !string.IsNullOrEmpty(source)) {
                try { sameAsKept = Safety.Same(Safety.Canonical(target), Safety.Canonical(source)); }
                catch (InvalidOperationException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            facts.Source = (facts.KeptCopyFound && (sameAsKept || sourceIsKept)) ? null : source;
            if (!facts.KeptCopyFound && !sourceIsKept && !string.IsNullOrEmpty(source) && Directory.Exists(source)) {
                string canonical = Safety.Canonical(source);
                if (!Safety.Same(canonical, cachedSource ?? "")) {
                    var files = Installer.SourceFiles(canonical);
                    cachedRequired = files.Sum(p => new FileInfo(p).Length) + TargetCheck.Headroom;
                    cachedLongest = files.Select(p => p.Length - canonical.Length - 1).DefaultIfEmpty(0).Max();
                    cachedSource = canonical;
                }
                facts.RequiredBytes = cachedRequired; facts.LongestRelative = cachedLongest;
            }
            if (facts.FreeBytes == 0) {
                try { facts.FreeBytes = new DriveInfo(Path.GetPathRoot(Safety.Canonical(target))).AvailableFreeSpace; }
                catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException) { }
            }
            string problem = TargetCheck.Problem(facts);
            bool reusingKept = facts.KeptCopyFound && facts.KeptCopyProblem == null && problem == null;
            Verdict keptVerdict = null;
            if (reusingKept) {
                // Reuse the single inspection already performed by Gather (avoiding a duplicate full-tree walk);
                // IdleFailures are enforced in step 2 and step 5, while step 3 checks compatibility of the kept copy itself.
                keptVerdict = facts.KeptInspection != null && facts.KeptInspection.Valid
                    ? ClientGate.Evaluate(facts.KeptInspection.Facts, TestedClient.Compiled(), new ManifestStore(root, UpdateConfig.Compiled()).Current(), new ReleaseBindingCheck(), new string[0])
                    : global::SoloStone.CheckClient.RunKept(root, target, TestedClient.Compiled(), UpdateConfig.Compiled(), new ReleaseBindingCheck(), new string[0]);
                if (keptVerdict.Kind == VerdictKind.Block) {
                    problem = "The kept Hearthstone copy in this folder cannot be used with this SoloStone release: " + Texts.Headline(keptVerdict) + " Choose a new empty folder, or delete this folder to copy fresh.";
                    reusingKept = false;
                }
            }
            string keptVersion = keptVerdict != null
                ? Texts.Version(keptVerdict.FoundVersion ?? facts.KeptCopyVersion, keptVerdict.FoundBuild)
                : facts.KeptCopyVersion;
            return new TargetResult {
                Target = target, Problem = problem, Required = facts.RequiredBytes, Free = facts.FreeBytes,
                ReusingKeptCopy = reusingKept, SameAsSource = sameAsKept, KeptClientVersion = keptVersion, KeptVerdict = keptVerdict
            };
        }
        public InstallState State() {
            if (File.Exists(Path.Combine(root, "install.json"))) return InstallState.Committed;
            if (File.Exists(Path.Combine(root, "install.pending.json"))) return InstallState.Pending;
            return InstallState.None;
        }
        public IDisposable Exclusive() => Program.OpenLease(root);
        Options Own() => new Options { Command = "setup", Root = root };
        public InstallRecord Setup(string source, string target, bool acceptedWarning, Action<SetupProgress> progress, CancellationToken cancel) {
            WindowsHost.RequireIdle(root);
            var own = Own();
            return Installer.Setup(new SetupOptions { Source = source, Root = root, ClientPath = target, Bundle = bundle, SaveRoot = WindowsHost.SaveRoot,
                Registered = WindowsHost.RegisteredFolders(), Check = facts => Program.CheckFolder(facts, own, WindowsHost.IdleFailures(root)),
                AcceptedWarning = acceptedWarning, Progress = progress, Cancel = cancel });
        }
        public InstallRecord Recover(Action<SetupProgress> progress, CancellationToken cancel) {
            WindowsHost.RequireIdle(root);
            return Installer.Recover(root, bundle, WindowsHost.RegisteredFolders(), WindowsHost.SaveRoot, progress, cancel);
        }
        public InstallRecord Load() => InstallRecord.Load(root);
        public void ApplyAppContainer(InstallRecord record) => WindowsHost.SetProtection(record, true);
        public void ApplyFirewall(InstallRecord record) => WindowsHost.SetProtection(record, false);
        public void SaveSettings(bool checkForUpdates) => Settings.SaveChecks(root, checkForUpdates);
        public void RemovePartial() => Installer.RemovePartial(root, WindowsHost.RegisteredFolders());
        public string LogPath => Texts.LogFile(root);
        public void Log(string line) => InstallerLog.Write(root, line);
    }

    // The real calls behind the launcher window. Update requests are made here and nowhere else in the window code.
    internal sealed class WindowsLauncherOps : ILauncherOps
    {
        readonly string root, bundle;
        readonly bool afterHelper;
        UpdateEngine lastEngine;
        string expectedExeSha;
        internal WindowsLauncherOps(string root, bool afterHelper = false) { this.root = root; this.afterHelper = afterHelper; bundle = AppDomain.CurrentDomain.BaseDirectory; }
        public bool AfterHelper => afterHelper;
        UpdateEngine Engine(Action<string> progress = null) => lastEngine = new UpdateEngine(root, new WindowsUpdateHost(root), progress);
        UpdateService NewService(UpdateEngine engine = null) => new UpdateService(root, UpdateConfig.Compiled(), new WebHttp(), engine ?? Engine(), afterHelper);
        // Startup must be able to display the installation and the recovery
        // error even when cleanup fails. All other actions retry under the lease.
        public IDisposable Lease(bool startup = false) => Program.OpenLease(root, recover: !startup);
        public ResumeOutcome Resume() {
            WindowsSandbox.Recover(root);
            var outcome = Engine().Resume();
            expectedExeSha = lastEngine?.ExpectedAppExeSha() ?? expectedExeSha;
            return outcome;
        }
        public StatusReport Status()
            => StatusReport.Build(root, Engine(), TestedClient.Compiled(), UpdateConfig.Compiled(), new ReleaseBindingCheck(), WindowsHost.IdleFailures(root));
        public bool FinishRestore() => Engine().FinishRestore();
        public UpdateStatus Check(CancellationToken cancel) => NewService().Check(cancel);
        public UpdateResult Apply(bool acceptWarning, CancellationToken cancel, string offeredVersion, Action committing, string source = null) {
            var engine = Engine();
            var result = NewService(engine).Apply(acceptWarning, cancel, offeredVersion, committing, source);
            expectedExeSha = engine.ExpectedAppExeSha() ?? expectedExeSha;
            return result;
        }
        public UpdateResult ApplyLocalFile(string path, bool acceptWarning, CancellationToken cancel, Action committing, string source = null, string expectedVersion = null, string expectedPackageSha256 = null) {
            var engine = Engine();
            var result = UpdateService.ApplyLocalPackage(root, UpdateConfig.Compiled(), engine, path, acceptWarning, cancel, committing, source, expectedVersion, expectedPackageSha256);
            expectedExeSha = engine.ExpectedAppExeSha() ?? expectedExeSha;
            return result;
        }
        // The old process must load nothing more once the new release is in place, so it starts the new one and leaves at once.
        public void Restart() {
            GuiHost.ReleaseInstance();
            // A helper is waiting for this process to exit, and it opens the launcher when it finishes.
            if (WindowsUpdateHost.HandedOff) Environment.Exit(0);
            _ = Path.Combine(root, "app", "SoloStone.exe");
            string sha = expectedExeSha ?? Engine().ExpectedAppExeSha();
            LauncherProcess.StartApp(root, "launch --root " + FirewallPlan.Quote(root),
                info => Process.Start(info)?.Dispose(),
                log: line => InstallerLog.Write(root, line),
                expectedSha: sha);
            Environment.Exit(0);
        }
        public int Launch(bool acceptWarning, Action<string> progress) {
            var record = InstallRecord.Load(root);
            Safety.Destinations(record, WindowsHost.RegisteredFolders());
            WindowsHost.RequireIdle(root);
            if (File.Exists(Installer.KeepClientIntentPath(root))) Installer.ClearKeepClientIntent(root);
            return WindowsHost.Launch(record, bundle, Engine(progress), acceptWarning, progress);
        }
        public RollbackResult Rollback() {
            var engine = Engine();
            var result = engine.Rollback();
            if (result.Outcome == RollbackOutcome.NoPrevious && ClientUpgrade.BackupInfo(root)?.CanRestore == true) {
                WindowsHost.RequireIdle(root);
                var restored = ClientUpgrade.RestoreBackup(root, WindowsHost.RegisteredFolders());
                if (WindowsHost.NeedsFirewall(restored.Record, restored.FirewallUpdateNeeded)) WindowsHost.Firewall(restored.Record, true);
                return new RollbackResult { Outcome = RollbackOutcome.Done, Version = restored.RestoredVersion, Message = "Rolled back client copy to Hearthstone " + restored.RestoredVersion + "." };
            }
            expectedExeSha = engine.ExpectedAppExeSha() ?? expectedExeSha;
            return result;
        }
        public RollbackResult ReturnToStable() {
            var engine = Engine();
            var result = engine.ReturnToStable();
            expectedExeSha = engine.ExpectedAppExeSha() ?? expectedExeSha;
            return result;
        }
        public RestoreResult RestoreBackup(string id, bool rollback, bool returnStable = false)
            => returnStable ? Engine().RestoreStableBackup(id) : rollback ? Engine().RestoreRollbackBackup(id) : Engine().RestoreBackup(id);
        public BackupResult BackupSaves() => Engine().BackupSaves(InstallRecord.Load(root));
        public BackupResult BackupSavesToFile(string path) => Engine().BackupSavesToFile(InstallRecord.Load(root), path);
        public RestoreResult RestoreSavesFromFile(string path) => Engine().RestoreSavesFromFile(path);
        public DiagnosticLogExportResult ExportLogsToFile(string path) => DiagnosticLogExport.Export(root, path);
        public ISteamDeckOps SteamDeckOps() => new WindowsSteamDeckOps(root, bundle);
        public SaveBackupInfo[] ListSaveBackups() => Engine().ListSaveBackups();
        public void SaveUpdatesSetting(bool on) => Settings.SaveChecks(root, on);
        public string SkippedVersion() => Settings.Load(root).SkippedVersion;
        public void SkipVersion(string version) => Settings.SaveSkipped(root, version);
        public void SetProtection(bool appContainer) => WindowsHost.SetProtection(InstallRecord.Load(root), appContainer);
        public void RepairFirewall() => SetProtection(false);
        public ClientUpgradePlan PlanClientUpgrade(string source, string releaseVersion = null) {
            if (releaseVersion != null) return Engine().PlanClientUpgrade(releaseVersion, source);
            string chosen = string.IsNullOrWhiteSpace(source) ? InstallRecord.Load(root).Source : source;
            return ClientUpgrade.Plan(root, chosen, TestedClient.Compiled(), new ManifestStore(root, UpdateConfig.Compiled()).Current(),
                new ReleaseBindingCheck(), WindowsHost.RegisteredFolders(), WindowsHost.SaveRoot, WindowsHost.IdleFailures(root));
        }
        public ClientUpgradeResult UpgradeClient(string source, bool acceptWarning, bool allowNoRollback, Action<string> progress, CancellationToken cancel) {
            WindowsHost.RequireIdle(root);
            var own = new Options { Command = "upgrade-client", Root = root };
            var result = ClientUpgrade.Upgrade(new ClientUpgradeOptions {
                Root = root, Source = source, Bundle = bundle, SaveRoot = WindowsHost.SaveRoot,
                Registered = WindowsHost.RegisteredFolders(), Check = facts => Program.CheckFolder(facts, own, WindowsHost.IdleFailures(root)),
                AcceptedWarning = acceptWarning, AllowNoRollback = allowNoRollback, Progress = progress, Cancel = cancel
            });
            if (WindowsHost.NeedsFirewall(result.Record, result.FirewallUpdateNeeded)) {
                progress("Windows will ask permission to update the copy's internet block…");
                WindowsHost.Firewall(result.Record, true);
            }
            return result;
        }
        public long DeleteClientBackup() {
            WindowsHost.RequireIdle(root,maintenance:true);
            return ClientUpgrade.DeleteBackup(root, WindowsHost.RegisteredFolders());
        }
        // Goes through the same command as the command line, so every uninstall check still runs. Returns the Inno uninstaller to start after this window closes.
        public string Uninstall(bool deleteSaves, bool keepClient, Action<string> progress) {
            var own = new Options { Command = "uninstall", Root = root, DeleteSaves = deleteSaves, KeepClient = keepClient };
            if (Program.Execute(own, progress) != 0) throw new InvalidOperationException("SoloStone could not be uninstalled. Nothing was removed.");
            return own.Uninstaller;
        }
    }

    internal sealed class WindowsSteamDeckOps : ISteamDeckOps
    {
        readonly string root, bundle;
        internal WindowsSteamDeckOps(string root, string bundle) { this.root = root; this.bundle = bundle; }
        public bool RequiresExternalClient => false;
        public bool CanExportSaves => File.Exists(Path.Combine(root, "install.json"));
        public string CheckBundle() => SteamDeckBundle.CheckProblem(bundle);
        public SteamDeckSettings LoadSettings() => SteamDeckSettings.Load(root);
        public void SaveSettings(SteamDeckSettings settings) => settings.Save(root);
        public string LocalClientVersion() => File.Exists(Path.Combine(root, "install.json")) ? InstallRecord.Load(root).ClientVersion : "";
        public SteamDeckExportPlan PlanExport(string folder, SteamDeckDeployMode mode, bool includeSaves, string externalWindowsClient = null) {
            using (Program.OpenLease(root)) {
                var record = InstallRecord.Load(root);
                var deckBundle = SteamDeckBundle.Load(bundle);
                return SteamDeckPackage.Plan(folder, record, deckBundle, WindowsHost.SaveRoot, WindowsHost.RegisteredFolders(), mode, includeSaves, externalWindowsClient: externalWindowsClient);
            }
        }
        public SteamDeckExportResult Export(SteamDeckExportPlan plan, Action<SteamDeckProgress> progress, CancellationToken cancel) {
            using (Program.OpenLease(root)) {
                var record = InstallRecord.Load(root);
                var deckBundle = SteamDeckBundle.Load(bundle);
                var engine = new UpdateEngine(root, new WindowsUpdateHost(root));
                return SteamDeckPackage.Export(plan, record, deckBundle, zip => engine.BackupSavesToFile(record, zip), progress, cancel);
            }
        }
        public SteamDeckRemoteStatus ProbeSsh(SteamDeckConnection conn, Func<HostKeyChallenge, bool> confirmHostKey, CancellationToken cancel)
            => new SteamDeckSshClient(root).Probe(conn, confirmHostKey, cancel);
        public SteamDeckDeployResult DeploySsh(SteamDeckConnection conn, SteamDeckDeployMode? requestedMode, bool includeSaves, Func<HostKeyChallenge, bool> confirmHostKey, Action<SteamDeckProgress> progress, CancellationToken cancel, string externalWindowsClient = null, Action onCommitStart = null, Func<string, bool> confirmClientWarning = null) {
            using (Program.OpenLease(root)) {
                var record = InstallRecord.Load(root);
                var deckBundle = SteamDeckBundle.Load(bundle);
                var engine = new UpdateEngine(root, new WindowsUpdateHost(root));
                return new SteamDeckSshClient(root).Deploy(conn, record, deckBundle, requestedMode, includeSaves, zip => engine.BackupSavesToFile(record, zip), confirmHostKey, progress, cancel, externalWindowsClient: externalWindowsClient, onCommitStart: onCommitStart, confirmClientWarning: confirmClientWarning);
            }
        }
    }
}
