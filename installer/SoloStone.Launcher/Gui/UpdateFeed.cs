using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;

namespace SoloStone
{
    // One entry of the official GitHub release feed (releases.atom, no API key, no rate limit).
    public sealed class FeedRelease
    {
        public string Title = "", Tag = "", Version = "", Url = "";
        public DateTimeOffset Published;
        public List<string> Lines = new List<string>();
    }

    public static class ReleaseFeed
    {
        public const string FeedUrl = "https://github.com/KeyStarr/SoloStone/releases.atom";
        public const string ReleasesUrl = "https://github.com/KeyStarr/SoloStone/releases";

        // The feed is downloaded by WindowsLauncherOps.FetchReleaseFeedText (the window code's one
        // network entry); this file only parses text, so it stays free of any network reference.
        static string HtmlDecode(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&#39;", "'").Replace("&#x27;", "'").Replace("&nbsp;", "\u00a0").Replace("&amp;", "&");
            s = Regex.Replace(s, @"&#x([0-9a-fA-F]+);", m => {
                int v;
                return int.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v > 0 && v <= 0x10FFFF && (v < 0xD800 || v > 0xDFFF) ? char.ConvertFromUtf32(v) : m.Value;
            });
            return Regex.Replace(s, @"&#([0-9]+);", m => {
                int v;
                return int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v > 0 && v <= 0x10FFFF && (v < 0xD800 || v > 0xDFFF) ? char.ConvertFromUtf32(v) : m.Value;
            });
        }

        public static List<FeedRelease> Parse(string atom)
        {
            var list = new List<FeedRelease>();
            if (string.IsNullOrEmpty(atom)) return list;
            try
            {
                var doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.LoadXml(atom);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("a", "http://www.w3.org/2005/Atom");
                foreach (XmlNode node in doc.SelectNodes("//a:entry", ns))
                {
                    var r = new FeedRelease();
                    var title = node.SelectSingleNode("a:title", ns);
                    var updated = node.SelectSingleNode("a:updated", ns);
                    var link = node.SelectSingleNode("a:link[@rel='alternate']/@href", ns) ?? node.SelectSingleNode("a:link/@href", ns);
                    var content = node.SelectSingleNode("a:content", ns);
                    r.Title = title != null ? HtmlDecode(title.InnerText ?? "").Trim() : "";
                    r.Url = link != null ? (link.Value ?? "").Trim() : "";
                    DateTimeOffset when;
                    if (updated != null && DateTimeOffset.TryParse(updated.InnerText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out when)) r.Published = when;
                    int tagAt = r.Url.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
                    if (tagAt >= 0) r.Tag = r.Url.Substring(tagAt + 5).Trim('/');
                    r.Version = r.Tag.TrimStart('v', 'V');
                    if (string.IsNullOrEmpty(r.Title)) r.Title = "SoloStone " + r.Version;
                    r.Lines = HtmlToLines(content != null ? content.InnerText : "");
                    // Keep the panel light: at most ~7000 characters of notes per release.
                    var clipped = new List<string>(); int chars = 0; bool cut = false;
                    foreach (var line in r.Lines)
                    {
                        if (chars + line.Length > 7000) { cut = true; break; }
                        clipped.Add(line); chars += line.Length;
                    }
                    if (cut) clipped.Add("…");
                    r.Lines = clipped;
                    if (!string.IsNullOrEmpty(r.Version) || !string.IsNullOrEmpty(r.Title)) list.Add(r);
                }
            }
            catch (Exception) { return new List<FeedRelease>(); }
            return list;
        }

        static List<string> HtmlToLines(string html)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(html)) return lines;
            string s = HtmlDecode(html);
            s = Regex.Replace(s, @"<h[1-6][^>]*>", "\n## ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</h[1-6]>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li[^>]*>", "\n• ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</li>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</p>|<br\s*/?>|</ul>|</ol>|</div>|</blockquote>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = HtmlDecode(s).Replace('\u00a0', ' ').Replace("\r", "");
            foreach (string raw in s.Split('\n'))
            {
                string t = Regex.Replace(raw, @"[ \t]+", " ").Trim();
                if (t.Length == 0 || t == "•" || t == "##") continue;
                if (t.StartsWith("• ", StringComparison.Ordinal)) t = "• " + t.Substring(2).Trim();
                lines.Add(t);
            }
            return lines;
        }
    }

    // Translucent "official updates" glass card on the empty left side of the launcher.
    // Everything is owner-drawn over the scene slice behind it (Backdrop).
    internal sealed class NewsPanel : Control
    {
        public float U = 1f, Fs = 1f;
        public Action<Graphics> Backdrop;
        public Action RefreshRequested;
        public Action<string> OpenUrl;
        public string CurrentVersion = "";
        public List<FeedRelease> Releases;
        public bool Loading, Failed;
        public DateTime? UpdatedAt;

        Font fHead, fRefresh, fTitle, fBadge, fDate, fBody, fHeading;
        readonly List<Font> owned = new List<Font>();
        readonly List<NoteItem> items = new List<NoteItem>();
        float _contentH, _scrollY;
        RectangleF _notesRect, _refreshRect, _linkRect, _notesClip;
        bool _hoverRefresh, _hoverLink;
        string _wrapKey = "";
        string _linkUrl;

        struct NoteItem { public string Text; public bool Heading, Bullet; public float X, Y, W, H; }

        public NewsPanel()
        {
            Name = "launcher.news";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Skin.LegalFill; TabStop = false;
        }

        public void SetMetrics(float u, float fs)
        {
            if (Math.Abs(u - U) < 0.0001f && Math.Abs(fs - Fs) < 0.0001f && fBody != null) return;
            U = u; Fs = fs;
            foreach (var f in owned) { try { f.Dispose(); } catch { } }
            owned.Clear();
            fHead = Keep(Skin.UiSemi(7.4f * fs));
            fRefresh = Keep(Skin.UiSemi(7.6f * fs));
            fTitle = Keep(Skin.Serif(14.2f * fs));
            fBadge = Keep(Skin.UiSemi(7.1f * fs));
            fDate = Keep(Skin.Ui(8.1f * fs));
            fBody = Keep(Skin.Ui(8.7f * fs));
            fHeading = Keep(Skin.Serif(9.8f * fs));
            _wrapKey = "";
            Invalidate();
        }
        Font Keep(Font f) { owned.Add(f); return f; }

        public void SetReleases(List<FeedRelease> list, DateTime when)
        {
            Releases = list; Loading = false; Failed = false; UpdatedAt = when; _scrollY = 0; _wrapKey = "";
            Invalidate();
        }
        public void SetLoading()
        {
            Loading = true; Failed = false; _wrapKey = "";
            Invalidate();
        }
        public void SetFailed()
        {
            Loading = false; Failed = true;
            Invalidate();
        }

        FeedRelease Latest => Releases != null && Releases.Count > 0 ? Releases[0] : null;

        bool NewerAvailable
        {
            get
            {
                var r = Latest;
                try { return r != null && SemVer.Valid(r.Version) && SemVer.Valid(CurrentVersion) && SemVer.Newer(r.Version, CurrentVersion); }
                catch { return false; }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) foreach (var f in owned) { try { f.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        // ---- geometry ----
        void Rebuild()
        {
            float u = U <= 0 ? 1f : U;
            int availPx = Math.Max(40, Width - (int)Math.Round(52f * u) - (int)Math.Round(10f * u));
            var r = Latest;
            string key = Width + "|" + (r == null ? "" : r.Title + r.Version) + "|" + (r == null ? 0 : r.Lines.Count) + "|" + (int)(Fs * 1000);
            if (key == _wrapKey) return;
            _wrapKey = key;
            items.Clear(); _contentH = 0f;
            if (r == null || fBody == null) return;
            float y = 0f;
            float bulletIndent = 13f * u;
            foreach (string raw in r.Lines)
            {
                string text = raw;
                bool heading = text.StartsWith("## ", StringComparison.Ordinal);
                bool bullet = text.StartsWith("• ", StringComparison.Ordinal);
                if (heading) text = text.Substring(3).Trim();
                else if (bullet) text = text.Substring(2).Trim();
                if (text.Length == 0) continue;
                Font f = heading ? fHeading : fBody;
                float x = heading ? 0f : bulletIndent;
                float w = Math.Max(30f, availPx - x);
                int measuredW = (int)Math.Floor(w);
                Size sz = TextRenderer.MeasureText(text, f, new Size(measuredW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                float h = sz.Height + (heading ? 5f * u : 3f * u);
                items.Add(new NoteItem { Text = text, Heading = heading, Bullet = bullet, X = x, Y = y, W = w, H = sz.Height });
                y += h + (heading && items.Count > 1 ? 3f * u : 0f);
            }
            _contentH = y;
        }

        public bool NeedsTick => Loading || Releases == null;

        // ---- painting ----
        protected override void OnPaint(PaintEventArgs e)
        {
            if (U <= 0) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (Backdrop != null) Backdrop(g); else g.Clear(Skin.LegalFill);
            float u = U, w = Width, h = Height;
            if (w < 40 || h < 40) return;

            // translucent obsidian glass
            var outer = Skin.Round(new RectangleF(1.5f * u, 1.5f * u, w - 3f * u, h - 3f * u), 15f * u);
            using (var lg = new LinearGradientBrush(new RectangleF(0, 0, w, h), Skin.Tint(168,9,14,27), Skin.Tint(140,5,8,16), 90f))
                g.FillPath(lg, outer);
            g.SetClip(outer, CombineMode.Intersect);
            using (var sheen = new LinearGradientBrush(new RectangleF(0, 0, w, 78f * u), Skin.Tint(34,126,176,255), Skin.Tint(0,126,176,255), 90f))
                g.FillRectangle(sheen, 0, 0, w, 78f * u);
            using (var bottom = new LinearGradientBrush(new RectangleF(0, h - 64f * u, w, 64f * u), Skin.Tint(0,0,0,0), Skin.Tint(88,0,0,0), 90f))
                g.FillRectangle(bottom, 0, h - 64f * u, w, 64f * u);
            g.ResetClip();

            using (var pen = new Pen(Skin.Tint(140,214,176,106), 1.5f * u)) g.DrawPath(pen, outer);
            using (var inner = Skin.Round(new RectangleF(7f * u, 7f * u, w - 14f * u, h - 14f * u), 10.5f * u))
            using (var pen = new Pen(Skin.Tint(46,230,196,130), 1f * u)) g.DrawPath(pen, inner);

            // moving glint along the top edge
            float t = (float)((Skin.Phase * 0.22) % 1.0);
            float gw = 150f * u;
            float gx = -gw + t * (w + gw);
            g.SetClip(Skin.Round(new RectangleF(8f * u, 1.5f * u, w - 16f * u, 4f * u), 2f * u), CombineMode.Intersect);
            using (var gl = new LinearGradientBrush(new RectangleF(gx, 0, gw, 1f), Color.Transparent, Color.Transparent, 0f))
            {
                var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.5f, 1f };
                cb.Colors = new[] { Skin.Tint(0,255,236,180), Skin.Tint(220,255,240,196), Skin.Tint(0,255,236,180) };
                gl.InterpolationColors = cb;
                g.FillRectangle(gl, gx, 1.5f * u, gw, 3f * u);
            }
            g.ResetClip();

            // corner filigree
            DrawCorner(g, 9f * u, 9f * u, 1f, 1f, 24f * u, u);
            DrawCorner(g, w - 9f * u, 9f * u, -1f, 1f, 24f * u, u);
            DrawCorner(g, 9f * u, h - 9f * u, 1f, -1f, 24f * u, u);
            DrawCorner(g, w - 9f * u, h - 9f * u, -1f, -1f, 24f * u, u);

            float padL = 26f * u, padR = 26f * u;

            // header: title + refresh
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            string head = Loc.T("Official updates · GitHub");
            bool cjk = Loc.IsChinese;
            float headTrack = (cjk ? 1.6f : 2.2f) * u;
            float hh = g.MeasureString("Ag", fHead).Height;
            using (var headBrush = new SolidBrush(Skin.Tint(224,208,174,118)))
                Skin.DrawTracked(g, head, fHead, headBrush, padL, 27f * u, headTrack);

            string refreshLabel = Loading ? Loc.T("Fetching official releases from GitHub…") : Loc.T("Refresh");
            if (Loading && Releases != null) refreshLabel = Loc.T("Refresh");
            float rw = TextRenderer.MeasureText(refreshLabel, fRefresh, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            _refreshRect = new RectangleF(w - padR - rw - 10f * u, 14f * u, rw + 10f * u, 26f * u);
            Color rc = Loading ? Skin.TextMute : (_hoverRefresh ? Skin.Tint(255,255,244,214) : Skin.Tint(255,214,184,122));
            TextRenderer.DrawText(g, refreshLabel, fRefresh, Rectangle.Round(new RectangleF(_refreshRect.X, _refreshRect.Y, _refreshRect.Width, _refreshRect.Height)), rc,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (_hoverRefresh && !Loading)
            {
                using (var pen = new Pen(Skin.Tint(160,255,232,176), Math.Max(1f, 1f * u)))
                    g.DrawLine(pen, _refreshRect.Right - rw - 1f * u, _refreshRect.Y + _refreshRect.Height - 5f * u, _refreshRect.Right - 1f * u, _refreshRect.Y + _refreshRect.Height - 5f * u);
            }
            // header hairline
            float hy = 44f * u;
            using (var lg = new LinearGradientBrush(new RectangleF(padL - 2f * u, hy - 0.75f * u, w - padL - padR + 4f * u, 1.5f * u), Skin.Tint(0,214,176,106), Skin.Tint(0,214,176,106), 0f))
            {
                var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.5f, 1f };
                cb.Colors = new[] { Skin.Tint(20,214,176,106), Skin.Tint(150,230,198,128), Skin.Tint(20,214,176,106) };
                lg.InterpolationColors = cb;
                g.FillRectangle(lg, padL - 2f * u, hy - 0.75f * u, w - padL - padR + 4f * u, 1.5f * u);
            }
            Skin.DrawDiamond(g, w / 2f, hy, 3.2f * u, Skin.Tint(240,234,200,132), Skin.Tint(160,70,44,12));

            _linkRect = RectangleF.Empty; _linkUrl = null;
            var latest = Latest;
            if (latest == null)
            {
                // loading or failed (no data yet)
                string msg = Failed ? Loc.T("Couldn't reach GitHub. Check your connection.") : Loc.T("Fetching official releases from GitHub…");
                int mw = (int)(w - padL - padR);
                Size ms = TextRenderer.MeasureText(msg, fBody, new Size(mw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                float cy = 56f * u + (h - 56f * u - 52f * u) / 2f;
                float my = cy - (Failed ? 22f * u : 0f);
                if (!Failed) DrawSpinner(g, w / 2f, my, 13f * u);
                TextRenderer.DrawText(g, msg, fBody, Rectangle.Round(new RectangleF(padL, my + (Failed ? 0 : 26f * u), mw, ms.Height + 4f * u)),
                    Failed ? Skin.Tint(255,255,196,170) : Skin.TextDim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                string link = Loc.T("Open GitHub ↗");
                float lw = TextRenderer.MeasureText(link, fRefresh, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                var lr = new RectangleF((w - lw) / 2f - 6f * u, my + 44f * u, lw + 12f * u, 26f * u);
                _linkRect = lr; _linkUrl = ReleaseFeed.ReleasesUrl;
                TextRenderer.DrawText(g, link, fRefresh, Rectangle.Round(lr), _hoverLink ? Skin.Tint(255,255,244,214) : Skin.Gold,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                if (_hoverLink) DrawUnderline(g, lr, lw, u);
                return;
            }

            // ---- latest release header ----
            bool newer = NewerAvailable;
            string badge = newer ? Loc.T("New version available") : Loc.T("Up to date");
            float bw = TextRenderer.MeasureText(badge, fBadge, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + 18f * u;
            float bh = 21f * u;
            var badgeRect = new RectangleF(w - padR - bw, 57f * u, bw, bh);
            using (var bp = Skin.Round(badgeRect, bh / 2f))
            {
                if (newer)
                {
                    using (var b = new LinearGradientBrush(new RectangleF(badgeRect.X, badgeRect.Y - 1, badgeRect.Width, badgeRect.Height + 2), Skin.Tint(255,255,238,190), Skin.Tint(255,206,156,72), 90f)) g.FillPath(b, bp);
                    using (var pen = new Pen(Skin.Tint(235,255,244,210), 1f * u)) g.DrawPath(pen, bp);
                    TextRenderer.DrawText(g, badge, fBadge, Rectangle.Round(badgeRect), Skin.Tint(255,46,26,6),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
                else
                {
                    using (var b = new SolidBrush(Skin.Tint(255,34,44,66))) g.FillPath(b, bp);
                    using (var pen = new Pen(Skin.Tint(120,130,152,186), 1f * u)) g.DrawPath(pen, bp);
                    TextRenderer.DrawText(g, badge, fBadge, Rectangle.Round(badgeRect), Skin.Tint(255,166,180,204),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            }
            // latest title
            string titleText = latest.Title;
            var titleRect = new RectangleF(padL, 52f * u, Math.Max(40f, badgeRect.X - padL - 10f * u), 32f * u);
            TextRenderer.DrawText(g, titleText, fTitle, Rectangle.Round(new RectangleF(titleRect.X, titleRect.Y + 1.6f * u, titleRect.Width, titleRect.Height)), Skin.Tint(120,0,0,0),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, titleText, fTitle, Rectangle.Round(titleRect), Skin.Tint(255,255,236,188),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            // date (+ tag)
            string dateLine = Loc.Date(latest.Published);
            if (!string.IsNullOrEmpty(latest.Version)) dateLine += "  ·  v" + latest.Version;
            TextRenderer.DrawText(g, dateLine, fDate, Rectangle.Round(new RectangleF(padL, 84f * u, w - padL - padR, 18f * u)), Skin.TextDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // divider ornament
            float oy = 107f * u;
            float half = (w - padL - padR) / 2f - 14f * u;
            using (var lg = new LinearGradientBrush(new RectangleF(padL, oy - 0.5f * u, half, 1f * u), Skin.Tint(0,214,176,106), Skin.Tint(120,226,194,126), 0f))
                g.FillRectangle(lg, padL, oy - 0.5f * u, half, 1f * u);
            using (var lg = new LinearGradientBrush(new RectangleF(w - padL - half, oy - 0.5f * u, half, 1f * u), Skin.Tint(120,226,194,126), Skin.Tint(0,214,176,106), 0f))
                g.FillRectangle(lg, w - padL - half, oy - 0.5f * u, half, 1f * u);
            Skin.DrawDiamond(g, w / 2f, oy, 2.8f * u, Skin.Tint(230,232,198,130), Color.Transparent);

            // ---- notes (clipped, scrollable) ----
            float notesTop = 114f * u, notesBottom = h - 44f * u;
            float notesLeft = padL, notesRight = w - padR - 8f * u;
            _notesRect = new RectangleF(notesLeft, notesTop, notesRight - notesLeft, Math.Max(10f, notesBottom - notesTop));
            _notesClip = _notesRect;
            Rebuild();
            float maxScroll = Math.Max(0f, _contentH - _notesRect.Height);
            if (_scrollY > maxScroll) _scrollY = maxScroll; if (_scrollY < 0f) _scrollY = 0f;

            g.SetClip(_notesRect, CombineMode.Intersect);
            if (items.Count == 0)
            {
                TextRenderer.DrawText(g, Loc.T("No release notes for this version."), fBody, Rectangle.Round(new RectangleF(_notesRect.X, _notesRect.Y, _notesRect.Width, 30f * u)), Skin.TextMute,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
            }
            foreach (var it in items)
            {
                float iy = _notesRect.Y + it.Y - _scrollY;
                // TextRenderer paints through GDI and ignores the GDI+ clip above, so only fully visible items are drawn;
                // the bottom fade + scrollbar show that more notes are available below.
                if (iy < _notesRect.Y - 0.5f) continue;
                if (iy + it.H > _notesRect.Bottom + 0.5f) break;
                if (it.Heading)
                {
                    TextRenderer.DrawText(g, it.Text, fHeading, Rectangle.Round(new RectangleF(_notesRect.X + it.X, iy, it.W, it.H + 4f * u)), Skin.Tint(255,244,216,158),
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                }
                else
                {
                    if (it.Bullet)
                        Skin.DrawDiamond(g, _notesRect.X + 4.6f * u, iy + 0.52f * fBody.GetHeight() + 1f * u, 2.7f * u, Skin.Tint(230,222,182,110), Color.Transparent);
                    TextRenderer.DrawText(g, it.Text, fBody, Rectangle.Round(new RectangleF(_notesRect.X + it.X, iy, it.W, it.H + 3f * u)), Skin.Tint(255,216,224,239),
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                }
            }
            g.ResetClip();

            // soft fade at the bottom edge of the notes area when more text is hidden below
            if (maxScroll > 0f)
            {
                var fade = new RectangleF(_notesRect.X, _notesRect.Bottom - 18f * u, _notesRect.Width, 18f * u);
                using (var lg = new LinearGradientBrush(new RectangleF(fade.X, fade.Y - 1f, 1f, fade.Height + 2f), Skin.Tint(0,8,12,22), Skin.Tint(190,8,12,22), 90f)) g.FillRectangle(lg, fade);
                float trackX = w - padR - 2.5f * u, trackY = notesTop, trackH = _notesRect.Height;
                using (var tb = new SolidBrush(Skin.Tint(34,214,176,106))) g.FillRectangle(tb, trackX, trackY, 2f * u, trackH);
                float thumbH = Math.Max(26f * u, trackH * (_notesRect.Height / Math.Max(_notesRect.Height, _contentH)));
                float thumbY = trackY + (trackH - thumbH) * (_scrollY / Math.Max(1f, maxScroll));
                using (var tb = new SolidBrush(Skin.Tint(200,226,190,122))) g.FillRectangle(tb, trackX - 0.5f * u, thumbY, 3f * u, thumbH);
            }

            // ---- footer: full release notes link + updated time ----
            string linkText = Loc.T("View full release notes ↗");
            float ltw = TextRenderer.MeasureText(linkText, fRefresh, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            var linkRect = new RectangleF(padL - 2f * u, h - 38f * u, ltw + 12f * u, 24f * u);
            _linkRect = linkRect; _linkUrl = !string.IsNullOrEmpty(latest.Url) ? latest.Url : ReleaseFeed.ReleasesUrl;
            TextRenderer.DrawText(g, linkText, fRefresh, Rectangle.Round(linkRect), _hoverLink ? Skin.Tint(255,255,246,214) : Skin.Tint(255,232,198,130),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (_hoverLink) DrawUnderline(g, linkRect, ltw, u);
            if (UpdatedAt.HasValue)
            {
                string upd = Loc.F("Updated at {0}", Loc.Time(UpdatedAt.Value));
                TextRenderer.DrawText(g, upd, fDate, Rectangle.Round(new RectangleF(w - padR - 150f * u, h - 36f * u, 150f * u, 22f * u)), Skin.TextMute,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        static void DrawUnderline(Graphics g, RectangleF r, float textW, float u)
        {
            using (var pen = new Pen(Skin.Tint(170,255,236,186), Math.Max(1f, 1f * u)))
                g.DrawLine(pen, r.X + 2f * u, r.Bottom - 4.5f * u, r.X + 2f * u + Math.Min(textW, r.Width - 4f * u), r.Bottom - 4.5f * u);
        }

        void DrawSpinner(Graphics g, float cx, float cy, float radius)
        {
            float t = (float)(Skin.Phase * 0.9);
            using (var pen = new Pen(Skin.Tint(120,214,176,106), Math.Max(1.6f, 2.2f * U)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, cx - radius, cy - radius, radius * 2f, radius * 2f, (t * 130f) % 360f, 110f);
            }
            using (var pen = new Pen(Skin.Tint(70,230,198,128), Math.Max(1f, 1.2f * U)))
                g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2f, radius * 2f);
        }

        static void DrawCorner(Graphics g, float x, float y, float sx, float sy, float len, float u)
        {
            using (var pen = new Pen(Skin.Tint(200,238,202,132), 1.6f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, x, y, x + sx * len, y);
                g.DrawLine(pen, x, y, x, y + sy * len);
            }
            Skin.DrawDiamond(g, x + sx * 5f * u, y + sy * 5f * u, 2.4f * u, Skin.Tint(240,244,214,156), Skin.Tint(150,70,44,12));
        }

        // ---- interaction ----
        void UpdateHover(Point p)
        {
            bool hr = _refreshRect.Contains(p) && !Loading;
            bool hl = !_linkRect.IsEmpty && _linkRect.Contains(p);
            if (hr != _hoverRefresh || hl != _hoverLink)
            {
                _hoverRefresh = hr; _hoverLink = hl;
                Cursor = (hr || hl) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); UpdateHover(e.Location); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverRefresh = _hoverLink = false; Cursor = Cursors.Default; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (_refreshRect.Contains(e.Location) && !Loading) { RefreshRequested?.Invoke(); return; }
            if (!_linkRect.IsEmpty && _linkRect.Contains(e.Location) && !string.IsNullOrEmpty(_linkUrl)) OpenUrl?.Invoke(_linkUrl);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_contentH <= _notesRect.Height) return;
            _scrollY -= Math.Sign(e.Delta) * 56f * U;
            float maxScroll = Math.Max(0f, _contentH - _notesRect.Height);
            if (_scrollY < 0f) _scrollY = 0f; if (_scrollY > maxScroll) _scrollY = maxScroll;
            // snap to item boundaries so the first visible note always starts flush with the top of the viewport
            if (_scrollY > 0f && _scrollY < maxScroll)
            {
                float best = 0f, bestD = float.MaxValue;
                foreach (var it in items) { float d = Math.Abs(it.Y - _scrollY); if (d < bestD) { bestD = d; best = it.Y; } }
                _scrollY = best;
            }
            Invalidate();
        }
    }
}