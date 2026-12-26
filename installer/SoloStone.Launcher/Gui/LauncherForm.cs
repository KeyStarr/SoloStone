using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStone
{
    // The window behind the shortcut: versions, update status, Play, Roll back, the updates switch and Uninstall.
    // Same controls, names and behaviour as the stock window; only the look is a grand, gilded hall.
    internal sealed class LauncherForm : Form
    {
        readonly WindowsLauncherOps ops; readonly LauncherModel model; readonly LauncherRunner runner;

        // ---- skinned surface ----
        readonly GlassPanel panel = new GlassPanel();
        readonly NewsPanel news = new NewsPanel();
        readonly AccountCard account = new AccountCard { Name = "launcher.account" };
        SkinButton themeButton, savesButton;
        OverlayBase overlay;
        readonly Stack stack = new Stack("launcher.body");
        readonly CrestView crest = new CrestView { Name = "launcher.icon" };
        readonly WordmarkLabel title = new WordmarkLabel { Name = "launcher.title", Text = Texts.AppName, AutoSize = false, UseMnemonic = false };
        readonly ChromeButton minButton = new ChromeButton { Name = "chrome.minimize" }, closeButton = new ChromeButton { Name = "chrome.close", IsClose = true };
        readonly SkinFooter footer = new SkinFooter { Name = "launcher.footer" };
        readonly LegalPanel legal = new LegalPanel();
        readonly Ornament sep1 = new Ornament { Name = "launcher.sep1" }, sep2 = new Ornament { Name = "launcher.sep2" };
        readonly Label fanNotice = new Label { Name = "launcher.fan-notice", AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter, BackColor = Skin.LegalFill, ForeColor = Skin.Tint(255,112,124,146) };
        readonly LinkLabel freeNotice;

        // ---- launcher content (same names and roles as before) ----
        readonly WrapText tested = new WrapText("launcher.tested"), yours = new WrapText("launcher.yours"), release = new WrapText("launcher.release");
        readonly WrapText headline = new WrapText("launcher.verdict"), detail = new WrapText("launcher.detail");
        readonly SkinCheck accept = new SkinCheck("launcher.accept", Texts.PlayWarning);
        readonly WrapText update = new WrapText("launcher.update");
        Font updateStatusFont, updateOfferFont;
        readonly SkinProgress bar = new SkinProgress { Name = "launcher.progress" };
        readonly SkinButton skip = new SkinButton("launcher.skip", Texts.Skip, SkinButtonKind.Ghost), installUpdate = new SkinButton("launcher.update-confirm", Texts.InstallUpdate, SkinButtonKind.Primary),
            updateNow = new SkinButton("launcher.update-now", Texts.UpdateNow, SkinButtonKind.Primary), later = new SkinButton("launcher.update-later", Texts.Later, SkinButtonKind.Ghost),
            skipVersion = new SkinButton("launcher.update-skip-version", Texts.SkipVersion, SkinButtonKind.Ghost);
        readonly FlowLayoutPanel updateButtons = new FlowLayoutPanel { Name = "launcher.update-buttons" };
        readonly WrapText notice = new WrapText("launcher.message");
        readonly WrapText protection = new WrapText("launcher.protection");
        readonly SkinButton changeProtection = new SkinButton("launcher.change-protection", Texts.UseSandbox, SkinButtonKind.Ghost);
        readonly SkinCheck switchBox = new SkinCheck("launcher.updates-switch", Texts.UpdatesSwitch);
        readonly SkinRow upgradeRow = new SkinRow("upgrade.path", "upgrade.browse", Texts.FolderBrowse);
        readonly SkinButton upgradeRecheck = new SkinButton("upgrade.recheck", Texts.Recheck, SkinButtonKind.Ghost);
        readonly WrapText upgradeStatus = new WrapText("upgrade.status");
        readonly SkinCheck upgradeAccept = new SkinCheck("upgrade.accept", Texts.AcceptWarning);
        readonly FlowLayoutPanel upgradeButtons = new FlowLayoutPanel { Name = "upgrade.buttons" };
        readonly SkinButton upgradeGo = new SkinButton("upgrade.go", Texts.UpgradeClientGo, SkinButtonKind.Primary), upgradeCancel = new SkinButton("upgrade.cancel", Texts.Cancel, SkinButtonKind.Ghost);
        readonly WrapText uninstallText = new WrapText("uninstall.text") { Visible = false };
        readonly SkinCheck deleteSaves = new SkinCheck("uninstall.delete-saves", Texts.UninstallSaves);
        readonly FlowLayoutPanel uninstallButtons = new FlowLayoutPanel { Name = "uninstall.buttons" };
        readonly SkinButton uninstallGo = new SkinButton("uninstall.go", Texts.UninstallGo, SkinButtonKind.Danger), uninstallKeep = new SkinButton("uninstall.keep", Texts.UninstallKeep, SkinButtonKind.Ghost);
        readonly SkinButton play = new SkinButton("launcher.play", Texts.Play, SkinButtonKind.Hero), rollback = new SkinButton("launcher.rollback", Texts.RollBack, SkinButtonKind.Ghost),
            restore = new SkinButton("launcher.restore-backup", Texts.RestoreBackup, SkinButtonKind.Ghost),
            backupSaves = new SkinButton("launcher.backup-saves", Texts.BackUpSaves, SkinButtonKind.Ghost), restoreSaves = new SkinButton("launcher.restore-saves", Texts.RestoreSaves, SkinButtonKind.Ghost),
            upgradeClient = new SkinButton("launcher.upgrade-client", Texts.UpgradeClient, SkinButtonKind.Ghost), deleteClientBackup = new SkinButton("launcher.delete-backup", Texts.DeleteClientBackup, SkinButtonKind.Ghost),
            firewall = new SkinButton("launcher.firewall", Texts.FixFirewall, SkinButtonKind.Ghost), uninstall = new SkinButton("launcher.uninstall", Texts.Uninstall, SkinButtonKind.Link);

        readonly SkinButton[] pillButtons;
        readonly SkinCheck[] checkBoxes;
        readonly System.Windows.Forms.Timer retryTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 40 };
        readonly CancellationTokenSource skipUpdate = new CancellationTokenSource();
        CancellationTokenSource applying, upgrading;
        bool updating, confirmingUninstall, retrying;
        internal string UninstallerPath;
        internal bool DeleteSavesChosen;
        internal int ExitCode => model.ExitCode;

        // ---- metrics, scene and animation ----
        float _u = 1f, _fs = 1f, _dpiScale = 1f;
        int _ox, _oy, _sceneMargin;
        Bitmap _scene;
        Ember[] _embers;
        readonly List<Font> _allFonts = new List<Font>();
        Font _bodyFont, _smallFont, _legalFont, _headlineFont, _offerFont, _btnFont, _boxFont, _heroFont, _titleFont;
        struct Ember { public float x, speed, sway, swaySpeed, size, drift, phase, alpha; public int tint; }

        internal LauncherForm(WindowsLauncherOps ops, bool warningPreAccepted) {
            this.ops = ops;
            ThemeStore.Initialize();
            model = new LauncherModel(warningPreAccepted);
            runner = new LauncherRunner(model, ops, a => Ui.Post(this, () => { a(); Render(); }));
            themeButton = new SkinButton("launcher.theme-library", Loc.T("Theme library"), SkinButtonKind.Ghost);
            savesButton = new SkinButton("launcher.save-manager", Loc.T("Save manager"), SkinButtonKind.Ghost);
            pillButtons = new[] { skip, installUpdate, updateNow, later, skipVersion, changeProtection, upgradeRecheck, upgradeGo, upgradeCancel, uninstallGo, uninstallKeep, rollback, restore, backupSaves, restoreSaves, upgradeClient, deleteClientBackup, firewall, uninstall, themeButton, savesButton };
            checkBoxes = new[] { accept, upgradeAccept, deleteSaves, switchBox };
            footer.BackColor = Skin.BarFill; legal.BackColor = Skin.LegalFill;
            fanNotice.SetText(Texts.FanNotice);
            // The notices keep their official roles: the fan notice is always shown, and the anti-scam link is docked
            // to the bottom strip. Skinned layout groups them in LegalPanel (the classic order was
            // Controls.Add(footer); Controls.Add(freeNotice); Controls.Add(header);) so they survive every status change.
            foreach (var c in new Control[] { uninstallButtons, fanNotice }) c.TabStop = false;

            Icon = Ui.AppIcon(); Name = "launcher"; Text = Texts.AppName; StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None; KeyPreview = true; MaximizeBox = false;
            BackColor = Skin.LegalFill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            freeNotice = new LinkLabel {
                Name = "launcher.free-notice", Text = Texts.FreeNotice, Dock = DockStyle.Bottom, AutoSize = false, UseMnemonic = false,
                BackColor = Skin.LegalFill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Skin.Tint(255,138,150,174),
                LinkArea = new LinkArea(Texts.FreeNoticePrefix.Length, Texts.ProjectLinkText.Length),
                LinkColor = Skin.Tint(255,228,192,122), ActiveLinkColor = Skin.Tint(255,255,238,190), VisitedLinkColor = Skin.Tint(255,228,192,122)
            };
            freeNotice.LinkClicked += (s, e) => {
                try { Process.Start(new ProcessStartInfo(Texts.ProjectUrl) { UseShellExecute = true })?.Dispose(); }
                catch (Win32Exception) {
                    model.Info(Loc.F("Could not open the browser. Visit {0}", Texts.ProjectUrl));
                    Render();
                }
            };

            // text blocks sit on the flat obsidian panel
            foreach (var w in new[] { tested, yours, release, headline, detail, update, notice, protection, upgradeStatus, uninstallText }) {
                w.BackColor = Skin.PanelFill; w.ForeColor = Skin.TextBody; w.MaxHeight = 220;
            }
            tested.ForeColor = yours.ForeColor = release.ForeColor = Skin.TextDim;
            // opaque backgrounds for everything that lives inside the dark strips (play stays transparent over the artwork)
            foreach (var b in pillButtons) if (b != play && b.Parent != footer) b.BackColor = Skin.PanelFill;
            foreach (var c in checkBoxes) c.BackColor = Skin.PanelFill;
            foreach (var b in new Control[] { firewall, backupSaves, restoreSaves, restore, deleteClientBackup, upgradeClient, rollback, themeButton, savesButton }) b.BackColor = Skin.BarFill;

            foreach (var f in new[] { updateButtons, upgradeButtons, uninstallButtons }) {
                f.AutoSize = true; f.AutoSizeMode = AutoSizeMode.GrowAndShrink; f.WrapContents = true;
                f.BackColor = Skin.PanelFill; f.Margin = Padding.Empty; f.Padding = Padding.Empty;
            }
            updateButtons.Controls.AddRange(new Control[] { skip, updateNow, later, skipVersion, installUpdate });
            upgradeButtons.Controls.AddRange(new Control[] { upgradeGo, upgradeRecheck, upgradeCancel });
            uninstallButtons.Controls.AddRange(new Control[] { uninstallGo, uninstallKeep });

            foreach (var b in new Control[] { firewall, backupSaves, restoreSaves, restore, deleteClientBackup, upgradeClient, rollback, themeButton, savesButton }) footer.Controls.Add(b);

            stack.Controls.AddRange(new Control[] { headline, tested, yours, release, sep1, detail, accept, update, bar, updateButtons, notice, protection, changeProtection,
                upgradeRow, upgradeStatus, upgradeAccept, upgradeButtons, switchBox, sep2, uninstall, uninstallText, deleteSaves, uninstallButtons });
            stack.BackColor = Skin.PanelFill; stack.Dock = DockStyle.Fill;
            stack.HandleCreated += (s, e) => Skin.DarkScroll(stack);
            stack.Paint += (s, e) => DrawWatermark(e.Graphics, stack.ClientSize);
            panel.Controls.Add(stack);

            legal.Fan = fanNotice; legal.Free = freeNotice;
            freeNotice.Dock = DockStyle.None; // LegalPanel places both notices itself
            legal.Controls.Add(fanNotice); legal.Controls.Add(freeNotice);
            legal.Dock = DockStyle.Bottom; footer.Dock = DockStyle.Bottom;

            // The hero plaque and the GitHub feed card sit straight on the artwork: each paints the scene slice behind it.
            play.BackColor = Skin.LegalFill;
            play.Backdrop = g => DrawSceneSlice(g, play);
            news.BackColor = Skin.LegalFill;
            news.Backdrop = g => DrawSceneSlice(g, news);
            news.RefreshRequested = StartFeed;
            news.OpenUrl = OpenExternal;
            account.BackColor = Skin.LegalFill;
            account.Backdrop = g => DrawSceneSlice(g, account);

            Controls.Add(account); Controls.Add(news); Controls.Add(panel); Controls.Add(play); Controls.Add(title); Controls.Add(crest); Controls.Add(minButton); Controls.Add(closeButton);
            Controls.Add(footer); Controls.Add(legal);

            title.DragRequested = BeginDrag; crest.DragRequested = BeginDrag;
            minButton.Click += (s, e) => WindowState = FormWindowState.Minimized;
            closeButton.Click += (s, e) => Close();

            AcceptButton = play;
            retryTimer.Tick += (s, e) => {
                retryTimer.Stop();
                if (!model.ShouldRetryStatus) return;
                retrying = true;
                Task.Run(() => {
                    StatusReport report = null;
                    try { report = runner.RefreshStatus(); } catch (Exception) { }
                    Ui.Post(this, () => { retrying = false; if (model.ShouldRetryStatus && report != null) model.ApplyReport(report); Render(); });
                });
            };
            animTimer.Tick += (s, e) => TickAnimation();
            FormClosing += (s, e) => { if (!model.CanClose || model.Phase == LauncherPhase.Running) { e.Cancel = true; if (model.Phase == LauncherPhase.Running) { model.Info(Loc.T("SoloStone is running. Quit from the game to close this window.")); Render(); } } };
            Shown += (s, e) => { Activate(); AttachHooks(); Render(); BeginStart(); StartFeed(); ReloadAccount(); animTimer.Start(); OpenStartupOverlay(); };
            BuildEmbers();
            Wire();
        }

        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        int DpiOfWindow() { try { int d = (int)GetDpiForWindow(Handle); if (d >= 96) return d; } catch { } return Math.Max(96, DeviceDpi); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (pillButtons != null) ApplyMetrics(DpiOfWindow()); }
        protected override void OnLoad(EventArgs e) { base.OnLoad(e); ApplyMetrics(DpiOfWindow()); }

        // ---- window metrics: everything is laid out from a 1240 x 780 logical stage, scaled for DPI ----
        int S(float logical) => (int)Math.Round(logical * _u);
        void Track(Font f) { if (f != null) _allFonts.Add(f); }
        void ApplyMetrics(int dpi) {
            _dpi = dpi;
            _dpiScale = Math.Max(1f, dpi / 96f);
            Rectangle wa = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1920, 1080);
            float fit = Math.Min(1f, Math.Min(wa.Width * 0.94f / (Skin.StageW * _dpiScale), wa.Height * 0.94f / (Skin.StageH * _dpiScale)));
            if (!(fit > 0f)) fit = 1f;
            _fs = fit; _u = _dpiScale * fit;

            // Fonts are kept alive until the window closes: WinForms' Font setter skips assignment when the new
            // font is Equals() to the old one, so a disposed old font could still be referenced by a control.
            _bodyFont = Skin.Ui(9.2f * _fs); Track(_bodyFont);
            _smallFont = Skin.Ui(8.7f * _fs); Track(_smallFont);
            _legalFont = Skin.Ui(8.2f * _fs); Track(_legalFont);
            _headlineFont = Skin.Serif(14.5f * _fs); Track(_headlineFont);
            _offerFont = Skin.Serif(12.5f * _fs); Track(_offerFont);
            _btnFont = Skin.UiSemi(9.1f * _fs); Track(_btnFont);
            _boxFont = Skin.Ui(9.4f * _fs); Track(_boxFont);
            _heroFont = Loc.IsChinese ? Skin.Display(26f * _fs) : Skin.Display(30f * _fs); Track(_heroFont);
            _titleFont = Skin.Wordmark(25.5f * _fs); Track(_titleFont);
            updateStatusFont = Skin.Ui(9.1f * _fs); Track(updateStatusFont);
            updateOfferFont = _offerFont;

            Font = _bodyFont;
            title.ArtFont = _titleFont;
            tested.Font = yours.Font = release.Font = _smallFont;
            headline.Font = _headlineFont; detail.Font = _bodyFont;
            update.Font = updateStatusFont;
            notice.Font = upgradeStatus.Font = uninstallText.Font = _bodyFont;
            protection.Font = _smallFont;
            accept.Font = upgradeAccept.Font = deleteSaves.Font = switchBox.Font = _bodyFont;
            upgradeRow.Box.Font = _boxFont;
            play.Font = _heroFont; uninstall.Font = _smallFont;
            foreach (var b in pillButtons) if (b != uninstall) b.Font = _btnFont;
            fanNotice.Font = freeNotice.Font = _legalFont;

            panel.U = upgradeRow.U = footer.U = legal.U = bar.U = sep1.U = sep2.U = play.U = _u;
            news.SetMetrics(_u, _fs);
            account.SetMetrics(_u, _fs);
            foreach (var b in pillButtons) b.U = _u;
            foreach (var c in checkBoxes) c.U = _u;
            var rowAction = upgradeRow.Action as SkinButton; if (rowAction != null) rowAction.U = _u;
            upgradeRow.Height = S(40);

            stack.Gap = S(9);
            stack.Padding = new Padding(S(26), S(18), S(24), S(18));
            panel.Padding = new Padding(S(15), S(15), S(15), S(15));
            sep1.Height = sep2.Height = S(14);
            update.MaxHeight = S(190); notice.MaxHeight = S(240); upgradeStatus.MaxHeight = S(205); uninstallText.MaxHeight = S(230);
            accept.Height = upgradeAccept.Height = deleteSaves.Height = S(27); switchBox.Height = S(26);

            var flowGap = new Padding(0, 0, S(8), S(6));
            foreach (var b in new Control[] { skip, updateNow, later, skipVersion, installUpdate, upgradeGo, upgradeRecheck, upgradeCancel, uninstallGo, uninstallKeep }) b.Margin = flowGap;
            var footGap = new Padding(0, 0, S(8), 0);
            foreach (var b in new Control[] { firewall, backupSaves, restoreSaves, restore, deleteClientBackup, upgradeClient, rollback, themeButton, savesButton }) b.Margin = footGap;
            footer.Padding = new Padding(S(22), S(6), S(22), S(4));
            footer.Height = S(44); legal.Height = S(52);

            var target = new Size(S(Skin.StageW), S(Skin.StageH));
            MinimumSize = Size.Empty;
            ClientSize = target;
            MinimumSize = target;
            try { Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2)); } catch { }
            LayoutUi();
            if (IsHandleCreated) BuildScene();
            PerformLayout();
        }
        int _dpi = 96;
        protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); try { ApplyMetrics(Math.Max(96, e.DeviceDpiNew)); } catch { } }

        void LayoutUi() {
            if (_u <= 0) return;
            int sw = S(Skin.StageW), sh = S(Skin.StageH);
            _ox = (ClientSize.Width - sw) / 2; _oy = (ClientSize.Height - sh) / 2;
            crest.Bounds = Stage(22, 8, 62, 62);
            title.Bounds = Stage(92, 8, 520, 62);
            minButton.Bounds = new Rectangle(ClientSize.Width - S(98), S(19), S(34), S(34));
            closeButton.Bounds = new Rectangle(ClientSize.Width - S(54), S(19), S(34), S(34));
            string layout = ThemeStore.Current != null ? ThemeStore.Current.Layout : "classic";
            if (layout == "mirror") {
                // mirrored: obsidian panel on the left, info column on the right
                panel.Bounds = Stage(30, 86, 536, 590);
                account.Bounds = Stage(596, 96, 574, 196);
                news.Bounds = Stage(596, 300, 574, 246);
                play.Bounds = Stage(648, 556, 468, 124);
            } else if (layout == "ribbon") {
                // data ribbon first: the profile card sits above the news feed
                panel.Bounds = Stage(674, 86, 536, 590);
                account.Bounds = Stage(70, 96, 520, 196);
                news.Bounds = Stage(70, 300, 520, 246);
                play.Bounds = Stage(72, 556, 468, 124);
            } else {
                // classic hall: news on top, profile card below it
                panel.Bounds = Stage(674, 86, 536, 590);
                news.Bounds = Stage(70, 96, 520, 246);
                account.Bounds = Stage(70, 350, 520, 196);
                play.Bounds = Stage(72, 556, 468, 124);
            }
            stack.PerformLayout();
        }
        Rectangle Stage(float x, float y, float w, float h) => new Rectangle(_ox + S(x), _oy + S(y), S(w), S(h));

        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (_u > 0 && IsHandleCreated) { LayoutUi(); BuildScene(); }
        }

        // ---- scene painting ----
        void BuildEmbers() {
            var rnd = new Random(20261225);
            _embers = new Ember[46];
            for (int i = 0; i < _embers.Length; i++) {
                var p = new Ember();
                p.x = (float)rnd.NextDouble();
                p.speed = 0.022f + (float)rnd.NextDouble() * 0.036f;
                p.sway = 0.4f + (float)rnd.NextDouble() * 1.5f;
                p.swaySpeed = 0.35f + (float)rnd.NextDouble() * 0.8f;
                p.size = 1.6f + (float)rnd.NextDouble() * 2.6f;
                p.drift = -0.5f + (float)rnd.NextDouble();
                p.phase = (float)rnd.NextDouble();
                p.alpha = 70 + rnd.Next(110);
                p.tint = rnd.Next(100) < 74 ? 0 : 1;
                _embers[i] = p;
            }
        }

        void BuildScene() {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0 || _u <= 0) return;
            int m = (int)Math.Ceiling(22f * _u);
            int sw = w + m * 2, sh = h + m * 2;
            Bitmap bmp = null;
            try {
                bmp = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp)) {
                    g.SmoothingMode = SmoothingMode.None;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    var img = Skin.Background;
                    if (img != null) {
                        float sc = Math.Max(sw / (float)img.Width, sh / (float)img.Height);
                        float dw = img.Width * sc, dh = img.Height * sc;
                        g.DrawImage(img, new RectangleF((sw - dw) / 2f, (sh - dh) / 2f, dw, dh));
                    } else {
                        using (var b = new LinearGradientBrush(new Rectangle(0, 0, sw, sh), Skin.Tint(255,12,22,42), Skin.Tint(255,4,7,14), 90f)) g.FillRectangle(b, 0, 0, sw, sh);
                    }

                    float sx = _ox + m, sy = _oy + m, u = _u;
                    // top scrim behind the title bar
                    using (var lg = new LinearGradientBrush(new RectangleF(0, 0, sw, 190f * u), Skin.Tint(206,3,6,12), Skin.Tint(0,3,6,12), 90f))
                        g.FillRectangle(lg, 0, 0, sw, 190f * u);
                    // left readability wash
                    using (var lg = new LinearGradientBrush(new RectangleF(0, 0, sx + 520f * u, 1f), Skin.Tint(120,3,6,12), Skin.Tint(0,3,6,12), 0f)) {
                        var cb = new ColorBlend(3); cb.Positions = new[] { 0f, 0.45f, 1f };
                        cb.Colors = new[] { Skin.Tint(132,3,6,12), Skin.Tint(44,3,6,12), Skin.Tint(0,3,6,12) };
                        lg.InterpolationColors = cb;
                        g.FillRectangle(lg, 0, 0, sx + 520f * u, sh);
                    }
                    // darken the right side before it reaches the obsidian panel
                    using (var lg = new LinearGradientBrush(new RectangleF(sx + 590f * u, 0, Math.Max(10f, sw - (sx + 590f * u)), 1f), Skin.Tint(0,3,6,14), Skin.Tint(158,3,6,14), 0f))
                        g.FillRectangle(lg, sx + 590f * u, 0, Math.Max(10f, sw - (sx + 590f * u)), sh);
                    // bottom scrim
                    using (var lg = new LinearGradientBrush(new RectangleF(0, sy + 540f * u, sw, 240f * u + m), Skin.Tint(0,3,6,12), Skin.Tint(158,3,6,12), 90f))
                        g.FillRectangle(lg, 0, sy + 540f * u, sw, 240f * u + m);
                    // soft warm halo behind the obsidian panel and behind the play plaque
                    Skin.GlowEllipse(g, new RectangleF(sx + 590f * u, sy + 20f * u, 740f * u, 720f * u), Skin.Tint(84,255,198,112), Skin.Tint(0,255,198,112));
                    Skin.GlowEllipse(g, new RectangleF(sx + 30f * u, sy + 500f * u, 560f * u, 210f * u), Skin.Tint(92,255,190,96), Skin.Tint(0,255,190,96));
                    // corner vignette
                    using (var lg = new LinearGradientBrush(new RectangleF(0, 0, 120f * u, sh), Skin.Tint(70,0,0,0), Skin.Tint(0,0,0,0), 0f))
                        g.FillRectangle(lg, 0, 0, 120f * u, sh);
                }
            } catch { if (bmp != null) { bmp.Dispose(); bmp = null; } }
            var prev = _scene; _scene = bmp; _sceneMargin = m;
            if (prev != null) { try { prev.Dispose(); } catch { } }
        }

        // Paints the exact slice of the (parallax-shifted) scene that lies behind a child control, so
        // owner-drawn children such as the PLAY plaque and the GitHub card blend seamlessly into the artwork.
        void DrawSceneSlice(Graphics g, Control c)
        {
            g.Clear(Skin.LegalFill);
            if (_scene == null || c == null) return;
            float ox = (float)Math.Sin(Skin.Phase * 0.11) * 9f * _u, oy = (float)Math.Sin(Skin.Phase * 0.083) * 5f * _u;
            int dx = (int)Math.Round(ox), dy = (int)Math.Round(oy);
            int sx = c.Left - (dx - _sceneMargin), sy = c.Top - (dy - _sceneMargin);
            if (sx < 0 || sy < 0 || sx + c.Width > _scene.Width || sy + c.Height > _scene.Height) return;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            try { g.DrawImage(_scene, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(sx, sy, c.Width, c.Height), GraphicsUnit.Pixel); } catch { }
        }

        // Faint crest watermark pinned to the bottom of the obsidian panel, behind nothing (drawn in the strip's Paint event).
        void DrawWatermark(Graphics g, Size sz) {
            try {
                var mark = Skin.Crest; if (mark == null || _u <= 0 || sz.Width <= 0 || sz.Height <= 0) return;
                float size = Math.Min(236f * _u, sz.Height * 0.55f);
                var dst = new Rectangle((int)((sz.Width - size) / 2f), (int)(sz.Height - size - 6f * _u), (int)size, (int)size);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (var ia = new ImageAttributes()) {
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.17f });
                    g.DrawImage(mark, dst, 0, 0, mark.Width, mark.Height, GraphicsUnit.Pixel, ia);
                }
            } catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { /* the scene is painted in OnPaint */ }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            if (_scene != null) {
                float ox = (float)Math.Sin(Skin.Phase * 0.11) * 9f * _u, oy = (float)Math.Sin(Skin.Phase * 0.083) * 5f * _u;
                int dx = (int)Math.Round(ox), dy = (int)Math.Round(oy);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                try { g.DrawImage(_scene, new Rectangle(dx - _sceneMargin, dy - _sceneMargin, _scene.Width, _scene.Height), 0, 0, _scene.Width, _scene.Height, GraphicsUnit.Pixel); } catch { }
            } else {
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)), Skin.Tint(255,12,22,42), Skin.Tint(255,4,7,14), 90f)) g.FillRectangle(b, 0, 0, ClientSize.Width, ClientSize.Height);
            }
            DrawEmbers(g);
            DrawFrame(g);
        }

        void DrawEmbers(Graphics g) {
            if (_embers == null || _u <= 0) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = _u;
            string mode = ThemeStore.Current != null ? ThemeStore.Current.Particles : "embers";
            if (mode == "none") return;
            bool falling = mode == "sakura" || mode == "snow";
            bool sakura = mode == "sakura";
            for (int i = 0; i < _embers.Length; i++) {
                var p = _embers[i];
                float life = (Skin.Phase * p.speed + p.phase) % 1f; if (life < 0f) life += 1f;
                float yy, xx;
                if (falling) {
                    yy = (life * 1.08f - 0.04f) * h;
                    xx = p.x * w + (float)Math.Sin(Skin.Phase * p.swaySpeed + p.phase * 19f) * p.sway * 40f * u + life * p.drift * 90f * u;
                } else {
                    yy = (1.03f - life * 1.10f) * h;
                    xx = p.x * w + (float)Math.Sin(Skin.Phase * p.swaySpeed + p.phase * 19f) * p.sway * 26f * u + life * p.drift * 46f * u;
                }
                xx = (xx % w + w) % w;
                float fade = (float)Math.Sin(Math.PI * life);
                int a = (int)(p.alpha * fade); if (a <= 2) continue;
                float sz = Math.Max(1f, p.size * u * (0.65f + 0.55f * life));
                if (sakura) {
                    // drifting petals: soft pink rotating ovals
                    float pw = sz * 2.6f, ph = sz * 1.25f;
                    var state = g.Save();
                    g.TranslateTransform(xx, yy);
                    g.RotateTransform((Skin.Phase * (22f + p.sway * 14f) + p.phase * 360f) % 360f);
                    Color petal = p.tint == 0 ? Color.FromArgb(a, Skin.Mix(Skin.Gold, Color.White, 0.42f)) : Color.FromArgb(a, Skin.Mix(Skin.Pal.Glow, Color.White, 0.55f));
                    using (var glow = new SolidBrush(Color.FromArgb(a / 4, petal))) g.FillEllipse(glow, -pw * 0.9f, -ph * 0.9f, pw * 1.8f, ph * 1.8f);
                    using (var core = new SolidBrush(petal)) g.FillEllipse(core, -pw / 2f, -ph / 2f, pw, ph);
                    using (var edge = new SolidBrush(Color.FromArgb(Math.Min(255, a), Color.White))) g.FillEllipse(edge, -pw / 2f + pw * 0.12f, -ph / 2f + ph * 0.12f, pw * 0.36f, ph * 0.36f);
                    g.Restore(state);
                } else if (!falling) {
                    Color col = p.tint == 0 ? Skin.Tint(a, 255, 214, 130) : Skin.Tint(a, 140, 220, 255);
                    using (var glow = new SolidBrush(Color.FromArgb(a / 3, col))) g.FillEllipse(glow, xx - sz * 3f, yy - sz * 3f, sz * 6f, sz * 6f);
                    using (var core = new SolidBrush(col)) g.FillEllipse(core, xx - sz / 2f, yy - sz / 2f, sz, sz);
                } else {
                    // snow: white / pale blue flakes with a soft halo
                    float fs2 = sz * 1.05f;
                    Color flake = p.tint == 0 ? Color.FromArgb(a, 255, 255, 255) : Color.FromArgb(a, Skin.Mix(Skin.Pal.Glow, Color.White, 0.35f));
                    using (var glow = new SolidBrush(Color.FromArgb(a / 4, flake))) g.FillEllipse(glow, xx - fs2 * 1.8f, yy - fs2 * 1.8f, fs2 * 3.6f, fs2 * 3.6f);
                    using (var core = new SolidBrush(flake)) g.FillEllipse(core, xx - fs2, yy - fs2, fs2 * 2f, fs2 * 2f);
                }
            }
        }

        void DrawFrame(Graphics g) {
            if (_u <= 0) return;
            float u = _u;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float inset = 9f * u;
            if (ClientSize.Width > inset * 4 && ClientSize.Height > inset * 4) {
                using (var pen = new Pen(Skin.Tint(56,228,196,132), Math.Max(1f, 1f * u))) g.DrawRectangle(pen, inset, inset, ClientSize.Width - inset * 2, ClientSize.Height - inset * 2);
                using (var pen = new Pen(Skin.Tint(150,238,206,140), Math.Max(1.3f, 1.6f * u))) {
                    float len = 34f * u;
                    // top-left and top-right gilded corner brackets
                    g.DrawLine(pen, inset, inset + len, inset, inset);
                    g.DrawLine(pen, inset, inset, inset + len, inset);
                    g.DrawLine(pen, ClientSize.Width - inset, inset + len, ClientSize.Width - inset, inset);
                    g.DrawLine(pen, ClientSize.Width - inset, inset, ClientSize.Width - inset - len, inset);
                    g.DrawLine(pen, inset, ClientSize.Height - inset - len, inset, ClientSize.Height - inset);
                    g.DrawLine(pen, ClientSize.Width - inset, ClientSize.Height - inset - len, ClientSize.Width - inset, ClientSize.Height - inset);
                }
                Skin.DrawDiamond(g, inset + 5.5f * u, inset + 5.5f * u, 3.4f * u, Skin.Tint(235,246,218,158), Skin.Tint(150,60,38,10));
                Skin.DrawDiamond(g, ClientSize.Width - inset - 5.5f * u, inset + 5.5f * u, 3.4f * u, Skin.Tint(235,246,218,158), Skin.Tint(150,60,38,10));
            }
        }

        void TickAnimation() {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            Skin.Phase += 0.04f;
            Invalidate(false);
            if (title.Visible) title.Invalidate();
            if (crest.Visible) crest.Invalidate();
            if (play.Visible) play.Invalidate();
            if (news.Visible) news.Invalidate();
            if (account.Visible) account.Invalidate();
            if (bar.Visible) bar.Invalidate();
        }

        // ---- GitHub official release feed (left card) ----
        bool feedBusy;
        void StartFeed()
        {
            if (feedBusy || IsDisposed) return;
            feedBusy = true;
            news.SetLoading();
            Task.Run(() => {
                List<FeedRelease> list = null;
                try {
                    string atom = ops.FetchReleaseFeedText();
                    if (!string.IsNullOrEmpty(atom)) list = ReleaseFeed.Parse(atom);
                } catch { }
                Ui.Post(this, () => {
                    if (IsDisposed) return;
                    feedBusy = false;
                    if (list != null && list.Count > 0) news.SetReleases(list, DateTime.Now);
                    else news.SetFailed();
                });
            });
        }
        void OpenExternal(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
            catch (Win32Exception) {
                model.Info(Loc.F("Could not open the browser. Visit {0}", url));
                Render();
            }
        }

        // ---- window chrome helpers ----
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        void BeginDrag() {
            if (WindowState != FormWindowState.Normal) return;
            try { ReleaseCapture(); SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero); } catch { }
        }
        protected override void WndProc(ref Message m) {
            base.WndProc(ref m);
            if (m.Msg == 0x0084) { // WM_NCHITTEST on uncovered artwork: edges resize, everything else drags the window natively
                int res = m.Result.ToInt32();
                if (res != 1) return; // only points that reach the form itself (children get their own hit tests)
                long lp = m.LParam.ToInt64();
                Point pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int b = Math.Max(4, (int)Math.Round(7f * _dpiScale));
                bool left = pt.X < b, right = pt.X >= ClientSize.Width - b, top = pt.Y < b, bottom = pt.Y >= ClientSize.Height - b;
                if (top && left) m.Result = (IntPtr)13;
                else if (top && right) m.Result = (IntPtr)14;
                else if (bottom && left) m.Result = (IntPtr)16;
                else if (bottom && right) m.Result = (IntPtr)17;
                else if (left) m.Result = (IntPtr)10;
                else if (right) m.Result = (IntPtr)11;
                else if (top) m.Result = (IntPtr)12;
                else if (bottom) m.Result = (IntPtr)15;
                else m.Result = (IntPtr)2; // HTCAPTION: dragging any empty area of the launcher moves the window
            }
        }

        void AttachHooks() {
#if SOLOSTONE_TEST_HOOKS
            TestControl.Attach(this, () => model.Snapshot().ToJson());
#endif
        }
        // A background failure must reach the window; an unobserved task exception would leave it stuck.
        void Background(Action work) {
            Task.Run(() => {
                try { work(); }
                catch (Exception e) { string message = Messages.Friendly(e); Ui.Post(this, () => { model.Failure(message); model.Ready(); Render(); }); }
            });
        }
        void Wire() {
            accept.CheckedChanged += (s, e) => { if (!updating) { model.ConfirmWarning(accept.Checked); Render(); } };
            skip.Click += (s, e) => { (model.Update == UpdateUi.Applying ? applying : skipUpdate).Cancel(); skip.Enabled = false; };
            installUpdate.Click += (s, e) => {
                if (model.CanConfirmUpdate) BeginApply(runner.ConfirmUpdate);
            };
            updateNow.Click += (s, e) => {
                if (model.CanOffer) BeginApply(runner.UpdateNow);
            };
            later.Click += (s, e) => { if (model.CanOffer) { runner.Later(); } };
            skipVersion.Click += (s, e) => { if (model.CanSkipVersion) { model.Busy(Loc.T("Saving your choice…")); Render(); Background(() => runner.SkipVersion()); } };
            play.Click += (s, e) => Play();
            rollback.Click += (s, e) => { if (model.CanRollback) { model.Busy(Loc.T("Rolling back…")); Render(); Background(() => runner.RollBack()); } };
            restore.Click += (s, e) => {
                if (!model.CanRestoreBackup) return;
                string id = model.BackupId;
                if (MessageBox.Show(this, model.RollbackRestoreConfirmation,
                    Texts.RestoreBackup, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                    RestoreSelectedBackup(id, rollback: true);
            };
            backupSaves.Click += (s, e) => {
                if (!model.CanBackupSaves) return;
                using (var dialog = new SaveFileDialog {
                    Title = Loc.T("Back up saves"), Filter = Loc.T("SoloStone save backup (*.zip)|*.zip"), DefaultExt = "zip",
                    AddExtension = true, OverwritePrompt = true, FileName = Texts.DefaultBackupFileName()
                }) {
                    if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.FileName)) return;
                    model.Busy(Loc.T("Backing up your saves…")); Render();
                    Background(() => runner.BackupSavesToFile(dialog.FileName));
                }
            };
            restoreSaves.Click += (s, e) => {
                if (!model.CanRestoreSaves) return;
                using (var dialog = new OpenFileDialog {
                    Title = Texts.RestoreSavesTitle,
                    Filter = Loc.T("SoloStone backups and saves (*.zip;*.xml)|*.zip;*.xml|SoloStone save backup (*.zip)|*.zip|SoloStone profile (*.xml)|*.xml"),
                    CheckFileExists = true, Multiselect = false
                }) {
                    if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.FileName)) return;
                    if (MessageBox.Show(this, System.IO.Path.GetFileName(dialog.FileName) + "\r\n\r\n" + Texts.RestoreFileWarning(dialog.FileName),
                        Texts.RestoreSavesTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                    model.Busy(Texts.RestoringSaves); Render();
                    Background(() => runner.RestoreSavesFromFile(dialog.FileName));
                }
            };
            upgradeClient.Click += (s, e) => {
                if (!model.CanUpgradeClient) return;
                confirmingUninstall = false;
                model.OpenUpgrade();
                upgradeRow.Box.Text = model.UpgradeSource;
                Render();
                CheckUpgradeFolder();
            };
            upgradeRow.Box.TextChanged += (s, e) => { if (!updating && model.UpgradeOpen) { model.EditUpgradeSource(upgradeRow.Box.Text); Render(); } };
            upgradeRow.Action.Click += (s, e) => {
                using (var picker = new FolderBrowserDialog { Description = Texts.FolderHelp, ShowNewFolderButton = false, SelectedPath = System.IO.Directory.Exists(upgradeRow.Box.Text) ? upgradeRow.Box.Text : "" }) {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    upgradeRow.Box.Text = picker.SelectedPath;
                    CheckUpgradeFolder();
                }
            };
            upgradeRecheck.Click += (s, e) => { if (model.UpgradeOpen && !model.UpgradeChecking) CheckUpgradeFolder(); };
            upgradeAccept.CheckedChanged += (s, e) => { if (!updating) { model.ConfirmUpgradeWarning(upgradeAccept.Checked); Render(); } };
            upgradeCancel.Click += (s, e) => { if (model.UpgradeOpen) { model.CloseUpgrade(); Render(); } };
            upgradeGo.Click += (s, e) => {
                if (!model.CanRunClientUpgrade) return;
                if (model.UpgradePlan.SameBuild && MessageBox.Show(this,
                    Loc.T("The build is unchanged. Recopy the entire client for repair or language changes? Any previous rollback copy will be replaced.")
                    + (model.UpgradePlan.NeedsNoRollbackConfirmation ? Loc.T("\r\nThe current copy cannot be kept for rollback.") : ""),
                    Texts.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                string source = upgradeRow.Box.Text;
                bool acceptWarn = model.UpgradeWarningConfirmed, noRollback = model.UpgradePlan?.Space == UpgradeSpaceKind.NoRollbackOnly;
                upgrading?.Dispose(); upgrading = new CancellationTokenSource();
                var token = upgrading.Token;
                model.Busy(model.CoupledRelease == null ? Loc.T("Updating your client copy…") : Loc.T("Preparing the SoloStone and client update…")); Render();
                Background(() => runner.UpgradeClient(source, acceptWarn, noRollback, token));
            };
            deleteClientBackup.Click += (s, e) => { if (model.CanDeleteClientBackup) { model.Busy(Loc.T("Deleting previous client backup copy…")); Render(); Background(() => runner.DeleteClientBackup()); } };
            changeProtection.Click += (s, e) => {
                if (!model.CanChangeProtection || confirmingUninstall) return;
                bool enable = !model.AppContainer;
                model.Busy(enable ? Loc.T("Checking AppContainer protection…") : Loc.T("Checking Windows Firewall…"));
                Render();
                Background(() => runner.SetProtection(enable));
            };
            firewall.Click += (s, e) => { if (model.CanFixFirewall) { model.Busy(Loc.T("Windows will ask for permission…")); Render(); Background(() => runner.RepairFirewall()); } };
            switchBox.CheckedChanged += (s, e) => { if (!updating && model.CanSwitch) { bool on = switchBox.Checked; Background(() => runner.SetUpdates(on)); } };
            uninstall.Click += (s, e) => { if (model.CanUninstall) { confirmingUninstall = true; Render(); } };
            uninstallKeep.Click += (s, e) => { confirmingUninstall = false; deleteSaves.Checked = false; Render(); };
            uninstallGo.Click += (s, e) => Uninstall();
            themeButton.Click += (s, e) => OpenThemeOverlay();
            savesButton.Click += (s, e) => OpenSaveOverlay();
        }

        // ---- themes / account profile / save library ----
        void ReloadAccount()
        {
            try { account.Refresh(AccountStats.Load(SaveLibrary.LiveDir)); } catch { account.Refresh(null); }
            // The full-card total is parsed from the installed game's card database off the UI thread; refresh the card
            // (and any open sheet that shows collection numbers) as soon as it is ready.
            if (!CardCatalog.Ready) CardCatalog.WarmUp(() => {
                try { if (IsDisposed || !IsHandleCreated) return; BeginInvoke(new Action(() => { if (IsDisposed) return; ReloadAccountCore(); })); } catch { }
            });
        }
        void ReloadAccountCore()
        {
            try { account.Refresh(AccountStats.Load(SaveLibrary.LiveDir)); } catch { account.Refresh(null); }
        }
        // Diagnostics only: SOLOSTONE_OPEN_OVERLAY=themes|saves opens a sheet straight away (used for visual verification).
        void OpenStartupOverlay()
        {
            try {
                string ov = Environment.GetEnvironmentVariable("SOLOSTONE_OPEN_OVERLAY");
                if (string.IsNullOrEmpty(ov)) return;
                BeginInvoke(new Action(() => {
                    if (IsDisposed) return;
                    if (string.Equals(ov, "themes", StringComparison.OrdinalIgnoreCase)) OpenThemeOverlay();
                    else if (string.Equals(ov, "saves", StringComparison.OrdinalIgnoreCase)) OpenSaveOverlay();
                    // Diagnostics only: SOLOSTONE_DIAG_APPLY=1 replays "apply theme while the sheet is open, then close"
                    // and records whether the footer buttons are clickable again afterwards.
                    if (Environment.GetEnvironmentVariable("SOLOSTONE_DIAG_APPLY") == "1" && overlay != null)
                    {
                        ApplyThemeLive();
                        string during = "during=" + themeButton.Enabled + "," + savesButton.Enabled;
                        CloseOverlay();
                        string after = "after=" + themeButton.Enabled + "," + savesButton.Enabled + ",overlay=" + (overlay == null);
                        try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "solostone-test-apply.log"), during + " " + after); } catch { }
                    }
                }));
            } catch { }
        }
        void OpenThemeOverlay()
        {
            var o = new ThemeOverlay(this, _dpiScale);
            o.Applied = id => ApplyThemeLive();
            OpenOverlay(o);
        }
        void OpenSaveOverlay()
        {
            var o = new SaveOverlay(this, _dpiScale);
            o.SaveSwitched = () => {
                ReloadAccount();
                if (model.Installed && model.Phase != LauncherPhase.Running) { model.Info(Loc.T("Save switched. It takes effect the next time the game starts.")); Render(); }
            };
            OpenOverlay(o);
        }
        void OpenOverlay(OverlayBase o)
        {
            CloseOverlay();
            overlay = o;
            o.SetMetrics(_u, _fs);
            o.CloseRequested = CloseOverlay;
            Controls.Add(o);
            o.BringToFront();
            o.Focus();
            themeButton.Enabled = false; savesButton.Enabled = false;
        }
        void CloseOverlay()
        {
            if (overlay == null) return;
            var o = overlay; overlay = null;
            try { Controls.Remove(o); o.Dispose(); } catch { }
            // Render() disables the two library buttons while a sheet is open (so they cannot fire behind it);
            // once the sheet is gone they must accept clicks again, even if no later Render() happens.
            themeButton.Enabled = true; savesButton.Enabled = true;
            Activate();
        }
        void ApplyThemeColors()
        {
            BackColor = Skin.LegalFill;
            footer.BackColor = Skin.BarFill; legal.BackColor = Skin.LegalFill;
            freeNotice.BackColor = Skin.LegalFill;
            freeNotice.ForeColor = Skin.Tint(255, 138, 150, 174);
            freeNotice.LinkColor = freeNotice.VisitedLinkColor = Skin.Tint(255, 228, 192, 122);
            freeNotice.ActiveLinkColor = Skin.Tint(255, 255, 238, 190);
            foreach (var w in new[] { tested, yours, release, headline, detail, update, notice, protection, upgradeStatus, uninstallText }) w.BackColor = Skin.PanelFill;
            foreach (var w in new[] { tested, yours, release, headline, detail, update, notice, protection, upgradeStatus, uninstallText }) w.ForeColor = Skin.TextBody;
            tested.ForeColor = yours.ForeColor = release.ForeColor = Skin.TextDim;
            foreach (var b in pillButtons) if (b != play && b.Parent != footer) b.BackColor = Skin.PanelFill;
            foreach (var c in checkBoxes) c.BackColor = Skin.PanelFill;
            foreach (var b in new Control[] { firewall, backupSaves, restoreSaves, restore, deleteClientBackup, upgradeClient, rollback, themeButton, savesButton }) b.BackColor = Skin.BarFill;
            foreach (var f in new[] { updateButtons, upgradeButtons, uninstallButtons }) f.BackColor = Skin.PanelFill;
            stack.BackColor = Skin.PanelFill;
            play.BackColor = Skin.LegalFill; news.BackColor = Skin.LegalFill; account.BackColor = Skin.LegalFill;
        }
        void ApplyThemeLive()
        {
            // repaint everything with the new palette / fonts / artwork / layout
            ApplyThemeColors();
            ApplyMetrics(_dpi);
            if (IsHandleCreated) BuildScene();
            LayoutUi();
            title.Invalidate(); crest.Invalidate(); news.Invalidate(); account.Invalidate(); play.Invalidate(); stack.Invalidate();
            Render();
            Invalidate(true);
        }
        void RestoreSelectedBackup(string id, bool rollback = false) {
            model.Busy(Texts.RestoringSaves); Render();
            Background(() => runner.RestoreBackup(id, rollback));
        }
        void CheckUpgradeFolder() {
            string source = upgradeRow.Box.Text;
            Background(() => runner.CheckClientUpgrade(source));
        }
        void BeginStart() {
            Background(() => { runner.Start(skipUpdate.Token); });
        }
        void BeginApply(Func<CancellationToken, Action, bool> apply) {
            applying?.Dispose();
            applying = new CancellationTokenSource();
            var token = applying.Token;
            model.Busy(Loc.T("Installing the update…")); Render();
            // Close the cancellation window on the UI thread before the helper can take over.
            Background(() => apply(token, () => Invoke(new Action(() => {
                if (!token.IsCancellationRequested) { model.UpdateCommitting(); Render(); }
            }))));
        }
        void Play() {
            if (!model.CanPlay) return;
            bool acceptWarning = model.WarningConfirmed;
            Background(() => {
                runner.Play(acceptWarning);
                Ui.Post(this, () => { if (model.Phase == LauncherPhase.Closing) Close(); });
            });
        }
        void Uninstall() {
            if (!confirmingUninstall || !model.CanUninstall) return;
            bool saves = deleteSaves.Checked;
            model.Busy(Loc.T("Removing SoloStone…")); confirmingUninstall = false; Render();
            Background(() => {
                string failure = null, path = null;
                try { path = ops.Uninstall(saves, message => Ui.Post(this, () => { model.Info(message); Render(); })); }
                catch (Exception e) when (Messages.Expected(e)) { failure = Messages.Friendly(e); }
                Ui.Post(this, () => {
                    if (failure != null) { model.Failure(failure); Render(); return; }
                    UninstallerPath = path; DeleteSavesChosen = saves;
                    model.Info(path == null ? Loc.T("SoloStone was removed.") : Loc.T("Opening the SoloStone uninstaller…"));
                    model.Ready(); Close();
                });
            });
        }
        void Render() {
            if (IsDisposed) return;
            updating = true;
            try {
                if (!retrying && model.ShouldRetryStatus) { if (!retryTimer.Enabled) retryTimer.Start(); }
                else retryTimer.Stop();
                bool installed = model.Installed;
                tested.Visible = installed; yours.Visible = installed; release.Visible = installed;
                tested.SetText(Loc.T(model.TestedLine)); yours.SetText(Loc.T(model.YourLine)); release.SetText(Loc.T(model.VersionLine));
                sep1.Visible = installed;
                headline.Visible = model.Phase != LauncherPhase.Starting || installed;
                headline.SetText(model.Phase == LauncherPhase.NotInstalled ? Loc.T(model.Report?.InstallProblem ?? Texts.NotInstalled) : Loc.T(model.Headline));
                headline.ForeColor = Skin.Tone(model.Kind);
                bool showUpgrade = model.UpgradeOpen && installed;
                detail.Visible = installed && !showUpgrade && model.Detail.Length != 0; detail.SetText(Loc.T(model.Detail));
                accept.Visible = !showUpgrade && model.ShowWarning; accept.Enabled = model.CanConfirmWarning; accept.Checked = model.WarningConfirmed;
                bool offeringUpdate = !showUpgrade && model.CanOffer;
                update.Font = offeringUpdate ? updateOfferFont : updateStatusFont;
                update.ForeColor = offeringUpdate ? Skin.GoldBright : Skin.TextDim;
                update.GapAfter = offeringUpdate ? S(4) : (int?)null;
                update.Visible = !showUpgrade && model.UpdateText.Length != 0; update.SetText(Loc.T(model.UpdateText));
                bar.Visible = model.UpdateBusy;
                updateButtons.Visible = !showUpgrade && (model.CanSkip || model.CanConfirmUpdate || offeringUpdate);
                skip.Visible = model.CanSkip; skip.Enabled = model.CanSkip && !(model.Update == UpdateUi.Applying ? applying : skipUpdate).IsCancellationRequested;
                updateNow.Visible = offeringUpdate; updateNow.Enabled = offeringUpdate;
                later.Visible = offeringUpdate; later.Enabled = offeringUpdate;
                skipVersion.Visible = offeringUpdate; skipVersion.Enabled = model.CanSkipVersion;
                installUpdate.Visible = model.CanConfirmUpdate; installUpdate.Enabled = model.CanConfirmUpdate;
                notice.Visible = model.Notice.Length != 0; notice.SetText(Loc.T(model.Notice));
                notice.ForeColor = model.NoticeIsProblem ? Skin.DangerText : Skin.TextBody;
                upgradeRow.Visible = showUpgrade; upgradeStatus.Visible = showUpgrade; upgradeButtons.Visible = showUpgrade;
                upgradeAccept.Visible = showUpgrade && model.UpgradePlan?.NeedsWarningConfirmation == true;
                upgradeAccept.Checked = model.UpgradeWarningConfirmed; upgradeAccept.Enabled = model.Idle && !model.UpgradeChecking;
                if (showUpgrade) {
                    if (upgradeRow.Box.Text.Length == 0 && model.UpgradeSource.Length != 0) upgradeRow.Box.Text = model.UpgradeSource;
                    upgradeStatus.SetText(model.UpgradeStatusText);
                    upgradeStatus.ForeColor = model.UpgradePlan?.Problem != null ? Skin.DangerText : Skin.TextBody;
                    upgradeGo.Text = model.UpgradeGoText;
                }
                upgradeRow.Box.Enabled = upgradeRow.Action.Enabled = showUpgrade && model.Idle && !model.UpgradeChecking;
                upgradeGo.Enabled = model.CanRunClientUpgrade; upgradeRecheck.Enabled = showUpgrade && model.Idle && !model.UpgradeChecking; upgradeCancel.Enabled = showUpgrade && model.Idle;
                switchBox.Visible = installed && !showUpgrade && model.Report.UpdatesConfigured; switchBox.Enabled = model.CanSwitch; switchBox.Checked = model.UpdatesOn;
                uninstallText.Visible = confirmingUninstall; uninstallText.SetText(Texts.UninstallAskFor(model.Report?.ClientPath));
                deleteSaves.Visible = confirmingUninstall; uninstallButtons.Visible = confirmingUninstall;
                sep2.Visible = installed && !showUpgrade;
                bool free = !confirmingUninstall && !showUpgrade;
                play.Enabled = model.CanPlay && free; rollback.Visible = model.CanRollback || (installed && (!string.IsNullOrEmpty(model.Report.PreviousVersion) || model.Report.ClientBackupRestorable)); rollback.Enabled = model.CanRollback && free;
                upgradeClient.Visible = installed && free; upgradeClient.Enabled = model.CanUpgradeClient && free;
                deleteClientBackup.Visible = model.HasClientBackup; deleteClientBackup.Text = Texts.DeleteClientBackupText(model.ClientBackupBytes); deleteClientBackup.Enabled = model.CanDeleteClientBackup && free;
                restore.Visible = model.OffersBackup; restore.Enabled = model.CanRestoreBackup && free;
                backupSaves.Visible = installed && free; backupSaves.Enabled = model.CanBackupSaves && free;
                restoreSaves.Visible = installed && free; restoreSaves.Enabled = model.CanRestoreSaves && free;
                protection.Visible = changeProtection.Visible = installed && free;
                string protProblem = model.Report?.ProtectionProblem;
                protection.SetText(protProblem != null ? Loc.T(protProblem) : (model.AppContainer
                    ? Loc.F("Offline protection: AppContainer (Beta). {0}", Texts.SandboxHelp)
                    : Loc.T("Offline protection: Windows Firewall. AppContainer needs no admin prompt and only protects games started through SoloStone.")));
                changeProtection.Text = model.AppContainer ? Texts.UseFirewall : Texts.UseSandbox;
                changeProtection.Enabled = model.CanChangeProtection && free;
                firewall.Visible = (model.FirewallProblem || model.Report?.ProtectionProblem != null) && !model.AppContainer; firewall.Enabled = model.CanFixFirewall && free;
                uninstall.Visible = installed && !showUpgrade; uninstall.Enabled = model.CanUninstall && free;
                play.Visible = !showUpgrade && model.Phase != LauncherPhase.NotInstalled;
                themeButton.Visible = true; savesButton.Visible = true;
                themeButton.Enabled = overlay == null; savesButton.Enabled = overlay == null;
                string feedVersion = model.Report?.ReleaseVersion ?? "";
                if (!string.Equals(news.CurrentVersion, feedVersion, StringComparison.Ordinal)) { news.CurrentVersion = feedVersion; news.Invalidate(); }
            } finally { updating = false; }
            stack.PerformLayout();
            if (footer != null) footer.PerformLayout();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                skipUpdate.Dispose(); applying?.Dispose(); upgrading?.Dispose();
                retryTimer.Dispose(); animTimer.Dispose();
                if (_scene != null) { try { _scene.Dispose(); } catch { } _scene = null; }
            }
            base.Dispose(disposing);
            if (disposing) foreach (var f in _allFonts) { try { f.Dispose(); } catch { } }
        }
    }
}