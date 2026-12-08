using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SoloStone
{
    public static class MacInstaller
    {
        public static Payload LoadBundledPayload(string bundleDir)
        {
            string path = Path.Combine(bundleDir, "payload.json");
            if (!File.Exists(path))
                throw new InvalidOperationException("SoloStone app bundle is missing payload.json (" + path + "). Rebuild the macOS app.");
            var payload = Json.Read<Payload>(path);
            payload.Verify(bundleDir);
            return payload;
        }

        public static string ReadReleaseVersion(string bundleDir)
        {
            string versionFile = Path.Combine(bundleDir, "VERSION.txt");
            if (File.Exists(versionFile)) return File.ReadAllText(versionFile).Trim();
            return typeof(MacInstaller).Assembly.GetName().Version?.ToString(3) ?? "0.5.0";
        }

        public static long DirectorySize(string folder)
        {
            long total = 0;
            foreach (string file in Safety.Tree(folder))
                total += new FileInfo(file).Length;
            return total;
        }

        public static TargetResult CheckTarget(string target, string root, string source)
        {
            if (string.IsNullOrWhiteSpace(target))
                return new TargetResult { Target = target ?? "", Problem = "Choose a folder for the offline copy." };
            try
            {
                string canonical = Safety.Canonical(target);
                string problem = Safety.ClientPathProblem(canonical, root, string.IsNullOrWhiteSpace(source) ? null : source, MacHost.SaveRoot);
                long required = 0;
                if (!string.IsNullOrWhiteSpace(source) && Directory.Exists(source))
                    required = DirectorySize(source) + 512L * 1024 * 1024;

                long free = 0;
                try
                {
                    string existing = canonical;
                    while (!string.IsNullOrEmpty(existing) && !Directory.Exists(existing))
                        existing = Path.GetDirectoryName(existing);
                    free = new DriveInfo(existing ?? "/").AvailableFreeSpace;
                }
                catch { }

                if (problem == null)
                {
                    Safety.NoLinks(canonical);
                    if (File.Exists(canonical)) problem = "That path is a file. Choose a folder.";
                    else if (Directory.Exists(canonical) && Directory.GetFileSystemEntries(canonical).Length != 0)
                        problem = "That folder already contains files. Choose an empty folder or a new one.";
                    else if (free > 0 && required > 0 && free < required)
                        problem = "Not enough available space on that drive.";
                }
                return new TargetResult { Target = canonical, Problem = problem, Required = required, Free = free };
            }
            catch (Exception ex)
            {
                return new TargetResult { Target = target, Problem = ex.Message };
            }
        }

        public static InstallRecord Setup(
            string root,
            string source,
            string target,
            bool acceptedWarning,
            string bundleDir,
            Action<int, string, long, long> progress,
            CancellationToken cancel)
        {
            root = Safety.Canonical(root);
            source = Safety.Canonical(MacHost.NormalizeClientFolder(source));
            target = Safety.Canonical(target);

            // Step 0: Check source client
            progress(0, "Checking your Hearthstone folder…", 0, 1);
            cancel.ThrowIfCancellationRequested();

            string[] idle = MacHost.IdleFailures();
            var facts = ClientFacts.Read(source);
            var manifest = new ManifestStore(root, UpdateConfig.Compiled()).Current();
            var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), manifest, new ReleaseBindingCheck(), idle);
            if (verdict.Kind == VerdictKind.Block)
                throw new InvalidOperationException(verdict.Message);
            if (verdict.Kind == VerdictKind.Warning && !acceptedWarning)
                throw new InvalidOperationException(verdict.Message);

            string completeProblem = MacHost.SourceCompletenessProblem(source);
            if (completeProblem != null)
                throw new InvalidOperationException(completeProblem);

            string idProblem = ClientIdentity.SourceProblem(source);
            if (idProblem != null)
                throw new InvalidOperationException(idProblem);

            // Step 1: Check copy location
            progress(1, "Checking the copy location…", 0, 1);
            cancel.ThrowIfCancellationRequested();

            var targetCheck = CheckTarget(target, root, source);
            if (targetCheck.Problem != null)
                throw new InvalidOperationException(targetCheck.Problem);

            var payload = LoadBundledPayload(bundleDir);
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "reports"));

            string stage = InstallRecord.StageOf(target);
            if (Directory.Exists(stage)) FsOps.DeleteTree(stage);

            try
            {
                // Step 2: Clone/copy and verify
                progress(2, "Copying Hearthstone into an isolated folder…", 0, 100);
                cancel.ThrowIfCancellationRequested();
                MacHost.CloneOrCopyDirectory(source, stage, (done, total) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    progress(2, "Copying Hearthstone…", done, total);
                });

                progress(2, "Verifying copied client files…", 90, 100);
                Hashes.Verify(stage, facts.Files);

                // Step 3: Add SoloStone offline files, patch identity, ad-hoc sign
                progress(3, "Adding SoloStone offline files and isolating settings…", 0, 100);
                cancel.ThrowIfCancellationRequested();

                var identityHashes = ClientIdentity.Apply(stage);

                foreach (var entry in payload.Files)
                {
                    string src = Safety.Child(bundleDir, entry.Key);
                    string dst = Safety.Child(stage, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, true);
                }

                string installId = Guid.NewGuid().ToString("N");
                File.WriteAllText(Path.Combine(stage, InstallRecord.Marker), installId + "\n", new UTF8Encoding(false));

                progress(3, "Signing isolated Hearthstone.app for macOS…", 75, 100);
                MacHost.AdHocSignApp(Path.Combine(stage, "Hearthstone.app"));

                // Record post-sign hashes of the isolated copy (codesign updates the outer Mach-O signature).
                var signedFiles = ClientFacts.Read(stage).Files;

                // Commit staging folder atomically
                if (Directory.Exists(target)) Directory.Delete(target);
                Directory.Move(stage, target);

                // Step 4: Configure and verify offline sandbox
                progress(4, "Verifying macOS offline sandbox…", 0, 100);
                cancel.ThrowIfCancellationRequested();

                string profilePath = MacHost.WriteOfflineProfile(root);
                MacHost.VerifySandboxBlocksNetwork(profilePath);

                var record = new InstallRecord
                {
                    Schema = InstallRecord.CurrentSchema,
                    InstallId = installId,
                    Root = root,
                    Source = source,
                    ClientPath = target,
                    ClientVersion = facts.Build ?? facts.Version,
                    ReleaseVersion = ReadReleaseVersion(bundleDir),
                    Files = signedFiles,
                    IdentityFiles = identityHashes,
                    Payload = payload,
                };
                Json.Save(Path.Combine(root, "install.json"), record);
                progress(4, "Setup complete.", 100, 100);
                return record;
            }
            catch
            {
                try { if (Directory.Exists(stage)) FsOps.DeleteTree(stage); } catch { }
                throw;
            }
        }

        public static string SyncBundledPayloadIfNeeded(string root, string bundleDir)
        {
            root = Safety.Canonical(root);
            string installPath = Path.Combine(root, "install.json");
            if (!File.Exists(installPath)) return null;
            if (string.IsNullOrWhiteSpace(bundleDir) || !File.Exists(Path.Combine(bundleDir, "payload.json"))) return null;

            var record = InstallRecord.Load(root);
            if (!Directory.Exists(record.Client)) return null;

            var bundled = LoadBundledPayload(bundleDir);
            string bundledVersion = ReadReleaseVersion(bundleDir);

            bool sameFiles = record.Payload?.Files != null && Hashes.SameSet(record.Payload.Files, bundled.Files);
            bool sameVersion = string.Equals(record.ReleaseVersion, bundledVersion, StringComparison.Ordinal);
            if (sameFiles && sameVersion)
            {
                // Also verify the files on disk still match; if they do, nothing to sync.
                try { bundled.Verify(record.Client); return null; }
                catch { }
            }

            if (record.Payload?.Files != null)
            {
                foreach (string oldRel in record.Payload.Files.Keys)
                {
                    if (bundled.Files.ContainsKey(oldRel)) continue;
                    try
                    {
                        string oldDst = Safety.Child(record.Client, oldRel);
                        if (File.Exists(oldDst)) File.Delete(oldDst);
                    }
                    catch { }
                }
            }

            foreach (var entry in bundled.Files)
            {
                string src = Safety.Child(bundleDir, entry.Key);
                string dst = Safety.Child(record.Client, entry.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
            }

            bundled.Verify(record.Client);
            record.Payload = bundled;
            record.ReleaseVersion = bundledVersion;
            Json.Save(installPath, record);
            return bundledVersion;
        }

        static string PendingBackupRecordPath(string root) => Path.Combine(Safety.Canonical(root), "state", "client-backup.pending.json");
        static string TrashOf(string client) => client + ".solostone-replacing";

        public static string Recover(string root)
        {
            root = Safety.Canonical(root);
            if (!Directory.Exists(root)) return null;
            string note = null;
            string installPath = Path.Combine(root, "install.json");
            string pendingPath = PendingBackupRecordPath(root);

            if (File.Exists(installPath))
            {
                InstallRecord record = null;
                try { record = InstallRecord.Load(root); } catch { }
                if (record != null)
                {
                    string client = record.Client;
                    string stage = InstallRecord.StageOf(client);
                    string trash = TrashOf(client);

                    // If an upgrade or rollback crashed after moving client out of the way, restore it.
                    if (!Directory.Exists(client))
                    {
                        if (Directory.Exists(trash) && InstallRecord.OwnsCopy(trash, record.InstallId))
                        {
                            Directory.Move(trash, client);
                            note = "An interrupted client update was undone. Your previous copy is back.";
                        }
                        else if (File.Exists(pendingPath))
                        {
                            var pending = Atomic.TryRead<ClientBackupRecord>(pendingPath);
                            if (pending != null && !string.IsNullOrEmpty(pending.BackupPath)
                                && Directory.Exists(pending.BackupPath)
                                && InstallRecord.OwnsCopy(pending.BackupPath, record.InstallId))
                            {
                                Directory.Move(pending.BackupPath, client);
                                note = "An interrupted client update was undone. Your previous copy is back.";
                            }
                        }
                    }

                    if (Directory.Exists(stage))
                    {
                        try { FsOps.DeleteTree(stage); } catch { }
                        note ??= "Cleaned up an interrupted setup or update staging folder.";
                    }
                    if (Directory.Exists(trash))
                    {
                        try { FsOps.DeleteTree(trash); } catch { }
                        note ??= "Cleaned up leftover temporary files from a previous client update.";
                    }
                }
            }
            else
            {
                string defaultStage = InstallRecord.StageOf(MacHost.DefaultClientTarget(root));
                if (Directory.Exists(defaultStage))
                {
                    try { FsOps.DeleteTree(defaultStage); } catch { }
                    note = "Removed an incomplete setup copy.";
                }
            }

            if (File.Exists(pendingPath))
            {
                try { File.Delete(pendingPath); } catch { }
            }

            return note;
        }

        public static ClientBackupInfo ClientBackupStatus(string root)
        {
            root = Safety.Canonical(root);
            var backup = ClientUpgrade.LoadBackup(root);
            if (backup == null) return null;
            bool exists = !string.IsNullOrEmpty(backup.BackupPath) && Directory.Exists(backup.BackupPath);
            if (!exists) return null;
            bool canRestore = false;
            try
            {
                var current = InstallRecord.Load(root);
                canRestore = InstallRecord.OwnsCopy(backup.BackupPath, current.InstallId);
            }
            catch { }
            return new ClientBackupInfo
            {
                ClientVersion = backup.ClientVersion,
                ReleaseVersion = backup.ReleaseVersion,
                BackupPath = backup.BackupPath,
                Utc = backup.Utc,
                Bytes = backup.Bytes,
                CanRestore = canRestore,
            };
        }

        public static ClientUpgradePlan PlanClientUpgrade(string root, string source, IBindingCheck binding = null)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);
            string normalized = MacHost.NormalizeClientFolder(source);
            var plan = new ClientUpgradePlan
            {
                Source = normalized,
                Target = record.Client,
                CurrentClientVersion = record.ClientVersion,
            };

            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
            {
                plan.Problem = "Choose your Hearthstone folder.";
                return plan;
            }

            try
            {
                string canonicalSource = Safety.Canonical(normalized);
                plan.Source = canonicalSource;
                if (Safety.Same(canonicalSource, record.Client) || Safety.Within(canonicalSource, record.Client) || Safety.Within(record.Client, canonicalSource))
                {
                    plan.Problem = "Choose your Battle.net Hearthstone folder, not SoloStone's own copy.";
                    return plan;
                }

                string[] idle = MacHost.IdleFailures();
                plan.RetryRunning = idle.Length > 0;
                var facts = ClientFacts.Read(canonicalSource);
                var manifest = new ManifestStore(root, UpdateConfig.Compiled()).Current();
                var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), manifest, binding ?? new ReleaseBindingCheck(), idle);
                plan.SourceVerdict = verdict;

                if (verdict.Kind == VerdictKind.Block)
                {
                    plan.Problem = verdict.Message;
                    return plan;
                }

                string completeProblem = MacHost.SourceCompletenessProblem(canonicalSource);
                if (completeProblem != null)
                {
                    plan.Problem = completeProblem;
                    return plan;
                }

                string idProblem = ClientIdentity.SourceProblem(canonicalSource);
                if (idProblem != null)
                {
                    plan.Problem = idProblem;
                    return plan;
                }

                long required = DirectorySize(canonicalSource) + 512L * 1024 * 1024;
                long currentBytes = Directory.Exists(record.Client) ? DirectorySize(record.Client) : 0;
                var existingBackup = ClientUpgrade.LoadBackup(root);
                long backupBytes = existingBackup != null && Directory.Exists(existingBackup.BackupPath) ? existingBackup.Bytes : 0;
                long free = 0;
                try
                {
                    string parent = Path.GetDirectoryName(record.Client) ?? root;
                    free = new DriveInfo(Directory.Exists(parent) ? parent : "/").AvailableFreeSpace;
                }
                catch { }

                var (kind, extra, shortfall) = ClientUpgrade.EvaluateSpace(required, free, currentBytes, backupBytes);
                plan.RequiredBytes = required;
                plan.FreeBytes = free;
                plan.CurrentClientBytes = currentBytes;
                plan.ExistingBackupBytes = backupBytes;
                plan.Space = kind;
                plan.ExtraBytesForRollback = extra;
                plan.ShortfallBytes = shortfall;
                if (kind == UpgradeSpaceKind.Insufficient)
                    plan.Problem = "Not enough free disk space (need about " + ClientUpgrade.Gb(shortfall) + " more).";
                return plan;
            }
            catch (Exception ex)
            {
                plan.Problem = ex.Message;
                return plan;
            }
        }

        public static ClientUpgradeResult UpgradeClient(
            string root,
            string source,
            bool acceptWarning,
            bool allowNoRollback,
            string bundleDir,
            Action<string> progress,
            CancellationToken cancel,
            IBindingCheck binding = null)
        {
            root = Safety.Canonical(root);
            progress ??= _ => { };
            var plan = PlanClientUpgrade(root, source, binding);
            if (!plan.Ready)
                throw new InvalidOperationException(plan.Problem ?? "That Hearthstone folder cannot be used.");
            if (plan.NeedsWarningConfirmation && !acceptWarning)
                throw new InvalidOperationException(plan.SourceVerdict.Message);
            if (plan.NeedsNoRollbackConfirmation && !allowNoRollback)
                throw new InvalidOperationException("Not enough free space to keep a rollback backup.");

            var record = InstallRecord.Load(root);
            string canonicalSource = plan.Source;
            var facts = ClientFacts.Read(canonicalSource);
            var payload = LoadBundledPayload(bundleDir);
            string releaseVersion = ReadReleaseVersion(bundleDir);
            string target = record.Client;
            string stage = InstallRecord.StageOf(target);
            string trash = TrashOf(target);
            string pendingPath = PendingBackupRecordPath(root);

            if (Directory.Exists(stage)) FsOps.DeleteTree(stage);
            if (Directory.Exists(trash)) FsOps.DeleteTree(trash);

            try
            {
                progress("Copying updated Hearthstone into staging…");
                cancel.ThrowIfCancellationRequested();
                MacHost.CloneOrCopyDirectory(canonicalSource, stage, (done, total) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    if (total > 0) progress("Copying Hearthstone… " + (int)(done * 100 / total) + "%");
                });

                progress("Verifying copied client files…");
                Hashes.Verify(stage, facts.Files);

                progress("Adding SoloStone offline files and isolating settings…");
                cancel.ThrowIfCancellationRequested();
                var identityHashes = ClientIdentity.Apply(stage);

                foreach (var entry in payload.Files)
                {
                    string src = Safety.Child(bundleDir, entry.Key);
                    string dst = Safety.Child(stage, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, true);
                }

                File.WriteAllText(Path.Combine(stage, InstallRecord.Marker), record.InstallId + "\n", new UTF8Encoding(false));

                progress("Signing isolated Hearthstone.app for macOS…");
                MacHost.AdHocSignApp(Path.Combine(stage, "Hearthstone.app"));
                var signedFiles = ClientFacts.Read(stage).Files;

                // Remove any older client backup before swapping.
                var oldBackup = ClientUpgrade.LoadBackup(root);
                if (oldBackup != null)
                {
                    try { if (!string.IsNullOrEmpty(oldBackup.BackupPath) && Directory.Exists(oldBackup.BackupPath)) FsOps.DeleteTree(oldBackup.BackupPath); } catch { }
                    try { string bp = ClientUpgrade.BackupRecordPath(root); if (File.Exists(bp)) File.Delete(bp); } catch { }
                }

                bool keepBackup = plan.Space == UpgradeSpaceKind.WithRollback;
                string previousVersion = record.ClientVersion;
                long backupBytes = plan.CurrentClientBytes;

                progress("Swapping in the updated client copy…");
                if (keepBackup)
                {
                    string backupPath = Path.Combine(Path.GetDirectoryName(target), "client-backup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
                    var backupRecord = new ClientBackupRecord
                    {
                        Schema = ClientBackupRecord.CurrentSchema,
                        InstallId = record.InstallId,
                        ClientVersion = record.ClientVersion,
                        ReleaseVersion = record.ReleaseVersion,
                        BackupPath = backupPath,
                        Bytes = backupBytes,
                        Files = record.Files,
                        IdentityFiles = record.IdentityFiles,
                        Payload = record.Payload,
                        Utc = DateTime.UtcNow.ToString("o"),
                    };
                    Atomic.Save(pendingPath, backupRecord);
                    Directory.Move(target, backupPath);
                    Directory.Move(stage, target);
                    Atomic.Save(ClientUpgrade.BackupRecordPath(root), backupRecord);
                    try { if (File.Exists(pendingPath)) File.Delete(pendingPath); } catch { }
                }
                else
                {
                    Directory.Move(target, trash);
                    Directory.Move(stage, target);
                    try { FsOps.DeleteTree(trash); } catch { }
                }

                record.Source = canonicalSource;
                record.ClientVersion = facts.Build ?? facts.Version;
                record.ReleaseVersion = releaseVersion;
                record.Files = signedFiles;
                record.IdentityFiles = identityHashes;
                record.Payload = payload;
                Json.Save(Path.Combine(root, "install.json"), record);

                return new ClientUpgradeResult
                {
                    Record = record,
                    PreviousVersion = previousVersion,
                    BackupCreated = keepBackup,
                    BackupBytes = keepBackup ? backupBytes : 0,
                };
            }
            catch
            {
                try { if (Directory.Exists(stage)) FsOps.DeleteTree(stage); } catch { }
                throw;
            }
        }

        public static ClientRollbackResult RollbackClient(string root, string bundleDir)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);
            var backup = ClientUpgrade.LoadBackup(root);
            if (backup == null || string.IsNullOrEmpty(backup.BackupPath) || !Directory.Exists(backup.BackupPath))
                throw new InvalidOperationException("No previous client backup is available to restore.");
            if (!InstallRecord.OwnsCopy(backup.BackupPath, record.InstallId))
                throw new InvalidOperationException("The client backup does not match this SoloStone installation.");

            string target = record.Client;
            string trash = TrashOf(target);
            if (Directory.Exists(trash)) FsOps.DeleteTree(trash);

            string replacedVersion = record.ClientVersion;
            Directory.Move(target, trash);
            try
            {
                Directory.Move(backup.BackupPath, target);
            }
            catch
            {
                if (!Directory.Exists(target) && Directory.Exists(trash))
                    Directory.Move(trash, target);
                throw;
            }

            record.ClientVersion = backup.ClientVersion;
            record.Files = backup.Files;
            record.IdentityFiles = backup.IdentityFiles;
            record.Payload = backup.Payload;
            if (!string.IsNullOrEmpty(backup.ReleaseVersion)) record.ReleaseVersion = backup.ReleaseVersion;
            Json.Save(Path.Combine(root, "install.json"), record);

            try { string bp = ClientUpgrade.BackupRecordPath(root); if (File.Exists(bp)) File.Delete(bp); } catch { }
            try { if (Directory.Exists(trash)) FsOps.DeleteTree(trash); } catch { }

            // Ensure current bundled payload is synced into the restored copy.
            SyncBundledPayloadIfNeeded(root, bundleDir);

            return new ClientRollbackResult
            {
                Record = InstallRecord.Load(root),
                RestoredVersion = backup.ClientVersion,
                ReplacedVersion = replacedVersion,
            };
        }

        public static long DeleteClientBackup(string root)
        {
            root = Safety.Canonical(root);
            var backup = ClientUpgrade.LoadBackup(root);
            if (backup == null) return 0;
            long bytes = backup.Bytes;
            if (!string.IsNullOrEmpty(backup.BackupPath) && Directory.Exists(backup.BackupPath))
                FsOps.DeleteTree(backup.BackupPath);
            string bp = ClientUpgrade.BackupRecordPath(root);
            if (File.Exists(bp)) File.Delete(bp);
            return bytes;
        }

        public static int Launch(string root, bool acceptWarning, Action<string> progress)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);

            progress("Checking installation integrity…");
            var verdict = EvaluateInstalled(record);
            if (verdict.Kind == VerdictKind.Block)
                throw new InvalidOperationException(verdict.Message);
            if (verdict.Kind == VerdictKind.Warning && !acceptWarning)
                throw new InvalidOperationException(verdict.Message);

            ClientIdentity.Verify(record.Client, record.IdentityFiles);
            Hashes.Verify(record.Client, record.Files);
            record.Payload.Verify(record.Client);

            string profilePath = MacHost.WriteOfflineProfile(root);
            string reports = Path.Combine(root, "reports");
            Directory.CreateDirectory(reports);

            string previousRun = null;
            string relaunchToken = null;

            for (;;)
            {
                string runId = Guid.NewGuid().ToString("D");
                string verdictText = verdict.Kind == VerdictKind.Warning ? "warning" : "allow";
                LaunchGrant.Write(reports, runId, verdictText, record.ClientVersion);

                string markerPath = Path.Combine(reports, "plugin-loaded.txt");
                string relaunchPath = Path.Combine(reports, "profile-switch-request.xml");
                try { if (File.Exists(markerPath)) File.Delete(markerPath); } catch { }
                try { if (File.Exists(relaunchPath)) File.Delete(relaunchPath); } catch { }

                var gameArgs = new List<string>
                {
                    "-launch",
                    "-uid", ClientIdentity.GameUid,
                    "-hs-installer-root", root,
                    "-hs-native-ui-run", runId,
                    "-logFile", Path.Combine(reports, "Player.log"),
                };
                if (previousRun != null && relaunchToken != null)
                {
                    gameArgs.Add("-hs-profile-previous-run");
                    gameArgs.Add(previousRun);
                    gameArgs.Add("-hs-profile-relaunch-token");
                    gameArgs.Add(relaunchToken);
                }

                // Export DYLD_INSERT_LIBRARIES inside the sandboxed subshell because /usr/bin/sandbox-exec is SIP-protected.
                var script = new StringBuilder();
                script.Append("export DOORSTOP_ENABLED=1; ");
                script.Append("export DOORSTOP_TARGET_ASSEMBLY=").Append(ShellQuote(Path.Combine(record.Client, "BepInEx", "core", "BepInEx.Preloader.dll"))).Append("; ");
                script.Append("export DOORSTOP_MONO_DLL_SEARCH_PATH_OVERRIDE=").Append(ShellQuote(Path.Combine(record.Client, "BepInEx", "unstripped_corlib"))).Append("; ");
                script.Append("export DYLD_LIBRARY_PATH=").Append(ShellQuote(record.Client)).Append("; ");
                script.Append("export DYLD_INSERT_LIBRARIES=").Append(ShellQuote(Path.Combine(record.Client, "libdoorstop.dylib"))).Append("; ");
                script.Append("exec ").Append(ShellQuote(Path.Combine(record.Client, "Hearthstone.app", "Contents", "MacOS", "Hearthstone")));
                foreach (string a in gameArgs) script.Append(' ').Append(ShellQuote(a));

                progress(previousRun == null ? "Starting SoloStone…" : "Switching save…");
                DateTime launchedUtc = DateTime.UtcNow;

                var psi = new ProcessStartInfo("/usr/bin/sandbox-exec")
                {
                    UseShellExecute = false,
                    WorkingDirectory = record.Client,
                };
                psi.ArgumentList.Add("-f");
                psi.ArgumentList.Add(profilePath);
                psi.ArgumentList.Add("/bin/bash");
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add(script.ToString());

                using var proc = Process.Start(psi);
                bool grantCleared = false;
                while (!proc.HasExited)
                {
                    if (!grantCleared && File.Exists(markerPath))
                    {
                        try { LaunchGrant.Remove(reports); } catch { }
                        grantCleared = true;
                        progress("SoloStone is running.");
                    }
                    Thread.Sleep(250);
                }

                try { LaunchGrant.Remove(reports); } catch { }

                // Check for in-game save-switch relaunch request (exit 0 + valid profile-switch-request.xml).
                if (proc.ExitCode == 0 && File.Exists(relaunchPath))
                {
                    try
                    {
                        relaunchToken = Relaunch.Read(relaunchPath, runId, launchedUtc);
                        previousRun = runId;
                        try { File.Delete(relaunchPath); } catch { }
                        continue;
                    }
                    catch
                    {
                        // Stale or invalid relaunch file -> normal exit.
                    }
                }

                return proc.ExitCode;
            }
        }

        public static Verdict EvaluateInstalled(InstallRecord record, IBindingCheck binding = null)
        {
            var facts = ClientFacts.Read(record.Client);
            var tested = TestedClient.Compiled();
            // The outer Hearthstone binary is ad-hoc re-signed during setup; if it still matches record.Files,
            // evaluate ClientGate using the tested outer hash so the launcher shows Allow instead of a false hash warning.
            const string outerExe = "Hearthstone.app/Contents/MacOS/Hearthstone";
            if (facts.Files.TryGetValue(outerExe, out string currentHash)
                && record.Files != null
                && record.Files.TryGetValue(outerExe, out string recordedHash)
                && Safety.Same(currentHash, recordedHash)
                && tested.Files != null
                && tested.Files.TryGetValue(outerExe, out string testedHash))
            {
                facts.Files[outerExe] = testedHash;
            }
            var manifest = new ManifestStore(record.Root, UpdateConfig.Compiled()).Current();
            return ClientGate.Evaluate(facts, tested, manifest, binding ?? new ReleaseBindingCheck(), MacHost.IdleFailures());
        }

        public static void Uninstall(string root, bool deleteSaves)
        {
            root = Safety.Canonical(root);
            DeleteClientBackup(root);
            string installPath = Path.Combine(root, "install.json");
            if (File.Exists(installPath))
            {
                var record = InstallRecord.Load(root);
                if (Directory.Exists(record.Client))
                    FsOps.DeleteTree(record.Client);
                File.Delete(installPath);
            }
            string sb = Path.Combine(root, "offline.sb");
            if (File.Exists(sb)) File.Delete(sb);

            MacHost.RemoveSoloStoneTraces();

            if (deleteSaves && Directory.Exists(MacHost.SaveRoot))
                FsOps.DeleteTree(MacHost.SaveRoot);
        }

        static string ShellQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
    }
}
