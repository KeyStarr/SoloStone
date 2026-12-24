using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SoloStone
{
    // The grand launcher skin: palette, embedded art (original artwork, crest, open-licence display fonts)
    // and owner-drawn controls. Nothing here changes what the launcher does; it only changes how it looks.
    internal static class Skin
    {
        public const float StageW = 1240f, StageH = 780f;
        public static float Phase;

        // Palette roles come from the active theme; before any theme is applied they are the classic "Celestial Dawn" colours.
        public static Palette Pal => ThemeStore.Current != null ? ThemeStore.Current.Pal : Palette.Classic();
        public static Color PanelFill => Pal.Panel;
        public static Color LegalFill => Pal.Legal;
        public static Color BarFill => Pal.Bar;
        public static Color FieldFill => Pal.Field;
        public static Color Gold => Pal.Accent;
        public static Color GoldBright => Pal.AccentHi;
        public static Color GoldDeep => Pal.AccentDeep;
        public static Color Ivory => Pal.Ivory;
        public static Color TextBody => Pal.TextBody;
        public static Color TextDim => Pal.TextDim;
        public static Color TextMute => Mix(Pal.TextDim, Pal.Panel, 0.32f);
        public static Color Cyan => Pal.Glow;
        public static Color DangerText => Pal.Danger;
        public static Color WarningText => Pal.Warning;

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(a.A, (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }
        public static Color MixColor(Color a, Color b, float t) => Mix(a, b, t);
        public static Color Mix(Color a, Color b, float t, int alpha)
        {
            var c = Mix(a, b, t);
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B);
        }

        // Recolours the classic gilded skin for another theme at paint time. The classic theme returns every colour untouched.
        public static Color Tint(int a, int r, int g, int b)
        {
            var p = Pal;
            if (p.Identity) return Color.FromArgb(a, r, g, b);
            float bri = 0.30f * r + 0.59f * g + 0.11f * b;
            int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
            if (bri < 100f && b >= r && (mx - mn) < 60)       // dark navy / obsidian surfaces
            {
                var c = Mix(p.Legal, p.Panel, bri / 100f);
                return Color.FromArgb(a, c.R, c.G, c.B);
            }
            if (r > g && g >= b && (r - b) > 26 && (r - g) <= 56 && bri >= 100f)   // warm gold family -> accent ramp
            {
                Color c;
                if (bri <= 150f) c = Mix(p.AccentDeep, p.Accent, (bri - 100f) / 50f);
                else if (bri <= 205f) c = Mix(p.Accent, p.AccentHi, (bri - 150f) / 55f);
                else c = Mix(p.AccentHi, Color.White, Math.Min(1f, (bri - 205f) / 55f) * 0.75f);
                return Color.FromArgb(a, c.R, c.G, c.B);
            }
            if (b > r + 34 && b >= g && bri >= 80f)           // arcane blue glow -> theme glow
            {
                var c = Mix(p.Glow, Color.White, Math.Max(0f, Math.Min(1f, (bri - 130f) / 125f)));
                return Color.FromArgb(a, c.R, c.G, c.B);
            }
            return Color.FromArgb(a, r, g, b);
        }

        static Bitmap bg, crest;
        static readonly PrivateFontCollection fonts = new PrivateFontCollection();
        static FontFamily marcellus, cinzel;
        static bool prepared;
        static readonly object gate = new object();
        static string themeUiFont = "", themeDisplayFont = "";
        static readonly Dictionary<string, bool> installedCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public static void UseTheme(ThemeDef t)
        {
            Prepare();
            if (t == null) return;
            lock (gate)
            {
                try { if (bg != null) { bg.Dispose(); bg = null; } } catch { }
                try { if (crest != null) { crest.Dispose(); crest = null; } } catch { }
                bg = DecodeImage(t.BgData);
                crest = DecodeImage(t.CrestData);
                themeUiFont = t.UiFont ?? ""; themeDisplayFont = t.DisplayFont ?? "";
            }
        }
        static Bitmap DecodeImage(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                using (var ms = new MemoryStream(data))
                using (var tmp = new Bitmap(ms)) return new Bitmap(tmp);
            }
            catch { return null; }
        }
        static bool InstalledFont(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            lock (installedCache)
            {
                bool ok;
                if (installedCache.TryGetValue(name, out ok)) return ok;
                ok = false;
                try
                {
                    using (var col = new InstalledFontCollection())
                        foreach (var f in col.Families)
                            if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) { ok = true; break; }
                }
                catch { }
                installedCache[name] = ok;
                return ok;
            }
        }

        static void Prepare()
        {
            if (prepared) return;
            lock (gate)
            {
                if (prepared) return;
                try
                {
                    using (var s = Resource("solostone.launcher.marcellus.ttf")) AddFont(s);
                    marcellus = FindFamily("Marcellus");
                }
                catch { marcellus = null; }
                try
                {
                    using (var s = Resource("solostone.launcher.cinzel.ttf")) AddFont(s);
                    cinzel = FindFamily("Cinzel Decorative");
                }
                catch { cinzel = null; }
                prepared = true;
            }
        }

        static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr AddFontMemResourceEx(IntPtr file, uint size, IntPtr reserved, out uint count);
        // GDI+ needs the font bytes to stay in memory for as long as the collection lives (process lifetime).
        static void AddFont(Stream s)
        {
            if (s == null) return;
            var data = new byte[s.Length];
            int read = 0; while (read < data.Length) { int n = s.Read(data, read, data.Length - read); if (n <= 0) break; read += n; }
            IntPtr mem = Marshal.AllocCoTaskMem(read);
            Marshal.Copy(data, 0, mem, read);
            uint count; AddFontMemResourceEx(mem, (uint)read, IntPtr.Zero, out count);
            fonts.AddMemoryFont(mem, read);
        }
        static FontFamily FindFamily(string name)
        {
            foreach (var f in fonts.Families) if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) return f;
            return fonts.Families.Length > 0 ? fonts.Families[fonts.Families.Length - 1] : null;
        }
        static Bitmap LoadImage(string name)
        {
            using (var s = Resource(name))
            {
                if (s == null) return null;
                using (var tmp = new Bitmap(s)) return new Bitmap(tmp);
            }
        }
        public static Bitmap Background { get { Prepare(); return bg; } }
        public static Bitmap Crest { get { Prepare(); return crest; } }

        // ---- fonts (points already carry the shrink factor; Windows maps points to the monitor DPI) ----
        static string cjkFamily;
        public static string CjkFamily
        {
            get
            {
                if (cjkFamily != null) return cjkFamily;
                foreach (string want in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" })
                {
                    try
                    {
                        using (var col = new InstalledFontCollection())
                            foreach (var f in col.Families)
                                if (string.Equals(f.Name, want, StringComparison.OrdinalIgnoreCase)) { cjkFamily = want; return cjkFamily; }
                    }
                    catch { }
                }
                cjkFamily = "SimSun";
                return cjkFamily;
            }
        }
        public static Font Display(float pt)
        {
            Prepare();
            if (Loc.IsChinese)
            {
                string fam = !string.IsNullOrEmpty(themeUiFont) && InstalledFont(themeUiFont) ? themeUiFont : CjkFamily;
                try { return new Font(fam, pt, FontStyle.Bold, GraphicsUnit.Point); } catch { }
            }
            if (!string.IsNullOrEmpty(themeDisplayFont) && InstalledFont(themeDisplayFont))
            {
                try { return new Font(themeDisplayFont, pt, FontStyle.Bold, GraphicsUnit.Point); } catch { }
            }
            try { if (marcellus != null) return new Font(marcellus, pt, FontStyle.Regular, GraphicsUnit.Point); } catch { }
            return new Font("Palatino Linotype", pt, FontStyle.Bold, GraphicsUnit.Point);
        }
        public static Font Wordmark(float pt)
        {
            Prepare();
            if (!string.IsNullOrEmpty(themeDisplayFont) && InstalledFont(themeDisplayFont))
            {
                try { return new Font(themeDisplayFont, pt, FontStyle.Bold, GraphicsUnit.Point); } catch { }
            }
            try { if (cinzel != null) return new Font(cinzel, pt, FontStyle.Bold, GraphicsUnit.Point); } catch { }
            return new Font("Palatino Linotype", pt, FontStyle.Bold, GraphicsUnit.Point);
        }
        static string UiFamily()
        {
            if (Loc.IsChinese) return !string.IsNullOrEmpty(themeUiFont) && InstalledFont(themeUiFont) ? themeUiFont : CjkFamily;
            return !string.IsNullOrEmpty(themeUiFont) && themeUiFont != "Microsoft YaHei UI" && InstalledFont(themeUiFont) ? themeUiFont : "Segoe UI";
        }
        public static Font Ui(float pt, FontStyle style = FontStyle.Regular) => new Font(UiFamily(), pt, style, GraphicsUnit.Point);
        public static Font UiSemi(float pt)
        {
            if (Loc.IsChinese) { try { return new Font(UiFamily(), pt, FontStyle.Bold, GraphicsUnit.Point); } catch { } }
            try { return new Font("Segoe UI Semibold", pt, FontStyle.Regular, GraphicsUnit.Point); }
            catch { return new Font("Segoe UI", pt, FontStyle.Bold, GraphicsUnit.Point); }
        }
        public static Font Serif(float pt, FontStyle style = FontStyle.Bold)
        {
            if (Loc.IsChinese) { try { return new Font(!string.IsNullOrEmpty(themeUiFont) && InstalledFont(themeUiFont) ? themeUiFont : CjkFamily, pt, FontStyle.Bold, GraphicsUnit.Point); } catch { } }
            if (!string.IsNullOrEmpty(themeDisplayFont) && InstalledFont(themeDisplayFont))
            {
                try { return new Font(themeDisplayFont, pt, FontStyle.Bold, GraphicsUnit.Point); } catch { }
            }
            return new Font("Palatino Linotype", pt, style, GraphicsUnit.Point);
        }

        public static Color Tone(VerdictKind? kind)
        {
            if (kind == VerdictKind.Block) return DangerText;
            if (kind == VerdictKind.Warning) return WarningText;
            if (kind == VerdictKind.Allow) return Pal.Identity ? Skin.Tint(255,255,234,184) : Mix(GoldBright, Color.White, 0.2f);
            return Ivory;
        }

        // ---- geometry helpers ----
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Max(0f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void GlowEllipse(Graphics g, RectangleF r, Color center, Color edge)
        {
            try
            {
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(r);
                    using (var pgb = new PathGradientBrush(path))
                    {
                        pgb.CenterPoint = new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f);
                        pgb.CenterColor = center;
                        pgb.SurroundColors = new Color[] { edge };
                        pgb.FocusScales = new PointF(0.42f, 0.42f);
                        g.FillPath(pgb, path);
                    }
                }
            }
            catch { }
        }

        // Draws text character by character so display words can carry generous letter spacing.
        public static float MeasureTracked(Graphics g, string text, Font font, float tracking)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            using (var fmt = new StringFormat(StringFormat.GenericTypographic))
            {
                fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                float total = 0f;
                for (int i = 0; i < text.Length; i++)
                    total += g.MeasureString(text.Substring(i, 1), font, 2000, fmt).Width + (i < text.Length - 1 ? tracking : 0f);
                return total;
            }
        }

        public static void DrawTracked(Graphics g, string text, Font font, Brush brush, float x, float centerY, float tracking)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (var fmt = new StringFormat(StringFormat.GenericTypographic))
            {
                fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                float h = g.MeasureString("Ag", font, 2000, fmt).Height;
                float y = centerY - h / 2f;
                float cx = x;
                for (int i = 0; i < text.Length; i++)
                {
                    string ch = text.Substring(i, 1);
                    g.DrawString(ch, font, brush, cx, y, fmt);
                    cx += g.MeasureString(ch, font, 2000, fmt).Width + tracking;
                }
            }
        }

        public static void DrawDiamond(Graphics g, float cx, float cy, float radius, Color fill, Color outline)
        {
            var pts = new PointF[] {
                new PointF(cx, cy - radius), new PointF(cx + radius, cy),
                new PointF(cx, cy + radius), new PointF(cx - radius, cy) };
            using (var b = new SolidBrush(fill)) g.FillPolygon(b, pts);
            if (outline.A > 0) using (var p = new Pen(outline, Math.Max(1f, radius * 0.16f))) g.DrawPolygon(p, pts);
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string appName, string idList);
        public static void DarkScroll(Control c)
        {
            try { if (c != null && c.IsHandleCreated) SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }
    }

    // The crest rendered over a soft arcane glow.
    internal sealed class CrestView : Control
    {
        public Action DragRequested;
        public CrestView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent; TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float pulse = (float)(0.5 + 0.5 * Math.Sin(Skin.Phase * 1.4));
            Skin.GlowEllipse(g, new RectangleF(-6, -6, Width + 12, Height + 12), Color.FromArgb((int)(64 + 26 * pulse), 96, 176, 255), Skin.Tint(0,96,176,255));
            Skin.GlowEllipse(g, new RectangleF(0, 0, Width, Height), Color.FromArgb((int)(54 + 18 * pulse), 255, 206, 120), Skin.Tint(0,255,206,120));
            var img = Skin.Crest;
            if (img != null) g.DrawImage(img, new Rectangle(0, 0, Width, Height));
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) DragRequested?.Invoke();
        }
        // Native caption hit: dragging from the crest is handled by Windows and never gets lost.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0084 && (m.Result == (IntPtr)1 || m.Result == (IntPtr)(-1))) m.Result = (IntPtr)2;
        }
    }

    // "SoloStone" wordmark: gilded gradient lettering from the embedded Cinzel Decorative face.
    internal sealed class WordmarkLabel : Label
    {
        public Font ArtFont;
        public Action DragRequested;
        public WordmarkLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            string text = Text;
            if (string.IsNullOrEmpty(text)) return;
            var font = ArtFont ?? Font;
            using (var path = new GraphicsPath())
            {
                using (var fmt = new StringFormat(StringFormat.GenericTypographic))
                    path.AddString(text, font.FontFamily, (int)font.Style, font.Size * g.DpiY / 72f, new PointF(0, 0), fmt);
                var b = path.GetBounds();
                if (b.Width <= 0 || b.Height <= 0) return;
                float x = (Width - b.Width) / 2f - b.X;
                float y = (Height - b.Height) / 2f - b.Y;
                using (var m = new Matrix()) { m.Translate(x, y); path.Transform(m); }
                TextFx.PaintWordmark(g, path, ThemeStore.Current);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) DragRequested?.Invoke();
        }
        // Native caption hit: dragging from the wordmark is handled by Windows and never gets lost.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0084 && (m.Result == (IntPtr)1 || m.Result == (IntPtr)(-1))) m.Result = (IntPtr)2;
        }
    }

    // Round minimize / close buttons that sit on the artwork.
    internal sealed class ChromeButton : Control
    {
        public bool IsClose;
        bool hover, down;
        public ChromeButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; TabStop = false;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float d = Math.Min(Width, Height) - 6f;
            var circle = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
            if (hover)
            {
                Color c = IsClose ? Color.FromArgb(down ? 245 : 228, 206, 72, 62) : Skin.Tint(46,255,236,190);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, circle);
                using (var p = new Pen(IsClose ? Skin.Tint(200,255,190,170) : Skin.Tint(130,255,236,190), 1.2f)) g.DrawEllipse(p, circle);
            }
            else
            {
                using (var b = new SolidBrush(Skin.Tint(34,8,14,26))) g.FillEllipse(b, circle);
                using (var p = new Pen(Skin.Tint(70,230,204,150), 1f)) g.DrawEllipse(p, circle);
            }
            Color ink = Skin.Tint(255,246,240,226);
            using (var pen = new Pen(ink, Math.Max(1.5f, d * 0.085f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float cx = Width / 2f, cy = Height / 2f, r = d * 0.24f;
                if (IsClose)
                {
                    g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                    g.DrawLine(pen, cx + r, cy - r, cx - r, cy + r);
                }
                else g.DrawLine(pen, cx - r, cy, cx + r, cy);
            }
        }
    }

    internal enum SkinButtonKind { Hero, Primary, Ghost, Link, Danger }

    // Owner-drawn button. Ghost/Primary/Danger are compact pills; Hero is the big gilded PLAY plaque.
    internal sealed class SkinButton : Button
    {
        public SkinButtonKind Kind;
        public float U = 1f;
        // For the Hero plaque: paints what is visually behind the button (the scene slice), so the button has no
        // rectangular backing; it sits straight on the artwork.
        public Action<Graphics> Backdrop;
        bool hover, down;
        public SkinButton(string name, string text, SkinButtonKind kind)
        {
            Name = name; Text = text; Kind = kind;
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; UseMnemonic = false;
            if (kind == SkinButtonKind.Hero) { AutoSize = false; TabStop = true; }
            else if (kind == SkinButtonKind.Link) { AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; TabStop = true; }
            else { AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; TabStop = true; }
        }
        public override Size GetPreferredSize(Size proposedSize)
        {
            float u = U <= 0 ? 1f : U;
            if (Kind == SkinButtonKind.Hero) return new Size((int)Math.Round(460 * u), (int)Math.Round(122 * u));
            if (Kind == SkinButtonKind.Link)
            {
                string lt = string.IsNullOrEmpty(Text) ? " " : Text;
                var lm = TextRenderer.MeasureText(lt, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                return new Size(lm.Width + (int)Math.Round(10 * u), (int)Math.Round(26 * u));
            }
            string t = string.IsNullOrEmpty(Text) ? " " : Text;
            var measured = TextRenderer.MeasureText(t, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int pad = Kind == SkinButtonKind.Primary ? (int)Math.Round(40 * u) : (int)Math.Round(30 * u);
            return new Size(measured.Width + pad, (int)Math.Round(30 * u));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { hover = false; down = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Kind == SkinButtonKind.Hero || BackColor.A == 255) e.Graphics.Clear(BackColor); else base.OnPaintBackground(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Kind == SkinButtonKind.Hero && Backdrop != null) Backdrop(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            if (Kind != SkinButtonKind.Hero && BackColor.A == 255) g.Clear(BackColor);
            switch (Kind)
            {
                case SkinButtonKind.Hero: PaintHero(g); break;
                case SkinButtonKind.Link: PaintLink(g); break;
                default: PaintPill(g); break;
            }
        }

        void PaintHero(Graphics g)
        {
            float u = U <= 0 ? 1f : U;
            bool en = Enabled;
            float px = 30f * u, py = 20f * u;
            if (down && en) py += 1.2f * u;
            var body = new RectangleF(px, py, Width - px * 2f, Height - py * 2f);
            if (body.Width < 10 || body.Height < 10) return;
            float rad = 15f * u;
            float pulse = (float)(0.5 + 0.5 * Math.Sin(Skin.Phase * 2.1));
            float pulse2 = (float)(0.5 + 0.5 * Math.Sin(Skin.Phase * 2.1 + 1.1));

            // soft dark bloom under the plaque (replaces the old hard rectangular bed)
            Skin.GlowEllipse(g, RectangleF.Inflate(body, 30f * u, 20f * u), Color.FromArgb(en ? 118 : 86, 0, 0, 0), Skin.Tint(0,0,0,0));

            // halo rings around the plaque
            for (int i = 5; i >= 1; i--)
            {
                if (!en) break;
                float grow = i * 2.3f * u;
                using (var halo = Skin.Round(RectangleF.Inflate(body, grow, grow), rad + grow * 0.7f))
                using (var pen = new Pen(Color.FromArgb((int)((hover ? 30 : 16) + (i <= 2 ? 16 * pulse : 8 * pulse2)), 255, 198, 98), 2.2f * u))
                    g.DrawPath(pen, halo);
            }

            using (var path = Skin.Round(body, rad))
            {
                // body gradient
                Color c1, c2, c3, c4, c5;
                if (!en)
                {
                    c1 = Skin.Tint(255,74,86,110); c2 = Skin.Tint(255,56,67,90); c3 = Skin.Tint(255,42,52,72);
                    c4 = Skin.Tint(255,32,41,58); c5 = Skin.Tint(255,25,33,48);
                }
                else if (down)
                {
                    c1 = Skin.Tint(255,240,214,154); c2 = Skin.Tint(255,217,174,98); c3 = Skin.Tint(255,184,136,62);
                    c4 = Skin.Tint(255,148,103,42); c5 = Skin.Tint(255,120,80,30);
                }
                else if (hover)
                {
                    c1 = Skin.Tint(255,255,246,210); c2 = Skin.Tint(255,252,220,148); c3 = Skin.Tint(255,229,180,92);
                    c4 = Skin.Tint(255,194,140,58); c5 = Skin.Tint(255,160,108,40);
                }
                else
                {
                    c1 = Skin.Tint(255,255,240,198); c2 = Skin.Tint(255,242,206,134); c3 = Skin.Tint(255,216,168,88);
                    c4 = Skin.Tint(255,175,124,52); c5 = Skin.Tint(255,142,94,34);
                }
                using (var lg = new LinearGradientBrush(new RectangleF(body.X, body.Y - 2, body.Width, body.Height + 4), c1, c5, 90f))
                {
                    var blend = new ColorBlend(5);
                    blend.Positions = new[] { 0f, 0.26f, 0.52f, 0.80f, 1f };
                    blend.Colors = new[] { c1, c2, c3, c4, c5 };
                    lg.InterpolationColors = blend;
                    g.FillPath(lg, path);
                }

                g.SetClip(path, CombineMode.Intersect);
                // top gloss
                if (en)
                {
                    using (var gloss = new LinearGradientBrush(new RectangleF(body.X, body.Y, body.Width, body.Height * 0.5f), Skin.Tint(92,255,255,255), Skin.Tint(0,255,255,255), 90f))
                        g.FillRectangle(gloss, body.X, body.Y, body.Width, body.Height * 0.5f);
                    // moving light sweep
                    float t = (float)((Skin.Phase % 4.6) / 4.6);
                    float bandW = 58f * u;
                    float bx = body.X - bandW * 2f + t * (body.Width + bandW * 3.2f);
                    using (var sheen = new LinearGradientBrush(new RectangleF(bx, body.Y != 0 ? 0 : 0, bandW, 1f), Skin.Tint(0,255,255,255), Skin.Tint(0,255,255,255), 0f))
                    {
                        var sb = new ColorBlend(3);
                        sb.Positions = new[] { 0f, 0.5f, 1f };
                        sb.Colors = new[] { Skin.Tint(0,255,255,255), Color.FromArgb(hover ? 92 : 62, 255, 255, 255), Skin.Tint(0,255,255,255) };
                        sheen.InterpolationColors = sb;
                        using (var m = new Matrix())
                        {
                            m.Translate(bx + bandW / 2f, body.Y + body.Height / 2f);
                            m.Rotate(-22f);
                            m.Translate(-(bx + bandW / 2f), -(body.Y + body.Height / 2f));
                            var old = g.Transform;
                            g.Transform = m;
                            g.FillRectangle(sheen, bx, body.Y - body.Height, bandW, body.Height * 3f);
                            g.Transform = old;
                            m.Dispose();
                        }
                    }
                }
                // bottom inner shade
                using (var shade = new LinearGradientBrush(new RectangleF(body.X, body.Y + body.Height * 0.62f, body.Width, body.Height * 0.38f + 2f), Skin.Tint(0,40,20,0), Color.FromArgb(en ? 70 : 40, 30, 16, 0), 90f))
                    g.FillRectangle(shade, body.X, body.Y + body.Height * 0.62f, body.Width, body.Height * 0.38f + 2f);
                g.ResetClip();

                // frame lines
                using (var rim = new Pen(en ? Skin.Tint(235,84,52,14) : Skin.Tint(180,22,30,46), 2.8f * u)) g.DrawPath(rim, path);
                using (var inner = Skin.Round(RectangleF.Inflate(body, -2.6f * u, -2.6f * u), rad - 2.2f * u))
                using (var pen = new Pen(en ? Skin.Tint(235,255,238,186) : Skin.Tint(130,140,156,186), 1.7f * u)) g.DrawPath(pen, inner);
                using (var inner2 = Skin.Round(RectangleF.Inflate(body, -7.5f * u, -7.5f * u), rad - 6f * u))
                using (var pen = new Pen(en ? Skin.Tint(95,255,246,208) : Skin.Tint(60,150,165,195), 1f * u)) g.DrawPath(pen, inner2);

                // corner studs
                Color studFill = en ? Skin.Tint(255,255,250,224) : Skin.Tint(255,110,126,150);
                Color studEdge = en ? Skin.Tint(180,92,58,18) : Skin.Tint(150,24,32,48);
                float sx = 15f * u, sy = 15f * u;
                Skin.DrawDiamond(g, body.X + sx, body.Y + sy, 3.4f * u, studFill, studEdge);
                Skin.DrawDiamond(g, body.Right - sx, body.Y + sy, 3.4f * u, studFill, studEdge);
                Skin.DrawDiamond(g, body.X + sx, body.Bottom - sy, 3.4f * u, studFill, studEdge);
                Skin.DrawDiamond(g, body.Right - sx, body.Bottom - sy, 3.4f * u, studFill, studEdge);

                // label: PLAY (or its localised form) in display capitals with fine letter spacing
                bool cjk = Loc.IsChinese;
                string label = cjk ? (Text ?? "") : (Text ?? "").ToUpperInvariant();
                var font = Font;
                float tracking = (cjk ? 12f : 8f) * u;
                float tw = Skin.MeasureTracked(g, label, font, tracking);
                float cx = body.X + body.Width / 2f;
                float cy = body.Y + body.Height / 2f + 1f * u;

                // flanking rules + gems
                float gemX = Math.Max(40f * u, tw / 2f + 34f * u);
                float lineStart = body.X + 44f * u, lineEnd = cx - gemX - 12f * u;
                if (lineEnd > lineStart + 10f * u)
                {
                    using (var linePen = new Pen(en ? Skin.Tint(150,86,50,12) : Skin.Tint(90,30,40,58), 1.3f * u))
                    {
                        g.DrawLine(linePen, lineStart, cy, lineEnd, cy);
                        g.DrawLine(linePen, cx + gemX + 12f * u, cy, body.Right - 44f * u, cy);
                    }
                }
                Skin.DrawDiamond(g, cx - gemX, cy, 5f * u, en ? Skin.Tint(255,255,246,214) : Skin.Tint(255,110,126,150), en ? Skin.Tint(200,88,52,14) : Skin.Tint(160,24,32,48));
                Skin.DrawDiamond(g, cx + gemX, cy, 5f * u, en ? Skin.Tint(255,255,246,214) : Skin.Tint(255,110,126,150), en ? Skin.Tint(200,88,52,14) : Skin.Tint(160,24,32,48));

                using (var shadow = new SolidBrush(Color.FromArgb(en ? 90 : 50, 255, 244, 214)))
                using (var ink = new LinearGradientBrush(new RectangleF(cx - tw / 2f - 4, cy - 22f * u, tw + 8, 48f * u), en ? Skin.Tint(255,64,34,6) : Skin.Tint(255,160,168,190), en ? Skin.Tint(255,34,17,3) : Skin.Tint(255,114,124,148), 90f))
                {
                    Skin.DrawTracked(g, label, font, shadow, cx - tw / 2f, cy + 1.7f * u, tracking);
                    Skin.DrawTracked(g, label, font, ink, cx - tw / 2f, cy, tracking);
                }
            }
        }

        void PaintPill(Graphics g)
        {
            float u = U <= 0 ? 1f : U;
            bool en = Enabled;
            float inset = 1.2f * u;
            float dy = (down && en) ? 0.8f * u : 0f;
            var r = new RectangleF(inset, inset + dy, Width - inset * 2f, Height - inset * 2f);
            float rad = (Kind == SkinButtonKind.Primary ? 8f : 7f) * u;
            Color textColor;

            // hover bloom
            if (en && hover)
            {
                for (int i = 2; i >= 1; i--)
                {
                    using (var halo = Skin.Round(RectangleF.Inflate(r, i * 1.6f * u, i * 1.6f * u), rad + i * 1.4f * u))
                    using (var pen = new Pen(Skin.Tint(26,255,214,130), 2f * u)) g.DrawPath(pen, halo);
                }
            }

            using (var path = Skin.Round(r, rad))
            {
                if (!en)
                {
                    using (var b = new SolidBrush(Skin.Tint(255,20,28,44))) g.FillPath(b, path);
                    using (var pen = new Pen(Skin.Tint(70,90,108,138), 1.1f * u)) g.DrawPath(pen, path);
                    textColor = Skin.Tint(255,102,116,140);
                }
                else if (Kind == SkinButtonKind.Primary)
                {
                    Color top = hover ? Skin.Tint(255,255,242,200) : Skin.Tint(255,250,224,160);
                    Color mid = hover ? Skin.Tint(255,236,190,100) : Skin.Tint(255,220,172,86);
                    Color bot = hover ? Skin.Tint(255,190,132,52) : Skin.Tint(255,168,112,42);
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bot, 90f))
                    {
                        var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.5f, 1f }; cb.Colors = new[] { top, mid, bot };
                        lg.InterpolationColors = cb; g.FillPath(lg, path);
                    }
                    g.SetClip(path, CombineMode.Intersect);
                    using (var gloss = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.5f), Skin.Tint(88,255,255,255), Skin.Tint(0,255,255,255), 90f))
                        g.FillRectangle(gloss, r.X, r.Y, r.Width, r.Height * 0.5f);
                    g.ResetClip();
                    using (var pen = new Pen(Skin.Tint(225,255,238,190), 1.3f * u)) g.DrawPath(pen, path);
                    textColor = Skin.Tint(255,42,22,4);
                }
                else if (Kind == SkinButtonKind.Danger)
                {
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), hover ? Skin.Tint(255,96,34,34) : Skin.Tint(255,66,24,28), hover ? Skin.Tint(255,62,20,24) : Skin.Tint(255,38,14,18), 90f)) g.FillPath(lg, path);
                    using (var pen = new Pen(Color.FromArgb(hover ? 220 : 150, 255, 140, 120), 1.2f * u)) g.DrawPath(pen, path);
                    textColor = hover ? Skin.Tint(255,255,208,196) : Skin.Tint(255,255,176,162);
                }
                else
                {
                    Color top = hover ? Skin.Tint(255,46,62,90) : Skin.Tint(255,30,42,64);
                    Color bot = hover ? Skin.Tint(255,28,39,60) : Skin.Tint(255,16,25,40);
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), top, bot, 90f)) g.FillPath(lg, path);
                    g.SetClip(path, CombineMode.Intersect);
                    using (var gloss = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.55f), Skin.Tint(34,255,244,220), Skin.Tint(0,255,244,220), 90f))
                        g.FillRectangle(gloss, r.X, r.Y, r.Width, r.Height * 0.55f);
                    g.ResetClip();
                    using (var pen = new Pen(Color.FromArgb(hover ? 230 : 120, 222, 184, 112), 1.15f * u)) g.DrawPath(pen, path);
                    textColor = hover ? Skin.Tint(255,255,244,214) : Skin.Tint(255,240,224,186);
                }
            }
            if (!string.IsNullOrEmpty(Text))
            {
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var brush = new SolidBrush(textColor))
                {
                    var tr = new RectangleF(4f * u, dy + 0.2f * u, Width - 8f * u, Height - 1f * u);
                    g.DrawString(Text, Font, brush, tr, fmt);
                }
            }
        }

        void PaintLink(Graphics g)
        {
            float u = U <= 0 ? 1f : U;
            bool en = Enabled;
            Color c = !en ? Skin.Tint(255,92,106,130) : (hover ? Skin.Tint(255,255,200,188) : Skin.Tint(255,232,154,142));
            using (var fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var brush = new SolidBrush(c))
            {
                var tr = new RectangleF(1f * u, 0f, Width - 2f * u, Height);
                string t = Text ?? "";
                g.DrawString(t, Font, brush, tr, fmt);
                if (en && hover)
                {
                    var sz = g.MeasureString(t, Font);
                    using (var pen = new Pen(Color.FromArgb(150, c), 1.1f * u)) g.DrawLine(pen, 1f * u, Height / 2f + sz.Height / 2f - 1f * u, 1f * u + Math.Min(sz.Width, Width - 2f * u), Height / 2f + sz.Height / 2f - 1f * u);
                }
            }
        }
    }

    // Owner-drawn checkbox with a gilded gem box.
    internal sealed class SkinCheck : CheckBox
    {
        public float U = 1f;
        bool hover;
        public SkinCheck(string name, string text)
        {
            Name = name; Text = text; AutoSize = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; UseMnemonic = false; AutoCheck = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (BackColor.A == 255) e.Graphics.Clear(BackColor); else base.OnPaintBackground(e);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { hover = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            float u = U <= 0 ? 1f : U;
            bool en = Enabled;
            if (BackColor.A == 255) g.Clear(BackColor);
            float b = 17f * u;
            float x = 1.5f * u;
            var box = new RectangleF(x, (Height - b) / 2f, b, b);
            using (var path = Skin.Round(box, 4f * u))
            {
                if (Checked && en)
                {
                    for (int i = 2; i >= 1; i--)
                        using (var halo = Skin.Round(RectangleF.Inflate(box, i * 1.5f * u, i * 1.5f * u), 5f * u))
                        using (var hp = new Pen(Skin.Tint(30,255,210,120), 2f * u)) g.DrawPath(hp, halo);
                    using (var lg = new LinearGradientBrush(new RectangleF(box.X, box.Y - 1, box.Width, box.Height + 2), Skin.Tint(255,255,240,196), Skin.Tint(255,186,130,54), 90f)) g.FillPath(lg, path);
                    using (var pen = new Pen(Skin.Tint(240,255,240,200), 1.3f * u)) g.DrawPath(pen, path);
                    using (var pen = new Pen(Skin.Tint(255,48,26,6), 2.2f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] {
                            new PointF(box.X + b * 0.24f, box.Y + b * 0.52f),
                            new PointF(box.X + b * 0.44f, box.Y + b * 0.72f),
                            new PointF(box.X + b * 0.78f, box.Y + b * 0.30f) });
                }
                else
                {
                    using (var br = new SolidBrush(Checked ? Skin.Tint(255,90,84,62) : Skin.Tint(255,18,27,44))) g.FillPath(br, path);
                    using (var pen = new Pen(Color.FromArgb(en ? (hover ? 220 : 125) : 60, 214, 176, 106), 1.4f * u)) g.DrawPath(pen, path);
                }
            }
            Color tc = !en ? Skin.Tint(255,100,114,138) : (Checked ? Skin.Tint(255,255,242,212) : Skin.Tint(255,216,224,240));
            var tr = new RectangleF(box.Right + 9f * u, 0f, Math.Max(10f, Width - box.Right - 10f * u), Height);
            TextRenderer.DrawText(g, Text ?? "", Font, Rectangle.Round(tr), tc,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // Animated indeterminate progress bar in the same gilded language.
    internal sealed class SkinProgress : Control
    {
        public float U = 1f;
        public SkinProgress()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = U <= 0 ? 1f : U;
            float h = 9f * u;
            var r = new RectangleF(0, (Height - h) / 2f, Width, h);
            if (r.Width < 8) return;
            using (var path = Skin.Round(r, h / 2f))
            {
                using (var b = new SolidBrush(Skin.Tint(255,16,25,42))) g.FillPath(b, path);
                using (var pen = new Pen(Skin.Tint(95,214,176,106), 1.1f * u)) g.DrawPath(pen, path);
                g.SetClip(path, CombineMode.Intersect);
                float t = (float)((Skin.Phase * 0.38) % 1.0);
                float bw = Math.Max(70f * u, r.Width * 0.30f);
                float x = -bw + t * (r.Width + bw);
                using (var lg = new LinearGradientBrush(new RectangleF(x, r.Y, Math.Max(2f, bw), r.Height), Color.Transparent, Color.Transparent, 0f))
                {
                    var cb = new ColorBlend(4);
                    cb.Positions = new[] { 0f, 0.35f, 0.65f, 1f };
                    cb.Colors = new[] { Skin.Tint(0,255,214,130), Skin.Tint(180,226,178,92), Skin.Tint(255,255,238,190), Skin.Tint(0,255,214,130) };
                    lg.InterpolationColors = cb;
                    g.FillRectangle(lg, x, r.Y, bw, r.Height);
                }
                g.ResetClip();
            }
        }
    }

    // Thin gilded divider with a centre gem.
    internal sealed class Ornament : Control
    {
        public float U = 1f;
        public Ornament()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = U <= 0 ? 1f : U;
            float y = Height / 2f;
            float cx = Width / 2f;
            float lh = Math.Max(1f, 1.1f * u);
            float half = Math.Min(cx - 10f * u, 200f * u);
            if (half > 12f * u)
            {
                var left = new RectangleF(cx - half - 10f * u, y - lh / 2f, half, lh);
                using (var lg = new LinearGradientBrush(left, Skin.Tint(0,214,176,106), Skin.Tint(170,230,194,126), 0f)) g.FillRectangle(lg, left);
                var right = new RectangleF(cx + 10f * u, y - lh / 2f, half, lh);
                using (var lg = new LinearGradientBrush(right, Skin.Tint(170,230,194,126), Skin.Tint(0,214,176,106), 0f)) g.FillRectangle(lg, right);
            }
            Skin.DrawDiamond(g, cx - 16f * u, y, 1.8f * u, Skin.Tint(190,226,190,122), Color.Transparent);
            Skin.DrawDiamond(g, cx + 16f * u, y, 1.8f * u, Skin.Tint(190,226,190,122), Color.Transparent);
            Skin.DrawDiamond(g, cx, y, 4.4f * u, Skin.Tint(240,234,200,132), Skin.Tint(160,70,44,12));
        }
    }

    // The tall obsidian glass panel that carries the launcher content.
    internal sealed class GlassPanel : Panel
    {
        public float U = 1f;
        public GlassPanel()
        {
            BackColor = Skin.PanelFill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            if (Width <= 0 || Height <= 0 || !IsHandleCreated) return;
            try
            {
                using (var path = Skin.Round(new RectangleF(0, 0, Width, Height), 16f * U))
                {
                    var old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Skin.PanelFill); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Skin.PanelFill);
            float u = U <= 0 ? 1f : U;
            float w = Width, h = Height;

            // soft top sheen inside the panel edge
            g.SetClip(Skin.Round(new RectangleF(0, 0, w, h), 16f * u), CombineMode.Intersect);
            using (var sheen = new LinearGradientBrush(new RectangleF(0, 0, w, 84f * u), Skin.Tint(34,120,170,255), Skin.Tint(0,120,170,255), 90f))
                g.FillRectangle(sheen, 0, 0, w, 84f * u);
            using (var bottom = new LinearGradientBrush(new RectangleF(0, h - 70f * u, w, 70f * u), Skin.Tint(0,0,0,0), Skin.Tint(70,0,0,0), 90f))
                g.FillRectangle(bottom, 0, h - 70f * u, w, 70f * u);
            // faint crest watermark in the lower part of the panel
            try
            {
                var mark = Skin.Crest;
                if (mark != null)
                {
                    float size = 238f * u;
                    var dst = new Rectangle((int)((w - size) / 2f), (int)(h - size - 18f * u), (int)size, (int)size);
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix00 = 1f, Matrix11 = 1f, Matrix22 = 1f, Matrix33 = 0.16f, Matrix44 = 1f });
                        g.DrawImage(mark, dst, 0, 0, mark.Width, mark.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            catch { }
            g.ResetClip();

            // double frame
            using (var outer = Skin.Round(new RectangleF(1.6f * u, 1.6f * u, w - 3.2f * u, h - 3.2f * u), 15f * u))
            using (var pen = new Pen(Skin.Tint(150,214,176,106), 1.7f * u)) g.DrawPath(pen, outer);
            using (var inner = Skin.Round(new RectangleF(7.5f * u, 7.5f * u, w - 15f * u, h - 15f * u), 10f * u))
            using (var pen = new Pen(Skin.Tint(56,230,196,130), 1f * u)) g.DrawPath(pen, inner);

            // top-centre crest jewel
            float cx = w / 2f, ty = 1.6f * u;
            using (var lg = new LinearGradientBrush(new RectangleF(cx - 70f * u, ty - 1.4f * u, 140f * u, 2.8f * u), Skin.Tint(0,255,236,180), Skin.Tint(255,255,236,180), 0f))
            {
                var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.5f, 1f };
                cb.Colors = new[] { Skin.Tint(0,255,236,180), Skin.Tint(255,255,240,196), Skin.Tint(0,255,236,180) };
                lg.InterpolationColors = cb;
                g.FillRectangle(lg, cx - 70f * u, ty - 1.4f * u, 140f * u, 2.8f * u);
            }
            Skin.GlowEllipse(g, new RectangleF(cx - 26f * u, ty - 20f * u, 52f * u, 44f * u), Skin.Tint(110,90,170,255), Skin.Tint(0,90,170,255));
            Skin.DrawDiamond(g, cx, ty + 1.6f * u, 6.2f * u, Skin.Tint(255,255,236,186), Skin.Tint(235,66,40,10));
            Skin.DrawDiamond(g, cx, ty + 1.6f * u, 2.6f * u, Skin.Tint(255,255,250,230), Color.Transparent);
            Skin.DrawDiamond(g, cx - 16f * u, ty + 1.6f * u, 2.6f * u, Skin.Tint(190,226,190,122), Color.Transparent);
            Skin.DrawDiamond(g, cx + 16f * u, ty + 1.6f * u, 2.6f * u, Skin.Tint(190,226,190,122), Color.Transparent);
            Skin.DrawDiamond(g, cx, h - 1.6f * u, 4.4f * u, Skin.Tint(225,214,176,106), Skin.Tint(160,50,30,8));

            // corner filigree
            DrawCorner(g, 10f * u, 10f * u, 1f, 1f, 30f * u, u);
            DrawCorner(g, w - 10f * u, 10f * u, -1f, 1f, 30f * u, u);
            DrawCorner(g, 10f * u, h - 10f * u, 1f, -1f, 30f * u, u);
            DrawCorner(g, w - 10f * u, h - 10f * u, -1f, -1f, 30f * u, u);
        }
        static void DrawCorner(Graphics g, float x, float y, float sx, float sy, float len, float u)
        {
            using (var pen = new Pen(Skin.Tint(215,238,202,132), 1.7f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, x, y, x + sx * len, y);
                g.DrawLine(pen, x, y, x, y + sy * len);
            }
            using (var pen = new Pen(Skin.Tint(150,214,176,106), 1.1f * u))
            {
                var arc = new RectangleF(x + (sx > 0 ? 4f * u : -16f * u), y + (sy > 0 ? 4f * u : -16f * u), 12f * u, 12f * u);
                g.DrawArc(pen, arc, sx > 0 ? (sy > 0 ? 180 : 90) : (sy > 0 ? 270 : 0), 90);
            }
            Skin.DrawDiamond(g, x + sx * 5.5f * u, y + sy * 5.5f * u, 2.6f * u, Skin.Tint(245,244,214,156), Skin.Tint(150,70,44,12));
        }
    }

    // One-line path field with its browse button (themed replacement of Row).
    internal sealed class SkinRow : Panel
    {
        public readonly TextBox Box;
        public readonly Button Action;
        public float U = 1f;
        public SkinRow(string boxName, string buttonName, string buttonText)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Box = new TextBox { Name = boxName, BorderStyle = BorderStyle.None, BackColor = Skin.FieldFill, ForeColor = Skin.Tint(255,236,240,250), AutoSize = false };
            Action = new SkinButton(buttonName, buttonText, SkinButtonKind.Ghost);
            Controls.Add(Box); Controls.Add(Action);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Skin.PanelFill);
            float u = U <= 0 ? 1f : U;
            var r = new RectangleF(1.3f * u, 1.3f * u, Width - 2.6f * u, Height - 2.6f * u);
            using (var path = Skin.Round(r, 7f * u))
            {
                using (var b = new SolidBrush(Skin.FieldFill)) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(Box.Enabled ? 130 : 60, 214, 176, 106), 1.2f * u)) g.DrawPath(pen, path);
            }
            using (var accent = new SolidBrush(Color.FromArgb(Box.Enabled ? 200 : 80, 214, 176, 106)))
                g.FillRectangle(accent, 1.3f * u + 1f * u, 7f * u, 2.2f * u, Math.Max(4f, Height - 14f * u));
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            float u = U <= 0 ? 1f : U;
            if (Action == null || Box == null) return;
            var pref = Action.PreferredSize;
            int ah = Math.Min(Height - 2, pref.Height);
            Action.Bounds = new Rectangle(Width - (int)Math.Round(5f * u) - pref.Width, (Height - ah) / 2, pref.Width, ah);
            int bx = (int)Math.Round(12f * u);
            int bh = Math.Min(Height - 4, Math.Max(16, (int)Math.Round(22f * u)));
            Box.Bounds = new Rectangle(bx, (Height - bh) / 2, Math.Max(30, Action.Left - bx - (int)Math.Round(6f * u)), bh);
        }
    }

    // Bottom utility strip with a gilded hairline.
    internal sealed class SkinFooter : FlowLayoutPanel
    {
        public float U = 1f;
        public SkinFooter()
        {
            BackColor = Skin.BarFill;
            FlowDirection = FlowDirection.RightToLeft;
            WrapContents = false;
            AutoSize = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float u = U <= 0 ? 1f : U;
            var r = new RectangleF(0, 0, Width, 1.6f * u);
            using (var lg = new LinearGradientBrush(new RectangleF(-1, 0, Width + 2, 1f), Skin.Tint(0,214,176,106), Skin.Tint(0,214,176,106), 0f))
            {
                var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.5f, 1f };
                cb.Colors = new[] { Skin.Tint(0,214,176,106), Skin.Tint(125,232,198,128), Skin.Tint(0,214,176,106) };
                lg.InterpolationColors = cb;
                g.FillRectangle(lg, r);
            }
        }
    }

    // Very bottom legal strip: fan notice and the free-project notice.
    internal sealed class LegalPanel : Panel
    {
        public float U = 1f;
        public Label Fan;
        public LinkLabel Free;
        public LegalPanel()
        {
            BackColor = Skin.LegalFill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Skin.LegalFill); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Skin.Tint(34,214,176,106), 1f)) e.Graphics.DrawLine(pen, 0, 0, Width, 0);
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Fan == null || Free == null) return;
            int half = Height / 2;
            Fan.Bounds = new Rectangle(12, 4, Math.Max(10, Width - 24), half - 3);
            Free.Bounds = new Rectangle(12, half, Math.Max(10, Width - 24), half - 4);
        }
    }
}