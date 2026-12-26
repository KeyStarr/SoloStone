using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SoloStone
{
    // Proton / Steam Linux Runtime configuration used on Steam Deck (and SteamOS) where system Wine is absent.
    internal sealed class ProtonSpec
    {
        internal string SteamRoot;
        internal string ProtonName;
        internal string ProtonDir;
        internal string SniperEntry;
        internal string CompatDataPath;
        internal bool DeckMode;
    }

    internal static class ProtonRuntime
    {
        internal const string SniperFolder = "SteamLinuxRuntime_sniper";
        internal const string SniperEntryName = "_v2-entry-point";
        internal const string PreferredProton = "Proton 10.0";
        static readonly Regex LibraryPathLine = new Regex("^\\s*\"path\"\\s+\"((?:\\\\.|[^\"\\\\])*)\"\\s*$", RegexOptions.Compiled);
        static readonly Regex NumericProton = new Regex("^Proton\\s+([0-9]+)\\.([0-9]+)$", RegexOptions.Compiled);

        internal static string FindSteamRoot(string home, string overrideRoot = null) {
            if (!string.IsNullOrWhiteSpace(overrideRoot)) {
                string full = Path.GetFullPath(overrideRoot).TrimEnd('/');
                if (Directory.Exists(full)) return full;
                throw new InvalidOperationException("Steam folder not found: " + full + ". Pass a valid folder with --steam <path>.");
            }
            foreach (string candidate in new[] {
                Path.Combine(home, ".local", "share", "Steam"),
                Path.Combine(home, ".steam", "steam"),
                Path.Combine(home, ".steam", "root"),
            }) {
                if (Directory.Exists(candidate)) return candidate;
            }
            throw new InvalidOperationException("Steam folder was not found in your home directory. Open Steam once (or pass --steam <path>) and try again.");
        }

        internal static string[] SteamLibraryRoots(string steamRoot) {
            var roots = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            void Add(string path) {
                if (string.IsNullOrWhiteSpace(path)) return;
                string normalized = path.Trim().TrimEnd('/');
                if (normalized.Length > 0 && seen.Add(normalized)) roots.Add(normalized);
            }
            Add(steamRoot);
            string vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf)) {
                foreach (string line in File.ReadLines(vdf)) {
                    var match = LibraryPathLine.Match(line);
                    if (!match.Success) continue;
                    string raw = match.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"");
                    Add(raw);
                }
            }
            return roots.ToArray();
        }

        internal static string FindSniper(IEnumerable<string> libraries) {
            foreach (string lib in libraries) {
                string entry = Path.Combine(lib, "steamapps", "common", SniperFolder, SniperEntryName);
                if (File.Exists(entry)) return entry;
            }
            throw new InvalidOperationException("SteamLinuxRuntime_sniper was not found in Steam. In Steam, search your Library for \"Steam Linux Runtime 3.0 (sniper)\" and install it, then try again.");
        }

        // Returns (name, dir) of the best matching Proton installation.
        internal static (string Name, string Dir) FindProton(IEnumerable<string> libraries, string preferred = null) {
            if (!string.IsNullOrWhiteSpace(preferred) && preferred.Contains('/')) {
                string trimmed = Path.GetFullPath(preferred).TrimEnd('/');
                string dir = File.Exists(trimmed) && Path.GetFileName(trimmed) == "proton" ? Path.GetDirectoryName(trimmed) : trimmed;
                if (dir != null && File.Exists(Path.Combine(dir, "proton"))) return (Path.GetFileName(dir), dir);
                throw new InvalidOperationException("Proton was not found at " + preferred + ".");
            }
            var found = new List<(string Name, string Dir)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string lib in libraries) {
                string common = Path.Combine(lib, "steamapps", "common");
                if (!Directory.Exists(common)) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(common); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { continue; }
                foreach (string dir in dirs) {
                    string name = Path.GetFileName(dir);
                    if (!name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(Path.Combine(dir, "proton"))) continue;
                    if (seen.Add(name)) found.Add((name, dir));
                }
            }
            if (!string.IsNullOrWhiteSpace(preferred)) {
                var exact = found.FirstOrDefault(p => string.Equals(p.Name, preferred.Trim(), StringComparison.OrdinalIgnoreCase));
                if (exact.Dir != null) return exact;
                throw new InvalidOperationException("Proton version \"" + preferred + "\" was not found in Steam. Installed: "
                    + (found.Count == 0 ? "none" : string.Join(", ", found.Select(p => p.Name))) + ".");
            }
            if (found.Count == 0)
                throw new InvalidOperationException("No Proton version was found in Steam. In Steam, install \"Proton 10.0\" (or \"Proton - Experimental\"), then try again.");
            return PickBestProton(found);
        }

        internal static (string Name, string Dir) PickBestProton(IReadOnlyList<(string Name, string Dir)> candidates) {
            var ten = candidates.FirstOrDefault(p => string.Equals(p.Name, PreferredProton, StringComparison.OrdinalIgnoreCase));
            if (ten.Dir != null) return ten;
            var numbered = candidates
                .Select(p => {
                    var m = NumericProton.Match(p.Name);
                    return m.Success ? (Item: p, Ok: true, Major: int.Parse(m.Groups[1].Value), Minor: int.Parse(m.Groups[2].Value))
                                     : (Item: p, Ok: false, Major: 0, Minor: 0);
                })
                .Where(x => x.Ok)
                .OrderByDescending(x => x.Major).ThenByDescending(x => x.Minor)
                .FirstOrDefault();
            if (numbered.Ok) return numbered.Item;
            foreach (string fallback in new[] { "Proton - Experimental", "Proton Hotfix" }) {
                var match = candidates.FirstOrDefault(p => string.Equals(p.Name, fallback, StringComparison.OrdinalIgnoreCase));
                if (match.Dir != null) return match;
            }
            return candidates.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).First();
        }

        internal static bool DetectSteamOS(Func<string, string> env = null, string osReleaseText = null) {
            Func<string, string> get = env ?? Environment.GetEnvironmentVariable;
            if (string.Equals(get("SOLOSTONE_STEAM_DECK"), "1", StringComparison.Ordinal)
                || string.Equals(get("SteamDeck"), "1", StringComparison.Ordinal)) return true;
            if (osReleaseText == null && File.Exists("/etc/os-release")) {
                try { osReleaseText = File.ReadAllText("/etc/os-release"); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
            }
            return osReleaseText != null && osReleaseText.Split('\n').Any(line => {
                string trimmed = line.Trim().TrimEnd('\r');
                return string.Equals(trimmed, "ID=steamos", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, "ID=\"steamos\"", StringComparison.OrdinalIgnoreCase);
            });
        }

        internal static ProtonSpec Resolve(string home, string compatData, string preferredProton = null, string steamOverride = null, bool deckMode = false) {
            string steamRoot = FindSteamRoot(home, steamOverride);
            string[] libraries = SteamLibraryRoots(steamRoot);
            string sniper = FindSniper(libraries);
            var proton = FindProton(libraries, preferredProton);
            return new ProtonSpec {
                SteamRoot = steamRoot,
                ProtonName = proton.Name,
                ProtonDir = proton.Dir,
                SniperEntry = sniper,
                CompatDataPath = Path.GetFullPath(compatData).TrimEnd('/'),
                DeckMode = deckMode,
            };
        }
    }
}
