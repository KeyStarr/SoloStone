using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SoloStone
{
    public sealed class TargetResult { public string Problem, Target; public long Required, Free; }

    public sealed class MacStatus
    {
        public InstallRecord Record;
        public Verdict Verdict;
        public ClientBackupInfo ClientBackup;
        public bool UpdatesConfigured;
        public bool CheckForUpdates;
        public string SyncedVersion;
        public string RecoveryNote;
        public string Error;
    }

    // Read-only IUpdateHost for macOS UpdateService.Check (manifest verification + version check).
    sealed class MacUpdateHost : IUpdateHost
    {
        public string SaveRoot => MacHost.SaveRoot;
        public string IdleProblem()
        {
            string[] idle = MacHost.IdleFailures();
            return idle.Length > 0 ? string.Join(" ", idle) : null;
        }
        public Verdict CheckStaged(string stagedApp, string root, string source = null, bool prepared = false) =>
            throw new NotSupportedException("In-place app swap is handled via the macOS .dmg installer.");
        public IEnumerable<string> RegisteredFolders() => new string[0];
        public bool RunningFrom(string folder) => false;
        public void HandOffSwap(string stagedApp, string version, string source = null, bool acceptWarning = false) =>
            throw new NotSupportedException("In-place app swap is handled via the macOS .dmg installer.");
        public void HandOffUndo(string helperFolder) =>
            throw new NotSupportedException("In-place undo is not used on macOS.");
    }

    // macOS launcher backend used by both the Avalonia UI and CLI commands.
    public sealed class MacLauncherBackend
    {
        public string Root { get; }
        public string BundleDir { get; }
        public IBindingCheck Bindings { get; }

        public MacLauncherBackend(string root = null, string bundleDir = null, IBindingCheck bindings = null)
        {
            Root = string.IsNullOrWhiteSpace(root) ? MacHost.DefaultRoot : Path.GetFullPath(root);
            BundleDir = string.IsNullOrWhiteSpace(bundleDir) ? MacHost.BundlePayloadDir : Path.GetFullPath(bundleDir);
            Bindings = bindings ?? new ReleaseBindingCheck();
        }

        public bool IsInstalled => File.Exists(Path.Combine(Root, "install.json"));

        public string DefaultClientTarget => MacHost.DefaultClientTarget(Root);

        public string[] FindClients() => MacHost.FindClients();

        public IDisposable AcquireLease(string busyMessage = null)
        {
            Directory.CreateDirectory(Root);
            return Lease.Open(Root, busyMessage);
        }

        internal Func<string[]> IdleFailures { get; init; } = MacHost.IdleFailures;

        void RequireIdle()
        {
            var failures = IdleFailures();
            if (failures.Length != 0) throw new InvalidOperationException(string.Join(" ", failures));
        }

        public string Recover()
        {
            using (AcquireLease())
            {
                RequireIdle();
                return MacInstaller.Recover(Root);
            }
        }

        public Verdict CheckSourceClient(string folder)
        {
            string normalized = MacHost.NormalizeClientFolder(folder);
            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
                return ClientPolicy.Blocked("That folder does not exist.");
            string[] idle = MacHost.IdleFailures();
            var facts = ClientFacts.Read(normalized);
            var manifest = new ManifestStore(Root, UpdateConfig.Compiled()).Current();
            var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), manifest, Bindings, idle);
            if (verdict.Kind != VerdictKind.Block)
            {
                string completeProblem = MacHost.SourceCompletenessProblem(normalized);
                if (completeProblem != null) return ClientPolicy.Blocked(completeProblem);
                string idProblem = ClientIdentity.SourceProblem(normalized);
                if (idProblem != null) return ClientPolicy.Blocked(idProblem);
            }
            return verdict;
        }

        public TargetResult CheckTarget(string target, string source) =>
            MacInstaller.CheckTarget(target, Root, MacHost.NormalizeClientFolder(source));

        public InstallRecord Setup(string source, string target, bool acceptedWarning, Action<int, string, long, long> progress, CancellationToken cancel)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                return MacInstaller.Setup(Root, source, target, acceptedWarning, BundleDir, progress, cancel);
            }
        }

        public MacStatus LoadStatus(bool syncPayload = true)
        {
            var config = UpdateConfig.Compiled();
            var status = new MacStatus
            {
                UpdatesConfigured = config.Configured,
                CheckForUpdates = Settings.Load(Root).CheckForUpdates,
            };

            try
            {
                using var lease = AcquireLease();
                var failures = IdleFailures();
                if (failures.Length != 0)
                {
                    if (IsInstalled) status.Record = InstallRecord.Load(Root);
                    status.Error = string.Join(" ", failures);
                    status.Verdict = ClientPolicy.Blocked(status.Error);
                    status.Verdict.RetryRunning = true;
                    return status;
                }
                status.RecoveryNote = MacInstaller.Recover(Root);
                if (!IsInstalled) return status;
                if (syncPayload)
                    status.SyncedVersion = MacInstaller.SyncBundledPayloadIfNeeded(Root, BundleDir);
                status.Record = InstallRecord.Load(Root);
                status.Verdict = MacInstaller.EvaluateInstalled(status.Record, Bindings);
                status.ClientBackup = MacInstaller.ClientBackupStatus(Root);
                return status;
            }
            catch (Exception ex)
            {
                status.Error = ex.Message;
                return status;
            }
        }

        public UpdateStatus CheckUpdates(CancellationToken cancel)
        {
            var config = UpdateConfig.Compiled();
            var engine = new UpdateEngine(Root, new MacUpdateHost());
            var service = new UpdateService(Root, config, new WebHttp(), engine);
            var result = service.Check(cancel);
            if (result.State == UpdateState.Available && result.Latest != null)
            {
                string skipped = Settings.Load(Root).SkippedVersion;
                if (SemVer.Valid(skipped) && !SemVer.Newer(result.Latest.Version, skipped))
                {
                    result.State = UpdateState.UpToDate;
                    result.Message = "SoloStone " + result.Latest.Version + " is available, but you skipped it.";
                }
            }
            return result;
        }

        public string ReleasePageUrl(string version)
        {
            var config = UpdateConfig.Compiled();
            if (!config.Configured || string.IsNullOrWhiteSpace(config.Repo)) return null;
            if (!string.IsNullOrWhiteSpace(version) && SemVer.Valid(version))
                return "https://github.com/" + config.Repo + "/releases/tag/v" + version;
            return "https://github.com/" + config.Repo + "/releases";
        }

        public void SetCheckForUpdates(bool on) => Settings.SaveChecks(Root, on);

        public void SkipUpdateVersion(string version)
        {
            if (SemVer.Valid(version)) Settings.SaveSkipped(Root, version);
        }

        public ClientUpgradePlan PlanClientUpgrade(string source) =>
            MacInstaller.PlanClientUpgrade(Root, source, Bindings);

        public ClientUpgradeResult UpgradeClient(string source, bool acceptWarning, bool allowNoRollback, Action<string> progress, CancellationToken cancel)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                return MacInstaller.UpgradeClient(Root, source, acceptWarning, allowNoRollback, BundleDir, progress, cancel, Bindings);
            }
        }

        public ClientRollbackResult RollbackClient()
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                return MacInstaller.RollbackClient(Root, BundleDir);
            }
        }

        public long DeleteClientBackup()
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                return MacInstaller.DeleteClientBackup(Root);
            }
        }

        public int Launch(bool acceptWarning, Action<string> progress)
        {
            using (AcquireLease("SoloStone is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                MacInstaller.SyncBundledPayloadIfNeeded(Root, BundleDir);
                return MacInstaller.Launch(Root, acceptWarning, progress);
            }
        }

        public void Uninstall(bool deleteSaves)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                MacInstaller.Uninstall(Root, deleteSaves);
            }
        }
    }
}
