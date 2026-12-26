using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace SoloStone
{
    // Theme palette: one place that holds every surface and accent colour a theme can change.
    internal sealed class Palette
    {
        public bool Identity;
        public Color Panel, Legal, Bar, Field, Accent, AccentHi, AccentDeep, TextBody, TextDim, Ivory, Glow, Danger, Warning;
        internal Color AccentMid => Skin.Mix(Accent, AccentHi, 0.45f);
        public static Palette Classic() => new Palette {
            Identity = true,
            Panel = Color.FromArgb(10, 16, 28), Legal = Color.FromArgb(5, 8, 15), Bar = Color.FromArgb(7, 11, 19), Field = Color.FromArgb(14, 22, 38),
            Accent = Color.FromArgb(214, 176, 106), AccentHi = Color.FromArgb(255, 232, 176), AccentDeep = Color.FromArgb(140, 100, 44),
            TextBody = Color.FromArgb(206, 215, 232), TextDim = Color.FromArgb(150, 164, 190), Ivory = Color.FromArgb(242, 236, 222),
            Glow = Color.FromArgb(120, 190, 255), Danger = Color.FromArgb(255, 143, 130), Warning = Color.FromArgb(255, 191, 104)
        };
    }

    // A theme definition. Built-in themes live in code + embedded art; user themes are folders under %LOCALAPPDATA%\SoloStone\themes\<id>.
    internal sealed class ThemeDef
    {
        public string Id = "", NameZh = "", NameEn = "", Author = "", Style = "classic";
        public string Layout = "classic";      // classic | mirror | ribbon
        public string TextEffect = "gold";     // gold | neon | chrome | flame
        public string Particles = "embers";    // embers | sakura | snow | ash | none
        public string UiFont = "", DisplayFont = "";
        public float Vignette = 0.55f;
        public bool BuiltIn;
        public string Dir = "";                // folder for user themes
        public byte[] BgData, CrestData;       // original image bytes (used for runtime + export)
        public Palette Pal = Palette.Classic();
        public string Name => Loc.IsChinese ? (string.IsNullOrEmpty(NameZh) ? NameEn : NameZh) : (string.IsNullOrEmpty(NameEn) ? NameZh : NameEn);
        public string StyleLabel => Loc.T(Style == "anime" ? "Anime" : Style == "realistic" ? "Realistic" : Style == "dark" ? "Dark fantasy" : "Grand hall");
        public string LayoutLabel => Loc.T(Layout == "mirror" ? "Mirror split" : Layout == "ribbon" ? "Data ribbon" : "Classic hall");
        public string EffectLabel => Loc.T(TextEffect == "neon" ? "Neon glow" : TextEffect == "chrome" ? "Frost chrome" : TextEffect == "flame" ? "Molten flame" : "Gilded gradient");
    }

    internal static class ThemeStore
    {
        public const int FormatVersion = 1;
        public static readonly List<ThemeDef> All = new List<ThemeDef>();
        public static ThemeDef Current = null;
        static bool ready;

        public static string RootDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStone", "themes");
        static string StateFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStone", "state", "launcher-theme.txt");
        internal static byte[] ResourceBytes(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
        }

        public static void Initialize()
        {
            if (ready) return;
            ready = true;
            BuildBuiltIns();
            LoadUserThemes();
            string saved = "";
            try { if (File.Exists(StateFile)) saved = File.ReadAllText(StateFile).Trim(); } catch { }
            var env = Environment.GetEnvironmentVariable("SOLOSTONE_THEME");
            if (!string.IsNullOrEmpty(env)) saved = env.Trim();
            ThemeDef pick = null;
            foreach (var t in All) if (string.Equals(t.Id, saved, StringComparison.OrdinalIgnoreCase)) pick = t;
            if (pick == null) pick = All[0];
            Apply(pick, persist: false);
        }

        public static void Apply(ThemeDef theme, bool persist = true)
        {
            if (theme == null) return;
            Current = theme;
            Skin.UseTheme(theme);
            if (persist)
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(StateFile)); File.WriteAllText(StateFile, theme.Id); } catch { }
            }
        }

        public static void ReloadUserThemes()
        {
            All.RemoveAll(t => !t.BuiltIn);
            LoadUserThemes();
        }

        static void Add(ThemeDef t) { All.Add(t); }

        static ThemeDef Make(string id, string zh, string en, string style, string layout, string effect, string particles, string uiFont, string displayFont, string bgRes, string crestRes, Palette pal)
        {
            var t = new ThemeDef {
                Id = id, NameZh = zh, NameEn = en, Style = style, Layout = layout, TextEffect = effect, Particles = particles,
                UiFont = uiFont ?? "", DisplayFont = displayFont ?? "", BuiltIn = true, Pal = pal,
                BgData = bgRes == null ? null : ResourceBytes(bgRes), CrestData = crestRes == null ? null : ResourceBytes(crestRes)
            };
            return t;
        }

        static Color Hex(string s) => Hex(s, Color.Black);
        static void BuildBuiltIns()
        {
            All.Clear();
            Add(Make("celestial", "圣殿晨曦", "Celestial Dawn", "classic", "classic", "gold", "embers", "", "",
                "solostone.launcher.bg.jpg", "solostone.launcher.crest.png", Palette.Classic()));

            Add(Make("starlight", "星海之约", "Starlight Vow", "anime", "mirror", "neon", "sakura", "Microsoft YaHei UI", "Segoe UI Black",
                "solostone.launcher.bg_anime.jpg", "solostone.launcher.crest_anime.png", new Palette {
                    Panel = Hex("#191230"), Legal = Hex("#0b0716"), Bar = Hex("#120c22"), Field = Hex("#261b44"),
                    Accent = Hex("#ff8fc7"), AccentHi = Hex("#ffe1f2"), AccentDeep = Hex("#8a3e78"),
                    TextBody = Hex("#efe7ff"), TextDim = Hex("#b9a8d8"), Ivory = Hex("#fff4fb"), Glow = Hex("#7fe3ff"),
                    Danger = Hex("#ff8a9c"), Warning = Hex("#ffc46e")
                }));

            Add(Make("frostfall", "凛冬要塞", "Frostfall Bastion", "realistic", "ribbon", "chrome", "snow", "", "Palatino Linotype",
                "solostone.launcher.bg_frost.jpg", "solostone.launcher.crest_frost.png", new Palette {
                    Panel = Hex("#0c1622"), Legal = Hex("#050a11"), Bar = Hex("#08101a"), Field = Hex("#142436"),
                    Accent = Hex("#9cc6ea"), AccentHi = Hex("#eef8ff"), AccentDeep = Hex("#3a6a96"),
                    TextBody = Hex("#e6eef8"), TextDim = Hex("#9db2c8"), Ivory = Hex("#f7fbff"), Glow = Hex("#bfe6ff"),
                    Danger = Hex("#ff9a8e"), Warning = Hex("#ffcf8a")
                }));

            Add(Make("embervoid", "熔渊王座", "Ember Throne", "dark", "classic", "flame", "ash", "", "Georgia",
                "solostone.launcher.bg_ember.jpg", "solostone.launcher.crest_ember.png", new Palette {
                    Panel = Hex("#1b0c0b"), Legal = Hex("#0a0404"), Bar = Hex("#130808"), Field = Hex("#2c1410"),
                    Accent = Hex("#ff8a4c"), AccentHi = Hex("#ffe0a8"), AccentDeep = Hex("#96321a"),
                    TextBody = Hex("#f5e4d8"), TextDim = Hex("#bd9f90"), Ivory = Hex("#fff3e4"), Glow = Hex("#ff5a2a"),
                    Danger = Hex("#ff8c7a"), Warning = Hex("#ffb866")
                }));

            for (int i = 0; i < All.Count; i++) if (string.IsNullOrEmpty(All[i].Author)) All[i].Author = "SoloStone";
        }

        // ---- user themes ----
        static void LoadUserThemes()
        {
            try
            {
                if (!Directory.Exists(RootDir)) return;
                foreach (var dir in Directory.GetDirectories(RootDir))
                {
                    try
                    {
                        var t = ReadFolder(dir);
                        if (t != null && !All.Exists(x => string.Equals(x.Id, t.Id, StringComparison.OrdinalIgnoreCase))) All.Add(t);
                    }
                    catch { }
                }
            }
            catch { }
        }

        static ThemeDef ReadFolder(string dir)
        {
            string jsonPath = Path.Combine(dir, "theme.json");
            if (!File.Exists(jsonPath)) return null;
            var fi = new FileInfo(jsonPath);
            if (fi.Length > 256 * 1024) return null;
            var map = SimpleJson.Parse(File.ReadAllText(jsonPath, Encoding.UTF8)) as Dictionary<string, object>;
            if (map == null) return null;
            return FromMap(map, dir, false);
        }

        static ThemeDef FromMap(Dictionary<string, object> map, string dir, bool builtIn)
        {
            var t = new ThemeDef { BuiltIn = builtIn, Dir = dir ?? "" };
            t.Id = CleanId(SimpleJson.Str(map, "id"));
            if (t.Id.Length == 0) t.Id = "user-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var name = map.ContainsKey("name") ? map["name"] : null;
            var nm = name as Dictionary<string, object>;
            if (nm != null) { t.NameZh = SimpleJson.Str(nm, "zh"); t.NameEn = SimpleJson.Str(nm, "en"); }
            else { t.NameZh = t.NameEn = SimpleJson.Str(map, "name"); }
            if (t.NameZh.Length == 0) t.NameZh = t.NameEn;
            if (t.NameEn.Length == 0) t.NameEn = t.NameZh;
            if (t.NameZh.Length == 0) t.NameZh = t.NameEn = t.Id;
            t.Author = SimpleJson.Str(map, "author");
            t.Style = OneOf(SimpleJson.Str(map, "style"), "classic", "classic", "anime", "realistic", "dark");
            t.Layout = OneOf(SimpleJson.Str(map, "layout"), "classic", "classic", "mirror", "ribbon");
            t.TextEffect = OneOf(SimpleJson.Str(map, "textEffect"), "gold", "gold", "neon", "chrome", "flame");
            t.Particles = OneOf(SimpleJson.Str(map, "particles"), "embers", "embers", "sakura", "snow", "ash", "none");
            t.UiFont = SimpleJson.Str(map, "uiFont");
            t.DisplayFont = SimpleJson.Str(map, "displayFont");
            double vig; if (SimpleJson.Num(map, "vignette", out vig)) t.Vignette = (float)Math.Max(0, Math.Min(1, vig));

            var pal = Palette.Classic();
            pal.Identity = false;
            var pm = map.ContainsKey("palette") ? map["palette"] as Dictionary<string, object> : null;
            if (pm != null)
            {
                pal.Panel = Col(SimpleJson.Str(pm, "panel"), pal.Panel);
                pal.Legal = Col(SimpleJson.Str(pm, "legal"), pal.Legal);
                pal.Bar = Col(SimpleJson.Str(pm, "bar"), pal.Bar);
                pal.Field = Col(SimpleJson.Str(pm, "field"), pal.Field);
                pal.Accent = Col(SimpleJson.Str(pm, "accent"), pal.Accent);
                pal.AccentHi = Col(SimpleJson.Str(pm, "accentHi"), Skin.Mix(pal.Accent, Color.White, 0.62f));
                pal.AccentDeep = Col(SimpleJson.Str(pm, "accentDeep"), Skin.Mix(pal.Accent, Color.Black, 0.52f));
                pal.TextBody = Col(SimpleJson.Str(pm, "text"), pal.TextBody);
                pal.TextDim = Col(SimpleJson.Str(pm, "dim"), pal.TextDim);
                pal.Ivory = Col(SimpleJson.Str(pm, "ivory"), Skin.Mix(pal.AccentHi, Color.White, 0.5f));
                pal.Glow = Col(SimpleJson.Str(pm, "glow"), pal.Glow);
                pal.Danger = Col(SimpleJson.Str(pm, "danger"), pal.Danger);
            }
            else pal = Palette.Classic();
            t.Pal = pal;

            if (!string.IsNullOrEmpty(dir))
            {
                string bg = SafeImageName(SimpleJson.Str(map, "background"), dir);
                if (bg != null) t.BgData = SafeRead(bg, 16 * 1024 * 1024);
                string cr = SafeImageName(SimpleJson.Str(map, "crest"), dir);
                if (cr != null) t.CrestData = SafeRead(cr, 6 * 1024 * 1024);
                if (t.BgData == null) t.BgData = ResourceBytes("solostone.launcher.bg.jpg");
                if (t.CrestData == null) t.CrestData = ResourceBytes("solostone.launcher.crest.png");
            }
            return t;
        }

        static string SafeImageName(string rel, string dir)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            rel = rel.Replace('\\', '/');
            if (rel.Contains("..") || rel.StartsWith("/") || rel.Contains(":")) return null;
            string ext = Path.GetExtension(rel).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".png") return null;
            string full = Path.GetFullPath(Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) return null;
            return File.Exists(full) ? full : null;
        }
        static byte[] SafeRead(string path, int max)
        {
            try { var fi = new FileInfo(path); if (fi.Length > max) return null; return File.ReadAllBytes(path); } catch { return null; }
        }

        // Imports a .sstheme / .zip package (or a folder) and returns the new theme.
        public static ThemeDef Import(string path)
        {
            Directory.CreateDirectory(RootDir);
            string tmp = Path.Combine(RootDir, ".import-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(tmp);
                if (Directory.Exists(path))
                {
                    foreach (var f in Directory.GetFiles(path)) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
                }
                else
                {
                    using (var zip = ZipFile.OpenRead(path))
                    {
                        int count = 0, total = 0;
                        foreach (var e in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Name)) continue;
                            if (++count > 24) throw new InvalidDataException("too many files");
                            string ext = Path.GetExtension(e.Name).ToLowerInvariant();
                            if (ext != ".json" && ext != ".jpg" && ext != ".jpeg" && ext != ".png") continue;
                            if (total + e.Length > 24 * 1024 * 1024) throw new InvalidDataException("package too large");
                            total += (int)e.Length;
                            string name = Path.GetFileName(e.Name);
                            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                            e.ExtractToFile(Path.Combine(tmp, name), true);
                        }
                    }
                }
                string jsonPath = Path.Combine(tmp, "theme.json");
                if (!File.Exists(jsonPath)) throw new InvalidDataException("theme.json missing");
                ThemeDef t;
                using (var reader = new StreamReader(jsonPath, Encoding.UTF8))
                {
                    var map = SimpleJson.Parse(reader.ReadToEnd()) as Dictionary<string, object>;
                    if (map == null) throw new InvalidDataException("bad theme.json");
                    t = FromMap(map, tmp, false);
                }
                string targetId = CleanId(t.Id);
                if (targetId.Length == 0) targetId = "user-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                // A built-in id cannot be replaced by an import.
                foreach (var b in All) if (b.BuiltIn && string.Equals(b.Id, targetId, StringComparison.OrdinalIgnoreCase)) targetId = targetId + "-user";
                t.Id = targetId;
                string dest = Path.Combine(RootDir, targetId);
                if (Directory.Exists(dest)) DeleteDir(dest);
                Directory.Move(tmp, dest);
                tmp = null;
                t.Dir = dest;
                // re-read images from their final home
                var back = ReadFolder(dest);
                if (back == null) throw new InvalidDataException("theme unreadable");
                back.Id = targetId;
                All.RemoveAll(x => !x.BuiltIn && string.Equals(x.Id, back.Id, StringComparison.OrdinalIgnoreCase));
                All.Add(back);
                return back;
            }
            finally
            {
                if (tmp != null) { try { DeleteDir(tmp); } catch { } }
            }
        }

        public static void Delete(ThemeDef t)
        {
            if (t == null || t.BuiltIn) return;
            try { if (Directory.Exists(t.Dir)) DeleteDir(t.Dir); } catch { }
            All.Remove(t);
        }

        static void DeleteDir(string dir) { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        // Writes an editable theme package (theme.json + images) that can be modified and imported again.
        public static void ExportTemplate(ThemeDef t, string outPath, bool builtInSource)
        {
            if (File.Exists(outPath)) File.Delete(outPath);
            using (var zip = ZipFile.Open(outPath, ZipArchiveMode.Create))
            {
                string json = ToJson(t);
                var e = zip.CreateEntry("theme.json", CompressionLevel.Optimal);
                using (var s = e.Open()) { var b = new UTF8Encoding(false).GetBytes(json); s.Write(b, 0, b.Length); }
                if (t.BgData != null)
                {
                    var be = zip.CreateEntry("bg.jpg", CompressionLevel.Optimal);
                    using (var s = be.Open()) s.Write(t.BgData, 0, t.BgData.Length);
                }
                if (t.CrestData != null)
                {
                    var ce = zip.CreateEntry("crest.png", CompressionLevel.Optimal);
                    using (var s = ce.Open()) s.Write(t.CrestData, 0, t.CrestData.Length);
                }
                var re = zip.CreateEntry("README.txt", CompressionLevel.Optimal);
                using (var s = re.Open())
                {
                    var b = new UTF8Encoding(true).GetBytes(Loc.T("How to make a theme:\r\n1. Unzip this package. Edit theme.json, bg.jpg (background, 16:10 recommended) and optionally crest.png.\r\n2. theme.json keys: name (zh/en), layout (classic | mirror | ribbon), textEffect (gold | neon | chrome | flame), particles (embers | sakura | snow | ash | none), palette colours (#rrggbb), uiFont / displayFont (any installed font name).\r\n3. Zip the files back (theme.json must sit at the root of the zip) and rename the file to .sstheme.\r\n4. In the launcher open Theme library > Import theme package and pick the .sstheme file.\r\n"));
                    s.Write(b, 0, b.Length);
                }
            }
        }

        static string ToJson(ThemeDef t)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"format\": 1,\n");
            sb.Append("  \"id\": ").Append(Q(t.Id)).Append(",\n");
            sb.Append("  \"name\": { \"zh\": ").Append(Q(t.NameZh)).Append(", \"en\": ").Append(Q(t.NameEn)).Append(" },\n");
            sb.Append("  \"author\": ").Append(Q(t.Author)).Append(",\n");
            sb.Append("  \"style\": ").Append(Q(t.Style)).Append(",\n");
            sb.Append("  \"layout\": ").Append(Q(t.Layout)).Append(",\n");
            sb.Append("  \"textEffect\": ").Append(Q(t.TextEffect)).Append(",\n");
            sb.Append("  \"particles\": ").Append(Q(t.Particles)).Append(",\n");
            sb.Append("  \"uiFont\": ").Append(Q(t.UiFont)).Append(",\n");
            sb.Append("  \"displayFont\": ").Append(Q(t.DisplayFont)).Append(",\n");
            sb.Append("  \"vignette\": ").Append(t.Vignette.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"background\": \"bg.jpg\",\n");
            sb.Append("  \"crest\": \"crest.png\",\n");
            sb.Append("  \"palette\": {\n");
            var p = t.Pal;
            sb.Append("    \"panel\": ").Append(Q(HexOf(p.Panel))).Append(",\n");
            sb.Append("    \"legal\": ").Append(Q(HexOf(p.Legal))).Append(",\n");
            sb.Append("    \"bar\": ").Append(Q(HexOf(p.Bar))).Append(",\n");
            sb.Append("    \"field\": ").Append(Q(HexOf(p.Field))).Append(",\n");
            sb.Append("    \"accent\": ").Append(Q(HexOf(p.Accent))).Append(",\n");
            sb.Append("    \"accentHi\": ").Append(Q(HexOf(p.AccentHi))).Append(",\n");
            sb.Append("    \"accentDeep\": ").Append(Q(HexOf(p.AccentDeep))).Append(",\n");
            sb.Append("    \"text\": ").Append(Q(HexOf(p.TextBody))).Append(",\n");
            sb.Append("    \"dim\": ").Append(Q(HexOf(p.TextDim))).Append(",\n");
            sb.Append("    \"ivory\": ").Append(Q(HexOf(p.Ivory))).Append(",\n");
            sb.Append("    \"glow\": ").Append(Q(HexOf(p.Glow))).Append(",\n");
            sb.Append("    \"danger\": ").Append(Q(HexOf(p.Danger))).Append("\n");
            sb.Append("  }\n}\n");
            return sb.ToString();
        }
        static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        static string HexOf(Color c) => "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2");
        static Color Col(string s, Color fallback) => Hex(s, fallback);

        public static Color Hex(string s, Color fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            s = s.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3) s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
            if (s.Length != 6) return fallback;
            int v;
            if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return fallback;
            return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
        }
        static string CleanId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            foreach (char c in s.Trim().ToLowerInvariant()) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_') sb.Append(c);
            if (sb.Length > 40) sb.Length = 40;
            return sb.ToString();
        }
        static string OneOf(string v, string fallback, params string[] allowed)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            foreach (var a in allowed) if (a == v) return v;
            return fallback;
        }
    }

    // Minimal, forgiving JSON reader for theme files.
    internal static class SimpleJson
    {
        public static object Parse(string text)
        {
            int at = 0;
            var v = Value(text ?? "", ref at, 0);
            Space(text, ref at);
            if (at != text.Length) throw new FormatException("json trailing");
            return v;
        }
        static void Space(string t, ref int at) { while (at < t.Length && char.IsWhiteSpace(t[at])) at++; }
        static object Value(string t, ref int at, int depth)
        {
            if (depth > 24) throw new FormatException("json deep");
            Space(t, ref at);
            if (at >= t.Length) throw new FormatException("json eof");
            char c = t[at];
            if (c == '{') return Map(t, ref at, depth);
            if (c == '[') return List(t, ref at, depth);
            if (c == '"') return Str(t, ref at);
            if (string.CompareOrdinal(t, at, "true", 0, 4) == 0) { at += 4; return true; }
            if (string.CompareOrdinal(t, at, "false", 0, 5) == 0) { at += 5; return false; }
            if (string.CompareOrdinal(t, at, "null", 0, 4) == 0) { at += 4; return null; }
            return Num(t, ref at);
        }
        static Dictionary<string, object> Map(string t, ref int at, int depth)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            at++; Space(t, ref at);
            if (at < t.Length && t[at] == '}') { at++; return d; }
            while (at < t.Length)
            {
                Space(t, ref at);
                if (t[at] != '"') throw new FormatException("json key");
                string k = Str(t, ref at);
                Space(t, ref at);
                if (at >= t.Length || t[at] != ':') throw new FormatException("json colon");
                at++;
                d[k] = Value(t, ref at, depth + 1);
                Space(t, ref at);
                if (at < t.Length && t[at] == ',') { at++; continue; }
                if (at < t.Length && t[at] == '}') { at++; return d; }
                throw new FormatException("json map");
            }
            throw new FormatException("json map eof");
        }
        static List<object> List(string t, ref int at, int depth)
        {
            var l = new List<object>();
            at++; Space(t, ref at);
            if (at < t.Length && t[at] == ']') { at++; return l; }
            while (at < t.Length)
            {
                l.Add(Value(t, ref at, depth + 1));
                Space(t, ref at);
                if (at < t.Length && t[at] == ',') { at++; continue; }
                if (at < t.Length && t[at] == ']') { at++; return l; }
                throw new FormatException("json list");
            }
            throw new FormatException("json list eof");
        }
        static string Str(string t, ref int at)
        {
            var sb = new StringBuilder();
            at++;
            while (at < t.Length)
            {
                char c = t[at++];
                if (c == '"') return sb.ToString();
                if (c == '\\' && at < t.Length)
                {
                    char e = t[at++];
                    if (e == 'n') sb.Append('\n'); else if (e == 'r') sb.Append('\r'); else if (e == 't') sb.Append('\t');
                    else if (e == 'u' && at + 4 <= t.Length) { int v; if (int.TryParse(t.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) sb.Append((char)v); at += 4; }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            throw new FormatException("json str");
        }
        static object Num(string t, ref int at)
        {
            int st = at;
            while (at < t.Length && ("+-0123456789.eE".IndexOf(t[at]) >= 0)) at++;
            double v;
            if (st == at || !double.TryParse(t.Substring(st, at - st), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException("json num");
            return v;
        }
        public static string Str(Dictionary<string, object> m, string key)
        {
            object v; if (m != null && m.TryGetValue(key, out v) && v is string) return (string)v;
            return "";
        }
        public static bool Num(Dictionary<string, object> m, string key, out double v)
        {
            v = 0; object o; if (m != null && m.TryGetValue(key, out o)) { if (o is double) { v = (double)o; return true; } if (o is string && double.TryParse((string)o, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return true; }
            return false;
        }
    }

    // Text effects for the big SOLOSTONE wordmark; theme.json picks one with "textEffect".
    internal static class TextFx
    {
        public static void PaintWordmark(Graphics g, GraphicsPath path, ThemeDef t)
        {
            var p = t != null ? t.Pal : Palette.Classic();
            string fx = t != null ? t.TextEffect : "gold";
            var bounds = path.GetBounds();

            // deep drop shadow for legibility over any artwork
            for (int i = 3; i >= 1; i--)
            {
                using (var shadow = (GraphicsPath)path.Clone())
                using (var m = new Matrix())
                using (var sb = new SolidBrush(Color.FromArgb(64 - i * 10, 0, 0, 0)))
                {
                    m.Translate(0, i * 1.1f);
                    shadow.Transform(m);
                    g.FillPath(sb, shadow);
                }
            }
            if (p.Identity && fx == "gold") { Gold(g, path, p, bounds, true); return; }

            if (fx == "neon")
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    float w = pass == 0 ? 11f : pass == 1 ? 6.5f : 3.4f;
                    int a = pass == 0 ? 46 : pass == 1 ? 86 : 150;
                    try
                    {
                        using (var pen = new Pen(Color.FromArgb(a, p.Accent), w) { LineJoin = LineJoin.Round })
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.DrawPath(pen, path);
                        }
                    }
                    catch { }
                }
                Gradient(g, path, bounds, new[] { Color.FromArgb(255, 255, 255), p.AccentHi, Skin.Mix(p.Accent, Color.White, 0.25f), p.AccentHi, Color.White }, 0);
                using (var pen = new Pen(Color.FromArgb(150, p.Accent), 1.2f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
            }
            else if (fx == "chrome")
            {
                try { using (var aura = new Pen(Color.FromArgb(52, p.Glow), 7f) { LineJoin = LineJoin.Round }) g.DrawPath(aura, path); } catch { }
                var blend = new ColorBlend(7);
                blend.Positions = new[] { 0f, 0.18f, 0.38f, 0.5f, 0.62f, 0.82f, 1f };
                blend.Colors = new[] { Color.White, p.AccentHi, Color.White, Skin.Mix(p.AccentDeep, Color.White, 0.25f), Color.White, p.Accent, Skin.Mix(p.AccentDeep, Color.Black, 0.15f) };
                using (var lg = new LinearGradientBrush(new RectangleF(bounds.X - 2, bounds.Y - 2, Math.Max(4, bounds.Width + 4), Math.Max(4, bounds.Height + 4)), Color.White, Color.Black, 90f))
                {
                    lg.InterpolationColors = blend;
                    g.FillPath(lg, path);
                }
                using (var pen = new Pen(Color.FromArgb(190, 22, 40, 62), 1.3f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
            }
            else if (fx == "flame")
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    float w = pass == 0 ? 12f : pass == 1 ? 7f : 3.6f;
                    int a = pass == 0 ? 40 : pass == 1 ? 78 : 140;
                    try { using (var pen = new Pen(Color.FromArgb(a, p.Glow), w) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path); } catch { }
                }
                Gradient(g, path, bounds, new[] { Color.FromArgb(255, 247, 208), p.AccentHi, p.Accent, Color.FromArgb(226, 96, 44), Color.FromArgb(170, 52, 22) }, 0);
                using (var pen = new Pen(Color.FromArgb(170, 48, 14, 6), 1.2f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
            }
            else
            {
                // accent recolour of the classic gilded gradient (used by user themes with textEffect "gold")
                for (int i = 3; i >= 1; i--)
                    using (var shadow = (GraphicsPath)path.Clone())
                    using (var m = new Matrix())
                    using (var sb = new SolidBrush(Color.FromArgb(46 - i * 8, 0, 0, 0)))
                    { m.Translate(0, i * 1.1f); shadow.Transform(m); g.FillPath(sb, shadow); }
                try { using (var aura = new Pen(Color.FromArgb(44, p.AccentHi), 7f) { LineJoin = LineJoin.Round }) g.DrawPath(aura, path); } catch { }
                Gradient(g, path, bounds, new[] { Skin.Mix(p.AccentHi, Color.White, 0.6f), p.AccentHi, Skin.Mix(p.Accent, p.AccentHi, 0.35f), p.AccentDeep, Skin.Mix(p.Accent, p.AccentDeep, 0.45f) }, 0);
                using (var pen = new Pen(Color.FromArgb(110, p.AccentDeep), 1.1f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
            }
        }

        static void Gold(Graphics g, GraphicsPath path, Palette p, RectangleF bounds, bool aura)
        {
            // exact original gilded treatment
            if (aura)
            {
                using (var shadow = (GraphicsPath)path.Clone())
                { /* shadows already painted by caller for classic */ }
                try { using (var pen = new Pen(Color.FromArgb(44, 255, 208, 120), 7f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path); } catch { }
            }
            Gradient(g, path, bounds, new[] { Color.FromArgb(255, 250, 228), Color.FromArgb(250, 222, 152), Color.FromArgb(226, 182, 102), Color.FromArgb(176, 128, 58), Color.FromArgb(216, 168, 92) }, 5);
            using (var pen = new Pen(Color.FromArgb(90, 44, 24, 4), 1.1f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
        }

        static void Gradient(Graphics g, GraphicsPath path, RectangleF bounds, Color[] cols, int fixedStops)
        {
            using (var lg = new LinearGradientBrush(new RectangleF(bounds.X - 2, bounds.Y - 2, Math.Max(4, bounds.Width + 4), Math.Max(4, bounds.Height + 4)), Color.White, Color.Black, 90f))
            {
                var blend = new ColorBlend(cols.Length);
                if (fixedStops == 5) blend.Positions = new[] { 0f, 0.30f, 0.55f, 0.80f, 1f };
                else if (cols.Length == 5) blend.Positions = new[] { 0f, 0.26f, 0.52f, 0.80f, 1f };
                else { for (int i = 0; i < cols.Length; i++) blend.Positions[i] = cols.Length <= 1 ? 0f : i / (float)(cols.Length - 1); }
                blend.Colors = cols;
                lg.InterpolationColors = blend;
                g.FillPath(lg, path);
            }
        }
    }

    // Small styled modal used to name a new save or rename an existing one.
    internal sealed class NameDialog : Form
    {
        readonly TextBox box;
        public string Value => box.Text.Trim();
        public NameDialog(string title, string initial, float dpiScale)
        {
            Text = title; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; BackColor = Skin.PanelFill; ForeColor = Skin.TextBody;
            AutoScaleMode = AutoScaleMode.None; Font = Skin.Ui(9.6f); ClientSize = new Size((int)(380 * dpiScale), (int)(128 * dpiScale));
            var lbl = new Label { Text = title, AutoSize = false, Bounds = new Rectangle((int)(18 * dpiScale), (int)(12 * dpiScale), ClientSize.Width - 36, (int)(24 * dpiScale)), ForeColor = Skin.Ivory, BackColor = Skin.PanelFill, Font = Skin.UiSemi(10f) };
            box = new TextBox { Text = initial ?? "", BorderStyle = BorderStyle.FixedSingle, BackColor = Skin.FieldFill, ForeColor = Color.FromArgb(238, 242, 252), Bounds = new Rectangle((int)(18 * dpiScale), (int)(44 * dpiScale), ClientSize.Width - 36, (int)(26 * dpiScale)) };
            var ok = new SkinButton("dlg.ok", Loc.T("OK"), SkinButtonKind.Primary) { AutoSize = false, Bounds = new Rectangle(ClientSize.Width - (int)(118 * dpiScale), (int)(86 * dpiScale), (int)(100 * dpiScale), (int)(30 * dpiScale)), U = dpiScale, BackColor = Skin.PanelFill };
            var cancel = new SkinButton("dlg.cancel", Loc.T("Cancel"), SkinButtonKind.Ghost) { AutoSize = false, Bounds = new Rectangle(ClientSize.Width - (int)(224 * dpiScale), (int)(86 * dpiScale), (int)(98 * dpiScale), (int)(30 * dpiScale)), U = dpiScale, BackColor = Skin.PanelFill };
            Controls.AddRange(new Control[] { lbl, box, ok, cancel });
            ok.Click += (s, e) => { if (Value.Length > 0) { DialogResult = DialogResult.OK; Close(); } };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Shown += (s, e) => { box.Focus(); box.SelectAll(); };
            AcceptButton = ok; CancelButton = cancel;
        }
    }
}