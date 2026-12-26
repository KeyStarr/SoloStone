using System;
using System.Threading;

namespace SoloStone
{
    public enum SteamDeckTransport { Ssh, Export }
    public enum SteamDeckModeChoice { Auto, FullInstall, UpdateOnly }

    public interface ISteamDeckOps
    {
        bool RequiresExternalClient { get; }
        bool CanExportSaves { get; }
        string CheckBundle();
        SteamDeckSettings LoadSettings();
        void SaveSettings(SteamDeckSettings settings);
        string LocalClientVersion();
        SteamDeckExportPlan PlanExport(string folder, SteamDeckDeployMode mode, bool includeSaves, string externalWindowsClient = null);
        SteamDeckExportResult Export(SteamDeckExportPlan plan, Action<SteamDeckProgress> progress, CancellationToken cancel);
        SteamDeckRemoteStatus ProbeSsh(SteamDeckConnection conn, Func<HostKeyChallenge, bool> confirmHostKey, CancellationToken cancel);
        void DeploySsh(SteamDeckConnection conn, SteamDeckDeployMode mode, bool includeSaves, Func<HostKeyChallenge, bool> confirmHostKey, Action<SteamDeckProgress> progress, CancellationToken cancel, string externalWindowsClient = null);
    }

    // Pure state machine for the Steam Deck deployment dialog (SSH deploy/update and USB/LocalSend export).
    public sealed class SteamDeckModel
    {
        public bool RequiresExternalClient { get; set; }
        public bool CanExportSaves { get; set; } = true;
        public string ExternalClientFolder { get; set; } = "";

        public SteamDeckTransport Transport { get; set; } = SteamDeckTransport.Ssh;
        public string Host { get; set; } = "steamdeck.local";
        public int Port { get; set; } = 22;
        public string User { get; set; } = "deck";
        public string Password { get; set; } = "";
        public string KeyPath { get; set; } = "";
        public bool UseKey { get; set; }
        public SteamDeckModeChoice SshModeChoice { get; set; } = SteamDeckModeChoice.Auto;
        public bool SshIncludeSaves { get; set; }
        public SteamDeckRemoteStatus RemoteStatus { get; set; }

        public string ExportFolder { get; set; } = "";
        public SteamDeckDeployMode ExportMode { get; set; } = SteamDeckDeployMode.FullInstall;
        public bool ExportIncludeSaves { get; set; }
        public SteamDeckExportPlan ExportPlan { get; set; }

        public string LocalClientVersion { get; set; } = "";
        public string BundleProblem { get; set; }
        public bool Busy { get; set; }
        public bool CancelRequested { get; set; }
        public int ProgressPercent { get; set; } = -1;
        public string StatusText { get; set; } = "";
        public string ErrorText { get; set; } = "";
        public string SuccessText { get; set; } = "";

        public SteamDeckDeployMode EffectiveSshMode {
            get {
                if (SshModeChoice == SteamDeckModeChoice.FullInstall) return SteamDeckDeployMode.FullInstall;
                if (SshModeChoice == SteamDeckModeChoice.UpdateOnly) return SteamDeckDeployMode.UpdateOnly;
                if (RequiresExternalClient) {
                    return RemoteStatus != null && RemoteStatus.Reachable
                        ? (RemoteStatus.Installed ? SteamDeckDeployMode.UpdateOnly : SteamDeckDeployMode.FullInstall)
                        : SteamDeckDeployMode.UpdateOnly;
                }
                return RemoteStatus != null && RemoteStatus.Reachable
                    ? RemoteStatus.RecommendedMode(LocalClientVersion)
                    : SteamDeckDeployMode.FullInstall;
            }
        }

        public bool NeedsExternalClientForSsh => RequiresExternalClient && EffectiveSshMode == SteamDeckDeployMode.FullInstall;
        public bool NeedsExternalClientForExport => RequiresExternalClient && ExportMode == SteamDeckDeployMode.FullInstall;
        public bool HasExternalClient => !string.IsNullOrWhiteSpace(ExternalClientFolder);

        public bool BundleReady => string.IsNullOrEmpty(BundleProblem);
        public bool HasSshTarget => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(User) && Port > 0 && Port <= 65535;
        public bool HasSshAuth => UseKey ? !string.IsNullOrWhiteSpace(KeyPath) : true;
        public bool CanProbe => !Busy && HasSshTarget && HasSshAuth;
        public bool CanDeploySsh => !Busy && BundleReady && HasSshTarget && HasSshAuth
            && (RemoteStatus == null || !RemoteStatus.Running)
            && (RemoteStatus == null || string.IsNullOrEmpty(RemoteStatus.PendingSaveProblem))
            && (EffectiveSshMode != SteamDeckDeployMode.UpdateOnly || RemoteStatus == null || RemoteStatus.Installed)
            && (!NeedsExternalClientForSsh || HasExternalClient);
        public bool CanPlanExport => !Busy && BundleReady && !string.IsNullOrWhiteSpace(ExportFolder)
            && (!NeedsExternalClientForExport || HasExternalClient);
        public bool CanExport => !Busy && BundleReady && ExportPlan != null && ExportPlan.Ready;
        public bool CanCancel => Busy && !CancelRequested;
        public bool CanClose => !Busy;

        public string RemoteSummaryText {
            get {
                if (RemoteStatus == null || !RemoteStatus.Reachable) return "";
                if (RemoteStatus.Running) return "SoloStone or Hearthstone is currently running on the Deck. Quit it before deploying.";
                if (!string.IsNullOrEmpty(RemoteStatus.PendingSaveProblem)) return RemoteStatus.PendingSaveProblem;
                string free = RemoteStatus.FreeBytes > 0 ? ClientUpgrade.Gb(RemoteStatus.FreeBytes) + " free" : "free space unknown";
                string proton = RemoteStatus.ProtonFound ? (RemoteStatus.ProtonName ?? "Proton found") : "Proton missing";
                string sniper = RemoteStatus.SniperFound ? "sniper OK" : "sniper missing";
                string bwrap = RemoteStatus.BwrapFound ? "bwrap OK" : "bwrap missing";
                if (RemoteStatus.Installed) {
                    string rec;
                    if (RequiresExternalClient) {
                        rec = "Recommended: Update SoloStone only (keeps client and saves).";
                    } else {
                        rec = RemoteStatus.RecommendedMode(LocalClientVersion) == SteamDeckDeployMode.UpdateOnly
                            ? "Recommended: Update SoloStone only (keeps client and saves)."
                            : "Client version differs from this PC (" + (RemoteStatus.ClientVersion ?? "unknown") + " vs " + (LocalClientVersion ?? "unknown") + "); Full Install recommended.";
                    }
                    return "Connected. Installed: SoloStone " + (RemoteStatus.ReleaseVersion ?? "?") + " (client " + (RemoteStatus.ClientVersion ?? "?") + "). "
                        + proton + ", " + sniper + ", " + bwrap + ", " + free + ". " + rec;
                }
                string freshNote = RequiresExternalClient
                    ? "Recommended: Full Install (choose a Windows Hearthstone folder containing Hearthstone.exe)."
                    : "Recommended: Full Install.";
                return "Connected. SoloStone is not installed on this Deck yet. "
                    + proton + ", " + sniper + ", " + bwrap + ", " + free + ". " + freshNote;
            }
        }

        public string ExportSummaryText {
            get {
                if (!BundleReady) return BundleProblem;
                if (ExportPlan == null) {
                    if (NeedsExternalClientForExport && !HasExternalClient)
                        return "Choose a Windows Hearthstone folder (containing Hearthstone.exe) and a destination folder.";
                    return "Choose a USB flash drive, microSD card, or local folder (for LocalSend).";
                }
                if (!ExportPlan.Ready) return ExportPlan.Problem;
                string kind = ExportPlan.Mode == SteamDeckDeployMode.FullInstall
                    ? "Full Install (" + ExportPlan.ClientFileCount + " game files)"
                    : "Update Only (mod + launcher)";
                string space = ExportPlan.FreeBytes > 0
                    ? "About " + ClientUpgrade.Gb(ExportPlan.RequiredBytes) + " needed, " + ClientUpgrade.Gb(ExportPlan.FreeBytes) + " free."
                    : "About " + ClientUpgrade.Gb(ExportPlan.RequiredBytes) + " needed.";
                return "Ready to export " + kind + (ExportPlan.IncludeSaves ? " with PC saves" : "") + " to " + ExportPlan.PackageDir + ". " + space;
            }
        }

        public SteamDeckConnection BuildConnection() => new SteamDeckConnection {
            Host = (Host ?? "").Trim(),
            Port = Port,
            User = (User ?? "").Trim(),
            Password = Password,
            KeyPath = UseKey ? (KeyPath ?? "").Trim() : null,
            UseKey = UseKey,
        };

        public void LoadSettings(SteamDeckSettings settings) {
            if (settings == null) return;
            Host = string.IsNullOrWhiteSpace(settings.Host) ? "steamdeck.local" : settings.Host;
            Port = settings.Port > 0 && settings.Port <= 65535 ? settings.Port : 22;
            User = string.IsNullOrWhiteSpace(settings.User) ? "deck" : settings.User;
            KeyPath = settings.KeyPath ?? "";
            UseKey = !string.IsNullOrWhiteSpace(KeyPath);
        }

        public SteamDeckSettings ToSettings() => new SteamDeckSettings {
            Schema = 1,
            Host = (Host ?? "").Trim(),
            Port = Port > 0 && Port <= 65535 ? Port : 22,
            User = (User ?? "").Trim(),
            KeyPath = UseKey && !string.IsNullOrWhiteSpace(KeyPath) ? KeyPath.Trim() : null,
        };

        public void BeginBusy(string message) {
            Busy = true;
            CancelRequested = false;
            ProgressPercent = -1;
            StatusText = message ?? "";
            ErrorText = "";
            SuccessText = "";
        }

        public void Report(SteamDeckProgress progress) {
            if (progress == null) return;
            StatusText = progress.Message ?? StatusText;
            ProgressPercent = progress.Percent;
        }

        public void EndSuccess(string message) {
            Busy = false;
            CancelRequested = false;
            ProgressPercent = 100;
            StatusText = "";
            ErrorText = "";
            SuccessText = message ?? "";
        }

        public void EndError(string message) {
            Busy = false;
            CancelRequested = false;
            ProgressPercent = -1;
            StatusText = "";
            ErrorText = message ?? "";
            SuccessText = "";
        }
    }

    public sealed class SteamDeckRunner
    {
        readonly SteamDeckModel model;
        readonly ISteamDeckOps ops;
        readonly Action<Action> post;

        public SteamDeckRunner(SteamDeckModel model, ISteamDeckOps ops, Action<Action> post) {
            this.model = model;
            this.ops = ops;
            this.post = post;
        }

        public void Initialize() {
            string bundleProblem = ops.CheckBundle();
            string clientVersion = ops.LocalClientVersion();
            bool requiresExternal = ops.RequiresExternalClient;
            bool canSaves = ops.CanExportSaves;
            SteamDeckSettings settings = ops.LoadSettings();
            post(() => {
                model.BundleProblem = bundleProblem;
                model.LocalClientVersion = clientVersion;
                model.RequiresExternalClient = requiresExternal;
                model.CanExportSaves = canSaves;
                if (requiresExternal) model.ExportMode = SteamDeckDeployMode.UpdateOnly;
                if (!canSaves) {
                    model.SshIncludeSaves = false;
                    model.ExportIncludeSaves = false;
                }
                model.LoadSettings(settings);
            });
        }

        public void ProbeSsh(Func<HostKeyChallenge, bool> confirmHostKey, CancellationToken cancel) {
            var conn = model.BuildConnection();
            var settings = model.ToSettings();
            post(() => model.BeginBusy("Connecting to " + conn.Host + "…"));
            try {
                ops.SaveSettings(settings);
                var status = ops.ProbeSsh(conn, confirmHostKey, cancel);
                post(() => {
                    model.RemoteStatus = status;
                    model.EndSuccess(model.RemoteSummaryText);
                });
            } catch (Exception e) {
                string msg = SteamDeckSshClient.FriendlyError(e, conn.Host);
                post(() => {
                    model.RemoteStatus = null;
                    model.EndError(msg);
                });
            }
        }

        public void DeploySsh(Func<HostKeyChallenge, bool> confirmHostKey, CancellationToken cancel) {
            var conn = model.BuildConnection();
            var settings = model.ToSettings();
            var mode = model.EffectiveSshMode;
            bool includeSaves = model.CanExportSaves && model.SshIncludeSaves;
            string externalClient = model.NeedsExternalClientForSsh ? model.ExternalClientFolder : null;
            post(() => model.BeginBusy(mode == SteamDeckDeployMode.UpdateOnly ? "Updating SoloStone on Steam Deck…" : "Deploying SoloStone to Steam Deck…"));
            try {
                ops.SaveSettings(settings);
                ops.DeploySsh(conn, mode, includeSaves, confirmHostKey, p => post(() => model.Report(p)), cancel, externalClient);
                post(() => model.EndSuccess(mode == SteamDeckDeployMode.UpdateOnly
                    ? "Steam Deck updated! Open SoloStone in Gaming Mode."
                    : "Steam Deck setup complete! Open SoloStone in Gaming Mode and set Controller Layout to \"Mouse Only\"."));
            } catch (Exception e) {
                string msg = SteamDeckSshClient.FriendlyError(e, conn.Host);
                post(() => model.EndError(msg));
            }
        }

        public void PlanExport() {
            string folder = model.ExportFolder;
            var mode = model.ExportMode;
            bool includeSaves = model.CanExportSaves && model.ExportIncludeSaves;
            string externalClient = model.NeedsExternalClientForExport ? model.ExternalClientFolder : null;
            var plan = ops.PlanExport(folder, mode, includeSaves, externalClient);
            post(() => {
                model.ExportPlan = plan;
                model.ErrorText = "";
                model.SuccessText = "";
            });
        }

        public void Export(CancellationToken cancel) {
            var plan = model.ExportPlan;
            post(() => model.BeginBusy("Exporting Steam Deck package…"));
            try {
                var result = ops.Export(plan, p => post(() => model.Report(p)), cancel);
                post(() => model.EndSuccess("Package exported to " + result.PackageDir + ". Copy or LocalSend this folder to your Deck, then double-click \"" + SteamDeckPackage.DesktopFileName + "\"."));
            } catch (OperationCanceledException) {
                post(() => model.EndError("Export cancelled."));
            } catch (Exception e) {
                string msg = Messages.Friendly(e);
                post(() => model.EndError(msg));
            }
        }
    }
}
