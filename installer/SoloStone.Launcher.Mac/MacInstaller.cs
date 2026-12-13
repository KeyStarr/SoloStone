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
            progress(0, "Checking your Hearthstone folderâ€¦", 0, 1);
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
            progress(1, "Checking the copy locationâ€¦", 0, 1);
            cancel.ThrowIfCancellationRequested();

            var targetCheck = CheckTarget(target, root, source);
            if (targetCheck.Problem != null)
                throw new InvalidOperationException(targetCheck.Problem);

            var payload = LoadBundledPayload(bundleDir);
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "reports"));

            string stage = InstallRecord.StageOf(target);
            if (File.Exists(Path.Combine(root, "install.json")))
                throw new InvalidOperationException("SoloStone is already installed.");
            var record = new InstallRecord {
                Schema = InstallRecord.CurrentSchema, InstallId = Guid.NewGuid().ToString("N"),
                Root = root, Source = source, ClientPath = target, Files = facts.Files,
                ClientVersion = facts.Build ?? facts.Version, ReleaseVersion = ReadReleaseVersion(bundleDir), Payload = payload };
            var transaction = MacTransaction.Begin(record, "setup");

            try
            {
                // Step 2: Clone/copy and verify
                progress(2, "Copying Hearthstone into an isolated folderâ€¦", 0, 100);
                cancel.ThrowIfCancellationRequested();
                MacHost.CloneOrCopyDirectory(source, stage, (done, total) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    progress(2, "Copying Hearthstoneâ€¦", done, total);
                });

                progress(2, "Verifying copied client filesâ€¦", 90, 100);
                Hashes.Verify(stage, facts.Files);

                // Step 3: Add SoloStone offline files, patch identity, ad-hoc sign
                progress(3, "Adding SoloStone offline files and isolating settingsâ€¦", 0, 100);
                cancel.ThrowIfCancellationRequested();

                var identityHashes = ClientIdentity.Apply(stage);

                foreach (var entry in payload.Files)
                {
                    string src = Safety.Child(bundleDir, entry.Key);
                    string dst = Safety.Child(stage, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, true);
                }

                progress(3, "Signing isolated Hearthstone.app for macOSâ€¦", 75, 100);
                MacHost.AdHocSignApp(Path.Combine(stage, "Hearthstone.app"));

                // Record post-sign hashes of the isolated copy (codesign updates the outer Mach-O signature).
                var signedFiles = ClientFacts.Read(stage).Files;

                // Verify the sandbox before publishing the copy; the journal owns staging throughout.
                progress(4, "Verifying macOS offline sandbox…", 0, 100);
                cancel.ThrowIfCancellationRequested();
                string profilePath = MacHost.WriteOfflineProfile(root);
                MacHost.VerifySandboxBlocksNetwork(profilePath);
                record.MacSourceExecutableSha256 = facts.Files[OuterExecutable];
                record.Files = signedFiles;
                record.IdentityFiles = identityHashes;
                transaction.Commit(record);
                progress(4, "Setup complete.", 100, 100);
                return record;
            }
            catch
            {
                try { Recover(root); } catch { }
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

        public static string Recover(string root)
        {
            root = Safety.Canonical(root);
            if (!Directory.Exists(root)) return null;
            return MacTransaction.Recover(root);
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
                MacTransaction.ValidateBackup(current, backup);
                canRestore = true;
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

        internal static (UpgradeSpaceKind Kind, long ExtraForRollback, long Shortfall) EvaluateStagingSpace(long required, long free, long backupBytes)
            => ClientUpgrade.EvaluateSpace(required, free, 0, backupBytes);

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
                long backupBytes = 0;
                if (existingBackup != null) {
                    MacTransaction.ValidateBackup(record, existingBackup);
                    if (Directory.Exists(existingBackup.BackupPath)) backupBytes = DirectorySize(existingBackup.BackupPath);
                }
                long free = 0;
                try
                {
                    string parent = Path.GetDirectoryName(record.Client) ?? root;
                    free = new DriveInfo(Directory.Exists(parent) ? parent : "/").AvailableFreeSpace;
                }
                catch { }

                var (kind, extra, shortfall) = EvaluateStagingSpace(required, free, backupBytes);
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

            // Preflight only credits the verified backup, never the active client.
            MacTransaction.RequireAbsent(stage);
            DeleteClientBackup(root);
            // APFS clones can share extents: logical backup bytes need not equal reclaimed bytes.
            if (new DriveInfo(Path.GetDirectoryName(target)).AvailableFreeSpace < plan.RequiredBytes)
                throw new InvalidOperationException("Not enough free disk space to stage the replacement client after removing the previous backup.");
            var backupRecord = new ClientBackupRecord {
                Schema = ClientBackupRecord.CurrentSchema, InstallId = record.InstallId,
                ClientVersion = record.ClientVersion, ReleaseVersion = record.ReleaseVersion,
                MacSourceExecutableSha256 = record.MacSourceExecutableSha256,
                BackupPath = record.Backup, Bytes = plan.CurrentClientBytes, Files = record.Files,
                IdentityFiles = record.IdentityFiles, Payload = record.Payload, Utc = DateTime.UtcNow.ToString("o") };
            var transaction = MacTransaction.Begin(record, "upgrade", backupRecord);

            try
            {
                progress("Copying updated Hearthstone into stagingâ€¦");
                cancel.ThrowIfCancellationRequested();
                MacHost.CloneOrCopyDirectory(canonicalSource, stage, (done, total) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    if (total > 0) progress("Copying Hearthstoneâ€¦ " + (int)(done * 100 / total) + "%");
                });

                progress("Verifying copied client filesâ€¦");
                Hashes.Verify(stage, facts.Files);

                progress("Adding SoloStone offline files and isolating settingsâ€¦");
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

                progress("Signing isolated Hearthstone.app for macOSâ€¦");
                MacHost.AdHocSignApp(Path.Combine(stage, "Hearthstone.app"));
                var signedFiles = ClientFacts.Read(stage).Files;

                bool keepBackup = true;
                string previousVersion = record.ClientVersion;
                long backupBytes = plan.CurrentClientBytes;
                progress("Swapping in the updated client copy…");
                record.Source = canonicalSource;
                record.ClientVersion = facts.Build ?? facts.Version;
                record.ReleaseVersion = releaseVersion;
                record.MacSourceExecutableSha256 = facts.Files[OuterExecutable];
                record.Files = signedFiles;
                record.IdentityFiles = identityHashes;
                record.Payload = payload;
                transaction.Commit(record);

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
                try { Recover(root); } catch { }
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

            MacTransaction.ValidateBackup(record, backup);
            ClientIdentity.Verify(backup.BackupPath, backup.IdentityFiles);
            Hashes.Verify(backup.BackupPath, backup.Files);
            backup.Payload.Verify(backup.BackupPath);
            string replacedVersion = record.ClientVersion;
            var transaction = MacTransaction.Begin(record, "rollback", backup);
            record.ClientVersion = backup.ClientVersion;
            record.MacSourceExecutableSha256 = backup.MacSourceExecutableSha256;
            record.Files = backup.Files;
            record.IdentityFiles = backup.IdentityFiles;
            record.Payload = backup.Payload;
            if (!string.IsNullOrEmpty(backup.ReleaseVersion)) record.ReleaseVersion = backup.ReleaseVersion;
            transaction.Commit(record);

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
            var record = InstallRecord.ReadRecord(root, "install.json");
            MacTransaction.ValidateBackup(record, backup);
            long bytes = backup.Bytes;
            if (!string.IsNullOrEmpty(backup.BackupPath) && Directory.Exists(backup.BackupPath))
                MacTransaction.DeleteOwned(backup.BackupPath, record.InstallId);
            string bp = ClientUpgrade.BackupRecordPath(root);
            if (File.Exists(bp)) File.Delete(bp);
            return bytes;
        }

        public static int Launch(string root, bool acceptWarning, Action<string> progress)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);

            progress("Checking installation integrityâ€¦");
            var facts = InstalledFacts(record);
            var verdict = EvaluateInstalled(record, facts, null);
            ClientIdentity.Verify(record.Client, record.IdentityFiles);
            Hashes.Verify(record.Client, record.Files);
            record.Payload.Verify(record.Client);
            string verdictText = LaunchGate.Admit(root, verdict, facts, record.ReleaseVersion, acceptWarning,
                () => new UpdateEngine(root, new MacUpdateHost()).BackupNow(record));

            string profilePath = MacHost.WriteOfflineProfile(root);
            string reports = Path.Combine(root, "reports");
            Directory.CreateDirectory(reports);

            string previousRun = null;
            string relaunchToken = null;
            string targetSlot = null;
            var usedTokens = new HashSet<string>();

            for (;;)
            {
                string runId = Guid.NewGuid().ToString("D");
                LaunchGrant.Write(reports, runId, verdictText, record.ClientVersion);

                string markerPath = Path.Combine(reports, "plugin-loaded.txt");
                string boundPath = Path.Combine(reports, "save-bound.txt");
                try { if (File.Exists(markerPath)) File.Delete(markerPath); } catch { }
                Safety.NoLinks(boundPath);
                if (File.Exists(boundPath)) File.Delete(boundPath);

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

                progress(previousRun == null ? "Starting SoloStoneâ€¦" : "Switching saveâ€¦");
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
                bool saveBound = previousRun == null;
                var confirmationClock = new Stopwatch();
                while (!proc.HasExited)
                {
                    if (!grantCleared && File.Exists(markerPath))
                    {
                        try { LaunchGrant.Remove(reports); } catch { }
                        grantCleared = true;
                        confirmationClock.Start();
                        progress("SoloStone is running.");
                    }
                    if (!saveBound) {
                        saveBound = SaveBound(boundPath, runId, targetSlot, MacHost.SaveRoot);
                        if (!saveBound && confirmationClock.Elapsed.TotalSeconds >= Health.FirstStartSeconds) {
                            proc.Kill(); proc.WaitForExit();
                            LaunchGrant.Remove(reports);
                            throw new InvalidOperationException("The selected save was not confirmed. SoloStone was stopped; saves were preserved.");
                        }
                    }
                    Thread.Sleep(250);
                }

                try { LaunchGrant.Remove(reports); } catch { }

                if (!saveBound && !SaveBound(boundPath, runId, targetSlot, MacHost.SaveRoot))
                    throw new InvalidOperationException("The selected save was not confirmed; saves were preserved.");
                relaunchToken = ReadSaveSwitch(proc.ExitCode, MacHost.SaveRoot, runId, launchedUtc, out targetSlot);
                if (relaunchToken != null)
                {
                    if (!usedTokens.Add(relaunchToken))
                        throw new InvalidOperationException("A save-switch token was reused. Start SoloStone again.");
                    previousRun = runId;
                    // The successor plugin consumes the request after binding the selected save.
                    continue;
                }

                return proc.ExitCode;
            }
        }

        internal static string ReadSaveSwitch(int exitCode, string saveRoot, string run, DateTime started, out string slot)
        {
            slot = null;
            return exitCode == Health.ExitSaveSwitch
                ? Relaunch.Read(Path.Combine(saveRoot, "profile-switch.xml"), run, started, out slot) : null;
        }

        internal static bool SaveBound(string path, string run, string slot, string saveRoot)
        {
            Safety.NoLinks(path);
            if (!File.Exists(path) || new FileInfo(path).Length > 8192) return false;
            try {
                var lines = File.ReadAllLines(path);
                string profile = slot == "legacy" ? Path.Combine(saveRoot, "profile.xml") : Path.Combine(saveRoot, "profiles", slot, "profile.xml");
                return lines.Contains("schema=1") && lines.Contains("runId=" + run) && lines.Contains("slotId=" + slot)
                    && lines.Any(line => Safety.Same(line, "profilePath=" + profile));
            } catch (IOException) { return false; }
        }

        const string OuterExecutable = "Hearthstone.app/Contents/MacOS/Hearthstone";

        internal static ClientFacts InstalledFacts(InstallRecord record)
        {
            var facts = ClientFacts.Read(record.Client);
            // Only reverse our own signing change. Older records keep the observed hash.
            if (!string.IsNullOrEmpty(record.MacSourceExecutableSha256)
                && facts.Files.TryGetValue(OuterExecutable, out string current)
                && record.Files.TryGetValue(OuterExecutable, out string signed)
                && Safety.Same(current, signed))
                facts.Files[OuterExecutable] = record.MacSourceExecutableSha256;
            return facts;
        }

        public static Verdict EvaluateInstalled(InstallRecord record, IBindingCheck binding = null)
            => EvaluateInstalled(record, InstalledFacts(record), binding);

        static Verdict EvaluateInstalled(InstallRecord record, ClientFacts facts, IBindingCheck binding)
        {
            var tested = TestedClient.Compiled();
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
                    MacTransaction.DeleteOwned(record.Client, record.InstallId);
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
