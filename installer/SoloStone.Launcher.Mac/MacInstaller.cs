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
            var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), null, new NoBindingManifest(), idle);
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

        public static Verdict EvaluateInstalled(InstallRecord record)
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
            return ClientGate.Evaluate(facts, tested, null, new NoBindingManifest(), new string[0]);
        }

        public static void Uninstall(string root, bool deleteSaves)
        {
            root = Safety.Canonical(root);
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
