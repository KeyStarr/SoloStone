using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Xml;

namespace SoloStone
{
    internal sealed class ClassStat
    {
        public string Hero = "", Name = "", Short = "";
        public long Xp; public int Level = 1; public int Pct;    // progress towards the next level, 0..100
    }

    // One ranked ladder (Standard / Classic / Wild) as stored in LadderState / ClassicLadderState / WildLadderState.
    internal sealed class LadderStat
    {
        public string Label = "", Key = "";
        public bool HasState;                                 // false when the save has no node (format never played)
        public int StarIndex, BestStarIndex, PlacementGames, Multiplier, StreakWins;
        public double HiddenRating = 1400;                    // LadderRules.StartRating when the node is absent
        public bool LegendReached;
        public bool Legend => LegendReached || StarIndex >= AccountStats.LegendIndex;
        public int Best => Math.Max(BestStarIndex, StarIndex);
        public bool InPlacement => PlacementGames < AccountStats.PlacementLength;
    }

    // Read-only summary of one SoloStone profile, built from saves\profiles.xml + profiles\<id>\profile.xml.
    internal sealed class AccountStats
    {
        public const int PlacementLength = 10;
        public bool Ok; public string Error = "";
        public string SlotName = "", SlotId = "";
        public long Gold, Dust; public int Matches, Wins, Losses;
        public List<ClassStat> Classes = new List<ClassStat>();
        public int StarIndex, ClassicStarIndex, ClassicPlacementGames; public bool HasClassic;
        public LadderStat Standard = new LadderStat { Key = "standard", Label = "Standard" };
        public LadderStat ClassicLadder = new LadderStat { Key = "classic", Label = "Classic" };
        public LadderStat WildLadder = new LadderStat { Key = "wild", Label = "Wild" };
        public LadderStat[] Ladders => new[] { Standard, ClassicLadder, WildLadder };
        public int Owned, Total = CardCatalog.Fallback;
        public int HighestLevel = 1; public string HighestClass = "";
        public double CollectionPct => Total <= 0 ? 0 : Math.Min(100.0, Owned * 100.0 / Total);

        static readonly int[] Thresholds = { 0, 40, 90, 160, 250, 360, 490, 640, 810, 1000, 1300, 1610, 1930, 2250, 2580, 2920, 3260, 3610, 3970, 4340, 4720, 5100, 5490, 5890, 6290, 6700, 7120, 7550, 7990, 8430, 8880, 9340, 9800, 10270, 10750, 11240, 11740, 12240, 12750, 13270, 13790, 14320, 14860, 15410, 15970, 16530, 17100, 17680, 18260, 18850, 19450, 20060, 20680, 21300, 21930, 22570, 23210, 23860, 24520, 25190 };
        static readonly string[] HeroOrder = { "HERO_08", "HERO_04", "HERO_09", "HERO_01", "HERO_06", "HERO_05", "HERO_03", "HERO_02", "HERO_07", "HERO_10", "HERO_11" };
        static readonly string[] Leagues = { "Bronze", "Silver", "Gold", "Platinum", "Diamond" };
        public const int LegendIndex = 150;

        public static int LevelOf(long xp)
        {
            int lv = 1;
            for (int i = 1; i < Thresholds.Length; i++) if (xp >= Thresholds[i]) lv = i + 1;
            return lv;
        }
        public static int LevelProgress(long xp)
        {
            int lv = LevelOf(xp);
            if (lv >= Thresholds.Length) return 100;
            long lo = Thresholds[lv - 1], hi = Thresholds[lv];
            return (int)Math.Max(0, Math.Min(100, (xp - lo) * 100 / Math.Max(1, hi - lo)));
        }
        // Mirrors LadderRules.RankName / LocalProfile.RankName.
        public static string RankName(int stars, bool chinese)
        {
            if (stars >= LegendIndex) return Loc.T("Legend");
            string league = Leagues[Math.Max(0, Math.Min(4, stars / 30))];
            int tier = 10 - stars % 30 / 3;
            string ln = chinese ? Loc.T("Rank:" + league) : league;
            return ln + " " + tier;
        }
        public static int RankStars(int stars) => stars >= LegendIndex ? 0 : stars % 3;
        public static string FormatRating(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture);
        public static string LadderRank(LadderStat l, bool chinese) => l == null ? "" : (l.HasState ? RankName(l.StarIndex, chinese) : Loc.T("Unranked"));
        public static string LadderBest(LadderStat l, bool chinese) => l == null || !l.HasState ? "—" : RankName(l.Best, chinese);
        // Short status chip for one ladder: placement progress, legend, streak or star bonus; empty once settled.
        public static string LadderTag(LadderStat l)
        {
            if (l == null) return "";
            if (!l.HasState) return Loc.T("Not played");
            if (l.Legend) return Loc.T("Legend");
            if (l.InPlacement) return Loc.F("Placement {0}/{1}", l.PlacementGames, PlacementLength);
            if (l.StreakWins > 0) return Loc.F("Win streak {0}", l.StreakWins);
            if (l.Multiplier > 1) return Loc.F("Star bonus ×{0}", l.Multiplier);
            return "";
        }
        public static string LadderMeta(LadderStat l, bool chinese)
        {
            if (l == null || !l.HasState) return Loc.T("No games yet");
            return Loc.F("Best {0}", LadderBest(l, chinese)) + "  ·  " + Loc.F("MMR {0}", FormatRating(l.HiddenRating));
        }
        public static string LadderShort(LadderStat l, bool chinese) => l == null ? "" : Loc.T(l.Label) + " " + LadderRank(l, chinese);
        public static string HeroName(string hero) => hero == "HERO_08" ? "Mage" : hero == "HERO_04" ? "Paladin" : hero == "HERO_09" ? "Priest" : hero == "HERO_01" ? "Warrior" : hero == "HERO_06" ? "Druid" : hero == "HERO_05" ? "Hunter" : hero == "HERO_03" ? "Rogue" : hero == "HERO_02" ? "Shaman" : hero == "HERO_07" ? "Warlock" : hero == "HERO_11" ? "Death Knight" : hero == "HERO_10" ? "Demon Hunter" : hero;
        static readonly Dictionary<string, string> ShortZh = new Dictionary<string, string> { { "HERO_08", "法师" }, { "HERO_04", "圣骑" }, { "HERO_09", "牧师" }, { "HERO_01", "战士" }, { "HERO_06", "德鲁" }, { "HERO_05", "猎人" }, { "HERO_03", "潜行" }, { "HERO_02", "萨满" }, { "HERO_07", "术士" }, { "HERO_10", "恶魔" }, { "HERO_11", "死骑" } };
        static readonly Dictionary<string, string> ShortEn = new Dictionary<string, string> { { "HERO_08", "MAG" }, { "HERO_04", "PAL" }, { "HERO_09", "PRI" }, { "HERO_01", "WAR" }, { "HERO_06", "DRU" }, { "HERO_05", "HUN" }, { "HERO_03", "ROG" }, { "HERO_02", "SHA" }, { "HERO_07", "WLK" }, { "HERO_10", "DH" }, { "HERO_11", "DK" } };

        static string Text(XmlNode n, string path) { var c = n != null ? n.SelectSingleNode(path) : null; return c != null ? (c.InnerText ?? "").Trim() : ""; }
        static int Int(string s) { int v; return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static long Long(string s) { long v; return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static double Double(string s, double fallback) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback; }

        // Mirrors LocalProfileData: Standard = LadderState, Classic = ClassicLadderState, Wild = WildLadderState.
        // A missing node means the format was never played; the game then treats it as LadderRules.Fresh().
        static LadderStat ReadLadder(XmlNode root, string nodeName, string key, string label)
        {
            var l = new LadderStat { Key = key, Label = label };
            var n = root != null ? root.SelectSingleNode(nodeName) : null;
            if (n == null) return l;
            l.HasState = true;
            l.StarIndex = Int(Text(n, "StarIndex"));
            l.BestStarIndex = Int(Text(n, "BestStarIndex"));
            l.PlacementGames = Int(Text(n, "PlacementGames"));
            l.Multiplier = Int(Text(n, "Multiplier"));
            l.StreakWins = Int(Text(n, "StreakWins"));
            l.LegendReached = string.Equals(Text(n, "LegendReached"), "true", StringComparison.OrdinalIgnoreCase);
            l.HiddenRating = Double(Text(n, "HiddenRating"), 1400);
            return l;
        }

        public static AccountStats Load(string savesDir)
        {
            var st = new AccountStats();
            try
            {
                if (string.IsNullOrEmpty(savesDir) || !Directory.Exists(savesDir)) { st.Error = Loc.T("No save data yet"); return st; }
                string catalog = Path.Combine(savesDir, "profiles.xml");
                string id = "";
                if (File.Exists(catalog))
                {
                    var cat = new XmlDocument { XmlResolver = null };
                    using (var s = new FileStream(catalog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) cat.Load(s);
                    id = Text(cat.DocumentElement, "SelectedId");
                    foreach (XmlNode slot in cat.SelectNodes("//ProfileSlot"))
                    {
                        if (Text(slot, "Id") == id) st.SlotName = Text(slot, "Name");
                        if (string.IsNullOrEmpty(id) && string.IsNullOrEmpty(st.SlotId)) { st.SlotId = Text(slot, "Id"); st.SlotName = Text(slot, "Name"); }
                    }
                }
                if (string.IsNullOrEmpty(id)) id = st.SlotId;
                string profDir = Directory.Exists(Path.Combine(savesDir, "profiles")) ? Path.Combine(savesDir, "profiles", id) : null;
                if (id.Length == 0 || profDir == null)
                {
                    var dirs = profDir != null ? Directory.GetDirectories(profDir) : Directory.GetDirectories(Path.Combine(savesDir, "profiles"));
                    if (dirs.Length > 0) profDir = dirs[0];
                }
                string prof = profDir != null ? Path.Combine(profDir, "profile.xml") : null;
                if (prof == null || !File.Exists(prof)) { st.Error = Loc.T("No save data yet"); return st; }
                st.SlotId = id;
                var doc = new XmlDocument { XmlResolver = null };
                using (var s = new FileStream(prof, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) doc.Load(s);
                var root = doc.DocumentElement;
                st.Gold = Long(Text(root, "GoldBalance"));
                st.Dust = Long(Text(root, "DustBalance"));
                st.StarIndex = Int(Text(root, "LadderState/StarIndex"));
                st.ClassicStarIndex = Int(Text(root, "ClassicLadderState/StarIndex"));
                st.ClassicPlacementGames = Int(Text(root, "ClassicLadderState/PlacementGames"));
                st.HasClassic = root.SelectSingleNode("ClassicLadderState") != null;
                st.Standard = ReadLadder(root, "LadderState", "standard", "Standard");
                st.ClassicLadder = ReadLadder(root, "ClassicLadderState", "classic", "Classic");
                st.WildLadder = ReadLadder(root, "WildLadderState", "wild", "Wild");

                foreach (XmlNode m in root.SelectNodes("Matches/LocalMatchRecord"))
                {
                    string r = Text(m, "Result");
                    if (r.Length == 0) continue;
                    st.Matches++;
                    if (r == "Won") st.Wins++; else if (r == "Lost") st.Losses++;
                }

                var xp = new Dictionary<string, long>();
                foreach (XmlNode c in root.SelectNodes("ClassXp/LocalClassXp")) xp[Text(c, "Hero")] = Long(Text(c, "Xp"));
                foreach (var hero in HeroOrder)
                {
                    long v; xp.TryGetValue(hero, out v);
                    var cs = new ClassStat { Hero = hero, Xp = v, Level = LevelOf(v), Pct = LevelProgress(v), Name = Loc.T(HeroName(hero)), Short = Loc.IsChinese ? ShortZh[hero] : ShortEn[hero] };
                    st.Classes.Add(cs);
                    if (cs.Level > st.HighestLevel || (cs.Level == st.HighestLevel && v > 0 && st.HighestClass.Length == 0)) { st.HighestLevel = cs.Level; st.HighestClass = cs.Name; }
                }
                if (st.HighestLevel < 2) { st.HighestLevel = 1; st.HighestClass = st.Classes[0].Name; }

                var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (XmlNode c in root.SelectNodes("Collection/LocalCardCount")) { string cid = Text(c, "Id"); if (cid.Length > 0) owned.Add(cid); }
                foreach (XmlNode c in root.SelectNodes("CoreGrants/LocalCardCount")) { string cid = Text(c, "Id"); if (cid.Length > 0) owned.Add(cid); }
                st.Owned = owned.Count;
                st.Total = CardCatalog.FullCardCount;   // full collection of the installed game build (never the old hard-coded 538)
                st.Ok = true;
                return st;
            }
            catch (Exception)
            {
                st.Error = Loc.T("Save data could not be read");
                return st;
            }
        }
    }

    // Compact "account profile" card: collection ring, ladder rank, currency and all 11 class levels.
    internal sealed class AccountCard : Control
    {
        public float U = 1f, FS = 1f;
        public Action<Graphics> Backdrop;
        public AccountStats Stats;
        Font fLabel, fName, fBig, fSmall, fTiny, fPct, fChip, fChipLv, fVal, fTag, fTagR, fRank;
        public AccountCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }
        public void SetMetrics(float u, float fs)
        {
            U = u; FS = fs;
            DisposeFonts();
            fLabel = Skin.UiSemi(8.4f * fs); fName = Skin.Ui(8.2f * fs); fBig = Skin.Serif(15.5f * fs);
            fSmall = Skin.Ui(7.9f * fs); fTiny = Skin.Ui(6.9f * fs); fPct = Skin.UiSemi(11.5f * fs);
            fChip = Skin.UiSemi(6.9f * fs); fChipLv = Skin.UiSemi(8.4f * fs);
            fVal = Skin.UiSemi(9.2f * fs); fTag = Skin.UiSemi(7.7f * fs); fTagR = Skin.Ui(7.1f * fs); fRank = Skin.Serif(14.2f * fs);
        }
        void DisposeFonts() { foreach (var f in new[] { fLabel, fName, fBig, fSmall, fTiny, fPct, fChip, fChipLv, fVal, fTag, fTagR, fRank }) { try { if (f != null) f.Dispose(); } catch { } } }
        protected override void Dispose(bool disposing) { if (disposing) DisposeFonts(); base.Dispose(disposing); }
        public void Refresh(AccountStats s) { Stats = s; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Backdrop != null) Backdrop(g); else g.Clear(Skin.LegalFill);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float u = U <= 0 ? 1f : U;
            float w = Width, h = Height;
            if (w < 40 || h < 30 || fBig == null) return;
            var card = new RectangleF(1.2f * u, 1.2f * u, w - 2.4f * u, h - 2.4f * u);
            float rad = 13f * u;

            // glass card
            using (var back = new SolidBrush(Color.FromArgb(196, Skin.PanelFill)))
            using (var path = Skin.Round(card, rad))
            {
                g.FillPath(back, path);
                g.SetClip(path, CombineMode.Intersect);
                using (var lg = new LinearGradientBrush(new RectangleF(card.X, card.Y, card.Width, 44f * u), Color.FromArgb(40, Skin.Gold), Color.FromArgb(0, Skin.Gold), 90f))
                    g.FillRectangle(lg, card.X, card.Y, card.Width, 44f * u);
                // slow moving sheen along the top rim
                float t = (float)((Skin.Phase * 0.20) % 1.0);
                float bx = card.X - 120f * u + t * (card.Width + 240f * u);
                using (var sheen = new LinearGradientBrush(new RectangleF(bx, card.Y, 120f * u, 2.4f * u), Color.FromArgb(0, Skin.GoldBright), Color.FromArgb(190, Skin.GoldBright), 0f))
                {
                    var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.5f, 1f };
                    cb.Colors = new[] { Color.FromArgb(0, Skin.GoldBright), Color.FromArgb(200, Skin.GoldBright), Color.FromArgb(0, Skin.GoldBright) };
                    sheen.InterpolationColors = cb;
                    g.FillRectangle(sheen, bx, card.Y, 120f * u, 2.4f * u);
                }
                g.ResetClip();
                using (var pen = new Pen(Color.FromArgb(150, Skin.Gold), 1.4f * u)) g.DrawPath(pen, path);
            }
            // corner gems
            Skin.DrawDiamond(g, card.X + 9f * u, card.Y + 9f * u, 2.4f * u, Color.FromArgb(235, Skin.GoldBright), Color.FromArgb(150, Skin.GoldDeep));
            Skin.DrawDiamond(g, card.Right - 9f * u, card.Y + 9f * u, 2.4f * u, Color.FromArgb(235, Skin.GoldBright), Color.FromArgb(150, Skin.GoldDeep));

            // header
            float padX = 16f * u;
            string head = Loc.IsChinese ? "账号档案" : "ACCOUNT PROFILE";
            Skin.DrawTracked(g, head, fLabel, new SolidBrush(Color.FromArgb(238, Skin.GoldBright)), padX, card.Y + 16f * u, Loc.IsChinese ? 1.6f * u : 1.4f * u);
            var st = Stats;
            if (st != null && st.Ok && !string.IsNullOrEmpty(st.SlotName))
            {
                string nm = st.SlotName;
                using (var b = new SolidBrush(Color.FromArgb(200, Skin.TextDim)))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(nm, fName, b, new RectangleF(card.X + 120f * u, card.Y + 5f * u, card.Width - 120f * u - padX - 10f * u, 22f * u), fmt);
            }
            using (var pen = new Pen(Color.FromArgb(70, Skin.Gold), 1f * u)) g.DrawLine(pen, card.X + padX, card.Y + 29f * u, card.Right - padX, card.Y + 29f * u);

            if (st == null || !st.Ok)
            {
                using (var b = new SolidBrush(Color.FromArgb(190, Skin.TextDim)))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Loc.T("No save data yet"), fBig, b, new RectangleF(card.X, card.Y + 30f * u, card.Width, (card.Height - 30f * u) * 0.55f), fmt);
                    string hint = Loc.T("Your account data appears here once a save exists.");
                    using (var fmt2 = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                        g.DrawString(hint, fSmall, b, new RectangleF(card.X + 20f * u, card.Y + 30f * u + (card.Height - 30f * u) * 0.58f, card.Width - 40f * u, 40f * u), fmt2);
                }
                return;
            }

            // ---- top row: collection ring + matches + currencies ----
            float ringCx = card.X + 45f * u, ringCy = card.Y + 62f * u, ringR = 20f * u;
            using (var bgPen = new Pen(Color.FromArgb(110, Skin.FieldFill), 5.2f * u)) g.DrawEllipse(bgPen, ringCx - ringR, ringCy - ringR, ringR * 2f, ringR * 2f);
            using (var arcPen = new Pen(Color.FromArgb(255, Skin.GoldBright), 5.2f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                using (var glow = new Pen(Color.FromArgb(60, Skin.Gold), 10f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    try { if (st.CollectionPct > 0.5) g.DrawArc(glow, ringCx - ringR, ringCy - ringR, ringR * 2f, ringR * 2f, -90f, (float)(360.0 * st.CollectionPct / 100.0)); } catch { }
                }
                try { if (st.CollectionPct > 0.5) g.DrawArc(arcPen, ringCx - ringR, ringCy - ringR, ringR * 2f, ringR * 2f, -90f, (float)(Math.Min(359.9, 360.0 * st.CollectionPct / 100.0))); } catch { }
            }
            using (var b = new SolidBrush(Color.FromArgb(250, Skin.Ivory)))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(((int)Math.Round(st.CollectionPct)) + "%", fPct, b, new RectangleF(ringCx - ringR, ringCy - ringR, ringR * 2f, ringR * 2f), fmt);
            float tx0 = card.X + 73f * u;
            using (var b = new SolidBrush(Color.FromArgb(205, Skin.TextDim))) g.DrawString(Loc.T("Card collection"), fTiny, b, tx0, card.Y + 44f * u);
            using (var b = new SolidBrush(Color.FromArgb(245, Skin.Ivory))) g.DrawString(st.Owned + " / " + st.Total, fVal, b, tx0, card.Y + 55f * u);
            var cbar = new RectangleF(tx0, card.Y + 75f * u, 62f * u, 3.4f * u);
            using (var bp = Skin.Round(cbar, 1.7f * u))
            {
                using (var b = new SolidBrush(Color.FromArgb(140, Skin.FieldFill))) g.FillPath(b, bp);
                float fw = (float)(cbar.Width * st.CollectionPct / 100.0);
                if (fw > 1.5f) using (var fb = Skin.Round(new RectangleF(cbar.X, cbar.Y, fw, cbar.Height), 1.7f * u)) using (var b = new SolidBrush(Color.FromArgb(255, Skin.GoldBright))) g.FillPath(b, fb);
            }

            // matches summary
            float mx0 = card.X + 172f * u;
            using (var b = new SolidBrush(Color.FromArgb(205, Skin.TextDim))) g.DrawString(Loc.T("Matches"), fTiny, b, mx0, card.Y + 44f * u);
            using (var b = new SolidBrush(Color.FromArgb(240, Skin.Ivory))) g.DrawString(Loc.F("{0} played · {1} won", st.Matches, st.Wins), fSmall, b, mx0, card.Y + 56f * u);

            // currencies (right)
            float rx = card.X + card.Width - padX - 170f * u;
            DrawCurrency(g, rx, card.Y + 52f * u, Loc.T("Gold"), st.Gold.ToString("N0", CultureInfo.InvariantCulture), Skin.Tint(255, 255, 208, 100), fSmall, fChipLv, u);
            DrawCurrency(g, rx + 90f * u, card.Y + 52f * u, Loc.T("Arcane dust"), st.Dust.ToString("N0", CultureInfo.InvariantCulture), Skin.Cyan, fSmall, fChipLv, u);

            // ---- ranked ladders: Standard / Classic / Wild ----
            float tgap = 8f * u, tileY = card.Y + 92f * u, tileH = 60f * u;
            float tileW = (card.Width - padX * 2f - tgap * 2f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                var lad = i == 0 ? st.Standard : i == 1 ? st.ClassicLadder : st.WildLadder;
                DrawLadderTile(g, new RectangleF(card.X + padX + i * (tileW + tgap), tileY, tileW, tileH), lad, i, u);
            }

            // ---- classes row ----
            float rowY = card.Y + 158f * u, gap = 4f * u;
            float cw = (card.Width - padX * 2f - gap * 10f) / 11f, chh = 27f * u;
            for (int i = 0; i < st.Classes.Count && i < 11; i++)
            {
                var c = st.Classes[i];
                var r = new RectangleF(card.X + padX + i * (cw + gap), rowY, cw, chh);
                bool top = c.Level >= Math.Max(2, st.HighestLevel) && st.HighestLevel > 1;
                using (var p = Skin.Round(r, 6f * u))
                {
                    if (top)
                    {
                        using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Skin.Mix(Skin.GoldBright, Color.White, 0.15f), Skin.Mix(Skin.Gold, Skin.GoldDeep, 0.35f), 90f)) g.FillPath(lg, p);
                        using (var pen = new Pen(Color.FromArgb(220, Skin.GoldBright), 1f * u)) g.DrawPath(pen, p);
                    }
                    else
                    {
                        using (var b = new SolidBrush(Color.FromArgb(150, Skin.FieldFill))) g.FillPath(b, p);
                        using (var pen = new Pen(Color.FromArgb(80, Skin.Gold), 1f * u)) g.DrawPath(pen, p);
                    }
                }
                Color ink = top ? Color.FromArgb(38, 22, 8) : Color.FromArgb(205, Skin.TextDim);
                Color inkLv = top ? Color.FromArgb(42, 22, 4) : Color.FromArgb(235, Skin.Gold);
                using (var b = new SolidBrush(ink))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(c.Short, fChip, b, new RectangleF(r.X, r.Y + 1f * u, r.Width, 11f * u), fmt);
                using (var b = new SolidBrush(inkLv))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString("Lv" + c.Level, fChipLv, b, new RectangleF(r.X, r.Y + 11f * u, r.Width, 15f * u), fmt);
            }
        }

        // One ladder tile: format label + status chip, rank + star pips, best rank + hidden rating.
        void DrawLadderTile(Graphics g, RectangleF r, LadderStat l, int idx, float u)
        {
            if (l == null) return;
            Color accent = idx == 0 ? Skin.GoldBright : idx == 1 ? Skin.Mix(Skin.Cyan, Color.White, 0.14f) : Skin.Tint(255, 150, 230, 150);
            int alphaBg = l.HasState ? 150 : 90;
            using (var path = Skin.Round(r, 8f * u))
            {
                using (var b = new SolidBrush(Color.FromArgb(alphaBg, Skin.FieldFill))) g.FillPath(b, path);
                using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height), Color.FromArgb(l.HasState ? 34 : 14, accent), Color.FromArgb(2, accent), 90f)) g.FillPath(lg, path);
                var old = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var sb = new SolidBrush(Color.FromArgb(l.HasState ? 225 : 110, accent))) g.FillRectangle(sb, r.X, r.Y, 2.6f * u, r.Height);
                g.Restore(old);
                using (var pen = new Pen(Color.FromArgb(l.HasState ? 105 : 55, accent), 1f * u)) g.DrawPath(pen, path);
            }
            float tx = r.X + 11f * u;
            // line 1: format label (left) + status chip (right)
            Skin.DrawTracked(g, Loc.T(l.Label), fTag, new SolidBrush(Color.FromArgb(l.HasState ? 245 : 155, accent)), tx, r.Y + 6f * u, 1.3f * u);
            string tag = AccountStats.LadderTag(l);
            if (tag.Length > 0)
            {
                Color tc = !l.HasState ? Color.FromArgb(155, Skin.TextDim) : l.InPlacement ? Color.FromArgb(240, Skin.WarningText) : Color.FromArgb(235, Skin.Gold);
                using (var b = new SolidBrush(tc))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(tag, fTagR, b, new RectangleF(tx, r.Y + 5.5f * u, r.Right - tx - 8f * u, 13f * u), fmt);
            }
            // line 2: rank name + star pips
            Color rankInk = l.HasState ? accent : Color.FromArgb(175, Skin.TextDim);
            using (var b = new SolidBrush(rankInk)) g.DrawString(AccountStats.LadderRank(l, Loc.IsChinese), fRank, b, tx - 1f * u, r.Y + 17f * u);
            if (l.HasState)
            {
                int stars = l.Legend ? 3 : AccountStats.RankStars(l.StarIndex);
                float py = r.Y + 31f * u;
                for (int k = 0; k < 3; k++)
                {
                    float px = r.Right - 12f * u - (2 - k) * 11.5f * u;
                    DrawStar(g, px, py, 4.6f * u, k < stars, accent);
                }
            }
            // line 3: best rank + rating (or "no games yet"), clipped to the tile so long localisations never spill over
            using (var b = new SolidBrush(Color.FromArgb(195, Skin.TextDim)))
            using (var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(AccountStats.LadderMeta(l, Loc.IsChinese), fTiny, b, new RectangleF(tx, r.Y + 43f * u, r.Right - tx - 8f * u, 12f * u), fmt);
        }

        void DrawCurrency(Graphics g, float x, float y, string label, string value, Color icon, Font small, Font big, float u)
        {
            using (var b = new SolidBrush(icon)) g.FillEllipse(b, x, y + 3.5f * u, 9f * u, 9f * u);
            using (var b = new SolidBrush(Color.FromArgb(180, Skin.TextDim))) g.DrawString(label, small, b, x + 13f * u, y - 2f * u);
            using (var b = new SolidBrush(Color.FromArgb(245, Skin.Ivory))) g.DrawString(value, big, b, x + 13f * u, y + 9f * u);
        }

        void DrawStar(Graphics g, float cx, float cy, float r, bool filled, Color? tint = null)
        {
            float u = U <= 0 ? 1f : U;
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2 + i * Math.PI / 5;
                float rr = (i % 2 == 0) ? r : r * 0.45f;
                pts[i] = new PointF(cx + (float)Math.Cos(ang) * rr, cy + (float)Math.Sin(ang) * rr);
            }
            Color fill = tint ?? Skin.GoldBright;
            Color rim = tint ?? Skin.Gold;
            if (filled) { using (var b = new SolidBrush(Color.FromArgb(255, fill))) g.FillPolygon(b, pts); }
            using (var p = new Pen(Color.FromArgb(200, rim), 1f * u)) g.DrawPolygon(p, pts);
        }
    }
}