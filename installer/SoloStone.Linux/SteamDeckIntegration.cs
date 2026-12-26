using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SoloStone
{
    // SteamOS Game Mode integration and save-safety guards shared by setup, launch, and in-place updates.
    internal static class SteamDeckIntegration
    {
        internal static readonly (string SourceRel, string GridSuffix)[] SteamArtFiles = {
            ("steam-art/capsule.jpg", "p.jpg"),
            ("steam-art/wide.jpg", ".jpg"),
            ("steam-art/hero.jpg", "_hero.jpg"),
            ("steam-art/logo.png", "_logo.png"),
            ("solostone.png", "_icon.png"),
        };

        static readonly uint[] Crc32Table = BuildCrc32Table();

        static uint[] BuildCrc32Table() {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++) {
                uint c = i;
                for (int bit = 0; bit < 8; bit++)
                    c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[i] = c;
            }
            return table;
        }

        // Standard IEEE 802.3 CRC32 over UTF-8(exe + appName), OR'd with 0x80000000 to match Steam's shortcut AppID rule.
        internal static uint ComputeShortcutAppId(string exe, string appName) {
            byte[] bytes = Encoding.UTF8.GetBytes((exe ?? "") + (appName ?? ""));
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in bytes)
                crc = Crc32Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return (crc ^ 0xFFFFFFFFu) | 0x80000000u;
        }

        // Read-only parser for Steam's binary userdata/<id>/config/shortcuts.vdf. Never throws on malformed/truncated files.
        internal static List<(string AppName, string Exe, uint AppId)> ParseShortcutsVdf(byte[] data) {
            var results = new List<(string AppName, string Exe, uint AppId)>();
            if (data == null || data.Length == 0) return results;
            int at = 0;

            bool ReadCString(out string value) {
                value = null;
                int nul = Array.IndexOf(data, (byte)0, at);
                if (nul < 0) return false;
                value = Encoding.UTF8.GetString(data, at, nul - at);
                at = nul + 1;
                return true;
            }

            bool ReadMap(int depth, Action<string, string, uint, bool> onEntry, out bool ok) {
                ok = true;
                while (at < data.Length) {
                    byte type = data[at++];
                    if (type == 0x08) return true;
                    if (!ReadCString(out string key)) { ok = false; return false; }
                    if (type == 0x00) {
                        if (depth == 1) {
                            string appName = "", exe = "";
                            uint appId = 0;
                            bool subOk;
                            if (!ReadMap(depth + 1, (k, s, u, isStr) => {
                                if (isStr) {
                                    if (string.Equals(k, "appname", StringComparison.OrdinalIgnoreCase)) appName = s;
                                    else if (string.Equals(k, "exe", StringComparison.OrdinalIgnoreCase)) exe = s;
                                } else {
                                    if (string.Equals(k, "appid", StringComparison.OrdinalIgnoreCase)) appId = u;
                                }
                            }, out subOk) || !subOk) { ok = false; return false; }
                            if (appId == 0 && (!string.IsNullOrEmpty(exe) || !string.IsNullOrEmpty(appName)))
                                appId = ComputeShortcutAppId(exe, appName);
                            results.Add((appName, exe, appId));
                        } else {
                            if (!ReadMap(depth + 1, null, out bool subOk) || !subOk) { ok = false; return false; }
                        }
                    } else if (type == 0x01) {
                        if (!ReadCString(out string s)) { ok = false; return false; }
                        onEntry?.Invoke(key, s, 0, true);
                    } else if (type == 0x02) {
                        if (at + 4 > data.Length) { ok = false; return false; }
                        uint u = BitConverter.ToUInt32(data, at);
                        at += 4;
                        onEntry?.Invoke(key, null, u, false);
                    } else if (type == 0x07) {
                        if (at + 8 > data.Length) { ok = false; return false; }
                        at += 8;
                    } else {
                        ok = false;
                        return false;
                    }
                }
                return true;
            }

            try { ReadMap(0, null, out _); }
            catch { }
            return results;
        }

        static bool IsNumericAccountId(string name) {
            if (string.IsNullOrEmpty(name) || name == "0") return false;
            foreach (char c in name) if (c < '0' || c > '9') return false;
            return true;
        }

        static string NormalizeExePath(string path) {
            string trimmed = (path ?? "").Trim().Trim('"');
            if (string.IsNullOrEmpty(trimmed)) return "";
            try { return Path.GetFullPath(trimmed).TrimEnd('/'); }
            catch { return trimmed.TrimEnd('/'); }
        }

        static bool MatchesLauncher(string appName, string exe, string normalizedLauncher) {
            string entryExe = NormalizeExePath(exe);
            if (string.IsNullOrEmpty(entryExe)) return false;
            if (string.Equals(entryExe, normalizedLauncher, StringComparison.Ordinal)) return true;
            return string.Equals(appName, "SoloStone", StringComparison.OrdinalIgnoreCase)
                && entryExe.EndsWith("/solostone", StringComparison.Ordinal);
        }

        // Read-only lookup of SoloStone shortcut AppIDs across all Steam userdata accounts.
        internal static List<(string AccountId, uint AppId)> FindShortcutAppIds(string steamRoot, string launcherPath) {
            var matches = new List<(string AccountId, uint AppId)>();
            if (string.IsNullOrWhiteSpace(steamRoot)) return matches;
            string userdata = Path.Combine(steamRoot, "userdata");
            if (!Directory.Exists(userdata)) return matches;
            string target = NormalizeLauncherForMatch(launcherPath);
            string[] accounts;
            try { accounts = Directory.GetDirectories(userdata); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return matches; }
            Array.Sort(accounts, StringComparer.Ordinal);
            foreach (string accountDir in accounts) {
                string accountId = Path.GetFileName(accountDir);
                if (!IsNumericAccountId(accountId)) continue;
                string vdf = Path.Combine(accountDir, "config", "shortcuts.vdf");
                if (!File.Exists(vdf)) continue;
                byte[] bytes;
                try { bytes = File.ReadAllBytes(vdf); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { continue; }
                foreach (var entry in ParseShortcutsVdf(bytes)) {
                    if (entry.AppId != 0 && MatchesLauncher(entry.AppName, entry.Exe, target)) {
                        var pair = (accountId, entry.AppId);
                        if (!matches.Contains(pair)) matches.Add(pair);
                    }
                }
            }
            return matches;
        }

        static string NormalizeLauncherForMatch(string launcherPath) {
            string normalized = NormalizeExePath(launcherPath);
            if (string.IsNullOrEmpty(normalized)) return "";
            try { return File.Exists(normalized) ? Safety.Canonical(normalized).TrimEnd('/') : normalized; }
            catch { return normalized; }
        }

        // Copies SoloStone's branded Gaming Mode artwork into Steam's userdata/<id>/config/grid/ folders.
        // Never modifies shortcuts.vdf. Idempotent: skips files whose SHA-256 already matches.
        internal static int InstallSteamArt(string launcherPath, string steamRoot, string launcherDir, Action<string> progress = null) {
            if (string.IsNullOrWhiteSpace(steamRoot) || !Directory.Exists(steamRoot) || string.IsNullOrWhiteSpace(launcherDir))
                return 0;

            var sources = new List<(string FullPath, string GridSuffix, string Sha256)>();
            foreach (var spec in SteamArtFiles) {
                string full = Path.Combine(launcherDir, spec.SourceRel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full)) continue;
                try {
                    Safety.NoLinks(full);
                    sources.Add((full, spec.GridSuffix, Hashes.FileHash(full)));
                } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { }
            }
            if (sources.Count == 0) return 0;

            var targets = FindShortcutAppIds(steamRoot, launcherPath);
            if (targets.Count == 0) {
                // Fallback before Steam has flushed shortcuts.vdf: install under deterministic CRC32 AppIDs
                // for both quoted and unquoted launcher paths across existing numeric userdata accounts.
                string userdata = Path.Combine(steamRoot, "userdata");
                if (!Directory.Exists(userdata)) return 0;
                string[] accounts;
                try { accounts = Directory.GetDirectories(userdata); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return 0; }
                Array.Sort(accounts, StringComparer.Ordinal);
                uint quotedId = ComputeShortcutAppId("\"" + launcherPath + "\"", "SoloStone");
                uint plainId = ComputeShortcutAppId(launcherPath, "SoloStone");
                foreach (string accountDir in accounts) {
                    string accountId = Path.GetFileName(accountDir);
                    if (!IsNumericAccountId(accountId)) continue;
                    targets.Add((accountId, quotedId));
                    if (plainId != quotedId) targets.Add((accountId, plainId));
                }
            }
            if (targets.Count == 0) return 0;

            int copied = 0;
            foreach (var target in targets) {
                string gridDir = Path.Combine(steamRoot, "userdata", target.AccountId, "config", "grid");
                try {
                    Safety.NoLinks(gridDir);
                    Directory.CreateDirectory(gridDir);
                    foreach (var src in sources) {
                        string dst = Path.Combine(gridDir, target.AppId.ToString(System.Globalization.CultureInfo.InvariantCulture) + src.GridSuffix);
                        Safety.NoLinks(dst);
                        if (File.Exists(dst) && Safety.Same(Hashes.FileHash(dst), src.Sha256)) continue;
                        string tmp = dst + ".solostone-tmp";
                        File.Copy(src.FullPath, tmp, true);
                        File.Move(tmp, dst, true);
                        copied++;
                    }
                } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                    progress?.Invoke("Could not copy Steam artwork into " + gridDir + ": " + e.Message);
                }
            }
            return copied;
        }

        internal static bool AddToSteam(string launcherPath, Action<string> progress, string desktopPath = null, string steamRoot = null, string launcherDir = null) {
            string artDir = launcherDir ?? Path.GetDirectoryName(launcherPath);
            var existing = !string.IsNullOrWhiteSpace(steamRoot)
                ? FindShortcutAppIds(steamRoot, launcherPath)
                : new List<(string AccountId, uint AppId)>();
            if (existing.Count > 0) {
                int artUpdated = InstallSteamArt(launcherPath, steamRoot, artDir, progress);
                progress?.Invoke(artUpdated > 0
                    ? "SoloStone Steam shortcut already exists; updated Gaming Mode artwork."
                    : "SoloStone Steam shortcut already exists.");
                return true;
            }

            string tool = LinuxConfig.OnPath("steamos-add-to-steam");
            if (tool == null) {
                progress?.Invoke("steamos-add-to-steam was not found; add " + launcherPath + " as a Non-Steam Game in Steam manually.");
                return false;
            }
            string target = !string.IsNullOrEmpty(desktopPath) && File.Exists(desktopPath) ? desktopPath : launcherPath;
            try {
                var start = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                start.ArgumentList.Add(target);
                using (var proc = Process.Start(start)) {
                    if (proc == null) return false;
                    string err = proc.StandardError.ReadToEnd();
                    proc.StandardOutput.ReadToEnd();
                    if (!proc.WaitForExit(15000)) { try { proc.Kill(); } catch { } progress?.Invoke("steamos-add-to-steam timed out; add " + launcherPath + " in Steam manually."); return false; }
                    if (proc.ExitCode != 0) {
                        progress?.Invoke("Could not add Steam shortcut automatically" + (string.IsNullOrWhiteSpace(err) ? "." : ": " + err.Trim()));
                        return false;
                    }
                    if (!string.IsNullOrWhiteSpace(steamRoot)) {
                        for (int attempt = 0; attempt < 16; attempt++) {
                            if (FindShortcutAppIds(steamRoot, launcherPath).Count > 0) break;
                            Thread.Sleep(250);
                        }
                        InstallSteamArt(launcherPath, steamRoot, artDir, progress);
                    }
                    progress?.Invoke("Added SoloStone to Steam with Gaming Mode artwork. Switch Controller Layout to \"Mouse Only\".");
                    return true;
                }
            } catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is IOException) {
                progress?.Invoke("Could not run steamos-add-to-steam: " + e.Message);
                return false;
            }
        }

        // Mirrors deck-remote.sh: refuse updates while a match, pack reveal, or profile write is in progress.
        internal static string PendingSaveProblem(string saveRoot) {
            if (string.IsNullOrWhiteSpace(saveRoot) || !Directory.Exists(saveRoot)) return null;
            var profiles = new List<string>();
            string legacy = Path.Combine(saveRoot, "profile.xml");
            if (File.Exists(legacy)) profiles.Add(legacy);
            string profilesDir = Path.Combine(saveRoot, "profiles");
            if (Directory.Exists(profilesDir)) {
                string[] dirs;
                try { dirs = Directory.GetDirectories(profilesDir); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return "Could not inspect the save folder: " + e.Message; }
                foreach (string dir in dirs) {
                    string p = Path.Combine(dir, "profile.xml");
                    if (File.Exists(p)) profiles.Add(p);
                }
            }
            foreach (string profile in profiles) {
                foreach (string suffix in new[] { ".tmp", ".restore-tmp", ".restore.tmp" }) {
                    if (File.Exists(profile + suffix))
                        return "A save write is in progress (" + Path.GetFileName(profile + suffix) + "). Start SoloStone once to finish it, then try again.";
                }
                string text;
                try { text = File.ReadAllText(profile); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return "Could not read save file: " + e.Message; }
                if (Regex.IsMatch(text, @"<Pending[ />]"))
                    return "A match is currently in progress. Launch SoloStone, finish or concede the match, then try again.";
                if (text.Contains("<PackRevealPending>true", StringComparison.Ordinal))
                    return "A pack opening is currently pending. Launch SoloStone and finish opening it, then try again.";
            }
            return null;
        }

        // Game Mode workaround for save-switch relaunches (exit code 46): Steam can keep its own UI on top of the
        // relaunched window. Once the window appears in gamescope, promote its app id up to 3 times (2s apart).
        internal static IDisposable StartGamescopeRaiser(Action<string> log = null) {
            string xprop = LinuxConfig.OnPath("xprop");
            if (xprop == null) return NoopDisposable.Instance;
            var cts = new CancellationTokenSource();
            var thread = new Thread(() => RunGamescopeRaiser(xprop, cts.Token, log)) { IsBackground = true, Name = "gamescope-raiser" };
            thread.Start();
            return new CancelDisposable(cts);
        }

        static void RunGamescopeRaiser(string xprop, CancellationToken cancel, Action<string> log) {
            string display = Environment.GetEnvironmentVariable("DISPLAY");
            if (string.IsNullOrEmpty(display)) display = ":0";
            int[] ReadInts(string propName) {
                try {
                    var start = new ProcessStartInfo(xprop) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                    start.Environment["DISPLAY"] = display;
                    start.ArgumentList.Add("-root");
                    start.ArgumentList.Add(propName);
                    using (var p = Process.Start(start)) {
                        if (p == null) return null;
                        string stdout = p.StandardOutput.ReadToEnd();
                        p.StandardError.ReadToEnd();
                        if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return null; }
                        int eq = stdout.IndexOf('=');
                        if (eq < 0) return null;
                        return Regex.Matches(stdout.Substring(eq + 1), @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).ToArray();
                    }
                } catch { return null; }
            }
            void SetLayer(int[] layer) {
                try {
                    var start = new ProcessStartInfo(xprop) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                    start.Environment["DISPLAY"] = display;
                    foreach (string arg in new[] { "-root", "-f", "GAMESCOPECTRL_BASELAYER_APPID", "32c", "-set", "GAMESCOPECTRL_BASELAYER_APPID", string.Join(",", layer) })
                        start.ArgumentList.Add(arg);
                    using (var p = Process.Start(start)) { p?.WaitForExit(3000); }
                } catch { }
            }
            HashSet<int> GamePids() {
                var pids = new HashSet<int>();
                try {
                    foreach (string dir in Directory.GetDirectories("/proc")) {
                        string name = Path.GetFileName(dir);
                        if (!int.TryParse(name, out int pid)) continue;
                        try {
                            string comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim();
                            if (string.Equals(comm, "Hearthstone.exe", StringComparison.OrdinalIgnoreCase)) pids.Add(pid);
                        } catch { }
                    }
                } catch { }
                return pids;
            }
            int? app = null;
            int raised = 0;
            var clock = Stopwatch.StartNew();
            long deadlineMs = 180_000, nextRaiseMs = 0;
            while (!cancel.IsCancellationRequested && clock.ElapsedMilliseconds < deadlineMs) {
                if (cancel.WaitHandle.WaitOne(500)) break;
                int[] windows = ReadInts("GAMESCOPE_FOCUSABLE_WINDOWS");
                if (windows == null) break; // Not running under gamescope (e.g. Desktop Mode).
                var triples = new List<(int Window, int App, int Pid)>();
                for (int i = 0; i + 2 < windows.Length; i += 3) triples.Add((windows[i], windows[i + 1], windows[i + 2]));
                if (app == null) {
                    var pids = GamePids();
                    var found = triples.FirstOrDefault(t => pids.Contains(t.Pid) && t.App != 0);
                    if (found.App == 0) continue;
                    app = found.App;
                    deadlineMs = clock.ElapsedMilliseconds + 15_000;
                }
                if (!triples.Any(t => t.App == app.Value)) break;
                if (raised >= 3 || clock.ElapsedMilliseconds < nextRaiseMs) continue;
                int[] focused = ReadInts("GAMESCOPE_FOCUSED_APP");
                if (focused != null && focused.Length > 0 && focused[0] == app.Value) continue;
                int[] existing = ReadInts("GAMESCOPECTRL_BASELAYER_APPID") ?? new int[0];
                var next = new List<int> { app.Value };
                next.AddRange(existing.Where(v => v != app.Value));
                SetLayer(next.ToArray());
                raised++;
                nextRaiseMs = clock.ElapsedMilliseconds + 2_000;
                log?.Invoke("Raised relaunched window in Game Mode (" + app.Value + ").");
            }
        }

        sealed class NoopDisposable : IDisposable { internal static readonly NoopDisposable Instance = new NoopDisposable(); public void Dispose() { } }
        sealed class CancelDisposable : IDisposable {
            readonly CancellationTokenSource cts;
            internal CancelDisposable(CancellationTokenSource cts) { this.cts = cts; }
            public void Dispose() { try { cts.Cancel(); } catch { } cts.Dispose(); }
        }
    }
}
