using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;

namespace SoloStone
{
    // Full collectible-card count of the game build installed with this launcher. The number comes from the card
    // database embedded in the engine assembly shipped in this release's payload
    // (payload\BepInEx\plugins\SabberStoneCore.dll -> SabberStoneCore.Resources.Facts.<meta>.json), so a new
    // release with new cards updates the total on its own. Only cards that exist in the game's collection are
    // counted: collectible entries, without hero skins or the eleven base hero portraits.
    // The parsed total is cached per engine file (size + timestamp), so later launches are instant and any
    // game/engine update invalidates the cache automatically.
    internal static class CardCatalog
    {
        public const int Fallback = 538;                  // previous hard-coded total, used only until the real count is read
        static readonly object gate = new object();
        static int full = Fallback;
        static bool loaded;
        static bool loading;
        static bool warmed;

        static readonly string[] BaseHeroes = { "HERO_01", "HERO_02", "HERO_03", "HERO_04", "HERO_05", "HERO_06", "HERO_07", "HERO_08", "HERO_09", "HERO_10", "HERO_11" };
        const int TagCollectible = 321, TagSet = 183, HeroSkinsSet = 17;

        /// <summary>Best known total. Falls back to the legacy number until the background load completes.</summary>
        public static int FullCardCount { get { lock (gate) return full; } }
        public static bool Ready { get { lock (gate) return loaded; } }

        static string EngineDll()
        {
            string over = Environment.GetEnvironmentVariable("SOLOSTONE_ENGINE_DLL");
            if (!string.IsNullOrEmpty(over) && File.Exists(over)) return over;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "payload", "BepInEx", "plugins", "SabberStoneCore.dll"),
                Path.Combine(baseDir, "SabberStoneCore.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStone", "app", "payload", "BepInEx", "plugins", "SabberStoneCore.dll"),
            };
            foreach (var p in candidates) if (File.Exists(p)) return p;
            return null;
        }

        static string CachePath()
        {
            string state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStone", "state");
            return Path.Combine(state, "card-catalog.txt");
        }

        static string EngineStamp(FileInfo fi) { return fi.Length.ToString(CultureInfo.InvariantCulture) + " " + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture); }

        // Reads the cached total when it still matches the installed engine file; otherwise parses it synchronously.
        public static int Load()
        {
            lock (gate)
            {
                if (loaded) return full;
                if (loading) return full;
                loading = true;
            }
            int result = -1;
            try
            {
                string dll = EngineDll();
                if (dll != null)
                {
                    var fi = new FileInfo(dll);
                    string stamp = EngineStamp(fi);
                    string cache = CachePath();
                    try
                    {
                        if (File.Exists(cache))
                        {
                            string[] row = File.ReadAllText(cache).Trim().Split(' ');
                            int n;
                            if (row.Length == 3 && (row[0] + " " + row[1]) == stamp && int.TryParse(row[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0) result = n;
                        }
                    }
                    catch { }
                    if (result < 0)
                    {
                        result = CountFromEngine(dll);
                        if (result > 0)
                        {
                            try
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(cache));
                                File.WriteAllText(cache, stamp + " " + result.ToString(CultureInfo.InvariantCulture));
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                try { string log = Environment.GetEnvironmentVariable("SOLOSTONE_CARD_LOG"); if (!string.IsNullOrEmpty(log)) File.WriteAllText(log, "error: " + ex); } catch { }
                result = -1;
            }
            lock (gate)
            {
                if (result > 0) { full = result; loaded = true; }
                loading = false;
                if (!loaded) loaded = true; // one failed attempt is enough; keep the fallback instead of retrying on every refresh
                return full;
            }
        }

        // Starts the one-time load on a worker thread so the window never waits for the JSON parse.
        public static void WarmUp(Action onReady)
        {
            lock (gate) { if (warmed) return; warmed = true; }
            var t = new Thread(() => {
                try { Load(); } catch { }
                if (onReady != null) { try { onReady(); } catch { } }
            }) { IsBackground = true, Name = "SoloStone card catalog" };
            t.Start();
        }

        static int CountFromEngine(string dllPath)
        {
            var asm = Assembly.LoadFrom(dllPath);
            string res = null;
            foreach (string n in asm.GetManifestResourceNames())
            {
                if (n.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && n.IndexOf(".Facts.", StringComparison.OrdinalIgnoreCase) >= 0)
                    if (res == null || n.Length < res.Length) res = n; // shortest name = default (English) card file
            }
            if (res == null) return -1;
            string raw;
            using (var s = asm.GetManifestResourceStream(res))
            using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
                raw = r.ReadToEnd();
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };
            var doc = ser.DeserializeObject(raw) as Dictionary<string, object>;
            if (doc == null) return -1;

            var baseHeroes = new HashSet<string>(BaseHeroes, StringComparer.OrdinalIgnoreCase);
            var isCard = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Action<object> scan = cardsObj => {
                var cards = cardsObj as object[];
                if (cards == null) return;
                foreach (object o in cards)
                {
                    var c = o as Dictionary<string, object>;
                    if (c == null) continue;
                    object idObj, tagsObj;
                    var id = c.TryGetValue("id", out idObj) ? idObj as string : null;
                    if (string.IsNullOrEmpty(id) || !c.TryGetValue("tags", out tagsObj)) continue;
                    bool collectible = false; int set = 0;
                    var tags = tagsObj as object[];
                    if (tags != null)
                    {
                        foreach (object t in tags)
                        {
                            var pair = t as object[];
                            if (pair == null || pair.Length < 2) continue;
                            int tagId, tagVal;
                            try { tagId = Convert.ToInt32(pair[0], CultureInfo.InvariantCulture); tagVal = Convert.ToInt32(pair[1], CultureInfo.InvariantCulture); }
                            catch { continue; }
                            if (tagId == TagCollectible && tagVal == 1) collectible = true;
                            else if (tagId == TagSet) set = tagVal;
                        }
                    }
                    // Same removal the game engine applies to its card table.
                    if (string.Equals(id, "HERO_01c", StringComparison.OrdinalIgnoreCase)) collectible = false;
                    isCard[id] = collectible && set != HeroSkinsSet && !baseHeroes.Contains(id);
                }
            };
            object topCards;
            if (doc.TryGetValue("cards", out topCards)) scan(topCards);
            object overlayObj;
            if (doc.TryGetValue("overlay", out overlayObj))
            {
                var overlay = overlayObj as Dictionary<string, object>;
                object overlayCards;
                if (overlay != null && overlay.TryGetValue("cards", out overlayCards)) scan(overlayCards);
            }
            int total = 0;
            foreach (bool ok in isCard.Values) if (ok) total++;
            try { string log = Environment.GetEnvironmentVariable("SOLOSTONE_CARD_LOG"); if (!string.IsNullOrEmpty(log)) File.WriteAllText(log, "resource=" + res + " ids=" + isCard.Count + " total=" + total); } catch { }
            return total;
        }
    }
}