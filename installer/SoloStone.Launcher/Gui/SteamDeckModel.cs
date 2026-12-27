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
        SteamDeckDeployResult DeploySsh(SteamDeckConnection conn, SteamDeckDeployMode? requestedMode, bool includeSaves, Func<HostKeyChallenge, bool> confirmHostKey, Action<SteamDeckProgress> progress, CancellationToken cancel, string externalWindowsClient = null, Action onCommitStart = null, Func<string, bool> confirmClientWarning = null);
    }

    // Pure state machine for the Steam Deck deployment dialog (Wi-Fi install/update and USB/LocalSend export).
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
        public string KeyPassphrase { get; set; } = "";
        public bool UseKey { get; set; }
        public bool AdvancedExpanded { get; set; }
        public SteamDeckModeChoice SshModeChoice { get; set; } = SteamDeckModeChoice.Auto;
        public bool SshIncludeSaves { get; set; }
        public SteamDeckRemoteStatus RemoteStatus { get; set; }
        public bool LastShortcutMissing { get; set; }

        public string ExportFolder { get; set; } = "";
        public SteamDeckDeployMode ExportMode { get; set; } = SteamDeckDeployMode.FullInstall;
        public bool ExportIncludeSaves { get; set; }
        public SteamDeckExportPlan ExportPlan { get; set; }

        public string LocalClientVersion { get; set; } = "";
        public string BundleProblem { get; set; }
        public bool Busy { get; set; }
        public bool Committing { get; set; }
        public bool CancelRequested { get; set; }
        public int ProgressPercent { get; set; } = -1;
        public string StatusText { get; set; } = "";
        public string ErrorText { get; set; } = "";
        public string SuccessText { get; set; } = "";
        public string WarningText { get; set; } = "";

        public bool HasCheckedDeck => RemoteStatus != null && RemoteStatus.Reachable;

        public SteamDeckDeployMode EffectiveSshMode {
            get {
                if (SshModeChoice == SteamDeckModeChoice.FullInstall) return SteamDeckDeployMode.FullInstall;
                if (SshModeChoice == SteamDeckModeChoice.UpdateOnly) return SteamDeckDeployMode.UpdateOnly;
                if (HasCheckedDeck) return RemoteStatus.RecommendedMode(LocalClientVersion);
                return RequiresExternalClient ? SteamDeckDeployMode.UpdateOnly : SteamDeckDeployMode.FullInstall;
            }
        }

        public bool NeedsExternalClientForSsh => RequiresExternalClient && EffectiveSshMode == SteamDeckDeployMode.FullInstall;
        public bool NeedsExternalClientForExport => RequiresExternalClient && ExportMode == SteamDeckDeployMode.FullInstall;
        public bool HasExternalClient => !string.IsNullOrWhiteSpace(ExternalClientFolder);

        public bool BundleReady => string.IsNullOrEmpty(BundleProblem);
        public bool HasSshTarget => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(User) && Port > 0 && Port <= 65535;
        public bool HasSshAuth => UseKey ? !string.IsNullOrWhiteSpace(KeyPath) : !string.IsNullOrEmpty(Password);
        public bool CanProbe => !Busy && HasSshTarget && HasSshAuth;

        public string RemoteBlockingProblem {
            get {
                if (!HasCheckedDeck) return null;
                if (RemoteStatus.Running)
                    return "SoloStone or Hearthstone is currently running on your Steam Deck. Quit it first, then check again.";
                if (!string.IsNullOrEmpty(RemoteStatus.PendingSaveProblem))
                    return RemoteStatus.PendingSaveProblem;
                if (!RemoteStatus.BwrapFound)
                    return "A required SteamOS component (bubblewrap) was not found on this Steam Deck.";
                if (EffectiveSshMode == SteamDeckDeployMode.FullInstall && RemoteStatus.Installed)
                    return CanExportSaves && SshIncludeSaves
                        ? "SoloStone is already installed on this Steam Deck. Choose Update Only to keep your client (your current Deck saves will be backed up before replacing), or uninstall SoloStone on the Deck first to replace the game client."
                        : "SoloStone is already installed on this Steam Deck. Choose Update Only to keep your client and saves, or uninstall SoloStone on the Deck first to replace the game client.";
                if (EffectiveSshMode == SteamDeckDeployMode.UpdateOnly && !RemoteStatus.Installed)
                    return "SoloStone is not installed on this Steam Deck yet. Choose Full Install.";
                if (EffectiveSshMode == SteamDeckDeployMode.FullInstall && !RemoteStatus.ProtonFound)
                    return "Proton is missing on your Steam Deck. Open Steam on the Deck, search for \"Proton 10.0\" (or \"Proton Experimental\"), install it, and check again.";
                if (EffectiveSshMode == SteamDeckDeployMode.FullInstall && !RemoteStatus.SniperFound)
                    return "Steam Linux Runtime 3.0 (sniper) is missing on your Steam Deck. Search for it in your Deck's Steam Library, install it, and check again.";
                return null;
            }
        }

        public bool RemoteReadyForAction => HasCheckedDeck && string.IsNullOrEmpty(RemoteBlockingProblem);
        public string ActiveErrorText => !string.IsNullOrEmpty(ErrorText) ? ErrorText : (Transport == SteamDeckTransport.Ssh ? (RemoteBlockingProblem ?? "") : "");

        public bool CanDeploySsh => !Busy && BundleReady && HasSshTarget && HasSshAuth
            && RemoteReadyForAction
            && (!NeedsExternalClientForSsh || HasExternalClient);

        public bool CanPlanExport => !Busy && BundleReady && !string.IsNullOrWhiteSpace(ExportFolder)
            && (!NeedsExternalClientForExport || HasExternalClient);
        public bool CanExport => !Busy && BundleReady && ExportPlan != null && ExportPlan.Ready;
        public bool CanCancel => Busy && !Committing && !CancelRequested;
        public bool CanClose => !Busy;

        public string PrimarySshActionLabel {
            get {
                if (!HasCheckedDeck) return "Check Steam Deck";
                return EffectiveSshMode == SteamDeckDeployMode.UpdateOnly
                    ? "Update Steam Deck (~45 MB)"
                    : "Install on Steam Deck (~13 GB)";
            }
        }

        public string RemoteSummaryText {
            get {
                if (!HasCheckedDeck) return "";
                string free = RemoteStatus.FreeBytes > 0 ? ClientUpgrade.Gb(RemoteStatus.FreeBytes) + " free" : "free space unknown";
                if (RemoteStatus.Installed) {
                    string baseLine = "Connected — SoloStone " + (RemoteStatus.ReleaseVersion ?? "?") + " is installed (" + free + ").";
                    bool differs = RemoteStatus.ClientVersionDiffers(LocalClientVersion);
                    if (differs) {
                        baseLine += " Note: Hearthstone client version on Deck (" + RemoteStatus.ClientVersion + ") differs from this PC (" + LocalClientVersion + "). Update Only keeps the Deck's client; to replace the client, uninstall on the Deck first.";
                    }
                    if (CanExportSaves && SshIncludeSaves) {
                        baseLine += " Ready to update SoloStone and REPLACE your Deck saves and settings (current Deck saves will be backed up first).";
                    } else if (!differs) {
                        baseLine += " Ready to update SoloStone while keeping your Deck client and saves.";
                    }
                    return baseLine;
                }
                string fresh = "Connected — SoloStone is not installed on this Deck yet (" + free + "). First install over Wi-Fi needs about 27 GB free during transfer (~14 GB kept afterward).";
                if (CanExportSaves && SshIncludeSaves) {
                    fresh += " Will also copy your saves and settings (any existing Deck saves will be backed up first).";
                }
                return fresh;
            }
        }

        public string RemoteDetailsText {
            get {
                if (!HasCheckedDeck) return "";
                string proton = RemoteStatus.ProtonFound ? (RemoteStatus.ProtonName ?? "found") : "missing";
                string sniper = RemoteStatus.SniperFound ? "OK" : "missing";
                string bwrap = RemoteStatus.BwrapFound ? "OK" : "missing";
                string client = string.IsNullOrEmpty(RemoteStatus.ClientVersion) ? "none" : RemoteStatus.ClientVersion;
                return "Client: " + client + " | Proton: " + proton + " | Runtime (sniper): " + sniper + " | Sandbox (bwrap): " + bwrap;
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
                string savesNote = ExportPlan.IncludeSaves ? " (replaces Deck saves; current Deck saves backed up first)" : "";
                return "Ready to export " + kind + savesNote + " to " + ExportPlan.PackageDir + ". " + space;
            }
        }

        public SteamDeckConnection BuildConnection() => new SteamDeckConnection {
            Host = (Host ?? "").Trim(),
            Port = Port,
            User = (User ?? "").Trim(),
            Password = UseKey ? null : Password,
            KeyPath = UseKey ? (KeyPath ?? "").Trim() : null,
            KeyPassphrase = UseKey && !string.IsNullOrEmpty(KeyPassphrase) ? KeyPassphrase : null,
            UseKey = UseKey,
        };

        public void LoadSettings(SteamDeckSettings settings) {
            if (settings == null) return;
            Host = string.IsNullOrWhiteSpace(settings.Host) ? "steamdeck.local" : settings.Host;
            Port = settings.Port > 0 && settings.Port <= 65535 ? settings.Port : 22;
            User = string.IsNullOrWhiteSpace(settings.User) ? "deck" : settings.User;
            KeyPath = settings.KeyPath ?? "";
            UseKey = !string.IsNullOrWhiteSpace(KeyPath);
            AdvancedExpanded = Port != 22 || !string.Equals(User, "deck", StringComparison.Ordinal) || UseKey;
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
            Committing = false;
            CancelRequested = false;
            ProgressPercent = -1;
            StatusText = message ?? "";
            ErrorText = "";
            SuccessText = "";
            WarningText = "";
        }

        public void Report(SteamDeckProgress progress) {
            if (progress == null) return;
            StatusText = progress.Message ?? StatusText;
            ProgressPercent = progress.Percent;
        }

        public void EndProbe() {
            Busy = false;
            Committing = false;
            CancelRequested = false;
            ProgressPercent = -1;
            StatusText = "";
            ErrorText = "";
            WarningText = "";
            SuccessText = "";
        }

        public void EndSuccess(string message) {
            Busy = false;
            Committing = false;
            CancelRequested = false;
            ProgressPercent = 100;
            StatusText = "";
            ErrorText = "";
            WarningText = "";
            SuccessText = message ?? "";
        }

        public void EndWarning(string message) {
            Busy = false;
            Committing = false;
            CancelRequested = false;
            ProgressPercent = -1;
            StatusText = "";
            ErrorText = "";
            SuccessText = "";
            WarningText = message ?? "";
        }

        public void EndError(string message) {
            Busy = false;
            Committing = false;
            CancelRequested = false;
            ProgressPercent = -1;
            StatusText = "";
            WarningText = "";
            ErrorText = message ?? "";
            SuccessText = "";
        }
    }

    public sealed class SteamDeckRunner
    {
        readonly SteamDeckModel model;
        readonly ISteamDeckOps ops;
        readonly Action<Action> post;
        int planGeneration;

        public SteamDeckRunner(SteamDeckModel model, ISteamDeckOps ops, Action<Action> post) {
            this.model = model;
            this.ops = ops;
            this.post = post;
        }

        public void InvalidateExportPlan() {
            Interlocked.Increment(ref planGeneration);
            model.ExportPlan = null;
        }

        // Synchronous initialization so controls always reflect saved settings immediately on open.
        public void Initialize() {
            string bundleProblem = ops.CheckBundle();
            string clientVersion = ops.LocalClientVersion();
            bool requiresExternal = ops.RequiresExternalClient;
            bool canSaves = ops.CanExportSaves;
            SteamDeckSettings settings = ops.LoadSettings();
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
                    model.LastShortcutMissing = false;
                    model.EndProbe();
                });
            } catch (Exception e) {
                string msg = SteamDeckSshClient.FriendlyError(e, conn.Host);
                post(() => {
                    model.RemoteStatus = null;
                    model.EndError(msg);
                });
            }
        }

        public void DeploySsh(Func<HostKeyChallenge, bool> confirmHostKey, CancellationToken cancel, Func<string, bool> confirmClientWarning = null) {
            var conn = model.BuildConnection();
            var settings = model.ToSettings();
            SteamDeckDeployMode? requestedMode = model.SshModeChoice == SteamDeckModeChoice.FullInstall ? SteamDeckDeployMode.FullInstall
                : model.SshModeChoice == SteamDeckModeChoice.UpdateOnly ? SteamDeckDeployMode.UpdateOnly
                : (SteamDeckDeployMode?)null;
            bool includeSaves = model.CanExportSaves && model.SshIncludeSaves;
            string externalClient = model.NeedsExternalClientForSsh ? model.ExternalClientFolder : null;
            post(() => {
                model.LastShortcutMissing = false;
                model.BeginBusy(requestedMode == SteamDeckDeployMode.UpdateOnly ? "Updating SoloStone on Steam Deck…" : "Connecting and preparing Steam Deck…");
            });
            try {
                ops.SaveSettings(settings);
                var result = ops.DeploySsh(conn, requestedMode, includeSaves, confirmHostKey, p => post(() => model.Report(p)), cancel, externalClient, () => post(() => model.Committing = true), confirmClientWarning);
                // Refresh Deck status after a successful install/update so the UI never stays stuck on pre-install state.
                SteamDeckRemoteStatus refreshed = null;
                try { refreshed = ops.ProbeSsh(conn, confirmHostKey, CancellationToken.None); } catch { }
                post(() => {
                    if (refreshed != null && refreshed.Reachable) model.RemoteStatus = refreshed;
                    else if (model.RemoteStatus != null && result != null && result.AppliedMode == SteamDeckDeployMode.FullInstall)
                        model.RemoteStatus.Installed = true;
                    if (result != null && result.AppliedMode == SteamDeckDeployMode.FullInstall)
                        model.SshModeChoice = SteamDeckModeChoice.Auto;
                    model.LastShortcutMissing = result != null && !result.ShortcutAdded;
                    if (result != null && !result.ShortcutAdded) {
                        model.EndWarning(Texts.SteamDeckShortcutMissing);
                    } else if (result != null && result.AppliedMode == SteamDeckDeployMode.UpdateOnly) {
                        model.EndSuccess(result.SavesImported
                            ? "Steam Deck updated! Your Deck saves and settings were replaced (previous saves were backed up first)."
                            : "Steam Deck updated! Open SoloStone in Gaming Mode (your client and saves were kept).");
                    } else {
                        model.EndSuccess("Steam Deck setup complete! " + Texts.SteamDeckControllerTip);
                    }
                });
            } catch (Exception e) {
                string msg = SteamDeckSshClient.FriendlyError(e, conn.Host);
                post(() => model.EndError(msg));
            }
        }

        public void PlanExport() {
            int gen = Interlocked.Increment(ref planGeneration);
            string folder = model.ExportFolder;
            var mode = model.ExportMode;
            bool includeSaves = model.CanExportSaves && model.ExportIncludeSaves;
            string externalClient = model.NeedsExternalClientForExport ? model.ExternalClientFolder : null;
            SteamDeckExportPlan plan = null;
            try { plan = ops.PlanExport(folder, mode, includeSaves, externalClient); }
            catch (Exception e) {
                string msg = Messages.Friendly(e);
                post(() => {
                    if (Volatile.Read(ref planGeneration) != gen) return;
                    model.ExportPlan = null;
                    model.ErrorText = msg;
                });
                return;
            }
            post(() => {
                if (Volatile.Read(ref planGeneration) != gen) return;
                model.ExportPlan = plan;
                model.ErrorText = "";
                model.SuccessText = "";
                model.WarningText = "";
            });
        }

        public void Export(CancellationToken cancel) {
            var plan = model.ExportPlan;
            string folder = model.ExportFolder;
            var mode = model.ExportMode;
            bool includeSaves = model.CanExportSaves && model.ExportIncludeSaves;
            string externalClient = model.NeedsExternalClientForExport ? model.ExternalClientFolder : null;
            Interlocked.Increment(ref planGeneration);
            post(() => {
                model.ExportPlan = null;
                model.BeginBusy("Exporting Steam Deck package…");
            });
            try {
                var result = ops.Export(plan, p => post(() => model.Report(p)), cancel);
                post(() => {
                    Interlocked.Increment(ref planGeneration);
                    model.ExportPlan = null;
                    model.EndSuccess("Package exported to " + result.PackageDir + ". Copy or LocalSend this folder to your Deck, then double-click \"" + SteamDeckPackage.DesktopFileName + "\".");
                });
            } catch (OperationCanceledException) {
                SteamDeckExportPlan replan = null;
                try { replan = ops.PlanExport(folder, mode, includeSaves, externalClient); } catch { replan = null; }
                post(() => {
                    model.ExportPlan = replan;
                    model.EndError("Export cancelled.");
                });
            } catch (Exception e) {
                string msg = Messages.Friendly(e);
                SteamDeckExportPlan replan = null;
                try { replan = ops.PlanExport(folder, mode, includeSaves, externalClient); } catch { replan = null; }
                post(() => {
                    model.ExportPlan = replan;
                    model.EndError(msg);
                });
            }
        }
    }
}
