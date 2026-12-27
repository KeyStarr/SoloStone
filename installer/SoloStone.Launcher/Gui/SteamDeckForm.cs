using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStone
{
    // Steam Deck deployment dialog: Wi-Fi/LAN (SSH) and Export Package (USB drive / LocalSend). Zero network calls here.
    internal sealed class SteamDeckForm : Form
    {
        readonly ISteamDeckOps ops;
        readonly SteamDeckModel model = new SteamDeckModel();
        readonly SteamDeckRunner runner;
        readonly Stack stack = new Stack("steamdeck.body");
        readonly FlowLayoutPanel transportBar = new FlowLayoutPanel { Name = "steamdeck.transport", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly RadioButton sshRadio = new RadioButton { Name = "steamdeck.mode-ssh", Text = Texts.SteamDeckTabSsh, AutoSize = true, Checked = true };
        readonly RadioButton exportRadio = new RadioButton { Name = "steamdeck.mode-export", Text = Texts.SteamDeckTabExport, AutoSize = true };
        readonly WrapText bundleNotice = new WrapText("steamdeck.bundle-notice") { ForeColor = Color.Firebrick };

        // SSH controls
        readonly WrapText sshSetupHint = new WrapText("steamdeck.ssh-hint");
        readonly Button copySshCmd = Ui.Button("steamdeck.copy-ssh-cmd", "Copy enable command");
        readonly WrapText hostLabel = new WrapText("steamdeck.host-lbl");
        readonly TextBox hostBox = new TextBox { Name = "steamdeck.host", Width = 240 };
        readonly WrapText sshDefaultsNote = new WrapText("steamdeck.ssh-defaults") { ForeColor = SystemColors.GrayText };
        readonly WrapText passLabel = new WrapText("steamdeck.password-lbl");
        readonly TextBox passBox = new TextBox { Name = "steamdeck.password", UseSystemPasswordChar = true, Width = 260 };
        readonly WrapText passNote = new WrapText("steamdeck.password-note") { ForeColor = SystemColors.GrayText };
        readonly Button advancedToggle = Ui.Button("steamdeck.advanced-toggle", "Advanced (Port, User, SSH key) ▸");
        readonly FlowLayoutPanel sshAdvancedFields = new FlowLayoutPanel { Name = "steamdeck.ssh-advanced", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
        readonly TextBox portBox = new TextBox { Name = "steamdeck.port", Width = 60, Text = "22" };
        readonly TextBox userBox = new TextBox { Name = "steamdeck.user", Width = 90, Text = "deck" };
        readonly CheckBox useKeyBox = Ui.Check("steamdeck.use-key", "Use SSH key file instead of password");
        readonly Row keyRow = new Row("steamdeck.key-path", "steamdeck.key-browse", Texts.FolderBrowse);
        readonly WrapText keyPassLabel = new WrapText("steamdeck.key-pass-lbl");
        readonly TextBox keyPassBox = new TextBox { Name = "steamdeck.key-pass", UseSystemPasswordChar = true, Width = 260 };
        readonly ComboBox sshModeCombo = new ComboBox { Name = "steamdeck.ssh-mode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
        readonly CheckBox sshSavesBox = Ui.Check("steamdeck.ssh-saves", Texts.SteamDeckIncludeSaves);
        readonly WrapText sshSavesNote = new WrapText("steamdeck.ssh-saves-note") { ForeColor = SystemColors.GrayText };
        readonly FlowLayoutPanel sshActionBar = new FlowLayoutPanel { Name = "steamdeck.ssh-actions", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly Button probeBtn = Ui.Button("steamdeck.probe", "Check Steam Deck");
        readonly Button deployBtn = Ui.Button("steamdeck.deploy", "Install on Steam Deck (~13 GB)");
        readonly WrapText remoteSummary = new WrapText("steamdeck.remote-summary");
        readonly Button detailsToggle = Ui.Button("steamdeck.details-toggle", "Details ▸");
        readonly WrapText remoteDetails = new WrapText("steamdeck.remote-details") { ForeColor = SystemColors.GrayText };

        // Export controls
        readonly WrapText exportHint = new WrapText("steamdeck.export-hint");
        readonly Row exportRow = new Row("steamdeck.export-path", "steamdeck.export-browse", Texts.FolderBrowse);
        readonly FlowLayoutPanel exportModeBar = new FlowLayoutPanel { Name = "steamdeck.export-mode", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly RadioButton exportFullRadio = new RadioButton { Name = "steamdeck.export-full", Text = "Full Install (game + mod)", AutoSize = true, Checked = true };
        readonly RadioButton exportUpdateRadio = new RadioButton { Name = "steamdeck.export-update", Text = "Update Only (mod + launcher)", AutoSize = true };
        readonly CheckBox exportSavesBox = Ui.Check("steamdeck.export-saves", Texts.SteamDeckIncludeSaves);
        readonly WrapText exportSavesNote = new WrapText("steamdeck.export-saves-note") { ForeColor = SystemColors.GrayText };
        readonly WrapText exportSummary = new WrapText("steamdeck.export-summary");
        readonly FlowLayoutPanel exportActionBar = new FlowLayoutPanel { Name = "steamdeck.export-actions", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly Button exportBtn = Ui.Button("steamdeck.export-go", "Create USB / LocalSend Folder");
        readonly Button removeIncompleteBtn = Ui.Button("steamdeck.remove-incomplete", "Remove incomplete export");

        // Shared progress / footer
        readonly ProgressBar bar = new ProgressBar { Name = "steamdeck.progress", Height = 16 };
        readonly WrapText statusText = new WrapText("steamdeck.status");
        readonly WrapText warningText = new WrapText("steamdeck.warning") { ForeColor = Color.FromArgb(160, 96, 0) };
        readonly WrapText errorText = new WrapText("steamdeck.error") { ForeColor = Color.Firebrick };
        readonly WrapText successText = new WrapText("steamdeck.success") { ForeColor = Color.FromArgb(24, 104, 59) };
        readonly FlowLayoutPanel footer = Ui.Footer("steamdeck.footer");
        readonly Button cancelBtn = Ui.Button("steamdeck.cancel", Texts.Cancel);
        readonly Button closeBtn = Ui.Button("steamdeck.close", Texts.Close);

        CancellationTokenSource cts;
        Font normalFont;
        Font boldFont;
        bool updating;
        bool detailsExpanded;

        internal SteamDeckForm(ISteamDeckOps ops) {
            this.ops = ops;
            runner = new SteamDeckRunner(model, ops, a => Ui.Post(this, () => { a(); Render(); }));
            Icon = Ui.AppIcon(); Name = "steamdeck"; Text = Texts.SteamDeckTitle; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(620, 620); MinimumSize = new Size(540, 480);
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96F, 96F); Font = SystemFonts.MessageBoxFont; MaximizeBox = false;
            normalFont = Font;
            boldFont = new Font(Font, FontStyle.Bold);

            transportBar.Controls.AddRange(new Control[] { sshRadio, exportRadio });

            sshSetupHint.SetText(Texts.SteamDeckSshHint);
            hostLabel.SetText("Steam Deck address (Host / IP):");
            sshDefaultsNote.SetText(Texts.SteamDeckSshDefaultsNote);
            passLabel.SetText("Deck Desktop Mode password (never saved):");
            passNote.SetText(Texts.SteamDeckPasswordNote);
            keyPassLabel.SetText("SSH key passphrase (optional, never saved):");
            sshSavesNote.SetText(Texts.SteamDeckSavesNote);
            sshAdvancedFields.Controls.AddRange(new Control[] {
                Ui.Line("steamdeck.port-lbl", "Port:"), portBox,
                Ui.Line("steamdeck.user-lbl", "User:"), userBox,
            });
            sshModeCombo.Items.AddRange(new object[] { "Auto (recommended)", "Full Install (game + mod)", "Update Only (mod + launcher)" });
            sshModeCombo.SelectedIndex = 0;
            sshActionBar.Controls.AddRange(new Control[] { probeBtn, deployBtn });

            exportHint.SetText(Texts.SteamDeckExportHint);
            exportModeBar.Controls.AddRange(new Control[] { exportFullRadio, exportUpdateRadio });
            exportSavesNote.SetText(Texts.SteamDeckSavesNote);
            exportActionBar.Controls.AddRange(new Control[] { exportBtn, removeIncompleteBtn });
            exportBtn.Font = boldFont;

            stack.Controls.AddRange(new Control[] {
                bundleNotice,
                transportBar,
                sshSetupHint, copySshCmd, hostLabel, hostBox, sshDefaultsNote,
                passLabel, passBox, passNote,
                advancedToggle, sshAdvancedFields, useKeyBox, keyRow, keyPassLabel, keyPassBox,
                sshModeCombo, sshSavesBox, sshSavesNote, sshActionBar,
                remoteSummary, detailsToggle, remoteDetails,
                exportHint, exportRow, exportModeBar, exportSavesBox, exportSavesNote, exportSummary, exportActionBar,
                bar, statusText, warningText, errorText, successText
            });
            footer.Controls.AddRange(new Control[] { closeBtn, cancelBtn });
            stack.Dock = DockStyle.Fill;
            Controls.Add(stack);
            Controls.Add(footer);

            Wire();
            FormClosing += (s, e) => { if (!model.CanClose) { e.Cancel = true; } };
            Shown += (s, e) => {
                runner.Initialize();
                updating = true;
                try {
                    hostBox.Text = model.Host;
                    portBox.Text = model.Port.ToString();
                    userBox.Text = model.User;
                    keyRow.Box.Text = model.KeyPath;
                    useKeyBox.Checked = model.UseKey;
                } finally { updating = false; }
                Render();
            };
        }

        void Wire() {
            sshRadio.CheckedChanged += (s, e) => { if (!updating && sshRadio.Checked) { model.Transport = SteamDeckTransport.Ssh; Render(); } };
            exportRadio.CheckedChanged += (s, e) => { if (!updating && exportRadio.Checked) { model.Transport = SteamDeckTransport.Export; Render(); } };

            copySshCmd.Click += (s, e) => {
                try { Clipboard.SetText(Texts.SteamDeckEnableSshCommand); model.StatusText = "Copied: " + Texts.SteamDeckEnableSshCommand; }
                catch { model.StatusText = "Run on your Deck: " + Texts.SteamDeckEnableSshCommand; }
                Render();
            };
            hostBox.TextChanged += (s, e) => { if (!updating) { model.Host = hostBox.Text; model.RemoteStatus = null; model.SuccessText = ""; model.WarningText = ""; Render(); } };
            portBox.TextChanged += (s, e) => { if (!updating) { model.Port = int.TryParse(portBox.Text, out int p) ? p : 0; model.RemoteStatus = null; model.SuccessText = ""; model.WarningText = ""; Render(); } };
            userBox.TextChanged += (s, e) => { if (!updating) { model.User = userBox.Text; model.RemoteStatus = null; model.SuccessText = ""; model.WarningText = ""; Render(); } };
            passBox.TextChanged += (s, e) => { if (!updating) { model.Password = passBox.Text; Render(); } };
            advancedToggle.Click += (s, e) => { model.AdvancedExpanded = !model.AdvancedExpanded; Render(); };
            useKeyBox.CheckedChanged += (s, e) => { if (!updating) { model.UseKey = useKeyBox.Checked; Render(); } };
            keyRow.Box.TextChanged += (s, e) => { if (!updating) { model.KeyPath = keyRow.Box.Text; Render(); } };
            keyPassBox.TextChanged += (s, e) => { if (!updating) { model.KeyPassphrase = keyPassBox.Text; Render(); } };
            keyRow.Action.Click += (s, e) => {
                using (var dlg = new OpenFileDialog { Title = "Select SSH Private Key", CheckFileExists = true, Filter = "All files (*.*)|*.*" }) {
                    if (dlg.ShowDialog(this) == DialogResult.OK) { keyRow.Box.Text = dlg.FileName; }
                }
            };
            sshModeCombo.SelectedIndexChanged += (s, e) => {
                if (!updating) {
                    model.SshModeChoice = sshModeCombo.SelectedIndex == 1 ? SteamDeckModeChoice.FullInstall
                        : sshModeCombo.SelectedIndex == 2 ? SteamDeckModeChoice.UpdateOnly : SteamDeckModeChoice.Auto;
                    model.ErrorText = "";
                    model.SuccessText = "";
                    model.WarningText = "";
                    Render();
                }
            };
            sshSavesBox.CheckedChanged += (s, e) => {
                if (!updating) {
                    model.SshIncludeSaves = sshSavesBox.Checked;
                    model.ErrorText = "";
                    model.SuccessText = "";
                    model.WarningText = "";
                    Render();
                }
            };
            probeBtn.Click += (s, e) => StartBackground(token => runner.ProbeSsh(ConfirmHostKey, token));
            deployBtn.Click += (s, e) => StartBackground(token => runner.DeploySsh(ConfirmHostKey, token, ConfirmClientWarning));
            detailsToggle.Click += (s, e) => { detailsExpanded = !detailsExpanded; Render(); };

            exportRow.Box.TextChanged += (s, e) => { if (!updating) { model.ExportFolder = exportRow.Box.Text; model.ExportPlan = null; Render(); } };
            exportRow.Box.Leave += (s, e) => { if (!updating && model.CanPlanExport) { runner.PlanExport(); Render(); } };
            exportRow.Action.Click += (s, e) => {
                using (var picker = new FolderBrowserDialog { Description = "Choose a USB flash drive, microSD card, or local folder for the Steam Deck package.", ShowNewFolderButton = true }) {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    exportRow.Box.Text = picker.SelectedPath;
                    model.ExportFolder = picker.SelectedPath;
                    if (model.CanPlanExport) runner.PlanExport();
                    Render();
                }
            };
            exportFullRadio.CheckedChanged += (s, e) => { if (!updating && exportFullRadio.Checked) { model.ExportMode = SteamDeckDeployMode.FullInstall; if (model.CanPlanExport) runner.PlanExport(); Render(); } };
            exportUpdateRadio.CheckedChanged += (s, e) => { if (!updating && exportUpdateRadio.Checked) { model.ExportMode = SteamDeckDeployMode.UpdateOnly; if (model.CanPlanExport) runner.PlanExport(); Render(); } };
            exportSavesBox.CheckedChanged += (s, e) => { if (!updating) { model.ExportIncludeSaves = exportSavesBox.Checked; if (model.CanPlanExport) runner.PlanExport(); Render(); } };
            exportBtn.Click += (s, e) => StartBackground(token => runner.Export(token));
            removeIncompleteBtn.Click += (s, e) => {
                string pkg = model.ExportPlan?.PackageDir;
                if (string.IsNullOrEmpty(pkg) || !SteamDeckPackage.IsIncompleteExport(pkg)) return;
                if (MessageBox.Show(this, "Remove incomplete SoloStone export folder?\r\n\r\n" + pkg, "Remove incomplete export", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try {
                    SteamDeckPackage.RemoveIncompleteExport(pkg);
                    if (model.CanPlanExport) runner.PlanExport();
                    else model.ExportPlan = null;
                } catch (Exception ex) {
                    model.EndError(Messages.Friendly(ex));
                }
                Render();
            };

            cancelBtn.Click += (s, e) => {
                if (model.CanCancel && cts != null) { model.CancelRequested = true; cts.Cancel(); Render(); }
            };
            closeBtn.Click += (s, e) => Close();
        }

        void StartBackground(Action<CancellationToken> work) {
            cts?.Dispose();
            cts = new CancellationTokenSource();
            var token = cts.Token;
            Task.Run(() => work(token));
        }

        bool ConfirmHostKey(HostKeyChallenge challenge) {
            bool result = false;
            void Ask() {
                string verifyHelp = Texts.SteamDeckHostKeyHelp + "\r\nTo verify on your Deck, open Konsole and run:\r\n  " + SteamDeckSshClient.HostKeyVerifyCommandFor(challenge.Algorithm);
                string text = challenge.Changed
                    ? "WARNING: The identity key for " + challenge.Host + ":" + challenge.Port + " has CHANGED!\r\n\r\n"
                      + "Algorithm: " + challenge.Algorithm + "\r\n"
                      + "Previous:  " + challenge.PreviousFingerprint + "\r\n"
                      + "New:       " + challenge.Fingerprint + "\r\n\r\n"
                      + verifyHelp + "\r\n\r\n"
                      + "Only continue if you reinstalled SteamOS or replaced this Deck."
                    : "Verify your Steam Deck before connecting:\r\n\r\n"
                      + verifyHelp + "\r\n\r\n"
                      + "Host: " + challenge.Host + ":" + challenge.Port + "\r\n"
                      + "Algorithm: " + challenge.Algorithm + "\r\n"
                      + "Fingerprint: " + challenge.Fingerprint + "\r\n\r\n"
                      + "Click Yes only if this matches your Deck.";
                result = MessageBox.Show(this, text, challenge.Changed ? "Steam Deck Identity Changed" : "Verify Steam Deck Host Key", MessageBoxButtons.YesNo,
                    challenge.Changed ? MessageBoxIcon.Warning : MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }
            if (InvokeRequired) Invoke((Action)Ask);
            else Ask();
            return result;
        }

        bool ConfirmClientWarning(string message) {
            bool result = false;
            void Ask() {
                result = MessageBox.Show(this,
                    message + "\r\n\r\nContinue installing this Hearthstone version on your Steam Deck anyway?",
                    "Hearthstone Client Warning",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }
            if (InvokeRequired) Invoke((Action)Ask);
            else Ask();
            return result;
        }

        void Render() {
            if (IsDisposed) return;
            updating = true;
            try {
                bool isSsh = model.Transport == SteamDeckTransport.Ssh;
                bool free = !model.Busy;
                bundleNotice.Visible = !model.BundleReady;
                bundleNotice.SetText(model.BundleProblem ?? "");
                sshRadio.Enabled = exportRadio.Enabled = free;

                sshSetupHint.Visible = copySshCmd.Visible = hostLabel.Visible = hostBox.Visible = sshDefaultsNote.Visible
                    = advancedToggle.Visible = sshModeCombo.Visible = sshSavesBox.Visible = sshActionBar.Visible = isSsh;
                sshSavesNote.Visible = isSsh && model.SshIncludeSaves;
                passLabel.Visible = passBox.Visible = passNote.Visible = isSsh && !model.UseKey;
                advancedToggle.Text = model.AdvancedExpanded ? "Advanced (Port, User, SSH key) ▾" : "Advanced (Port, User, SSH key) ▸";
                sshAdvancedFields.Visible = useKeyBox.Visible = isSsh && model.AdvancedExpanded;
                keyRow.Visible = keyPassLabel.Visible = keyPassBox.Visible = isSsh && model.AdvancedExpanded && model.UseKey;

                remoteSummary.Visible = isSsh && model.RemoteSummaryText.Length != 0;
                remoteSummary.ForeColor = model.RemoteReadyForAction ? Color.FromArgb(24, 104, 59) : SystemColors.ControlText;
                remoteSummary.SetText(model.RemoteSummaryText);
                int modeIdx = model.SshModeChoice == SteamDeckModeChoice.FullInstall ? 1
                    : model.SshModeChoice == SteamDeckModeChoice.UpdateOnly ? 2 : 0;
                if (sshModeCombo.SelectedIndex != modeIdx) sshModeCombo.SelectedIndex = modeIdx;
                detailsToggle.Visible = isSsh && model.HasCheckedDeck;
                detailsToggle.Text = detailsExpanded ? "Details ▾" : "Details ▸";
                remoteDetails.Visible = isSsh && model.HasCheckedDeck && detailsExpanded;
                remoteDetails.SetText(model.RemoteDetailsText);

                copySshCmd.Enabled = advancedToggle.Enabled = free;
                hostBox.Enabled = portBox.Enabled = userBox.Enabled = useKeyBox.Enabled = passBox.Enabled = keyRow.Box.Enabled = keyRow.Action.Enabled = keyPassBox.Enabled = sshModeCombo.Enabled = sshSavesBox.Enabled = free;
                probeBtn.Enabled = model.CanProbe;
                deployBtn.Visible = model.HasCheckedDeck;
                deployBtn.Enabled = model.CanDeploySsh;
                deployBtn.Text = model.EffectiveSshMode == SteamDeckDeployMode.UpdateOnly ? "Update Steam Deck (~45 MB)" : "Install on Steam Deck (~13 GB)";
                probeBtn.Font = model.HasCheckedDeck ? normalFont : boldFont;
                deployBtn.Font = model.HasCheckedDeck ? boldFont : normalFont;

                exportHint.Visible = exportRow.Visible = exportModeBar.Visible = exportSavesBox.Visible
                    = exportSummary.Visible = exportActionBar.Visible = !isSsh;
                exportSavesNote.Visible = !isSsh && model.ExportIncludeSaves;
                exportRow.Box.Enabled = exportRow.Action.Enabled = exportFullRadio.Enabled = exportUpdateRadio.Enabled = exportSavesBox.Enabled = free;
                exportSummary.SetText(model.ExportSummaryText);
                exportSummary.ForeColor = model.ExportPlan != null && !model.ExportPlan.Ready ? Color.Firebrick : SystemColors.ControlText;
                exportBtn.Enabled = model.CanExport;
                removeIncompleteBtn.Visible = !isSsh && free && model.ExportPlan != null && !model.ExportPlan.Ready && SteamDeckPackage.IsIncompleteExport(model.ExportPlan.PackageDir);

                bar.Visible = model.Busy;
                if (model.Busy) {
                    if (model.ProgressPercent >= 0) { bar.Style = ProgressBarStyle.Continuous; bar.Value = Math.Min(100, Math.Max(0, model.ProgressPercent)); }
                    else bar.Style = ProgressBarStyle.Marquee;
                }
                statusText.Visible = model.StatusText.Length != 0;
                statusText.SetText(model.StatusText);
                warningText.Visible = model.WarningText.Length != 0;
                warningText.SetText(model.WarningText);
                string err = model.ActiveErrorText;
                errorText.Visible = err.Length != 0;
                errorText.SetText(err);
                successText.Visible = model.SuccessText.Length != 0;
                successText.SetText(model.SuccessText);
                cancelBtn.Enabled = model.CanCancel;
                cancelBtn.Visible = model.Busy;
                closeBtn.Enabled = model.CanClose;
            } finally { updating = false; }
            stack.PerformLayout();
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                cts?.Dispose();
                boldFont?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
