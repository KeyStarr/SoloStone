using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace SoloStone
{
    // Full-window modal sheet with owner-drawn content (theme gallery, save manager).
    internal abstract class OverlayBase : Control
    {
        protected float U = 1f, FS = 1f;
        protected readonly Form Host;
        protected sealed class Hit { public RectangleF Rect; public Action Click; public bool Enabled = true; }
        protected readonly List<Hit> Hits = new List<Hit>();
        protected Point MouseAt; protected bool MouseIn; protected int HoverHit = -1;
        protected Font FTitle, FBig, FItem, FSemi, FSmall, FTiny, FBtn, FSub;
        public Action CloseRequested;

        protected OverlayBase(Form host)
        {
            Host = host;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Skin.LegalFill; TabStop = true; Dock = DockStyle.Fill;
        }
        public void SetMetrics(float u, float fs)
        {
            U = u; FS = fs;
            DisposeFonts();
            FTitle = Skin.Display(21f * fs); FBig = Skin.Serif(19f * fs); FItem = Skin.UiSemi(10.6f * fs); FSemi = Skin.UiSemi(9.4f * fs);
            FSmall = Skin.Ui(8.8f * fs); FTiny = Skin.Ui(7.7f * fs); FBtn = Skin.UiSemi(9.2f * fs); FSub = Skin.Ui(9f * fs);
            Invalidate();
        }
        void DisposeFonts()
        {
            foreach (var f in new[] { FTitle, FBig, FItem, FSemi, FSmall, FTiny, FBtn, FSub }) { try { if (f != null) f.Dispose(); } catch { } }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Hits.Clear();
            g.Clear(Skin.MixColor(Skin.LegalFill, Color.Black, 0.30f));
            if (U <= 0 || FTitle == null) return;
            PaintContent(g);
            // recompute hover for the freshly built hit list
            HoverHit = -1;
            if (MouseIn) for (int i = Hits.Count - 1; i >= 0; i--) if (Hits[i].Enabled && Hits[i].Rect.Contains(MouseAt.X, MouseAt.Y)) { HoverHit = i; break; }
            Cursor = HoverHit >= 0 ? Cursors.Hand : Cursors.Default;
        }
        protected abstract void PaintContent(Graphics g);
        protected virtual void Wheel(int delta) { }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            MouseAt = e.Location; MouseIn = true;
            int old = HoverHit; HoverHit = -1;
            for (int i = Hits.Count - 1; i >= 0; i--) if (Hits[i].Enabled && Hits[i].Rect.Contains(e.X, e.Y)) { HoverHit = i; break; }
            Cursor = HoverHit >= 0 ? Cursors.Hand : Cursors.Default;
            if (old != HoverHit) Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            MouseIn = false;
            if (HoverHit != -1) { HoverHit = -1; Invalidate(); }
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = Hits.Count - 1; i >= 0; i--)
                if (Hits[i].Enabled && Hits[i].Rect.Contains(e.X, e.Y)) { var a = Hits[i].Click; a?.Invoke(); return; }
        }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Wheel(e.Delta); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; CloseRequested?.Invoke(); }
        }
        protected void AddHit(RectangleF r, Action click, bool enabled = true) { Hits.Add(new Hit { Rect = r, Click = click, Enabled = enabled }); }
        protected bool IsHover(RectangleF r) => MouseIn && r.Contains(MouseAt.X, MouseAt.Y);

        // ---- shared drawing helpers ----
        protected RectangleF Card(float w, float h)
        {
            float cw = Math.Min(Width - 40f * U, w * U), ch = Math.Min(Height - 40f * U, h * U);
            return new RectangleF((Width - cw) / 2f, (Height - ch) / 2f, cw, ch);
        }
        protected void DrawSheet(Graphics g, RectangleF c, string title, string subtitle)
        {
            float u = U;
            using (var path = Skin.Round(c, 18f * u))
            {
                using (var b = new SolidBrush(Color.FromArgb(246, Skin.PanelFill))) g.FillPath(b, path);
                g.SetClip(path, CombineMode.Intersect);
                using (var lg = new LinearGradientBrush(new RectangleF(c.X, c.Y, c.Width, 96f * u), Color.FromArgb(56, Skin.Gold), Color.FromArgb(0, Skin.Gold), 90f)) g.FillRectangle(lg, c.X, c.Y, c.Width, 96f * u);
                using (var bot = new LinearGradientBrush(new RectangleF(c.X, c.Bottom - 90f * u, c.Width, 90f * u), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(72, 0, 0, 0), 90f)) g.FillRectangle(bot, c.X, c.Bottom - 90f * u, c.Width, 90f * u);
                g.ResetClip();
                using (var pen = new Pen(Color.FromArgb(170, Skin.Gold), 1.6f * u)) g.DrawPath(pen, path);
            }
            Skin.DrawDiamond(g, c.X + 26f * u, c.Y + 32f * u, 5.5f * u, Color.FromArgb(245, Skin.GoldBright), Color.FromArgb(170, Skin.GoldDeep));
            using (var b = new SolidBrush(Color.FromArgb(250, Skin.GoldBright)))
                g.DrawString(title, FTitle, b, c.X + 42f * u, c.Y + 14f * u);
            if (!string.IsNullOrEmpty(subtitle))
                using (var b = new SolidBrush(Color.FromArgb(190, Skin.TextDim)))
                using (var fmt = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(subtitle, FSub, b, new RectangleF(c.X + 44f * u, c.Y + 58f * u, c.Width - 180f * u, 22f * u), fmt);
            using (var b = new SolidBrush(Color.FromArgb(150, Skin.TextDim)))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString(Loc.T("Esc to close"), FTiny, b, new RectangleF(c.Right - 150f * u, c.Y + 18f * u, 126f * u, 24f * u), fmt);
            using (var pen = new Pen(Color.FromArgb(64, Skin.Gold), 1f * u)) g.DrawLine(pen, c.X + 20f * u, c.Y + 80f * u, c.Right - 20f * u, c.Y + 80f * u);
        }
        protected void DrawButton(Graphics g, RectangleF r, string text, string kind, bool enabled, bool hover)
        {
            float u = U;
            float rad = 8f * u;
            Color ink;
            using (var path = Skin.Round(r, rad))
            {
                if (!enabled)
                {
                    using (var b = new SolidBrush(Color.FromArgb(22, 30, 44))) g.FillPath(b, path);
                    using (var pen = new Pen(Color.FromArgb(70, 90, 108, 138), 1.1f * u)) g.DrawPath(pen, path);
                    ink = Color.FromArgb(104, 118, 142);
                }
                else if (kind == "primary")
                {
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), hover ? Skin.MixColor(Skin.GoldBright, Color.White, 0.2f) : Skin.GoldBright, Skin.MixColor(Skin.Gold, Skin.GoldDeep, 0.45f), 90f)) g.FillPath(lg, path);
                    using (var pen = new Pen(Color.FromArgb(230, Skin.GoldBright), 1.2f * u)) g.DrawPath(pen, path);
                    ink = Color.FromArgb(40, 24, 8);
                }
                else if (kind == "danger")
                {
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), Color.FromArgb(hover ? 96 : 66, 34, 24, 28), Color.FromArgb(hover ? 62 : 38, 20, 14, 18), 90f)) g.FillPath(lg, path);
                    using (var pen = new Pen(Color.FromArgb(hover ? 220 : 150, 255, 140, 120), 1.2f * u)) g.DrawPath(pen, path);
                    ink = Color.FromArgb(255, 200, 190);
                }
                else
                {
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), hover ? Color.FromArgb(52, Skin.FieldFill) : Color.FromArgb(30, Skin.FieldFill), Color.FromArgb(12, Skin.PanelFill), 90f)) g.FillPath(lg, path);
                    using (var pen = new Pen(Color.FromArgb(hover ? 235 : 130, Skin.Gold), 1.15f * u)) g.DrawPath(pen, path);
                    ink = hover ? Color.FromArgb(255, Skin.MixColor(Skin.GoldBright, Color.White, 0.2f)) : Color.FromArgb(240, Skin.GoldBright);
                }
            }
            using (var b = new SolidBrush(ink))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text, FBtn, b, new RectangleF(r.X + 6f * u, r.Y, r.Width - 12f * u, r.Height), fmt);
        }
        protected void ActionButton(Graphics g, float x, float y, float w, float h, string text, string kind, Action click, bool enabled = true)
        {
            var r = new RectangleF(x, y, w * U, h * U);
            bool hov = enabled && IsHover(r);
            DrawButton(g, r, text, kind, enabled, hov);
            if (enabled) AddHit(r, click);
        }
        protected void Toast(Graphics g, RectangleF r, string msg, bool bad)
        {
            if (string.IsNullOrEmpty(msg)) return;
            using (var b = new SolidBrush(bad ? Color.FromArgb(255, Skin.Pal.Danger) : Color.FromArgb(235, Skin.GoldBright)))
            using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(msg, FSmall, b, r, fmt);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeFonts();
            base.Dispose(disposing);
        }
    }

    // Theme gallery: built-in and user themes, live preview thumbnails, import / export / delete.
    internal sealed class ThemeOverlay : OverlayBase
    {
        int selected, scroll;
        string toast = ""; bool toastBad;
        readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
        public Action<string> Applied;
        float dpiScale;

        public ThemeOverlay(Form host, float dpiScale) : base(host)
        {
            this.dpiScale = dpiScale;
            ThemeStore.Initialize();
            selected = Math.Max(0, ThemeStore.All.FindIndex(t => ReferenceEquals(t, ThemeStore.Current)));
        }
        protected override void PaintContent(Graphics g)
        {
            float u = U, fs = FS;
            var c = Card(1100, 664);
            DrawSheet(g, c, Loc.T("Theme library"), Loc.T("Pick a theme and apply it. Import a .sstheme package to add your own design."));

            float gap = 14f * u, cols = 4f;
            float gx = c.X + 26f * u, gy = c.Y + 90f * u, gw = c.Width - 52f * u, gh = c.Height - 90f * u - 86f * u;
            float cw = (gw - gap * (cols - 1f)) / cols, ch = 236f * u;
            int n = ThemeStore.All.Count, rows = (n + 3) / 4;
            float contentH = rows * ch + Math.Max(0, rows - 1) * gap;
            scroll = (int)Math.Max(0, Math.Min(scroll, contentH - gh));
            var gridClip = new RectangleF(gx, gy, gw, gh);
            g.SetClip(gridClip, CombineMode.Intersect);
            for (int i = 0; i < n; i++)
            {
                var t = ThemeStore.All[i];
                int row = i / 4, col = i % 4;
                var r = new RectangleF(gx + col * (cw + gap), gy + row * (ch + gap) - scroll, cw, ch);
                if (r.Bottom < gy - 6f * u || r.Y > gy + gh + 6f * u) continue;
                bool sel = i == selected, cur = ReferenceEquals(t, ThemeStore.Current), hov = IsHover(r);
                DrawThemeCard(g, r, t, sel, cur, hov);
                int idx = i;
                AddHit(r, () => { selected = idx; toast = ""; Invalidate(); });
            }
            g.ResetClip();
            // thin scroll indicator
            if (contentH > gh + 1f)
            {
                float bh = Math.Max(28f * u, gh * gh / contentH);
                float by = gy + (gh - bh) * (scroll / Math.Max(1f, contentH - gh));
                using (var b = new SolidBrush(Color.FromArgb(120, Skin.Gold))) g.FillRectangle(b, c.Right - 16f * u, by, 3f * u, bh);
            }

            // footer
            float fy = c.Bottom - 58f * u, fh = 36f * u;
            var selTheme = selected >= 0 && selected < ThemeStore.All.Count ? ThemeStore.All[selected] : ThemeStore.Current;
            ActionButton(g, c.X + 26f * u, fy, 134, 36, Loc.T("Apply theme"), "primary", ApplySelected);
            ActionButton(g, c.X + 168f * u, fy, 176, 36, Loc.T("Import theme package…"), "ghost", Import);
            ActionButton(g, c.X + 352f * u, fy, 192, 36, Loc.T("Export editable template…"), "ghost", Export);
            ActionButton(g, c.X + 552f * u, fy, 112, 36, Loc.T("Delete theme"), "danger", Delete, selTheme != null && !selTheme.BuiltIn);
            ActionButton(g, c.Right - 122f * u, fy, 96, 36, Loc.T("Close"), "ghost", () => CloseRequested?.Invoke());
            Toast(g, new RectangleF(c.X + 26f * u, c.Bottom - 86f * u, c.Width - 52f * u, 22f * u), toast, toastBad);
        }

        void DrawThemeCard(Graphics g, RectangleF r, ThemeDef t, bool sel, bool cur, bool hov)
        {
            float u = U, fs = FS;
            using (var path = Skin.Round(r, 12f * u))
            {
                var fill = Skin.MixColor(Color.FromArgb(255, 255, 255), t.Pal.Panel, 0.86f);
                fill = Skin.MixColor(t.Pal.Panel, t.Pal.Legal, 0.25f);
                using (var b = new SolidBrush(Color.FromArgb(235, fill))) g.FillPath(b, path);
                g.SetClip(path, CombineMode.Intersect);
                // preview image (cover crop into the upper part)
                var pr = new RectangleF(r.X + 7f * u, r.Y + 7f * u, r.Width - 14f * u, 118f * u);
                using (var ppath = Skin.Round(pr, 8f * u))
                {
                    var img = Thumb(t);
                    g.SetClip(ppath, CombineMode.Intersect);
                    using (var fb = new LinearGradientBrush(pr, t.Pal.AccentDeep, t.Pal.Legal, 35f)) g.FillRectangle(fb, pr);
                    if (img != null)
                    {
                        float sc = Math.Max(pr.Width / img.Width, pr.Height / img.Height);
                        float dw = img.Width * sc, dh = img.Height * sc;
                        g.DrawImage(img, new RectangleF(pr.X + (pr.Width - dw) / 2f, pr.Y + (pr.Height - dh) / 2f, dw, dh));
                    }
                    // name veil at the bottom of the preview so the card reads like a poster
                    using (var veil = new LinearGradientBrush(new RectangleF(pr.X, pr.Bottom - 46f * u, pr.Width, 46f * u), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(216, t.Pal.Legal), 90f))
                        g.FillRectangle(veil, pr.X, pr.Bottom - 46f * u, pr.Width, 46f * u);
                    g.ResetClip();
                }
                using (var pen = new Pen(Color.FromArgb(110, t.Pal.Accent), 1.0f * u)) using (var pp = Skin.Round(pr, 8f * u)) g.DrawPath(pen, pp);
                if (cur)
                {
                    var badge = new RectangleF(pr.Right - 66f * u, pr.Y + 6f * u, 60f * u, 19f * u);
                    using (var bp = Skin.Round(badge, 9f * u))
                    using (var b = new SolidBrush(Color.FromArgb(225, t.Pal.Accent))) g.FillPath(b, bp);
                    using (var b = new SolidBrush(Color.FromArgb(250, t.Pal.Legal)))
                    using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(Loc.T("In use"), FTiny, b, badge, fmt);
                }
                g.ResetClip();

                using (var b = new SolidBrush(Color.FromArgb(250, t.Pal.Ivory))) g.DrawString(t.Name, FItem, b, r.X + 12f * u, r.Y + 130f * u);
                using (var b = new SolidBrush(Color.FromArgb(200, t.Pal.TextDim)))
                    g.DrawString(t.StyleLabel + " · " + t.LayoutLabel, FTiny, b, r.X + 12f * u, r.Y + 158f * u);
                using (var b = new SolidBrush(Color.FromArgb(230, t.Pal.Accent)))
                    g.DrawString(t.EffectLabel + " · " + Loc.T(t.Particles == "sakura" ? "Sakura petals" : t.Particles == "snow" ? "Falling snow" : t.Particles == "ash" ? "Rising embers" : t.Particles == "none" ? "Still air" : "Drifting sparks"), FTiny, b, r.X + 12f * u, r.Y + 176f * u);
                using (var b = new SolidBrush(Color.FromArgb(150, t.Pal.TextDim)))
                {
                    string author = (string.IsNullOrEmpty(t.Author) ? "SoloStone" : t.Author);
                    g.DrawString((t.BuiltIn ? Loc.T("Built-in") : Loc.T("Custom")) + " · " + author, FTiny, b, r.X + 12f * u, r.Y + 196f * u);
                }
                // swatches
                float swx = r.X + 12f * u, swy = r.Y + 214f * u;
                foreach (var col in new[] { t.Pal.Accent, t.Pal.AccentHi, t.Pal.AccentDeep, t.Pal.Glow, t.Pal.Panel })
                {
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, swx, swy, 9f * u, 9f * u);
                    using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 0.8f * u)) g.DrawEllipse(pen, swx, swy, 9f * u, 9f * u);
                    swx += 13f * u;
                }
            }
            using (var pen = new Pen(sel ? Color.FromArgb(255, Skin.GoldBright) : (hov ? Color.FromArgb(170, Skin.Gold) : Color.FromArgb(90, Skin.Gold)), sel ? 2.6f * u : 1.3f * u))
            using (var path = Skin.Round(sel ? RectangleF.Inflate(r, 1.5f * u, 1.5f * u) : r, 13f * u)) g.DrawPath(pen, path);
        }

        Bitmap Thumb(ThemeDef t)
        {
            if (t == null) return null;
            Bitmap bmp;
            if (thumbs.TryGetValue(t.Id, out bmp)) return bmp;
            try
            {
                if (t.BgData == null) return null;
                using (var ms = new MemoryStream(t.BgData))
                using (var src = new Bitmap(ms))
                {
                    bmp = new Bitmap(480, 280);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        float sc = Math.Max(480f / src.Width, 280f / src.Height);
                        float dw = src.Width * sc, dh = src.Height * sc;
                        g.DrawImage(src, new RectangleF((480 - dw) / 2f, (280 - dh) / 2f, dw, dh));
                    }
                }
                thumbs[t.Id] = bmp;
                return bmp;
            }
            catch { return null; }
        }

        void ApplySelected()
        {
            if (selected < 0 || selected >= ThemeStore.All.Count) return;
            var t = ThemeStore.All[selected];
            ThemeStore.Apply(t);
            Applied?.Invoke(t.Id);
            CloseRequested?.Invoke();
        }
        void Import()
        {
            using (var dlg = new OpenFileDialog { Title = Loc.T("Import theme package"), Filter = Loc.T("SoloStone theme package (*.sstheme;*.zip)|*.sstheme;*.zip"), CheckFileExists = true, Multiselect = false })
            {
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                try
                {
                    var t = ThemeStore.Import(dlg.FileName);
                    selected = ThemeStore.All.IndexOf(t);
                    scroll = Math.Max(0, (selected / 4) * (int)(Math.Round(236f * U + 14f * U)) - (int)(20f * U));
                    toast = Loc.F("Imported “{0}”. Click Apply theme to use it.", t.Name); toastBad = false;
                }
                catch (Exception)
                {
                    toast = Loc.T("Import failed: the theme package is invalid or damaged."); toastBad = true;
                }
                Invalidate();
            }
        }
        void Export()
        {
            if (selected < 0 || selected >= ThemeStore.All.Count) return;
            var t = ThemeStore.All[selected];
            using (var dlg = new SaveFileDialog { Title = Loc.T("Export editable template"), Filter = Loc.T("SoloStone theme package (*.sstheme)|*.sstheme"), DefaultExt = "sstheme", AddExtension = true, OverwritePrompt = true, FileName = t.Id + ".sstheme" })
            {
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                try
                {
                    ThemeStore.ExportTemplate(t, dlg.FileName, t.BuiltIn);
                    toast = Loc.F("Template exported: {0} — edit theme.json / bg.jpg, zip it as .sstheme and import it back.", Path.GetFileName(dlg.FileName)); toastBad = false;
                }
                catch (Exception)
                {
                    toast = Loc.T("Could not write the theme package."); toastBad = true;
                }
                Invalidate();
            }
        }
        void Delete()
        {
            if (selected < 0 || selected >= ThemeStore.All.Count) return;
            var t = ThemeStore.All[selected];
            if (t.BuiltIn) return;
            if (MessageBox.Show(Host, Loc.F("Delete the custom theme “{0}”?", t.Name), Loc.T("Delete theme"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool wasCurrent = ReferenceEquals(t, ThemeStore.Current);
            var bmpThumb = Thumb(t);
            ThemeStore.Delete(t);
            if (thumbs.TryGetValue(t.Id, out bmpThumb) && bmpThumb != null) { try { bmpThumb.Dispose(); } catch { } thumbs.Remove(t.Id); }
            selected = Math.Max(0, Math.Min(selected, ThemeStore.All.Count - 1));
            if (wasCurrent)
            {
                ThemeStore.Apply(ThemeStore.All[0]);
                Applied?.Invoke(ThemeStore.All[0].Id);
            }
            toast = Loc.F("Deleted “{0}”.", t.Name); toastBad = false;
            Invalidate();
        }
        protected override void Wheel(int delta) { scroll -= Math.Sign(delta) * (int)(84f * U); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { foreach (var b in thumbs.Values) { try { if (b != null) b.Dispose(); } catch { } } thumbs.Clear(); }
            base.Dispose(disposing);
        }
    }

    // Save manager: visual slot list, silent switching, new blank save, duplicate, rename.
    internal sealed class SaveOverlay : OverlayBase
    {
        string selectedId = "";
        int scroll;
        string toast = ""; bool toastBad;
        public Action SaveSwitched;
        readonly float dpiScale;

        public SaveOverlay(Form host, float dpiScale) : base(host)
        {
            this.dpiScale = dpiScale;
            ReloadList();
            selectedId = SaveLibrary.ActiveId;
        }
        void ReloadList()
        {
            SaveLibrary.EnsureLoaded();
            SaveLibrary.SnapshotActive();
            foreach (var s in SaveLibrary.Slots) SaveLibrary.RefreshStats(s);
            if (SaveLibrary.Find(selectedId) == null) selectedId = SaveLibrary.ActiveId;
        }
        SaveSlot Selected => SaveLibrary.Find(selectedId);

        protected override void PaintContent(Graphics g)
        {
            float u = U;
            var c = Card(1100, 668);
            DrawSheet(g, c, Loc.T("Save manager"), Loc.T("Switching silently moves save files; a blank slot gets a brand-new profile the next time the game starts."));

            float listX = c.X + 26f * u, listY = c.Y + 92f * u, listW = 512f * u, listH = c.Height - 92f * u - 86f * u;
            float rowH = 84f * u, rowGap = 10f * u;
            var slots = SaveLibrary.Slots;
            float contentH = slots.Count * rowH + Math.Max(0, slots.Count - 1) * rowGap;
            scroll = (int)Math.Max(0, Math.Min(scroll, Math.Max(0, contentH - listH)));
            g.SetClip(new RectangleF(listX, listY, listW, listH), CombineMode.Intersect);
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                var r = new RectangleF(listX, listY + i * (rowH + rowGap) - scroll, listW, rowH);
                if (r.Bottom < listY - 4f * u || r.Y > listY + listH + 4f * u) continue;
                DrawSlotRow(g, r, s, s.Id == selectedId, s.Id == SaveLibrary.ActiveId, IsHover(r));
                string id = s.Id;
                AddHit(r, () => { selectedId = id; toast = ""; Invalidate(); });
            }
            g.ResetClip();
            if (contentH > listH + 1f)
            {
                float bh = Math.Max(28f * u, listH * listH / contentH);
                float by = listY + (listH - bh) * (scroll / Math.Max(1f, contentH - listH));
                using (var b = new SolidBrush(Color.FromArgb(120, Skin.Gold))) g.FillRectangle(b, listX + listW + 5f * u, by, 3f * u, bh);
            }

            // right: detail of the selected slot
            float dx = c.Right - 26f * u - 500f * u, dy = c.Y + 92f * u, dw = 500f * u, dh = c.Height - 92f * u - 86f * u;
            DrawDetail(g, new RectangleF(dx, dy, dw, dh), Selected);

            // footer buttons
            float fy = c.Bottom - 58f * u;
            var sel = Selected;
            bool canSwitch = sel != null && sel.Id != SaveLibrary.ActiveId;
            ActionButton(g, c.X + 26f * u, fy, 152, 36, Loc.T("Switch to this save"), "primary", DoSwitch, canSwitch);
            ActionButton(g, c.X + 190f * u, fy, 136, 36, Loc.T("New blank save"), "ghost", DoNewBlank);
            ActionButton(g, c.X + 338f * u, fy, 144, 36, Loc.T("Duplicate current"), "ghost", DoDuplicate);
            ActionButton(g, c.X + 494f * u, fy, 92, 36, Loc.T("Rename"), "ghost", DoRename, sel != null);
            ActionButton(g, c.Right - 122f * u, fy, 96, 36, Loc.T("Close"), "ghost", () => CloseRequested?.Invoke());
            Toast(g, new RectangleF(c.X + 26f * u, c.Bottom - 86f * u, c.Width - 52f * u, 22f * u), toast, toastBad);
        }

        void DrawSlotRow(Graphics g, RectangleF r, SaveSlot s, bool sel, bool active, bool hov)
        {
            float u = U;
            using (var path = Skin.Round(r, 11f * u))
            {
                using (var b = new SolidBrush(Color.FromArgb(active ? 205 : 150, Skin.FieldFill))) g.FillPath(b, path);
                if (sel)
                {
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), Color.FromArgb(46, Skin.Gold), Color.FromArgb(10, Skin.Gold), 0f)) g.FillPath(lg, path);
                }
                using (var pen = new Pen(sel ? Color.FromArgb(255, Skin.GoldBright) : (hov || active ? Color.FromArgb(190, Skin.Gold) : Color.FromArgb(80, Skin.Gold)), sel ? 2.2f * u : 1.1f * u)) g.DrawPath(pen, path);
            }
            float x = r.X + 16f * u;
            using (var b = new SolidBrush(Color.FromArgb(250, Skin.Ivory))) g.DrawString(s.Name, FItem, b, x, r.Y + 10f * u);
            if (active)
            {
                var sz = g.MeasureString(s.Name, FItem);
                var badge = new RectangleF(x + sz.Width + 10f * u, r.Y + 12f * u, 62f * u, 19f * u);
                using (var bp = Skin.Round(badge, 9f * u))
                using (var b = new SolidBrush(Color.FromArgb(232, Skin.Gold))) g.FillPath(b, bp);
                using (var b = new SolidBrush(Color.FromArgb(250, Skin.LegalFill)))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(Loc.T("In use"), FTiny, b, badge, fmt);
            }
            var st = s.Stats;
            string line2, line3;
            if (st == null || !st.Ok)
            {
                line2 = Loc.T("Empty slot · a new profile is created when the game starts");
                line3 = "";
            }
            else
            {
                string when = s.UpdatedUtc == default(DateTime) ? "" : s.UpdatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                string ladders = AccountStats.LadderShort(st.Standard, Loc.IsChinese) + "   ·   " + AccountStats.LadderShort(st.ClassicLadder, Loc.IsChinese) + "   ·   " + AccountStats.LadderShort(st.WildLadder, Loc.IsChinese);
                line2 = (when.Length > 0 ? when + "   ·   " : "") + ladders + "   ·   " + Loc.T("Collection") + " " + ((int)Math.Round(st.CollectionPct)) + "%";
                line3 = Loc.T("Gold") + " " + st.Gold.ToString("N0", CultureInfo.InvariantCulture) + "   ·   " + Loc.T("Highest class") + " " + st.HighestClass + " Lv" + st.HighestLevel + "   ·   " + Loc.T("Matches") + " " + st.Matches;
            }
            using (var b = new SolidBrush(Color.FromArgb(205, Skin.TextDim)))
                g.DrawString(line2, FSmall, b, x, r.Y + 36f * u);
            if (line3.Length > 0)
                using (var b = new SolidBrush(Color.FromArgb(190, Skin.Gold)))
                    g.DrawString(line3, FTiny, b, x, r.Y + 58f * u);
        }

        void DrawDetail(Graphics g, RectangleF r, SaveSlot s)
        {
            float u = U;
            using (var path = Skin.Round(r, 12f * u))
            {
                using (var b = new SolidBrush(Color.FromArgb(120, Skin.PanelFill))) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(70, Skin.Gold), 1f * u)) g.DrawPath(pen, path);
            }
            if (s == null) return;
            float x = r.X + 20f * u, y = r.Y + 16f * u, w = r.Width - 40f * u;
            using (var b = new SolidBrush(Color.FromArgb(200, Skin.TextDim))) g.DrawString(Loc.T("Selected save"), FTiny, b, x, y);
            using (var b = new SolidBrush(Color.FromArgb(250, Skin.GoldBright))) g.DrawString(s.Name, FBig, b, x, y + 14f * u);
            var st = s.Stats;
            if (st == null || !st.Ok)
            {
                using (var b = new SolidBrush(Color.FromArgb(190, Skin.TextDim)))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Loc.T("Empty slot"), FItem, b, new RectangleF(r.X, r.Y + 120f * u, r.Width, 30f * u), fmt);
                    using (var b2 = new SolidBrush(Color.FromArgb(170, Skin.TextDim)))
                        g.DrawString(Loc.T("A brand-new profile is created the first time the game starts with this slot active."), FSmall, b2, new RectangleF(r.X + 30f * u, r.Y + 156f * u, r.Width - 60f * u, 60f * u));
                }
                return;
            }
            float yy = y + 62f * u;
            // ranked ladders: Standard / Classic / Wild
            float lx = x + 120f * u;
            for (int i = 0; i < st.Ladders.Length; i++)
            {
                var lad = st.Ladders[i];
                Color accent = i == 0 ? Skin.GoldBright : i == 1 ? Skin.Mix(Skin.Cyan, Color.White, 0.14f) : Skin.Tint(255, 150, 230, 150);
                if (i > 0) yy += 25f * u;
                using (var b = new SolidBrush(Color.FromArgb(205, Skin.TextDim))) g.DrawString(Loc.T(lad.Label), FTiny, b, x, yy + 3f * u);
                Color ink = lad.HasState ? accent : Color.FromArgb(170, Skin.TextDim);
                string rankTxt = AccountStats.LadderRank(lad, Loc.IsChinese) + (lad.HasState ? "  " + StarText(lad.Legend ? 3 : AccountStats.RankStars(lad.StarIndex)) : "");
                using (var b = new SolidBrush(ink)) g.DrawString(rankTxt, FItem, b, lx, yy - 2f * u);
                string meta = lad.HasState
                    ? Loc.F("Best {0}", AccountStats.LadderBest(lad, Loc.IsChinese))
                        + (lad.InPlacement ? "  ·  " + Loc.F("Placement {0}/{1}", lad.PlacementGames, AccountStats.PlacementLength)
                            : (lad.StreakWins > 0 ? "  ·  " + Loc.F("Win streak {0}", lad.StreakWins) : (lad.Multiplier > 1 ? "  ·  " + Loc.F("Star bonus ×{0}", lad.Multiplier) : "")))
                        + "  ·  " + Loc.F("Hidden rating {0}", AccountStats.FormatRating(lad.HiddenRating))
                    : Loc.T("No games yet");
                using (var b = new SolidBrush(Color.FromArgb(190, Skin.TextDim)))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(meta, FTiny, b, new RectangleF(lx, yy + 3f * u, r.Right - 20f * u - lx, 16f * u), fmt);
            }
            yy += 30f * u;
            using (var pen = new Pen(Color.FromArgb(50, Skin.Gold), 1f * u)) g.DrawLine(pen, x, yy - 4f * u, r.Right - 20f * u, yy - 4f * u);

            // collection
            using (var b = new SolidBrush(Color.FromArgb(200, Skin.TextDim))) g.DrawString(Loc.T("Card collection"), FTiny, b, x, yy + 2f * u);
            using (var b = new SolidBrush(Color.FromArgb(240, Skin.Ivory))) g.DrawString(((int)Math.Round(st.CollectionPct)) + "%  ·  " + st.Owned + " / " + st.Total, FSemi, b, x + 120f * u, yy);
            var barR = new RectangleF(x, yy + 20f * u, w, 6f * u);
            using (var bp = Skin.Round(barR, 3f * u))
            {
                using (var b = new SolidBrush(Color.FromArgb(120, Skin.FieldFill))) g.FillPath(b, bp);
                float fw = (float)(barR.Width * st.CollectionPct / 100.0);
                if (fw > 2f) using (var fb = Skin.Round(new RectangleF(barR.X, barR.Y, fw, barR.Height), 3f * u)) using (var b = new SolidBrush(Color.FromArgb(255, Skin.GoldBright))) g.FillPath(b, fb);
            }
            yy += 38f * u;
            using (var b = new SolidBrush(Color.FromArgb(200, Skin.TextDim))) g.DrawString(Loc.T("Gold") + " / " + Loc.T("Arcane dust"), FTiny, b, x, yy + 2f * u);
            using (var b = new SolidBrush(Color.FromArgb(240, Skin.Ivory))) g.DrawString(st.Gold.ToString("N0", CultureInfo.InvariantCulture) + "  /  " + st.Dust.ToString("N0", CultureInfo.InvariantCulture), FSemi, b, x + 120f * u, yy);
            yy += 26f * u;
            using (var b = new SolidBrush(Color.FromArgb(200, Skin.TextDim))) g.DrawString(Loc.T("Matches"), FTiny, b, x, yy + 2f * u);
            using (var b = new SolidBrush(Color.FromArgb(240, Skin.Ivory))) g.DrawString(Loc.F("{0} played · {1} won", st.Matches, st.Wins), FSemi, b, x + 120f * u, yy);
            yy += 32f * u;
            using (var pen = new Pen(Color.FromArgb(50, Skin.Gold), 1f * u)) g.DrawLine(pen, x, yy - 4f * u, r.Right - 20f * u, yy - 4f * u);
            using (var b = new SolidBrush(Color.FromArgb(200, Skin.TextDim))) g.DrawString(Loc.T("Class levels"), FTiny, b, x, yy);
            yy += 20f * u;
            // two columns x six rows
            float colW = w / 2f, rowH2 = 24f * u;
            for (int i = 0; i < st.Classes.Count && i < 12; i++)
            {
                var cs = st.Classes[i];
                float cx = x + (i / 6) * colW, cy = yy + (i % 6) * rowH2;
                bool top = cs.Level >= Math.Max(2, st.HighestLevel) && st.HighestLevel > 1;
                using (var b = new SolidBrush(Color.FromArgb(225, top ? Skin.GoldBright : Skin.TextBody))) g.DrawString(cs.Name, FSmall, b, cx, cy + 2f * u);
                using (var b = new SolidBrush(Color.FromArgb(235, top ? Skin.GoldBright : Skin.Gold))) g.DrawString("Lv" + cs.Level, FSemi, b, cx + colW - 84f * u, cy);
                var pr = new RectangleF(cx + colW - 134f * u, cy + 7f * u, 42f * u, 4f * u);
                using (var b = new SolidBrush(Color.FromArgb(120, Skin.FieldFill))) g.FillRectangle(b, pr);
                using (var b = new SolidBrush(Color.FromArgb(230, top ? Skin.GoldBright : Skin.Gold))) g.FillRectangle(b, pr.X, pr.Y, pr.Width * cs.Pct / 100f, pr.Height);
            }
        }
        string StarText(int n) => n <= 0 ? "" : new string('★', n) + new string('☆', Math.Max(0, 3 - n));

        void DoSwitch()
        {
            var sel = Selected;
            if (sel == null || sel.Id == SaveLibrary.ActiveId) return;
            if (SaveLibrary.GameRunning()) { toast = Loc.T("Quit the game first, then switch saves."); toastBad = true; Invalidate(); return; }
            if (MessageBox.Show(Host, Loc.F("Switch to “{0}”?\n\nThe current save is archived silently first; the next game launch will use the selected save.", sel.Name), Loc.T("Switch to this save"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string name = sel.Name;
            string err = SaveLibrary.SwitchTo(sel.Id);
            if (err.Length != 0) { toast = err; toastBad = true; Invalidate(); return; }
            ReloadList();
            selectedId = sel.Id;
            toast = Loc.F("Switched to “{0}”. It takes effect the next time the game starts.", name); toastBad = false;
            SaveSwitched?.Invoke();
            Invalidate();
        }
        void DoNewBlank()
        {
            string def = SaveLibrary.NextName(Loc.T("New save"));
            using (var dlg = new NameDialog(Loc.T("New blank save"), def, dpiScale))
            {
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                var s = SaveLibrary.NewBlank(dlg.Value);
                selectedId = s.Id;
                ReloadList();
                toast = Loc.F("Created blank slot “{0}”. Switch to it and start the game to create a brand-new profile.", s.Name); toastBad = false;
            }
            Invalidate();
        }
        void DoDuplicate()
        {
            SaveLibrary.SnapshotActive();
            var a = SaveLibrary.Find(SaveLibrary.ActiveId);
            string baseName = a != null ? a.Name : Loc.T("My save");
            string def = SaveLibrary.NextName(Loc.F("{0} copy", baseName));
            using (var dlg = new NameDialog(Loc.T("Duplicate current save"), def, dpiScale))
            {
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                var s = SaveLibrary.DuplicateActive(dlg.Value);
                selectedId = s.Id;
                ReloadList();
                toast = Loc.F("Copied the current save to “{0}”.", s.Name); toastBad = false;
            }
            Invalidate();
        }
        void DoRename()
        {
            var sel = Selected;
            if (sel == null) return;
            using (var dlg = new NameDialog(Loc.T("Rename save"), sel.Name, dpiScale))
            {
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                string old = sel.Name;
                SaveLibrary.Rename(sel, dlg.Value);
                ReloadList();
                toast = Loc.F("Renamed “{0}” to “{1}”.", old, sel.Name); toastBad = false;
            }
            Invalidate();
        }
        protected override void Wheel(int delta) { scroll -= Math.Sign(delta) * (int)(64f * U); }
    }
}