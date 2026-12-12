using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStoneLauncher
{
    // ─────────────────────────── 调色板 ───────────────────────────
    internal static class Pal
    {
        public static readonly Color BgTop = Color.FromArgb(10, 11, 13);
        public static readonly Color BgBottom = Color.FromArgb(24, 19, 16);
        public static readonly Color PanelFill = Color.FromArgb(216, 17, 14, 12);
        public static readonly Color PanelEdge = Color.FromArgb(47, 38, 31);
        public static readonly Color Hair = Color.FromArgb(58, 45, 34);
        public static readonly Color TextHi = Color.FromArgb(242, 234, 224);
        public static readonly Color TextBody = Color.FromArgb(200, 190, 179);
        public static readonly Color TextDim = Color.FromArgb(138, 127, 114);
        public static readonly Color Accent = Color.FromArgb(255, 159, 69);
        public static readonly Color AccentDeep = Color.FromArgb(255, 106, 31);
        public static readonly Color Gold = Color.FromArgb(255, 217, 160);
        public static readonly Color Green = Color.FromArgb(95, 224, 160);
        public static readonly Color Red = Color.FromArgb(255, 106, 94);
        public static readonly Color Field = Color.FromArgb(12, 10, 9);
        public static readonly Color Console = Color.FromArgb(11, 9, 8);
    }

    // ─────────────────────────── 绘图工具 ───────────────────────────
    internal static class Art
    {
        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
        private static readonly Dictionary<string, string> Resolved = new Dictionary<string, string>();

        public static string Family(string wanted)
        {
            if (Resolved.ContainsKey(wanted)) return Resolved[wanted];
            string[] fallback = new string[0];
            if (wanted.StartsWith("Microsoft YaHei")) fallback = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "SimHei", "Segoe UI" };
            else if (wanted.StartsWith("Consolas")) fallback = new[] { "Consolas", "Cascadia Mono", "Courier New" };
            else fallback = new[] { wanted, "Segoe UI" };

            string chosen = "Segoe UI";
            try
            {
                using (InstalledFontCollection col = new InstalledFontCollection())
                {
                    var names = new HashSet<string>(col.Families.Select(f => f.Name));
                    foreach (string f in fallback)
                        if (names.Contains(f)) { chosen = f; break; }
                }
            }
            catch (Exception) { }
            Resolved[wanted] = chosen;
            return chosen;
        }

        public static Font F(string family, float px, FontStyle style)
        {
            string key = family + "|" + px + "|" + style;
            Font cached = Fonts.ContainsKey(key) ? Fonts[key] : null;
            if (cached != null) return cached;
            Font f;
            try { f = new Font(Family(family), px, style, GraphicsUnit.Pixel); }
            catch (Exception) { f = new Font(FontFamily.GenericSansSerif, px, style, GraphicsUnit.Pixel); }
            Fonts[key] = f;
            return f;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 1f) { p.AddRectangle(r); p.CloseFigure(); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (GraphicsPath p = Round(r, rad))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static void FillRoundGrad(Graphics g, RectangleF r, float rad, Color top, Color bottom, float angle)
        {
            using (GraphicsPath p = Round(r, rad))
            {
                g.SetClip(p);
                using (LinearGradientBrush b = new LinearGradientBrush(r, top, bottom, angle))
                    g.FillRectangle(b, r);
                g.ResetClip();
            }
        }

        public static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            using (GraphicsPath p = Round(r, rad))
            using (Pen pen = new Pen(c, w))
            {
                pen.Alignment = PenAlignment.Inset;
                g.DrawPath(pen, p);
            }
        }

        public static void Glow(Graphics g, float cx, float cy, float radius, Color c)
        {
            if (radius <= 0 || c.A <= 0) return;
            RectangleF r = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(r);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = c;
                    b.SurroundColors = new[] { Color.FromArgb(0, c) };
                    g.FillPath(b, p);
                }
            }
        }

        public static void T(Graphics g, string text, Font f, Color c, float x, float y, float w, float h,
                             StringAlignment align)
        {
            text = Lang.T(text);
            var sf = new StringFormat
            {
                Alignment = align,
                LineAlignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(text, f, b, new RectangleF(x, y, w, h), sf);
        }

        public static void TV(Graphics g, string text, Font f, Color c, float x, float y, float w, float h,
                              StringAlignment align, StringAlignment vAlign)
        {
            text = Lang.T(text);
            var sf = new StringFormat
            {
                Alignment = align,
                LineAlignment = vAlign,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(text, f, b, new RectangleF(x, y, w, h), sf);
        }

        public static void Wrap(Graphics g, string text, Font f, Color c, RectangleF r)
        {
            text = Lang.T(text);
            var sf = new StringFormat
            {
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisWord
            };
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(text, f, b, r, sf);
        }

        public static void Spaced(Graphics g, string text, Font f, Color c, float x, float y, float tracking)
        {
            text = Lang.T(text);
            float pen = x;
            using (SolidBrush b = new SolidBrush(c))
            {
                foreach (char ch in text)
                {
                    string s = ch.ToString();
                    SizeF sz = g.MeasureString(s, f);
                    g.DrawString(s, f, b, pen, y);
                    pen += sz.Width - 1.6f + tracking;
                }
            }
        }

        public static void Dot(Graphics g, float cx, float cy, float r, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        }

        // ── 图标 ──
        public enum Ico { None, Install, Check, Rollback, Play, Stop }

        public static void Icon(Graphics g, Ico kind, RectangleF box, Color c, float stroke)
        {
            if (kind == Ico.None) return;
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            float s = Math.Min(box.Width, box.Height);
            using (Pen pen = new Pen(c, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                switch (kind)
                {
                    case Ico.Install:
                        {
                            float w = s * 0.62f;
                            // 托盘
                            g.DrawLine(pen, cx - w / 2, cy + s * 0.22f, cx + w / 2, cy + s * 0.22f);
                            g.DrawLine(pen, cx - w / 2, cy + s * 0.22f, cx - w / 2, cy + s * 0.05f);
                            g.DrawLine(pen, cx + w / 2, cy + s * 0.22f, cx + w / 2, cy + s * 0.05f);
                            // 箭头
                            g.DrawLine(pen, cx, cy - s * 0.34f, cx, cy + s * 0.10f);
                            g.DrawLine(pen, cx - s * 0.15f, cy - s * 0.07f, cx, cy + s * 0.10f);
                            g.DrawLine(pen, cx + s * 0.15f, cy - s * 0.07f, cx, cy + s * 0.10f);
                            break;
                        }
                    case Ico.Check:
                        {
                            using (GraphicsPath p = new GraphicsPath())
                            {
                                p.AddArc(cx - s * 0.34f, cy - s * 0.34f, s * 0.68f, s * 0.68f, -110, 220);
                                g.DrawPath(pen, p);
                            }
                            g.DrawLine(pen, cx - s * 0.16f, cy, cx - s * 0.03f, cy + s * 0.13f);
                            g.DrawLine(pen, cx - s * 0.03f, cy + s * 0.13f, cx + s * 0.20f, cy - s * 0.14f);
                            break;
                        }
                    case Ico.Rollback:
                        {
                            using (GraphicsPath p = new GraphicsPath())
                            {
                                p.AddArc(cx - s * 0.32f, cy - s * 0.30f, s * 0.64f, s * 0.64f, 20, 290);
                                g.DrawPath(pen, p);
                            }
                            g.DrawLine(pen, cx - s * 0.40f, cy - s * 0.18f, cx - s * 0.26f, cy - s * 0.30f);
                            g.DrawLine(pen, cx - s * 0.26f, cy - s * 0.30f, cx - s * 0.30f, cy - s * 0.05f);
                            break;
                        }
                    case Ico.Play:
                        {
                            using (GraphicsPath p = new GraphicsPath())
                            {
                                p.AddPolygon(new[]
                                {
                                    new PointF(cx - s * 0.26f, cy - s * 0.34f),
                                    new PointF(cx + s * 0.36f, cy),
                                    new PointF(cx - s * 0.26f, cy + s * 0.34f)
                                });
                                using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
                            }
                            break;
                        }
                    case Ico.Stop:
                        {
                            using (GraphicsPath p = Round(new RectangleF(cx - s * 0.24f, cy - s * 0.24f, s * 0.48f, s * 0.48f), 2f))
                            using (SolidBrush b = new SolidBrush(c))
                                g.FillPath(b, p);
                            break;
                        }
                }
            }
        }
    }

    // ─────────────────────────── 按钮区域 ───────────────────────────
    internal sealed class BtnZone
    {
        public string Id;
        public string Kind;          // primary | ghost | ghostSm | launch | tiny | chromeMin | chromeClose
        public string Text = "";
        public string Sub = "";
        public Art.Ico Icon = Art.Ico.None;
        public bool Enabled = true;
        public float Hover;
        public bool Pressed;
        public RectangleF R;
        public bool Hot;             // 运行时按钮改为“停止”
    }

    // ─────────────────────────── 环境状态 ───────────────────────────
    internal sealed class EnvState
    {
        public string Root;
        public bool Valid;
        public string Error = "未选择游戏目录";
        public int Total, Ok, Differ, Missing, Backups;
        public bool ExeOk, DataOk, InjectOk, EngineOk, PluginOk, ConfigOk;
        public string ConfigNote = "";
        public bool PortInUse;
        public string ReceiptVersion;
    }

    // ─────────────────────────── 主窗口 ───────────────────────────
    public sealed class LauncherForm : Form
    {
        private const int LW = 1080, LH = 700;
        private const int TitleH = 56;

        private readonly ServerPackage _pkg;
        private float S = 1f;
        private Bitmap _bgBmp, _uiBmp, _frame;

        private readonly List<BtnZone> _zones = new List<BtnZone>();
        private string _hoverId, _pressId;

        private TextBox _path;
        private RichTextBox _rtb;
        private Timer _timer;
        private long _startTicks;
        private float _clock;
        private float _fade = 0.0f;

        private EnvState _env = new EnvState();
        private bool _busy;
        private int _progress = 0;
        private string _progressMsg = "等待操作";
        private bool _progressBusy;

        private bool _running;
        private int _pid;
        private Process _gameProc;
        private DateTime _launchAt = DateTime.MinValue;
        private bool _portUp;
        private bool _refreshBusy;
        private bool _probeSuspended;
        private DateTime _probeResumeAt = DateTime.MinValue;
        private DateTime _launchGuardUntil = DateTime.MinValue;
        private string[] _preFilesAtLaunch = new string[0];

        private long _logPos;
        private long _pollTick;

        private Dust[] _dust = new Dust[0];

        private sealed class Dust { public float X, Y, R, Vx, Vy, A; }

        // ───────── 构造 ─────────
        public LauncherForm()
        {
            _pkg = ServerPackage.Load();

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            Text = "SoloStone Mod 控制台";
            BackColor = Pal.BgTop;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                float dpi = Math.Max(1f, g.DpiX / 96f);
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                float fitW = (wa.Width - 32) / (float)LW;
                float fitH = (wa.Height - 32) / (float)LH;
                S = Math.Min(dpi, Math.Min(fitW, fitH));
                S = Math.Max(0.75f, S);
            }

            ClientSize = new Size((int)(LW * S), (int)(LH * S));
            Opacity = 0.0;

            BuildZones();
            BuildChildren();
            BuildDust();
            ApplyRegion();

            _startTicks = Environment.TickCount;

            _timer = new Timer { Interval = 33 };
            _timer.Tick += (s, e) => OnTick();
            _timer.Start();

            IntroLog();
            DetectInitialRoot();
            RefreshAsync(true);
        }

        // ───────── 区域 ─────────
        private BtnZone AddZone(string id, string kind, RectangleF r, string text)
        {
            var z = new BtnZone { Id = id, Kind = kind, Text = text, R = r };
            _zones.Add(z);
            return z;
        }

        private void BuildZones()
        {
            AddZone("install", "primary", new RectangleF(372, 180, 250, 42), "安装 / 修复插件").Icon = Art.Ico.Install;
            var v = AddZone("verify", "ghost", new RectangleF(634, 180, 190, 42), "校验完整性");
            v.Icon = Art.Ico.Check;
            var r = AddZone("restore", "ghost", new RectangleF(836, 180, 208, 42), "回滚备份");
            r.Icon = Art.Ico.Rollback;
            var l = AddZone("launch", "launch", new RectangleF(372, 238, 672, 68), "启动游戏");
            l.Icon = Art.Ico.Play;
            l.Sub = "F5 · 插件随游戏进程启动";

            var cl = AddZone("clear", "tiny", new RectangleF(948, 364, 76, 26), "清空日志");
            var ar = AddZone("archive", "tiny", new RectangleF(700, 364, 88, 26), "存档备份");
            var dg = AddZone("diag", "tiny", new RectangleF(796, 364, 78, 26), "诊断包");

            var b = AddZone("browse", "ghostSm", new RectangleF(800, 118, 106, 34), "浏览…");
            b.Text = "浏览…";
            var d = AddZone("detect", "ghostSm", new RectangleF(916, 118, 108, 34), "自动检测");

            var mi = AddZone("min", "chromeMin", new RectangleF(982, 14, 30, 30), "");
            var cx = AddZone("close", "chromeClose", new RectangleF(1020, 14, 30, 30), "");

            var eula = AddZone("eula", "link", new RectangleF(36, 646, 220, 18), "开源协议 · 已签署");
            eula.Enabled = true;
        }

        private Rectangle Rc(float x, float y, float w, float h)
        {
            return new Rectangle((int)(x * S), (int)(y * S), (int)(w * S), (int)(h * S));
        }

        private void BuildChildren()
        {
            _path = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Pal.Field,
                ForeColor = Pal.TextHi,
                Font = new Font("Microsoft YaHei UI", 13f * S, FontStyle.Regular, GraphicsUnit.Pixel),
                AutoSize = false
            };
            _path.Bounds = Rc(404, 123, 372, 22);
            _path.TextChanged += (s, e) => { };
            _path.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    ApplyRootFromBox();
                }
            };
            _path.Leave += (s, e) => { ApplyRootFromBox(); Invalidate(); };
            _path.Enter += (s, e) => Invalidate();
            Controls.Add(_path);

            var logHost = new Panel { BackColor = Pal.Console, Bounds = Rc(392, 396, 640, 254) };
            Controls.Add(logHost);

            _rtb = new RichTextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Pal.Console,
                ForeColor = Pal.TextBody,
                Font = new Font("Consolas", 12.5f * S, FontStyle.Regular, GraphicsUnit.Pixel),
                ReadOnly = true,
                DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                WordWrap = true,
                TabStop = false,
                Bounds = new Rectangle(0, 0, (int)((640 + 26) * S), (int)(254 * S))
            };
            logHost.Controls.Add(_rtb);
        }

        private void BuildDust()
        {
            var rnd = new Random(20261117);
            _dust = new Dust[30];
            for (int i = 0; i < _dust.Length; i++)
            {
                _dust[i] = new Dust
                {
                    X = rnd.Next(0, LW),
                    Y = rnd.Next(0, LH),
                    R = 0.6f + rnd.Next(0, 14) / 10f,
                    Vx = (rnd.Next(0, 100) - 50) / 900f,
                    Vy = -(0.15f + rnd.Next(0, 60) / 200f),
                    A = 12 + rnd.Next(0, 24)
                };
            }
        }

        private void ApplyRegion()
        {
            int r = (int)(14 * S);
            using (GraphicsPath p = Art.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), r / S))
            {
                using (Region reg = new Region(p))
                    Region = reg.Clone();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRegion();
            BuildLayers();
        }

        // ───────── 状态 ─────────
        private string ExeDir()
        {
            try { return Path.GetDirectoryName(Application.ExecutablePath); }
            catch (Exception) { return Environment.CurrentDirectory; }
        }

        private void DetectInitialRoot()
        {
            string saved = ReadSetting("root");
            if (saved != null)
            {
                string err;
                string ok = Installer.NormalizeRoot(saved, out err);
                if (ok != null) { _root = ok; _path.Text = ok; return; }
            }
            string guess = FindGame(ExeDir());
            if (guess != null) { _root = guess; _path.Text = guess; }
        }

        private string _root;

        private string FindGame(string startDir)
        {
            var probes = new List<string>();
            if (startDir != null) { probes.Add(startDir); probes.Add(Path.GetDirectoryName(startDir.TrimEnd('\\'))); }
            probes.Add(Environment.CurrentDirectory);
            foreach (string p in probes)
            {
                if (p == null) continue;
                string err;
                if (Installer.NormalizeRoot(p, out err) != null) return Path.GetFullPath(p).TrimEnd('\\');
            }
            // 各固定磁盘根目录下一层
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                string r = d.RootDirectory.FullName;
                string err;
                if (Installer.NormalizeRoot(r, out err) != null) return r.TrimEnd('\\');
                try
                {
                    string[] subs = Directory.GetDirectories(r);
                    if (subs.Length > 400) continue;
                    foreach (string sub in subs)
                    {
                        if (Installer.NormalizeRoot(sub, out err) != null) return sub;
                    }
                }
                catch (Exception) { }
            }
            return null;
        }

        private void ApplyRootFromBox()
        {
            string text = _path.Text.Trim();
            if (text == _root) return;
            _root = text;
            SaveSetting("root", text);
            RefreshAsync(false);
        }

        // ───────── 环境探测 ─────────
        private EnvState Probe(string root)
        {
            var e = new EnvState { Total = _pkg.Entries.Length, Root = root };
            string err;
            string full = Installer.NormalizeRoot(root, out err);
            e.Error = err;
            if (full == null) return e;
            e.Valid = true;
            e.Root = full;

            PlanItem[] plan = Installer.BuildPlan(full, _pkg);
            foreach (PlanItem it in plan)
            {
                if (it.Match) e.Ok++;
                else if (it.Exists) e.Differ++;
                else e.Missing++;
            }

            Func<string, bool> ok = rel =>
            {
                foreach (PlanItem it in plan)
                    if (string.Equals(it.Entry.Rel, rel, StringComparison.OrdinalIgnoreCase)) return it.Match;
                return false;
            };

            e.ExeOk = File.Exists(Path.Combine(full, "Hearthstone.exe"));
            e.DataOk = Directory.Exists(Path.Combine(full, "Hearthstone_Data"));
            e.InjectOk = ok("winhttp.dll") && ok("doorstop_config.ini");
            e.EngineOk = ok("BepInEx/plugins/SabberStoneCore.dll");
            e.PluginOk = ok("BepInEx/plugins/SoloStone.Plugin.dll");

            try
            {
                string cfg = Path.Combine(full, "client.config");
                if (File.Exists(cfg))
                {
                    string txt = File.ReadAllText(cfg);
                    bool host = txt.Contains("127.0.0.1");
                    bool port = txt.Contains("Port = " + _pkg.Port);
                    e.ConfigOk = host && port;
                    e.ConfigNote = e.ConfigOk ? "已指向 127.0.0.1:" + _pkg.Port : "未指向本地 Aurora";
                }
                else { e.ConfigOk = false; e.ConfigNote = "client.config 缺失"; }
            }
            catch (Exception) { e.ConfigOk = false; e.ConfigNote = "client.config 读取失败"; }

            e.Backups = Installer.ListBackups(full).Count;
            e.ReceiptVersion = Installer.ReadReceiptVersion(full);
            e.PortInUse = Installer.IsPortListening(_pkg.Port);
            return e;
        }

        private void RefreshAsync(bool initial)
        {
            if (_refreshBusy || _probeSuspended) return;
            _refreshBusy = true;
            string root = _root;
            Task.Run(() =>
            {
                EnvState st = Probe(root);
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _refreshBusy = false;
                        ApplyEnv(st, initial);
                    }));
                }
                catch (Exception) { _refreshBusy = false; }
            });
        }

        private void ApplyEnv(EnvState st, bool initial)
        {
            _env = st;
            UpdateZoneState();
            BuildLayers();
            Invalidate();

            if (initial)
            {
                if (st.Valid)
                {
                    Log(LogKind.Info, "环境检测：目录 " + st.Root);
                    Log(LogKind.Info, "插件文件 " + st.Ok + "/" + st.Total + " 校验通过" +
                                      (st.Missing > 0 ? "，缺失 " + st.Missing : "") +
                                      (st.Differ > 0 ? "，不一致 " + st.Differ : ""));
                }
                else Log(LogKind.Warn, "未定位到游戏目录：" + st.Error);
            }
        }

        private void UpdateZoneState()
        {
            BtnZone add = Z("install");
            BtnZone ver = Z("verify");
            BtnZone res = Z("restore");
            BtnZone lau = Z("launch");
            BtnZone bro = Z("browse");
            BtnZone det = Z("detect");

            bool idle = !_busy;
            add.Enabled = idle && _env.Valid && !_running;
            ver.Enabled = idle && _env.Valid;
            res.Enabled = idle && _env.Valid && !_running && _env.Backups > 0;
            lau.Enabled = idle && (_env.Valid || _running);
            bro.Enabled = idle;
            det.Enabled = idle;

            if (_running)
            {
                lau.Text = "停止插件";
                lau.Icon = Art.Ico.Stop;
                lau.Hot = true;
                lau.Sub = "PID " + _pid + " · 已运行 " + Elapsed() +
                          (_portUp ? " · Aurora 已就绪" : " · 等待引擎");
            }
            else
            {
                lau.Text = "启动游戏";
                lau.Icon = Art.Ico.Play;
                lau.Hot = false;
                lau.Sub = "F5 · 插件随游戏进程启动";
            }
        }

        private BtnZone Z(string id)
        {
            foreach (BtnZone z in _zones) if (z.Id == id) return z;
            return new BtnZone();
        }

        private string Elapsed()
        {
            if (_launchAt == DateTime.MinValue) return "00:00";
            TimeSpan ts = DateTime.Now - _launchAt;
            return string.Format("{0:00}:{1:00}:{2:00}", ts.TotalHours, ts.Minutes, ts.Seconds);
        }

        // ───────── 日志 ─────────
        private void IntroLog()
        {
            Log(LogKind.Good, "SoloStone Mod 控制台已就绪");
            Log(LogKind.Info, "内置插件包：" + Lang.T(_pkg.Name) + " · " + _pkg.Version);
            Log(LogKind.Info, _pkg.Entries.Length + " 个文件 / " + Installer.FormatSize(_pkg.TotalBytes) +
                              " · 目标游戏 " + _pkg.GameVersion);
            Log(LogKind.Info, "安装仅覆盖插件文件，saves 与游戏本体不受影响");
            Log(Seal.LastStatus.StartsWith("完整") ? LogKind.Good : LogKind.Warn,
                "完整性自校验：" + Seal.LastStatus);
            string at = LicenseGate.AcceptanceTime();
            Log(LogKind.Info, "开源禁售协议已签署" + (at.Length > 0 ? "（" + at + "）" : "") +
                              " · 严禁倒卖 / 付费分发");
            if (Installer.IsLowIntegrity())
            {
                Log(LogKind.Warn, "警告：启动器正以“低完整性”运行（客户端目录带 Low 标签）。");
                Log(LogKind.Warn, "  这会让游戏内 BepInEx 无法写入配置，从而退化成原版游戏。");
                Log(LogKind.Warn, "  请点“安装 / 修复插件”校正目录权限，然后重启本程序。");
            }
        }

        private void Log(LogKind kind, string msg)
        {
            if (_rtb == null) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(() => Log(kind, msg))); } catch (Exception) { }
                return;
            }
            msg = Lang.T(msg);

            Color c = Pal.TextBody;
            switch (kind)
            {
                case LogKind.Action: c = Pal.Accent; break;
                case LogKind.Good: c = Pal.Green; break;
                case LogKind.Warn: c = Color.FromArgb(255, 183, 77); break;
                case LogKind.Error: c = Pal.Red; break;
            }

            if (_rtb.TextLength > 60000)
            {
                _rtb.Select(0, 20000);
                _rtb.SelectedText = "";
            }

            _rtb.SelectionStart = _rtb.TextLength;
            _rtb.SelectionLength = 0;
            _rtb.SelectionColor = Color.FromArgb(110, 100, 90);
            _rtb.AppendText(DateTime.Now.ToString("HH:mm:ss") + "   ");
            _rtb.SelectionColor = c;
            _rtb.AppendText(msg + "\r\n");
            _rtb.SelectionStart = _rtb.TextLength;
            _rtb.ScrollToCaret();
        }

        // ───────── 定时器 ─────────
        private void OnTick()
        {
            _clock = (Environment.TickCount - _startTicks) / 1000f;

            if (_fade < 1f)
            {
                _fade += 0.06f;
                if (_fade > 1f) _fade = 1f;
                Opacity = _fade;
            }

            foreach (BtnZone z in _zones)
            {
                float target = (z.Id == _hoverId && z.Enabled) ? 1f : 0f;
                z.Hover += (target - z.Hover) * 0.22f;
                if (z.Hover < 0.01f) z.Hover = 0f;
            }

            if (_running && _gameProc != null && _gameProc.HasExited)
            {
                Log(LogKind.Warn, "游戏进程已退出（PID " + _pid + "）");
                _running = false;
                _gameProc = null;
                _portUp = false;
                _pid = 0;
                UpdateZoneState();
                BuildLayers();
            }
            else if (!_running)
            {
                int pid;
                if (Installer.IsGameRunning(out pid))
                {
                    _running = true;
                    _pid = pid;
                    _launchAt = DateTime.Now;
                    _portUp = Installer.CanConnect(_pkg.Port, 300);
                    try { _gameProc = Process.GetProcessById(pid); } catch (Exception) { }
                    _logPos = GameLogLength();
                    Log(LogKind.Action, "检测到已在运行的游戏进程 PID " + pid + " · 接管监听");
                    UpdateZoneState();
                    BuildLayers();
                }
            }

            _pollTick++;
            if (_running && _pollTick % 15 == 0)
            {
                bool up = _portUp || Installer.CanConnect(_pkg.Port, 250);
                if (up != _portUp)
                {
                    _portUp = up;
                    if (up) Log(LogKind.Good, "Aurora 本地引擎已监听 127.0.0.1:" + _pkg.Port + " · 插件就绪");
                    UpdateZoneState();
                    BuildLayers();
                }
                TailGameLog();
            }

            if (_pollTick % 15 == 0 && _env.Valid)
            {
                if (_probeSuspended && DateTime.Now > _probeResumeAt) _probeSuspended = false;
                if (_launchGuardUntil > DateTime.MinValue) CheckPreloaderCrash(_env.Root);
            }

            if (!_running && !_busy && _pollTick % 90 == 0)
            {
                // 低频刷新（例如用户手动改了文件）
                RefreshAsync(false);
            }

            Invalidate();
        }

        private void TailGameLog()
        {
            if (!_env.Valid) return;
            string p = Path.Combine(_env.Root, "BepInEx", "LogOutput.log");
            if (!File.Exists(p)) return;
            try
            {
                using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    if (_logPos <= 0 || _logPos > len) _logPos = Math.Max(0, len - 4096);
                    if (len <= _logPos) return;
                    fs.Seek(_logPos, SeekOrigin.Begin);
                    byte[] buf = new byte[(int)Math.Min(len - _logPos, 20000)];
                    int read = fs.Read(buf, 0, buf.Length);
                    _logPos += read;
                    string txt = Encoding.UTF8.GetString(buf);
                    string[] lines = txt.Split('\n');
                    int shown = 0;
                    foreach (string raw in lines)
                    {
                        string line = raw.Trim();
                        if (line.Length < 6) continue;
                        string low = line.ToLowerInvariant();
                        if (!(low.Contains("solostone") || low.Contains("sabber") || low.Contains("aurora") ||
                              low.Contains("exception") || low.Contains("error") || low.Contains("loading plugin")))
                            continue;
                        Log(low.Contains("exception") || low.Contains("error") ? LogKind.Error : LogKind.Info,
                            "BepInEx │ " + line);
                        if (++shown > 40) break;
                    }
                }
            }
            catch (Exception) { }
        }

        private long GameLogLength()
        {
            try
            {
                string p = Path.Combine(_env.Root, "BepInEx", "LogOutput.log");
                if (File.Exists(p)) return new FileInfo(p).Length;
            }
            catch (Exception) { }
            return 0;
        }

        // ───────── 动作 ─────────
        private void ActInstall()
        {
            if (_busy) return;
            string root = _root;
            string err;
            string full = Installer.NormalizeRoot(root, out err);
            if (full == null)
            {
                Log(LogKind.Error, "无法安装：" + err);
                MessageBox.Show(this, Lang.T(err) + "\r\n\r\n" + Lang.T("请选择包含 Hearthstone.exe 的客户端根目录。"),
                    Lang.T("无法安装插件"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_running)
            {
                Log(LogKind.Warn, "游戏正在运行，请先停止插件再安装。");
                return;
            }

            _busy = true;
            _progress = 0;
            _progressBusy = true;
            _progressMsg = "正在校验并写入插件文件…";
            UpdateZoneState();
            BuildLayers();
            Invalidate();
            Log(LogKind.Action, "开始安装 / 修复插件 → " + full);

            Task.Run(() =>
            {
                InstallReport rep;
                try
                {
                    rep = Installer.Install(full, _pkg,
                        (kind, msg) => Log(kind, msg),
                        pct =>
                        {
                            try
                            {
                                BeginInvoke(new Action(() => { _progress = pct; Invalidate(); }));
                            }
                            catch (Exception) { }
                        });
                    BeginInvoke(new Action(() =>
                    {
                        _busy = false;
                        _progressBusy = false;
                        _progress = 100;
                        _progressMsg = rep.Ok ? "安装完成 · 插件就绪" : "安装失败";
                        Log(rep.Ok ? LogKind.Good : LogKind.Error,
                            rep.Ok ? "插件已部署完成，可以启动游戏。" : "安装未完成。");
                        if (rep.Ok)
                        {
                            Installer.RepairIntegrity(full);
                            Log(LogKind.Info, "已校正客户端目录权限与完整性标签（避免 BepInEx 注入失败）");
                        }
                        SaveSetting("root", full);
                        _root = full;
                        UpdateZoneState();
                        RefreshAsync(false);
                        Invalidate();
                    }));
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            _busy = false;
                            _progressBusy = false;
                            _progressMsg = "安装失败 · 已回滚";
                            Log(LogKind.Error, ex.Message);
                            UpdateZoneState();
                            RefreshAsync(false);
                            Invalidate();
                        }));
                    }
                    catch (Exception) { }
                }
            });
        }

        private void ActVerify()
        {
            if (_busy || !_env.Valid) return;
            string root = _env.Root;
            _busy = true;
            _progressBusy = true;
            _progressMsg = "正在逐文件校验 SHA-256…";
            UpdateZoneState();
            Log(LogKind.Action, "开始校验插件完整性…");
            Task.Run(() =>
            {
                int ok, diff, miss;
                List<string> problems;
                Installer.Verify(root, _pkg, out ok, out diff, out miss, out problems);
                BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    _progressBusy = false;
                    _progressMsg = diff == 0 && miss == 0 ? "校验通过" : "存在异常文件";
                    Log(diff == 0 && miss == 0 ? LogKind.Good : LogKind.Warn,
                        "校验结果：正常 " + ok + " · 不一致 " + diff + " · 缺失 " + miss);
                    for (int i = 0; i < Math.Min(problems.Count, 8); i++) Log(LogKind.Warn, "  " + problems[i]);
                    if (problems.Count > 8) Log(LogKind.Warn, "  … 其余 " + (problems.Count - 8) + " 项略");
                    UpdateZoneState();
                    RefreshAsync(false);
                    Invalidate();
                }));
            });
        }

        private void ActRestore()
        {
            if (_busy || !_env.Valid) return;
            List<BackupInfo> list = Installer.ListBackups(_env.Root);
            if (list.Count == 0) { Log(LogKind.Warn, "没有可用的备份。"); return; }

            using (var dlg = new BackupDialog(list, _pkg, S))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                BackupInfo sel = dlg.Selected;
                if (sel == null) return;
                _busy = true;
                _progressBusy = true;
                _progressMsg = "正在回滚至 " + sel.Id;
                UpdateZoneState();
                Log(LogKind.Action, "开始回滚：" + sel.Id + "（" + sel.Created + "）");
                Task.Run(() =>
                {
                    try
                    {
                        Installer.Restore(_env.Root, sel.Dir, (k, m) => Log(k, m));
                        BeginInvoke(new Action(() =>
                        {
                            _busy = false;
                            _progressBusy = false;
                            _progressMsg = "回滚完成";
                            UpdateZoneState();
                            RefreshAsync(false);
                            Invalidate();
                        }));
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            _busy = false;
                            _progressBusy = false;
                            _progressMsg = "回滚失败";
                            Log(LogKind.Error, ex.Message);
                            UpdateZoneState();
                            Invalidate();
                        }));
                    }
                });
            }
        }

        private void ActArchive()
        {
            if (!_env.Valid)
            {
                Log(LogKind.Warn, "请先选择客户端目录，再使用存档备份。");
                return;
            }
            using (var dlg = new ArchiveDialog(_env.Root, S, (k, m) => Log(k, m)))
                dlg.ShowDialog(this);
        }

        private void ActDiag()
        {
            if (_busy || !_env.Valid) return;
            string root = _env.Root;
            _busy = true;
            _progressBusy = true;
            _progressMsg = "正在收集环境信息与日志…";
            UpdateZoneState();
            Log(LogKind.Action, "开始导出诊断包…");

            Task.Run(() =>
            {
                string path = null;
                Exception err = null;
                try { path = Diagnostics.Export(root, _pkg, _rtb.Text); }
                catch (Exception ex) { err = ex; }

                BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    _progressBusy = false;
                    _progressMsg = err == null ? "诊断包已导出" : "诊断包导出失败";
                    UpdateZoneState();
                    Invalidate();
                    if (err != null)
                    {
                        Log(LogKind.Error, "诊断包导出失败：" + err.Message);
                        return;
                    }
                    FileInfo fi = new FileInfo(path);
                    Log(LogKind.Good, "诊断包已生成：" + path + "（" + Installer.FormatSize(fi.Length) + "）");
                    if (MessageBox.Show(this, Lang.T("诊断包已生成：") + "\r\n" + path + "\r\n\r\n" + Lang.T("现在打开所在文件夹吗？"),
                            Lang.T("诊断包"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    {
                        try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch (Exception) { }
                    }
                }));
            });
        }

        private void ToggleLaunch()
        {
            if (_busy) return;
            if (_running) { StopGame(); return; }

            string err;
            string full = Installer.NormalizeRoot(_root, out err);
            if (full == null) { Log(LogKind.Error, "无法启动：" + err); return; }
            if (_env.Ok != _env.Total)
            {
                Log(LogKind.Warn, "插件文件不完整（缺失 " + _env.Missing + " · 不一致 " + _env.Differ +
                                  "），请先点“安装 / 修复插件”。");
                return;
            }

            try
            {
                // 每次启动游戏前都要过一遍“付费即被骗”提示（可取消启动）
                try
                {
                    using (var nf = new NoticeForm(true, S))
                    {
                        if (nf.ShowDialog(this) != DialogResult.OK)
                        {
                            Log(LogKind.Warn, "已取消启动：未确认提示。");
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log(LogKind.Error, "提示文案校验失败，已阻止启动：" + ex.Message);
                    return;
                }

                // 启动前后暂停后台哈希巡检，避免与游戏内 BepInEx 抢配置/日志文件
                WaitProbeIdle();
                _probeSuspended = true;
                _probeResumeAt = DateTime.Now.AddSeconds(30);
                _preFilesAtLaunch = PreloaderLogs(full);
                _launchGuardUntil = DateTime.Now.AddSeconds(18);

                // 直接拉起游戏（游戏目录与启动器都必须是“中等完整性”，否则
                // preloader 写不了 BepInEx.cfg，游戏会退化成原版）
                var psi = new ProcessStartInfo(Path.Combine(full, "Hearthstone.exe"))
                {
                    WorkingDirectory = full,
                    UseShellExecute = false
                };
                _gameProc = Process.Start(psi);

                _running = true;
                _pid = _gameProc != null ? _gameProc.Id : 0;
                _portUp = false;
                _logPos = GameLogLength();
                Log(LogKind.Good, "已启动 Hearthstone.exe（PID " + _pid + "），等待 Aurora 引擎监听 127.0.0.1:" + _pkg.Port + "…");
                UpdateZoneState();
                BuildLayers();
            }
            catch (Exception ex)
            {
                _probeSuspended = false;
                Log(LogKind.Error, "启动失败：" + ex.Message);
            }
        }

        /// <summary>启动前等后台巡检结束（最多 4 秒），避免哈希句柄与游戏争用文件。</summary>
        private void WaitProbeIdle()
        {
            DateTime limit = DateTime.Now.AddMilliseconds(4000);
            while (_refreshBusy && DateTime.Now < limit)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(60);
            }
        }

        /// <summary>游戏根目录里的 Doorstop 预加载日志（按时间倒序）。</summary>
        private static string[] PreloaderLogs(string root)
        {
            try
            {
                var files = new System.IO.DirectoryInfo(root).GetFiles("preloader_*.log");
                Array.Sort(files, (a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
                string[] names = new string[files.Length];
                for (int i = 0; i < files.Length; i++) names[i] = files[i].Name;
                return names;
            }
            catch (Exception) { return new string[0]; }
        }

        /// <summary>启动后 18 秒内若出现新的 preloader 崩溃日志，说明注入失败，直接提示用户。</summary>
        private void CheckPreloaderCrash(string root)
        {
            if (_launchGuardUntil == DateTime.MinValue || DateTime.Now > _launchGuardUntil) return;
            string[] now = PreloaderLogs(root);
            if (now.Length == 0) return;
            bool fresh = now.Length > _preFilesAtLaunch.Length || Array.IndexOf(_preFilesAtLaunch, now[0]) < 0;
            if (!fresh) return;
            _launchGuardUntil = DateTime.MinValue;
            string reason = "";
            try
            {
                string txt = File.ReadAllText(Path.Combine(root, now[0]));
                int i = txt.IndexOf("Exception:", StringComparison.Ordinal);
                if (i >= 0) reason = txt.Substring(i, Math.Min(220, txt.Length - i)).Replace("\r", " ").Replace("\n", " ");
            }
            catch (Exception) { }
            Log(LogKind.Error, "BepInEx 注入失败：Doorstop 预加载器异常退出，游戏会以原版模式运行。");
            if (reason.Length > 0) Log(LogKind.Warn, "  原因：" + reason);
            Log(LogKind.Warn, "  处理：点“安装 / 修复插件”，确认没有其它程序占用游戏目录文件后再次启动。");
        }

        private void StopGame()
        {
            Process p = _gameProc;
            if (p == null)
            {
                int pid;
                if (Installer.IsGameRunning(out pid))
                {
                    try { p = Process.GetProcessById(pid); } catch (Exception) { }
                }
            }
            if (p == null) { _running = false; UpdateZoneState(); return; }

            Log(LogKind.Action, "正在关闭游戏进程 PID " + _pid + "…");
            Process target = p;
            Task.Run(() =>
            {
                try
                {
                    target.CloseMainWindow();
                    if (!target.WaitForExit(8000)) target.Kill();
                }
                catch (Exception) { }
            });
        }

        // ───────── 鼠标 ─────────
        private PointF ToLogical(Point p)
        {
            return new PointF(p.X / S, p.Y / S);
        }

        private BtnZone HitZone(PointF lp)
        {
            foreach (BtnZone z in _zones)
                if (z.R.Contains(lp)) return z;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF lp = ToLogical(e.Location);
            BtnZone z = HitZone(lp);
            string id = (z != null && z.Enabled) ? z.Id : null;
            if (id != _hoverId)
            {
                _hoverId = id;
                Invalidate();
            }
            if (z != null && z.Enabled) Cursor = Cursors.Hand;
            else if (e.Y < TitleH * S) Cursor = Cursors.SizeAll;
            else Cursor = Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverId = null;
            _pressId = null;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF lp = ToLogical(e.Location);
            BtnZone z = HitZone(lp);
            if (e.Button == MouseButtons.Left && z != null && z.Enabled)
            {
                _pressId = z.Id;
                foreach (BtnZone o in _zones) o.Pressed = (o.Id == z.Id);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            PointF lp = ToLogical(e.Location);
            BtnZone z = HitZone(lp);
            string pressed = _pressId;
            _pressId = null;
            foreach (BtnZone o in _zones) o.Pressed = false;
            Invalidate();

            if (pressed == null || z == null || z.Id != pressed || !z.Enabled) return;

            switch (z.Id)
            {
                case "install": ActInstall(); break;
                case "verify": ActVerify(); break;
                case "restore": ActRestore(); break;
                case "launch": ToggleLaunch(); break;
                case "clear": _rtb.Clear(); break;
                case "archive": ActArchive(); break;
                case "diag": ActDiag(); break;
                case "browse": PickFolder(); break;
                case "detect": AutoDetect(); break;
                case "min": WindowState = FormWindowState.Minimized; break;
                case "close": Close(); break;
                case "eula":
                    using (var lf = new LicenseForm(true))
                        lf.ShowDialog(this);
                    break;
            }
        }

        private void PickFolder()
        {
            using (var fb = new FolderBrowserDialog())
            {
                fb.Description = "选择炉石离线客户端根目录（包含 Hearthstone.exe）";
                fb.ShowNewFolderButton = false;
                if (_env.Valid) fb.SelectedPath = _env.Root;
                if (fb.ShowDialog(this) == DialogResult.OK)
                {
                    _path.Text = fb.SelectedPath;
                    ApplyRootFromBox();
                }
            }
        }

        private void AutoDetect()
        {
            string g = FindGame(ExeDir());
            if (g == null)
            {
                Log(LogKind.Warn, "自动检测未找到客户端目录，请手动浏览选择。");
                MessageBox.Show(this, Lang.T("未在常见位置找到含 Hearthstone.exe 的客户端目录。"), Lang.T("自动检测"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _path.Text = g;
            ApplyRootFromBox();
            Log(LogKind.Info, "已识别客户端目录：" + g);
        }

        // ───────── 键盘 ─────────
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.F5) { e.Handled = true; ToggleLaunch(); }
            if (e.KeyCode == Keys.F8) { e.Handled = true; if (_running) StopGame(); }
            if (e.KeyCode == Keys.F6) { e.Handled = true; ActInstall(); }
            if (e.KeyCode == Keys.Escape) { e.Handled = true; WindowState = FormWindowState.Minimized; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 让 F 键在输入框聚焦时也生效
            if (keyData == Keys.F5) { ToggleLaunch(); return true; }
            if (keyData == Keys.F6) { ActInstall(); return true; }
            if (keyData == Keys.F8) { if (_running) StopGame(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ───────── 拖动 / 命中标题栏 ─────────
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) // WM_NCHITTEST
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) // HTCLIENT
                {
                    Point p = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
                    PointF lp = ToLogical(p);
                    if (lp.Y < TitleH && lp.Y > 4 && HitZone(lp) == null)
                        m.Result = (IntPtr)2; // HTCAPTION
                }
                return;
            }
            base.WndProc(ref m);
        }

        // ───────── 设置持久化（仅写入 exe 所在目录） ─────────
        private string SettingsPath()
        {
            return Path.Combine(ExeDir(), "solostone-launcher.ini");
        }

        private string ReadSetting(string key)
        {
            try
            {
                string p = SettingsPath();
                if (!File.Exists(p)) return null;
                foreach (string line in File.ReadAllLines(p))
                {
                    int i = line.IndexOf('=');
                    if (i > 0 && line.Substring(0, i).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                        return line.Substring(i + 1).Trim();
                }
            }
            catch (Exception) { }
            return null;
        }

        private void SaveSetting(string key, string value)
        {
            try
            {
                string p = SettingsPath();
                var lines = new List<string>();
                if (File.Exists(p))
                    foreach (string l in File.ReadAllLines(p))
                        if (!l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) lines.Add(l);
                lines.Add(key + "=" + value);
                File.WriteAllLines(p, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        // ───────── 缓存层 ─────────
        private void BuildLayers()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            if (_bgBmp != null) _bgBmp.Dispose();
            _bgBmp = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(_bgBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(S, S);
                DrawBackground(g);
            }

            if (_uiBmp != null) _uiBmp.Dispose();
            _uiBmp = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(_uiBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(S, S);
                DrawStaticUi(g);
            }
        }

        // ───────── 背景 ─────────
        private void DrawBackground(Graphics g)
        {
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, LW, LH),
                Pal.BgTop, Pal.BgBottom, 96f))
                g.FillRectangle(b, 0, 0, LW, LH);

            Art.Glow(g, 980, 40, 640, Color.FromArgb(64, 255, 122, 40));
            Art.Glow(g, 760, 700, 520, Color.FromArgb(40, 255, 84, 22));
            Art.Glow(g, 40, 660, 460, Color.FromArgb(26, 120, 70, 190));
            Art.Glow(g, 300, 120, 420, Color.FromArgb(14, 255, 200, 130));

            // 细斜线纹理
            using (Pen p = new Pen(Color.FromArgb(9, 255, 220, 180), 1f))
            {
                for (int i = -LH; i < LW; i += 26)
                    g.DrawLine(p, i, 0, i + LH, LH);
            }

            // 四周压暗
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddRectangle(new RectangleF(0, 0, LW, LH));
                using (PathGradientBrush b = new PathGradientBrush(path))
                {
                    b.CenterColor = Color.FromArgb(0, 0, 0, 0);
                    b.SurroundColors = new[] { Color.FromArgb(160, 4, 3, 3) };
                    b.CenterPoint = new PointF(LW / 2f, LH / 2f);
                    b.FocusScales = new PointF(0.42f, 0.36f);
                    g.FillPath(b, path);
                }
            }
        }

        // ───────── 动态背景层 ─────────
        private void DrawAmbient(Graphics g)
        {
            // 缓慢漂移的暖光
            float gx = 900 + (float)Math.Sin(_clock * 0.35f) * 40f;
            float gy = 90 + (float)Math.Cos(_clock * 0.28f) * 26f;
            Art.Glow(g, gx, gy, 520, Color.FromArgb(26, 255, 140, 50));

            // 极细光带
            for (int i = 0; i < 2; i++)
            {
                float speed = 26f + i * 12f;
                float off = (_clock * speed + i * 420f) % (LW + 900f) - 450f;
                float w = 180f;
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(off, -120, w, LH + 240),
                    Color.FromArgb(0, 255, 210, 160),
                    Color.FromArgb(i == 0 ? 30 : 18, 255, 200, 140), 90f))
                {
                    b.InterpolationColors = new ColorBlend
                    {
                        Colors = new[]
                        {
                            Color.FromArgb(0, 255, 220, 180),
                            Color.FromArgb(i == 0 ? 26 : 14, 255, 210, 160),
                            Color.FromArgb(0, 255, 220, 180)
                        },
                        Positions = new[] { 0f, 0.5f, 1f }
                    };
                    g.FillRectangle(b, off, -120, w, LH + 240);
                }
            }

            // 尘埃
            foreach (Dust d in _dust)
            {
                d.Y += d.Vy;
                d.X += d.Vx;
                if (d.Y < -10) { d.Y = LH + 10; d.X = (d.X + 300f) % LW; }
                if (d.X < 0) d.X += LW;
                if (d.X > LW) d.X -= LW;
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)d.A, 255, 214, 170)))
                    g.FillEllipse(b, d.X, d.Y, d.R, d.R);
            }
        }

        // ───────── 静态界面 ─────────
        private void DrawStaticUi(Graphics g)
        {
            DrawTitleBar(g);
            DrawLeftColumn(g);
            DrawRightColumn(g);
            DrawFooter(g);

            // 分栏细线
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(352, 70, 2, 600),
                Color.FromArgb(0, 255, 180, 120), Color.FromArgb(70, 255, 170, 110), 90f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 255, 180, 120), Color.FromArgb(60, 255, 170, 110), Color.FromArgb(0, 255, 180, 120) },
                    Positions = new[] { 0f, 0.45f, 1f }
                };
                g.FillRectangle(b, 352, 70, 1, 600);
            }
        }

        private void DrawTitleBar(Graphics g)
        {
            // 徽记
            RectangleF hex = new RectangleF(34, 12, 32, 32);
            using (GraphicsPath hp = new GraphicsPath())
            {
                float cx = hex.X + hex.Width / 2f, cy = hex.Y + hex.Height / 2f, r = 15f;
                for (int i = 0; i < 6; i++)
                {
                    double a = Math.PI / 6 + i * Math.PI / 3;
                    PointF pt = new PointF(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a));
                    if (i == 0) hp.AddLine(pt, pt);
                    else hp.AddLine(hp.GetLastPoint(), pt);
                }
                hp.CloseFigure();
                using (LinearGradientBrush b = new LinearGradientBrush(hex, Color.FromArgb(255, 196, 110),
                    Color.FromArgb(214, 88, 24), 90f))
                    g.FillPath(b, hp);
                using (Pen p = new Pen(Color.FromArgb(90, 255, 230, 190)))
                    g.DrawPath(p, hp);
            }
            Art.T(g, "S", Art.F("Microsoft YaHei UI", 15f, FontStyle.Bold), Color.FromArgb(30, 16, 6), 34, 18, 32, 22,
                  StringAlignment.Center);

            Art.Spaced(g, "SOLOSTONE", Art.F("Segoe UI", 18f, FontStyle.Bold), Pal.TextHi, 78, 12, 2.4f);
            Art.T(g, "MOD 控制台 · 卡拉赞 13/13 · 离线 Aurora 引擎",
                Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Regular), Pal.TextDim, 79, 36, 420, 16, StringAlignment.Near);

            // 信息胶囊
            DrawChip(g, 690, 16, 138, "游戏 " + _pkg.GameVersion);
            DrawChip(g, 838, 16, 130, "AURORA :" + _pkg.Port);

            // 标题栏底光
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(0, TitleH - 1, LW, 1),
                Color.FromArgb(0, 255, 170, 100), Color.FromArgb(88, 255, 160, 80), 0f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 255, 170, 100), Color.FromArgb(70, 255, 160, 80), Color.FromArgb(0, 255, 170, 100) },
                    Positions = new[] { 0f, 0.35f, 1f }
                };
                g.FillRectangle(b, 0, TitleH - 1, LW, 1.2f);
            }
        }

        private void DrawChip(Graphics g, float x, float y, float w, string text)
        {
            RectangleF r = new RectangleF(x, y, w, 24);
            Art.FillRound(g, r, 12, Color.FromArgb(26, 255, 190, 120));
            Art.StrokeRound(g, r, 12, Color.FromArgb(60, 255, 180, 110), 1f);
            Art.T(g, text, Art.F("Segoe UI", 10.5f, FontStyle.Regular), Color.FromArgb(206, 186, 166),
                x + 10, y + 5, w - 20, 14, StringAlignment.Center);
        }

        private void DrawLeftColumn(Graphics g)
        {
            string title, desc;
            Color accent;
            if (!_env.Valid)
            {
                title = "未选择游戏目录"; desc = _env.Error; accent = Pal.TextDim;
            }
            else if (_busy && _progressBusy)
            {
                title = "正在写入插件文件"; desc = _progressMsg; accent = Pal.Accent;
            }
            else if (_running)
            {
                if (_portUp) { title = "插件运行中"; desc = "已运行 " + Elapsed() + " · Aurora 已就绪 · PID " + _pid; accent = Pal.Green; }
                else { title = "插件启动中"; desc = "等待游戏内的 Aurora 引擎监听 127.0.0.1:" + _pkg.Port + "…"; accent = Pal.Accent; }
            }
            else if (_env.Ok == _env.Total && _env.Total > 0)
            {
                title = "插件就绪"; desc = "卡拉赞 13/13 · " + _env.Total + " 个文件校验通过"; accent = Pal.Accent;
            }
            else if (_env.Missing > 0 && _env.Differ == 0)
            {
                title = "插件未安装"; desc = "内置 " + _env.Total + " 个插件文件待部署"; accent = Pal.Accent;
            }
            else
            {
                title = "插件文件异常"; desc = "缺失 " + _env.Missing + " · 不一致 " + _env.Differ + "，建议修复安装"; accent = Pal.Red;
            }

            Art.T(g, title, Art.F("Microsoft YaHei UI", 20f, FontStyle.Bold), Pal.TextHi, 36, 204, 300, 30,
                  StringAlignment.Near);
            Art.Wrap(g, desc, Art.F("Microsoft YaHei UI", 11f, FontStyle.Regular), Pal.TextDim,
                new RectangleF(36, 236, 296, 40));

            // 细线
            DrawHair(g, 36, 282, 296);
            string[] labels = { "版本", "构建", "端口", "备份", "进程" };
            string[] values =
            {
                _env.Valid ? "卡拉赞 13/13" : "—",
                _pkg.DisplayVersion(),
                "127.0.0.1:" + _pkg.Port,
                _env.Backups + " 份",
                _running ? ("PID " + _pid + (_portUp ? " · 就绪" : " · 启动中")) : "未运行"
            };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = 292 + i * 30;
                Art.T(g, labels[i], Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Regular), Pal.TextDim,
                    112, y + 7, 72, 18, StringAlignment.Near);
                Art.T(g, values[i], Art.F("Microsoft YaHei UI", 12f, FontStyle.Regular),
                    i == 4 && _running ? Pal.Green : Pal.TextBody, 190, y + 5, 142, 20, StringAlignment.Near);
            }

            DrawHair(g, 36, 452, 296);

            Art.T(g, "环境自检", Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Bold), Color.FromArgb(190, 172, 152),
                36, 464, 120, 16, StringAlignment.Near);
            Art.T(g, "6 项", Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), Pal.TextDim,
                36, 464, 296, 16, StringAlignment.Far);

            string[,] rows = BuildCheckRows();
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float y = 486 + i * 26;
                Color dot = rows[i, 2] == "0" ? Pal.Green : rows[i, 2] == "1" ? Pal.Accent :
                            rows[i, 2] == "2" ? Pal.Red : Pal.TextDim;
                Art.Dot(g, 40, y + 10, 3.2f, dot);
                Art.Dot(g, 40, y + 10, 6.4f, Color.FromArgb(26, dot));
                Art.T(g, rows[i, 0], Art.F("Microsoft YaHei UI", 11f, FontStyle.Regular), Pal.TextBody,
                    54, y + 2, 190, 18, StringAlignment.Near);
                Art.T(g, rows[i, 1], Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), dot,
                    36, y + 2, 296, 18, StringAlignment.Far);
            }
        }

        /// <summary>行：0=名称 1=状态文字 2=状态码(0正常1警告2异常3未知)</summary>
        private string[,] BuildCheckRows()
        {
            var t = new string[6, 3];
            t[0, 0] = "游戏本体";
            t[1, 0] = "BepInEx 注入";
            t[2, 0] = "规则引擎";
            t[3, 0] = "主插件";
            t[4, 0] = "客户端指向";
            t[5, 0] = "本地端口 1119";

            bool valid = _env.Valid;
            t[0, 1] = !valid ? "未知" : (_env.ExeOk && _env.DataOk ? "就绪" : "缺失");
            t[0, 2] = !valid ? "3" : (_env.ExeOk && _env.DataOk ? "0" : "2");

            t[1, 1] = !valid ? "未知" : (_env.InjectOk ? "就绪" : "缺失");
            t[1, 2] = !valid ? "3" : (_env.InjectOk ? "0" : "2");

            t[2, 1] = !valid ? "未知" : (_env.EngineOk ? "就绪" : "缺失");
            t[2, 2] = !valid ? "3" : (_env.EngineOk ? "0" : "2");

            t[3, 1] = !valid ? "未知" : (_env.PluginOk ? "就绪" : "缺失");
            t[3, 2] = !valid ? "3" : (_env.PluginOk ? "0" : "2");

            t[4, 1] = !valid ? "未知" : (_env.ConfigOk ? "已指向" : "未指向");
            t[4, 2] = !valid ? "3" : (_env.ConfigOk ? "0" : "1");

            if (!valid) { t[5, 1] = "未知"; t[5, 2] = "3"; }
            else if (_portUp) { t[5, 1] = "已监听"; t[5, 2] = "0"; }
            else if (_env.PortInUse) { t[5, 1] = "被占用"; t[5, 2] = "2"; }
            else { t[5, 1] = "空闲"; t[5, 2] = "0"; }
            return t;
        }

        private void DrawRightColumn(Graphics g)
        {
            DrawPathCard(g);
            DrawConsoleCard(g);
            DrawProgress(g);
        }

        private void DrawPathCard(Graphics g)
        {
            RectangleF card = new RectangleF(372, 80, 672, 80);
            Art.FillRound(g, card, 10, Pal.PanelFill);
            Art.StrokeRound(g, card, 10, Pal.PanelEdge, 1f);
            using (Pen p = new Pen(Color.FromArgb(26, 255, 230, 200), 1f))
                g.DrawLine(p, card.X + 12, card.Y + 1, card.Right - 12, card.Y + 1);

            Art.T(g, "游戏目录", Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Bold), Color.FromArgb(210, 190, 168),
                392, 94, 120, 16, StringAlignment.Near);
            string hint = _env.Valid ? (_env.Root) : "需选择含 Hearthstone.exe 的客户端根目录";
            Art.T(g, hint, Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), Pal.TextDim,
                512, 94, 512, 16, StringAlignment.Far);

            RectangleF field = new RectangleF(392, 116, 400, 34);
            Art.FillRound(g, field, 8, Pal.Field);
            Art.StrokeRound(g, field, 8,
                _path != null && _path.Focused ? Color.FromArgb(170, 255, 160, 80) : Color.FromArgb(45, 38, 32), 1f);
        }

        private void DrawConsoleCard(Graphics g)
        {
            RectangleF card = new RectangleF(372, 358, 672, 308);
            Art.FillRound(g, card, 10, Pal.PanelFill);
            Art.StrokeRound(g, card, 10, Pal.PanelEdge, 1f);
            using (Pen p = new Pen(Color.FromArgb(26, 255, 230, 200), 1f))
                g.DrawLine(p, card.X + 12, card.Y + 1, card.Right - 12, card.Y + 1);

            Art.Dot(g, 394, 379, 3f, _running ? Pal.Green : Color.FromArgb(120, 255, 170, 100));
            Art.T(g, "运行日志", Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Bold), Color.FromArgb(210, 190, 168),
                406, 371, 120, 16, StringAlignment.Near);
            Art.T(g, "关键行自动跟随", Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular),
                Pal.TextDim, 480, 371, 180, 16, StringAlignment.Near);

            RectangleF box = new RectangleF(392, 396, 640, 254);
            Art.FillRound(g, box, 8, Pal.Console);
            Art.StrokeRound(g, box, 8, Color.FromArgb(38, 32, 27), 1f);
        }

        private void DrawProgress(Graphics g)
        {
            RectangleF bar = new RectangleF(372, 322, 672, 5);
            Art.FillRound(g, bar, 2.5f, Color.FromArgb(34, 27, 22));

            float pct = _progress / 100f;
            if (_progressBusy)
            {
                float w = 190f;
                float x = 372 + ((_clock * 260f) % (672 + w)) - w;
                float ww = Math.Min(w, 372 + 672 - x);
                if (ww > 0 && x < 1044)
                {
                    RectangleF seg = new RectangleF(Math.Max(372, x), bar.Y, ww, bar.Height);
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(Math.Max(372, x), bar.Y, Math.Max(4, ww), bar.Height),
                        Color.FromArgb(0, 255, 160, 80), Color.FromArgb(255, 255, 170, 90), 0f))
                    {
                        b.InterpolationColors = new ColorBlend
                        {
                            Colors = new[] { Color.FromArgb(0, 255, 140, 60), Color.FromArgb(240, 255, 180, 100), Color.FromArgb(0, 255, 140, 60) },
                            Positions = new[] { 0f, 0.5f, 1f }
                        };
                        g.SetClip(Art.Round(bar, 2.5f));
                        g.FillRectangle(b, seg);
                        g.ResetClip();
                    }
                }
            }
            else if (pct > 0)
            {
                RectangleF f = new RectangleF(bar.X, bar.Y, bar.Width * pct, bar.Height);
                using (LinearGradientBrush b = new LinearGradientBrush(f, Pal.Accent, Pal.AccentDeep, 0f))
                {
                    g.SetClip(Art.Round(bar, 2.5f));
                    g.FillRectangle(b, f);
                    g.ResetClip();
                }
            }

            string msg = _progressMsg;
            Color mc = Pal.TextDim;
            if (_progressBusy) { mc = Pal.Accent; }
            else if (_progress >= 100) { mc = Pal.Green; }
            Art.T(g, msg, Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), mc, 372, 332, 560, 16, StringAlignment.Near);
            if (_progressBusy)
                Art.T(g, _progress + "%", Art.F("Segoe UI", 9.5f, FontStyle.Regular), Pal.TextDim,
                    372, 332, 672, 16, StringAlignment.Far);
        }

        private void DrawFooter(Graphics g)
        {
            DrawHair(g, 36, 670, 1008);
            Art.T(g, "全部数据只写入游戏目录 · 备份保存在 patch-backups · 不在 C 盘生成任何文件",
                Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), Pal.TextDim, 36, 680, 700, 14, StringAlignment.Near);
            Art.T(g, "Karazhan 13/13 · 插件控制台 v1.0 · F5 启动 / F6 安装",
                Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), Pal.TextDim, 600, 680, 444, 14, StringAlignment.Far);
        }

        private void DrawHair(Graphics g, float x, float y, float w)
        {
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(x, y, w, 1), Color.FromArgb(0, 255, 190, 130), Color.FromArgb(70, 255, 180, 120), 0f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 255, 190, 130), Color.FromArgb(60, 255, 180, 120), Color.FromArgb(0, 255, 190, 130) },
                    Positions = new[] { 0f, 0.4f, 1f }
                };
                g.FillRectangle(b, x, y, w, 1);
            }
        }

        // ───────── 动态绘制 ─────────
        private Color StateColor()
        {
            if (!_env.Valid) return Color.FromArgb(120, 110, 100);
            if (_running) return _portUp ? Pal.Green : Pal.Accent;
            if (_env.Ok == _env.Total) return Pal.Accent;
            if (_env.Differ > 0) return Pal.Red;
            return Pal.Accent;
        }

        private void DrawOrb(Graphics g)
        {
            float cx = 186f, cy = 136f;
            float pulse = 0.5f + 0.5f * (float)Math.Sin(_clock * 1.6f);
            Color c = StateColor();

            Art.Glow(g, cx, cy, 74 + pulse * 10, Color.FromArgb(52 + (int)(18 * pulse), c));

            // 旋转弧
            float rot = _clock * 26f;
            using (Pen pen = new Pen(Color.FromArgb(110, c), 1.4f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, cx - 56, cy - 56, 112, 112, rot, 108);
            }
            using (Pen pen = new Pen(Color.FromArgb(52, c), 1f))
            {
                g.DrawArc(pen, cx - 66, cy - 66, 132, 132, -rot * 1.4f + 40, 64);
            }

            // 球体
            RectangleF orb = new RectangleF(cx - 40, cy - 40, 80, 80);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(orb);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterPoint = new PointF(cx - 12, cy - 16);
                    b.CenterColor = Color.FromArgb(255, 255, 214, 160);
                    Color edge = _running ? Color.FromArgb(14, 60, 40) : Color.FromArgb(70, 26, 8);
                    b.SurroundColors = new[] { edge };
                    g.FillPath(b, p);
                }
            }

            using (Pen p = new Pen(Color.FromArgb(120, 255, 200, 150), 1f))
                g.DrawEllipse(p, orb);

            // 内圈
            using (Pen p = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
                g.DrawEllipse(p, cx - 30, cy - 30, 60, 60);

            // 服务器字形（三格）
            using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 40, 20, 8)))
            {
                for (int i = 0; i < 3; i++)
                {
                    RectangleF bar = new RectangleF(cx - 15, cy - 16 + i * 12, 30, 6);
                    using (GraphicsPath p = Art.Round(bar, 3f))
                        g.FillPath(b, p);
                    Art.Dot(g, cx - 14, cy - 13 + i * 12, 1.3f, Color.FromArgb(255, 255, 210, 160));
                }
            }

            // 状态点
            Art.Dot(g, cx, cy + 52, 2.6f, Color.FromArgb(220, c));
        }

        private void DrawZones(Graphics g)
        {
            foreach (BtnZone z in _zones)
                DrawButton(g, z);
        }

        private void DrawButton(Graphics g, BtnZone z)
        {
            if (z.Kind == "chromeMin" || z.Kind == "chromeClose")
            {
                DrawChrome(g, z);
                return;
            }

            RectangleF r = z.R;
            bool on = z.Enabled;
            float hov = z.Hover;
            float dy = z.Pressed ? 1.5f : 0f;
            float a = on ? 1f : 0.42f;

            switch (z.Kind)
            {
                case "primary":
                    {
                        Art.FillRound(g, new RectangleF(r.X, r.Y + 4, r.Width, r.Height), 9f, Color.FromArgb(52, 0, 0, 0));
                        Color top = Mix(Color.FromArgb(255, 192, 105), Color.FromArgb(255, 208, 138), hov);
                        Color bot = Mix(Color.FromArgb(229, 107, 28), Color.FromArgb(240, 122, 40), hov);
                        if (!on) { top = Color.FromArgb(90, 90, 80); bot = Color.FromArgb(70, 62, 54); }
                        Art.FillRoundGrad(g, r, 9f, top, bot, 90f);
                        // 顶部高光
                        RectangleF gloss = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height * 0.44f);
                        Art.FillRoundGrad(g, gloss, 8f, Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f);
                        Art.StrokeRound(g, r, 9f, Color.FromArgb(z.Pressed ? 120 : 70, 255, 226, 190), 1f);

                        DrawBtnLabel(g, z, r, Color.FromArgb(z.Enabled ? 255 : 160, 255, 250, 242), 13f, true);
                        break;
                    }
                case "ghost":
                case "ghostSm":
                    {
                        float fs = z.Kind == "ghost" ? 12.5f : 11.5f;
                        Color fill = Color.FromArgb((int)(5 + 20 * hov), 255, 176, 96);
                        if (!on) fill = Color.FromArgb(4, 255, 176, 96);
                        Art.FillRound(g, r, 9f, fill);
                        Color edge = Color.FromArgb((int)(56 + 90 * hov), 255, 180, 110);
                        if (!on) edge = Color.FromArgb(40, 200, 170, 140);
                        Art.StrokeRound(g, r, 9f, edge, 1f);
                        DrawBtnLabel(g, z, r, Color.FromArgb(z.Enabled ? 216 : 130, 206, 194, 180), fs, false);
                        break;
                    }
                case "launch":
                    {
                        Color c1 = z.Hot ? Color.FromArgb(255, 120, 96) : Color.FromArgb(255, 170, 78);
                        Color c2 = z.Hot ? Color.FromArgb(178, 30, 20) : Color.FromArgb(186, 58, 12);
                        if (on)
                        {
                            Art.FillRound(g, new RectangleF(r.X - 2, r.Y + 4, r.Width + 4, r.Height), 14f, Color.FromArgb(46, 0, 0, 0));
                            Art.Glow(g, r.X + r.Width / 2f, r.Y + r.Height / 2f, 210, Color.FromArgb(34, c1));
                        }
                        Color t1 = Mix(c1, Lighten(c1), hov);
                        Color t2 = Mix(c2, Lighten(c2), hov);
                        Art.FillRoundGrad(g, r, 12f, t1, t2, 90f);

                        // 扫光
                        float sweep = (_clock * 0.55f) % 1.6f;
                        if (sweep < 1f)
                        {
                            float sx = r.X - 160 + sweep * (r.Width + 320);
                            g.SetClip(Art.Round(r, 12f));
                            using (LinearGradientBrush b = new LinearGradientBrush(
                                new RectangleF(sx, r.Y, 150, r.Height),
                                Color.FromArgb(0, 255, 255, 255), Color.FromArgb(42, 255, 250, 235), 0f))
                            {
                                b.InterpolationColors = new ColorBlend
                                {
                                    Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(40, 255, 250, 235), Color.FromArgb(0, 255, 255, 255) },
                                    Positions = new[] { 0f, 0.5f, 1f }
                                };
                                g.FillRectangle(b, sx, r.Y, 150, r.Height);
                            }
                            g.ResetClip();
                        }

                        Art.FillRoundGrad(g, new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height * 0.42f), 11f,
                            Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f);
                        Art.StrokeRound(g, r, 12f, Color.FromArgb(80, 255, 230, 200), 1.2f);

                        // 文案
                        float fs = 18f;
                        Font f = Art.F("Microsoft YaHei UI", fs, FontStyle.Bold);
                        SizeF sz = g.MeasureString(Lang.T(z.Text), f);
                        float iconW = 22f, gap = 13f;
                        float total = iconW + gap + sz.Width;
                        float x0 = r.X + (r.Width - total) / 2f;
                        Art.Icon(g, z.Icon, new RectangleF(x0, r.Y + 12, iconW, 24), Color.FromArgb(250, 255, 250, 242), 2f);
                        Art.T(g, z.Text, f, Color.FromArgb(255, 255, 250, 243),
                            x0 + iconW + gap, r.Y + 9, sz.Width + 8, 32, StringAlignment.Near);

                        Art.T(g, z.Sub, Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Regular),
                            Color.FromArgb(210, 255, 246, 235), r.X, r.Y + 41, r.Width, 16, StringAlignment.Center);
                        break;
                    }
                case "tiny":
                    {
                        Art.FillRound(g, r, 6f, Color.FromArgb((int)(6 + 26 * hov), 255, 200, 150));
                        Art.StrokeRound(g, r, 6f, Color.FromArgb((int)(40 + 60 * hov), 255, 190, 130), 1f);
                        Art.T(g, z.Text, Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular),
                            Color.FromArgb(180, 170, 158), r.X, r.Y + 5, r.Width, 16, StringAlignment.Center);
                        break;
                    }
                case "link":
                    {
                        Color c = hov > 0.3f ? Pal.Accent : Color.FromArgb(124, 114, 103);
                        Art.Dot(g, r.X + 4, r.Y + 9, 2.2f, c);
                        Art.T(g, z.Text, Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), c,
                            r.X + 14, r.Y + 1, r.Width - 14, 16, StringAlignment.Near);
                        if (hov > 0.3f)
                        {
                            using (Pen p = new Pen(Color.FromArgb(120, 255, 160, 80), 1f))
                                g.DrawLine(p, r.X + 14, r.Y + 17, r.X + 14 + 96, r.Y + 17);
                        }
                        break;
                    }
            }
        }

        private void DrawBtnLabel(Graphics g, BtnZone z, RectangleF r, Color c, float fs, bool bold)
        {
            Font f = Art.F("Microsoft YaHei UI", fs, bold ? FontStyle.Bold : FontStyle.Regular);
            float iconW = z.Icon == Art.Ico.None ? 0f : 16f;
            float gap = z.Icon == Art.Ico.None ? 0f : 9f;
            SizeF sz = g.MeasureString(Lang.T(z.Text), f);
            float total = iconW + gap + sz.Width;
            float x0 = r.X + (r.Width - total) / 2f;
            float cy = r.Y + r.Height / 2f;
            if (z.Icon != Art.Ico.None)
                Art.Icon(g, z.Icon, new RectangleF(x0, cy - 9, iconW, 18), Color.FromArgb(c.A, 255, 214, 170), 1.7f);
            Art.TV(g, z.Text, f, c, x0 + iconW + gap, cy - 11, sz.Width + 6, 22,
                StringAlignment.Near, StringAlignment.Center);
        }

        private void DrawChrome(Graphics g, BtnZone z)
        {
            RectangleF r = z.R;
            bool close = z.Kind == "chromeClose";
            if (z.Hover > 0.02f)
            {
                Color c = close ? Color.FromArgb((int)(70 * z.Hover), 220, 60, 50) : Color.FromArgb((int)(40 * z.Hover), 255, 200, 140);
                Art.FillRound(g, r, 7f, c);
            }
            Color gcol = Color.FromArgb((int)(140 + 100 * z.Hover), 220, 205, 190);
            using (Pen p = new Pen(gcol, 1.4f))
            {
                if (close)
                {
                    g.DrawLine(p, r.X + 10, r.Y + 10, r.Right - 10, r.Bottom - 10);
                    g.DrawLine(p, r.Right - 10, r.Y + 10, r.X + 10, r.Bottom - 10);
                }
                else
                {
                    g.DrawLine(p, r.X + 10, r.Y + 15, r.Right - 10, r.Y + 15);
                }
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        private static Color Lighten(Color c)
        {
            return Color.FromArgb(c.A,
                Math.Min(255, c.R + 26), Math.Min(255, c.G + 26), Math.Min(255, c.B + 26));
        }

        private void DrawBorder(Graphics g)
        {
            using (GraphicsPath p = Art.Round(new RectangleF(0.5f, 0.5f, LW - 1, LH - 1), 14f))
            {
                using (Pen pen = new Pen(Color.FromArgb(72, 255, 180, 120), 1f))
                    g.DrawPath(pen, p);
                using (Pen pen = new Pen(Color.FromArgb(60, 40, 34, 28), 1f))
                {
                    pen.Alignment = PenAlignment.Inset;
                    g.DrawPath(pen, p);
                }
            }
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(0, 0, LW, 1), Color.FromArgb(0, 255, 210, 160), Color.FromArgb(90, 255, 220, 180), 0f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 255, 210, 160), Color.FromArgb(90, 255, 220, 180), Color.FromArgb(0, 255, 210, 160) },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                g.FillRectangle(b, 1, 1, LW - 2, 1);
            }
        }

        // ───────── 绘制主入口 ─────────
        protected override void OnPaint(PaintEventArgs e)
        {
            if (_bgBmp == null || _bgBmp.Width != ClientSize.Width) BuildLayers();

            bool dbg = Environment.GetEnvironmentVariable("SS_DUMP") == "1";
            bool skipAmb = Environment.GetEnvironmentVariable("SS_SKIP_AMB") == "1";
            bool skipDyn = Environment.GetEnvironmentVariable("SS_SKIP_DYN") == "1";
            if (dbg && !_dumped) { _dumped = true; DumpAll(); }

            // 整帧先合成到离屏位图，再一次性贴到窗口。
            // 直接往窗口 DC 上做半透明叠加会出现竖向白色光带一类的合成瑕疵
            if (_frame == null || _frame.Width != ClientSize.Width || _frame.Height != ClientSize.Height)
            {
                if (_frame != null) _frame.Dispose();
                // 24bpp：整帧不含 alpha，避免贴图时出现竖向半透明接缝/白条
                _frame = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            }

            using (Graphics g = Graphics.FromImage(_frame))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.Clear(Color.Black);
                if (_bgBmp != null) g.DrawImage(_bgBmp, 0, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                g.ScaleTransform(S, S);
                if (!skipAmb) DrawAmbient(g);
                g.ResetTransform();

                if (_uiBmp != null) g.DrawImage(_uiBmp, 0, 0);

                g.ScaleTransform(S, S);
                if (!skipDyn)
                {
                    DrawOrb(g);
                    DrawZones(g);
                    DrawProgress(g);
                    DrawBorder(g);
                }
            }

            e.Graphics.DrawImage(_frame, 0, 0);
        }

        private bool _dumped;

        private void DumpAll()
        {
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), ".dump");
                System.IO.Directory.CreateDirectory(dir);
                for (int stage = 0; stage <= 3; stage++)
                {
                    using (Bitmap b = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (Graphics gg = Graphics.FromImage(b))
                        {
                            gg.CompositingMode = CompositingMode.SourceOver;
                            if (stage >= 0 && _bgBmp != null) gg.DrawImage(_bgBmp, 0, 0);
                            gg.SmoothingMode = SmoothingMode.AntiAlias;
                            if (stage >= 1)
                            {
                                gg.ScaleTransform(S, S);
                                DrawAmbient(gg);
                                gg.ResetTransform();
                            }
                            if (stage >= 2 && _uiBmp != null) gg.DrawImage(_uiBmp, 0, 0);
                            if (stage >= 3)
                            {
                                gg.ScaleTransform(S, S);
                                DrawOrb(gg);
                                DrawZones(gg);
                                DrawProgress(gg);
                                DrawBorder(gg);
                            }
                        }
                        b.Save(System.IO.Path.Combine(dir, "stage" + stage + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            catch (Exception ex)
            {
                try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), ".dump", "err.txt"), ex.ToString()); } catch { }
            }
        }
    }

    // ─────────────────────────── 回滚对话框 ───────────────────────────
    public sealed class BackupDialog : Form
    {
        private readonly List<BackupInfo> _items;
        private readonly float _s;
        private ListBox _list;
        private readonly List<BtnZone> _zones = new List<BtnZone>();
        private string _hoverId, _pressId;
        public BackupInfo Selected { get; private set; }

        public BackupDialog(List<BackupInfo> items, ServerPackage pkg, float scale)
        {
            _items = items;
            _s = Math.Max(0.75f, scale);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            BackColor = Pal.BgTop;
            DoubleBuffered = true;
            ClientSize = new Size((int)(560 * _s), (int)(444 * _s));

            var ok = new BtnZone { Id = "ok", Kind = "primary", Text = "恢复此快照", R = new RectangleF(376, 384, 160, 40) };
            var cancel = new BtnZone { Id = "cancel", Kind = "ghost", Text = "取消", R = new RectangleF(272, 384, 92, 40) };
            _zones.Add(ok); _zones.Add(cancel);
            _zones.Add(new BtnZone { Id = "close", Kind = "chromeClose", R = new RectangleF(514, 14, 30, 30) });

            _list = new ListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Pal.Console,
                ForeColor = Pal.TextBody,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = (int)(54 * _s),
                Font = new Font("Microsoft YaHei UI", 12f * _s, FontStyle.Regular, GraphicsUnit.Pixel),
                IntegralHeight = false
            };
            _list.Bounds = new Rectangle((int)(24 * _s), (int)(110 * _s), (int)(512 * _s), (int)(244 * _s));
            _list.DrawItem += DrawItem;
            _list.SelectedIndex = 0;
            Controls.Add(_list);

            Region = null;
            ApplyRegion();
        }

        private void ApplyRegion()
        {
            using (GraphicsPath p = Art.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 14 * _s))
            using (Region reg = new Region(p))
                Region = reg.Clone();
        }

        private PointF L(Point p) { return new PointF(p.X / _s, p.Y / _s); }

        private BtnZone Hit(PointF p)
        {
            foreach (BtnZone z in _zones) if (z.R.Contains(p)) return z;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            BtnZone z = Hit(L(e.Location));
            string id = z != null ? z.Id : null;
            if (id != _hoverId) { _hoverId = id; Invalidate(); }
            Cursor = z != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e); _hoverId = null; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            BtnZone z = Hit(L(e.Location));
            if (z != null) { _pressId = z.Id; z.Pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            BtnZone z = Hit(L(e.Location));
            string pressed = _pressId;
            _pressId = null;
            foreach (BtnZone o in _zones) o.Pressed = false;
            Invalidate();
            if (z == null || pressed != z.Id) return;
            if (z.Id == "cancel" || z.Id == "close") { DialogResult = DialogResult.Cancel; Close(); }
            else if (z.Id == "ok")
            {
                int i = _list.SelectedIndex;
                if (i >= 0 && i < _items.Count) { Selected = _items[i]; DialogResult = DialogResult.OK; Close(); }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(_s, _s);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, 560, 444),
                Pal.BgTop, Pal.BgBottom, 96f))
                g.FillRectangle(b, 0, 0, 560, 444);
            Art.Glow(g, 470, -40, 380, Color.FromArgb(48, 255, 130, 50));

            Art.T(g, "回滚到安装前快照", Art.F("Microsoft YaHei UI", 17f, FontStyle.Bold), Pal.TextHi,
                24, 22, 420, 26, StringAlignment.Near);
            Art.T(g, "选择一次安装前的备份，把插件文件恢复到当时状态。",
                Art.F("Microsoft YaHei UI", 10.5f, FontStyle.Regular), Pal.TextDim,
                24, 54, 480, 18, StringAlignment.Near);
            Art.T(g, "存档 saves 不在备份范围内，始终不会被改动。",
                Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular), Color.FromArgb(120, 255, 190, 130),
                24, 74, 480, 16, StringAlignment.Near);

            RectangleF card = new RectangleF(24, 98, 512, 264);
            Art.FillRound(g, card, 10, Color.FromArgb(210, 17, 14, 12));
            Art.StrokeRound(g, card, 10, Pal.PanelEdge, 1f);

            foreach (BtnZone z in _zones)
            {
                BtnZone copy = z;
                if (copy.Kind == "chromeClose") DrawChrome(g, copy);
                else DrawButton(g, copy);
            }

            using (Pen p = new Pen(Color.FromArgb(70, 255, 180, 120), 1f))
                g.DrawPath(p, Art.Round(new RectangleF(0.5f, 0.5f, 559, 443), 14f));

            Art.T(g, "回滚会覆盖当前插件文件；若已启动游戏请先停止。",
                Art.F("Microsoft YaHei UI", 9f, FontStyle.Regular), Pal.TextDim,
                24, 428, 520, 14, StringAlignment.Near);
        }

        private void DrawChrome(Graphics g, BtnZone z)
        {
            if (z.Hover > 0.02f)
                Art.FillRound(g, z.R, 7f, Color.FromArgb((int)(70 * z.Hover), 220, 60, 50));
            using (Pen p = new Pen(Color.FromArgb((int)(140 + 100 * z.Hover), 220, 205, 190), 1.4f))
            {
                g.DrawLine(p, z.R.X + 10, z.R.Y + 10, z.R.Right - 10, z.R.Bottom - 10);
                g.DrawLine(p, z.R.Right - 10, z.R.Y + 10, z.R.X + 10, z.R.Bottom - 10);
            }
        }

        private void DrawButton(Graphics g, BtnZone z)
        {
            RectangleF r = z.R;
            if (z.Kind == "primary")
            {
                Art.FillRound(g, new RectangleF(r.X, r.Y + 3, r.Width, r.Height), 9f, Color.FromArgb(46, 0, 0, 0));
                Art.FillRoundGrad(g, r, 9f,
                    Mix(Color.FromArgb(255, 192, 105), Color.FromArgb(255, 208, 138), z.Hover),
                    Mix(Color.FromArgb(229, 107, 28), Color.FromArgb(240, 122, 40), z.Hover), 90f);
                Art.StrokeRound(g, r, 9f, Color.FromArgb(80, 255, 226, 190), 1f);
                Art.TV(g, z.Text, Art.F("Microsoft YaHei UI", 12f, FontStyle.Bold),
                    Color.FromArgb(255, 255, 250, 242), r.X, r.Y, r.Width, r.Height,
                    StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                Art.FillRound(g, r, 9f, Color.FromArgb((int)(5 + 20 * z.Hover), 255, 176, 96));
                Art.StrokeRound(g, r, 9f, Color.FromArgb((int)(56 + 90 * z.Hover), 255, 180, 110), 1f);
                Art.TV(g, z.Text, Art.F("Microsoft YaHei UI", 12f, FontStyle.Regular),
                    Color.FromArgb(216, 206, 194, 180), r.X, r.Y, r.Width, r.Height,
                    StringAlignment.Center, StringAlignment.Center);
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _items.Count) return;
            BackupInfo info = _items[e.Index];
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle b = e.Bounds;

            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush br = new SolidBrush(sel ? Color.FromArgb(36, 28, 22) : Color.FromArgb(11, 9, 8)))
                g.FillRectangle(br, b);
            if (sel)
            {
                using (Pen p = new Pen(Pal.Accent, 2f))
                    g.DrawLine(p, b.X + 1, b.Y + 6, b.X + 1, b.Bottom - 6);
            }

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float px = b.X + 16, py = b.Y + 8;
            Art.T(g, info.Id, Art.F("Segoe UI", 11f, FontStyle.Bold),
                sel ? Pal.Gold : Color.FromArgb(200, 188, 174), px, py, b.Width - 32, 18, StringAlignment.Near);
            Art.T(g, (info.Created ?? "时间未知") + " · " + info.FileCount + " 个文件 · " + (info.Package ?? "SoloStone"),
                Art.F("Microsoft YaHei UI", 9f, FontStyle.Regular), Color.FromArgb(130, 120, 110),
                px, py + 22, b.Width - 32, 16, StringAlignment.Near);

            using (Pen p = new Pen(Color.FromArgb(30, 255, 200, 150), 1f))
                g.DrawLine(p, b.X + 12, b.Bottom - 1, b.Right - 12, b.Bottom - 1);
        }
    }

    // ─────────────────── 防付费 / 防诈骗提示窗 ───────────────────
    // 文案不写在代码里，而是从 notice.bin（AES-256-CBC + HMAC）解密得到，
    // 被改动或被删除时启动器拒绝使用，避免有人篡改这段提示。
    public sealed class NoticeForm : Form
    {
        private const int LW = 660, LH = 402;
        private readonly float _s;
        private readonly bool _forLaunch;
        private readonly string[] _lines;
        private readonly List<BtnZone> _zones = new List<BtnZone>();
        private string _hoverId, _pressId;

        public NoticeForm(bool forLaunch) : this(forLaunch, 0f) { }

        public NoticeForm(bool forLaunch, float scale)
        {
            _forLaunch = forLaunch;
            _lines = LicenseGate.NoticeLines();

            if (scale <= 0f)
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float dpi = Math.Max(1f, g.DpiX / 96f);
                    Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                    float fitW = (wa.Width - 40) / (float)LW;
                    float fitH = (wa.Height - 40) / (float)LH;
                    scale = Math.Min(dpi, Math.Min(fitW, fitH));
                }
            }
            _s = Math.Max(0.8f, scale);

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            BackColor = Pal.BgTop;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size((int)(LW * _s), (int)(LH * _s));

            string okText = _forLaunch ? "我已知晓 · 继续启动" : "我已知晓 · 进入";
            var ok = new BtnZone { Id = "ok", Kind = "primary", Text = okText, R = new RectangleF(360, 318, 276, 44) };
            _zones.Add(ok);
            if (_forLaunch)
                _zones.Add(new BtnZone { Id = "cancel", Kind = "ghost", Text = "取消启动", R = new RectangleF(248, 318, 100, 44) });
            _zones.Add(new BtnZone { Id = "close", Kind = "chromeClose", R = new RectangleF(616, 14, 30, 30) });

            ApplyRegion();
        }

        private void ApplyRegion()
        {
            using (GraphicsPath p = Art.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 14 * _s))
            using (Region reg = new Region(p))
                Region = reg.Clone();
        }

        private PointF L(Point p) { return new PointF(p.X / _s, p.Y / _s); }

        private BtnZone Hit(PointF p)
        {
            foreach (BtnZone z in _zones) if (z.R.Contains(p)) return z;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            BtnZone z = Hit(L(e.Location));
            string id = z != null ? z.Id : null;
            if (id != _hoverId) { _hoverId = id; Invalidate(); }
            Cursor = z != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e); _hoverId = null; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            BtnZone z = Hit(L(e.Location));
            if (z != null) { _pressId = z.Id; z.Pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            BtnZone z = Hit(L(e.Location));
            string pressed = _pressId;
            _pressId = null;
            foreach (BtnZone o in _zones) o.Pressed = false;
            Invalidate();
            if (z == null || pressed != z.Id) return;
            if (z.Id == "ok") { DialogResult = DialogResult.OK; Close(); }
            else { DialogResult = DialogResult.Cancel; Close(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(_s, _s);

            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, LW, LH),
                Pal.BgTop, Pal.BgBottom, 96f))
                g.FillRectangle(b, 0, 0, LW, LH);
            Art.Glow(g, 520, -60, 420, Color.FromArgb(56, 255, 120, 40));

            // 警示三角
            PointF[] tri =
            {
                new PointF(46, 44), new PointF(74, 44), new PointF(60, 20)
            };
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(tri);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(36, 255, 130, 70)))
                    g.FillPath(br, p);
                g.DrawPath(new Pen(Color.FromArgb(210, 255, 150, 80), 1.2f), p);
            }
            Art.T(g, "!", Art.F("Segoe UI", 13f, FontStyle.Bold), Color.FromArgb(255, 236, 200),
                48, 30, 24, 16, StringAlignment.Center);

            string title = _lines.Length > 0 ? _lines[0] : "重要提示";
            Art.T(g, title, Art.F("Microsoft YaHei UI", 17f, FontStyle.Bold), Pal.Gold,
                92, 20, 500, 26, StringAlignment.Near);
            Art.T(g, _forLaunch ? "启动前请再确认一次：本程序不收费。" : "协议已记录。请再确认一次：本程序不收费。",
                Art.F("Microsoft YaHei UI", 10f, FontStyle.Regular), Pal.TextDim,
                92, 50, 520, 18, StringAlignment.Near);

            RectangleF card = new RectangleF(24, 80, 612, 206);
            Art.FillRound(g, card, 10, Color.FromArgb(212, 20, 15, 12));
            Art.StrokeRound(g, card, 10, Color.FromArgb(70, 255, 150, 90), 1f);

            float y = 96;
            for (int i = 1; i < _lines.Length - 1; i++)
            {
                string line = _lines[i];
                if (i == 1)
                {
                    // 首句加粗放大，直击要害
                    Art.Wrap(g, line, Art.F("Microsoft YaHei UI", 14.5f, FontStyle.Bold),
                        Color.FromArgb(255, 236, 170, 110), new RectangleF(48, y, 564, 52));
                    y += 56;
                }
                else
                {
                    Art.Wrap(g, line, Art.F("Microsoft YaHei UI", 10.8f, FontStyle.Regular),
                        Color.FromArgb(200, 196, 186), new RectangleF(48, y, 564, 44));
                    y += 40;
                }
            }

            foreach (BtnZone z in _zones)
            {
                BtnZone copy = z;
                if (copy.Kind == "chromeClose") DrawChrome(g, copy);
                else DrawButton(g, copy);
            }

            using (Pen p = new Pen(Color.FromArgb(70, 255, 180, 120), 1f))
                g.DrawPath(p, Art.Round(new RectangleF(0.5f, 0.5f, LW - 1, LH - 1), 14f));

            string foot = _lines.Length > 0 ? _lines[_lines.Length - 1] : "";
            Art.T(g, foot, Art.F("Microsoft YaHei UI", 9f, FontStyle.Regular), Color.FromArgb(140, 128, 116),
                24, 380, 612, 14, StringAlignment.Near);
        }

        private void DrawChrome(Graphics g, BtnZone z)
        {
            if (z.Hover > 0.02f)
                Art.FillRound(g, z.R, 7f, Color.FromArgb((int)(70 * z.Hover), 220, 60, 50));
            using (Pen p = new Pen(Color.FromArgb((int)(140 + 100 * z.Hover), 220, 205, 190), 1.4f))
            {
                g.DrawLine(p, z.R.X + 10, z.R.Y + 10, z.R.Right - 10, z.R.Bottom - 10);
                g.DrawLine(p, z.R.Right - 10, z.R.Y + 10, z.R.X + 10, z.R.Bottom - 10);
            }
        }

        private void DrawButton(Graphics g, BtnZone z)
        {
            RectangleF r = z.R;
            if (z.Kind == "primary")
            {
                Art.FillRound(g, new RectangleF(r.X, r.Y + 3, r.Width, r.Height), 9f, Color.FromArgb(46, 0, 0, 0));
                Art.FillRoundGrad(g, r, 9f,
                    Mix(Color.FromArgb(255, 192, 105), Color.FromArgb(255, 208, 138), z.Hover),
                    Mix(Color.FromArgb(229, 107, 28), Color.FromArgb(240, 122, 40), z.Hover), 90f);
                Art.StrokeRound(g, r, 9f, Color.FromArgb(80, 255, 226, 190), 1f);
                Art.TV(g, z.Text, Art.F("Microsoft YaHei UI", 12.5f, FontStyle.Bold),
                    Color.FromArgb(255, 255, 250, 242), r.X, r.Y, r.Width, r.Height,
                    StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                Art.FillRound(g, r, 9f, Color.FromArgb((int)(5 + 20 * z.Hover), 255, 176, 96));
                Art.StrokeRound(g, r, 9f, Color.FromArgb((int)(56 + 90 * z.Hover), 255, 180, 110), 1f);
                Art.TV(g, z.Text, Art.F("Microsoft YaHei UI", 12f, FontStyle.Regular),
                    Color.FromArgb(216, 206, 194, 180), r.X, r.Y, r.Width, r.Height,
                    StringAlignment.Center, StringAlignment.Center);
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    // ─────────────────── 存档备份中心 ───────────────────
    // 整包快照客户端 saves 目录，写入 <root>\saves-backups；还原前把原存档改名留档。
    public sealed class ArchiveDialog : Form
    {
        private const int LW = 640, LH = 480;
        private readonly float _s;
        private readonly string _root;
        private readonly Action<LogKind, string> _log;
        private readonly List<BtnZone> _zones = new List<BtnZone>();
        private readonly List<SnapshotInfo> _snaps = new List<SnapshotInfo>();
        private ListBox _lb;
        private string _hoverId, _pressId;
        private string _status = "";

        public ArchiveDialog(string root, float scale, Action<LogKind, string> log)
        {
            _root = root;
            _log = log;
            _s = Math.Max(0.8f, scale);

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            BackColor = Pal.BgTop;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size((int)(LW * _s), (int)(LH * _s));

            _zones.Add(new BtnZone { Id = "snap", Kind = "primary", Text = "立即快照", R = new RectangleF(24, 414, 150, 40) });
            _zones.Add(new BtnZone { Id = "restore", Kind = "ghost", Text = "还原所选", R = new RectangleF(186, 414, 150, 40) });
            _zones.Add(new BtnZone { Id = "open", Kind = "ghostSm", Text = "打开备份目录", R = new RectangleF(348, 414, 140, 40) });
            _zones.Add(new BtnZone { Id = "close", Kind = "chromeClose", R = new RectangleF(598, 12, 28, 28) });

            BuildList();
            ApplyRegion();
            Reload();
        }

        private void BuildList()
        {
            _lb = new ListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(22, 16, 13),
                ForeColor = Pal.TextBody,
                Font = new Font("Microsoft YaHei UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel),
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = (int)(34 * _s),
                IntegralHeight = false
            };
            _lb.Bounds = new Rectangle((int)(24 * _s), (int)(92 * _s), (int)(592 * _s), (int)(306 * _s));
            _lb.DrawItem += DrawRow;
            _lb.DoubleClick += (s, e) => DoRestore();
            Controls.Add(_lb);
        }

        private void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool empty = _snaps.Count == 0;
            Rectangle r = e.Bounds;
            bool sel = !empty && e.Index == _lb.SelectedIndex;
            using (SolidBrush b = new SolidBrush(sel ? Color.FromArgb(38, 255, 165, 80) : Color.FromArgb(0, 0, 0, 0)))
                e.Graphics.FillRectangle(b, r);

            if (empty)
            {
                Art.T(e.Graphics, "还没有快照 · 点左下角「立即快照」把当前存档打包",
                    Art.F("Microsoft YaHei UI", 12f, FontStyle.Regular), Color.FromArgb(120, 110, 100),
                    r.X + 14, r.Y + 9, r.Width - 20, 18, StringAlignment.Near);
                return;
            }

            SnapshotInfo si = _snaps[e.Index];
            Art.T(e.Graphics, si.When.ToString("yyyy-MM-dd  HH:mm:ss"),
                Art.F("Microsoft YaHei UI", 12.5f, FontStyle.Regular),
                sel ? Color.FromArgb(255, 240, 220) : Pal.TextBody,
                r.X + 14, r.Y + 9, 300, 18, StringAlignment.Near);
            Art.T(e.Graphics, Installer.FormatSize(si.Size),
                Art.F("Microsoft YaHei UI", 11.5f, FontStyle.Regular), Color.FromArgb(170, 152, 136),
                r.X, r.Y + 9, r.Width - 16, 18, StringAlignment.Far);
            using (Pen p = new Pen(Color.FromArgb(26, 255, 200, 150), 1f))
                e.Graphics.DrawLine(p, r.X + 12, r.Bottom - 1, r.Right - 12, r.Bottom - 1);
        }

        private void Reload()
        {
            _snaps.Clear();
            try { _snaps.AddRange(SavesArchive.List(_root)); }
            catch (Exception) { }
            _lb.Items.Clear();
            if (_snaps.Count == 0) _lb.Items.Add("（暂无快照）");
            else foreach (SnapshotInfo si in _snaps) _lb.Items.Add(si.Name);
            Invalidate();
        }

        private PointF L(Point p) { return new PointF(p.X / _s, p.Y / _s); }

        private BtnZone Hit(PointF p)
        {
            foreach (BtnZone z in _zones) if (z.R.Contains(p)) return z;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            BtnZone z = Hit(L(e.Location));
            string id = z != null ? z.Id : null;
            if (id != _hoverId) { _hoverId = id; Invalidate(); }
            Cursor = z != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e); _hoverId = null; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            BtnZone z = Hit(L(e.Location));
            if (z != null) { _pressId = z.Id; z.Pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            BtnZone z = Hit(L(e.Location));
            string pressed = _pressId;
            _pressId = null;
            foreach (BtnZone o in _zones) o.Pressed = false;
            Invalidate();
            if (z == null || pressed != z.Id) return;
            switch (z.Id)
            {
                case "snap": DoSnapshot(); break;
                case "restore": DoRestore(); break;
                case "open": OpenDir(); break;
                default: Close(); break;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
        }

        private void DoSnapshot()
        {
            try
            {
                UseWaitCursor = true;
                _status = "正在打包存档…";
                Invalidate();
                Application.DoEvents();

                int files; long bytes;
                string p = SavesArchive.Snapshot(_root, out files, out bytes);
                if (_log != null) _log(LogKind.Good, "存档快照完成：" + Path.GetFileName(p) + "（" + files + " 个文件，" + Installer.FormatSize(bytes) + "）");
                _status = "已生成 " + Path.GetFileName(p);
                Reload();
            }
            catch (Exception ex)
            {
                _status = "";
                MessageBox.Show(this, ex.Message, Lang.T("存档快照失败"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { UseWaitCursor = false; Invalidate(); }
        }

        private void DoRestore()
        {
            if (_snaps.Count == 0) return;
            int idx = _lb.SelectedIndex;
            if (idx < 0 || idx >= _snaps.Count) { MessageBox.Show(this, Lang.T("先在列表里选中一份快照。"), Lang.T("还原存档"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            SnapshotInfo si = _snaps[idx];
            if (MessageBox.Show(this, string.Format(Lang.T("把存档还原到 {0}？"), si.When.ToString("yyyy-MM-dd HH:mm:ss")) + "\r\n\r\n" +
                                       Lang.T("当前存档会先改名为 saves.old-时间戳 留在原地，可手动换回。"),
                    Lang.T("还原存档"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try
            {
                UseWaitCursor = true;
                SavesArchive.Restore(_root, si.Path, _log);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                UseWaitCursor = false;
                MessageBox.Show(this, ex.Message, Lang.T("还原失败"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenDir()
        {
            try
            {
                string dir = SavesArchive.Dir(_root);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception) { }
        }

        private void ApplyRegion()
        {
            using (GraphicsPath p = Art.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 14 * _s))
            using (Region reg = new Region(p))
                Region = reg.Clone();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(_s, _s);

            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, LW, LH),
                Pal.BgTop, Pal.BgBottom, 96f))
                g.FillRectangle(b, 0, 0, LW, LH);
            Art.Glow(g, 520, -40, 400, Color.FromArgb(52, 255, 120, 40));

            Art.T(g, "存档备份", Art.F("Microsoft YaHei UI", 17f, FontStyle.Bold), Pal.Gold,
                28, 20, 300, 26, StringAlignment.Near);
            Art.T(g, "整包快照 saves 目录 · 还原前自动留档 · 不写 C 盘",
                Art.F("Microsoft YaHei UI", 10f, FontStyle.Regular), Pal.TextDim,
                28, 50, 460, 18, StringAlignment.Near);

            RectangleF card = new RectangleF(14, 84, 612, 322);
            Art.FillRound(g, card, 10, Color.FromArgb(220, 20, 15, 12));
            Art.StrokeRound(g, card, 10, Color.FromArgb(56, 255, 150, 90), 1f);

            foreach (BtnZone z in _zones)
            {
                if (z.Kind == "chromeClose") DrawChrome(g, z);
                else DrawButton(g, z);
            }

            if (_status.Length > 0)
                Art.T(g, _status, Art.F("Microsoft YaHei UI", 9.5f, FontStyle.Regular),
                    Color.FromArgb(180, 200, 170, 140), 500, 438, 200, 16, StringAlignment.Far);

            Art.T(g, "快照与还原都在客户端目录内完成；价格为零，任何收费都是诈骗。",
                Art.F("Microsoft YaHei UI", 9f, FontStyle.Regular), Color.FromArgb(140, 128, 116),
                24, 462, 592, 14, StringAlignment.Near);

            using (Pen p = new Pen(Color.FromArgb(70, 255, 180, 120), 1f))
                g.DrawPath(p, Art.Round(new RectangleF(0.5f, 0.5f, LW - 1, LH - 1), 14f));
        }

        private void DrawChrome(Graphics g, BtnZone z)
        {
            if (z.Hover > 0.02f)
                Art.FillRound(g, z.R, 7f, Color.FromArgb((int)(70 * z.Hover), 220, 60, 50));
            using (Pen p = new Pen(Color.FromArgb((int)(140 + 100 * z.Hover), 220, 205, 190), 1.4f))
            {
                g.DrawLine(p, z.R.X + 9, z.R.Y + 9, z.R.Right - 9, z.R.Bottom - 9);
                g.DrawLine(p, z.R.Right - 9, z.R.Y + 9, z.R.X + 9, z.R.Bottom - 9);
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        private void DrawButton(Graphics g, BtnZone z)
        {
            RectangleF r = z.R;
            if (z.Kind == "primary")
            {
                Art.FillRound(g, new RectangleF(r.X, r.Y + 3, r.Width, r.Height), 9f, Color.FromArgb(46, 0, 0, 0));
                Art.FillRoundGrad(g, r, 9f,
                    Mix(Color.FromArgb(255, 192, 105), Color.FromArgb(255, 208, 138), z.Hover),
                    Mix(Color.FromArgb(229, 107, 28), Color.FromArgb(240, 122, 40), z.Hover), 90f);
                Art.StrokeRound(g, r, 9f, Color.FromArgb(80, 255, 226, 190), 1f);
                Art.TV(g, z.Text, Art.F("Microsoft YaHei UI", 12.5f, FontStyle.Bold),
                    Color.FromArgb(255, 255, 250, 242), r.X, r.Y, r.Width, r.Height,
                    StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                Art.FillRound(g, r, 9f, Color.FromArgb((int)(5 + 20 * z.Hover), 255, 176, 96));
                Art.StrokeRound(g, r, 9f, Color.FromArgb((int)(56 + 90 * z.Hover), 255, 180, 110), 1f);
                Art.TV(g, z.Text, Art.F("Microsoft YaHei UI", 12f, FontStyle.Regular),
                    Color.FromArgb(216, 206, 194, 180), r.X, r.Y, r.Width, r.Height,
                    StringAlignment.Center, StringAlignment.Center);
            }
        }
    }
}
