using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SoloStone
{
    public partial class SteamDeckWindow : Window
    {
        readonly SteamDeckModel model = new SteamDeckModel();
        readonly SteamDeckRunner runner;
        CancellationTokenSource cts;
        bool updating = true;
        bool detailsExpanded;

        public SteamDeckWindow() : this(new MacLauncherBackend().SteamDeckOps()) { }

        public SteamDeckWindow(ISteamDeckOps ops)
        {
            InitializeComponent();
            runner = new SteamDeckRunner(model, ops, a => Dispatcher.UIThread.Post(() => { a(); Render(); }));
            Closing += (_, e) => { if (!model.CanClose) e.Cancel = true; };
            Opened += (_, _) =>
            {
                var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                if (screen != null && screen.Scaling > 0)
                {
                    double maxLogical = screen.WorkingArea.Height / screen.Scaling * 0.9;
                    if (maxLogical > 380) MaxHeight = Math.Min(760, maxLogical);
                }
                runner.Initialize();
                updating = true;
                try
                {
                    HostBox.Text = model.Host;
                    PortBox.Text = model.Port.ToString();
                    UserBox.Text = model.User;
                    KeyPathBox.Text = model.KeyPath;
                    UseKeyBox.IsChecked = model.UseKey;
                    ExportUpdateRadio.IsChecked = model.ExportMode == SteamDeckDeployMode.UpdateOnly;
                    ExportFullRadio.IsChecked = model.ExportMode == SteamDeckDeployMode.FullInstall;
                }
                finally { updating = false; }
                Render();
            };
            updating = false;
        }

        void OnTransportChanged(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            model.Transport = ExportRadio.IsChecked == true ? SteamDeckTransport.Export : SteamDeckTransport.Ssh;
            Render();
        }

        async void OnCopySshCommand(object sender, RoutedEventArgs e)
        {
            try
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                {
                    await clipboard.SetTextAsync(Texts.SteamDeckEnableSshCommand);
                    model.StatusText = "Copied: " + Texts.SteamDeckEnableSshCommand;
                }
                else
                {
                    model.StatusText = "Run on your Deck: " + Texts.SteamDeckEnableSshCommand;
                }
            }
            catch
            {
                model.StatusText = "Run on your Deck: " + Texts.SteamDeckEnableSshCommand;
            }
            Render();
        }

        void OnSshFieldChanged(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            model.Host = HostBox.Text ?? "";
            model.Port = int.TryParse(PortBox.Text, out int p) ? p : 0;
            model.User = UserBox.Text ?? "";
            model.RemoteStatus = null;
            Render();
        }

        void OnPasswordChanged(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            model.Password = PasswordBox.Text ?? "";
            Render();
        }

        void OnToggleAdvanced(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            model.AdvancedExpanded = !model.AdvancedExpanded;
            Render();
        }

        void OnToggleDetails(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            detailsExpanded = !detailsExpanded;
            Render();
        }

        void OnUseKeyChanged(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            model.UseKey = UseKeyBox.IsChecked == true;
            Render();
        }

        void OnKeyPathChanged(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            model.KeyPath = KeyPathBox.Text ?? "";
            Render();
        }

        void OnKeyPassphraseChanged(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            model.KeyPassphrase = KeyPassphraseBox.Text ?? "";
            Render();
        }

        async void OnBrowseKey(object sender, RoutedEventArgs e)
        {
            var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select SSH private key",
                AllowMultiple = false,
            });
            if (picked != null && picked.Count > 0 && picked[0].TryGetLocalPath() is string path && !string.IsNullOrWhiteSpace(path))
            {
                KeyPathBox.Text = path;
                model.KeyPath = path;
                Render();
            }
        }

        void OnSshModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updating) return;
            model.SshModeChoice = SshModeCombo.SelectedIndex == 1 ? SteamDeckModeChoice.UpdateOnly
                : SshModeCombo.SelectedIndex == 2 ? SteamDeckModeChoice.FullInstall
                : SteamDeckModeChoice.Auto;
            Render();
        }

        void OnSshSavesChanged(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            model.SshIncludeSaves = SshSavesBox.IsChecked == true;
            Render();
        }

        void QueuePlanExport()
        {
            if (!model.CanPlanExport) return;
            Task.Run(() => runner.PlanExport());
        }

        void OnExternalClientChanged(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            string value = (sender as TextBox)?.Text ?? "";
            model.ExternalClientFolder = value;
            runner.InvalidateExportPlan();
            updating = true;
            try
            {
                if (!ReferenceEquals(sender, SshExternalClientBox)) SshExternalClientBox.Text = value;
                if (!ReferenceEquals(sender, ExportExternalClientBox)) ExportExternalClientBox.Text = value;
            }
            finally { updating = false; }
            Render();
        }

        async void OnBrowseExternalClient(object sender, RoutedEventArgs e)
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select Windows Hearthstone folder (containing Hearthstone.exe)",
                AllowMultiple = false,
            });
            if (picked != null && picked.Count > 0 && picked[0].TryGetLocalPath() is string path && !string.IsNullOrWhiteSpace(path))
            {
                updating = true;
                try
                {
                    SshExternalClientBox.Text = path;
                    ExportExternalClientBox.Text = path;
                }
                finally { updating = false; }
                model.ExternalClientFolder = path;
                runner.InvalidateExportPlan();
                if (model.Transport == SteamDeckTransport.Export) QueuePlanExport();
                Render();
            }
        }

        void OnExportPathChanged(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            model.ExportFolder = ExportPathBox.Text ?? "";
            runner.InvalidateExportPlan();
            Render();
        }

        void OnExportPathLostFocus(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            if (model.Transport == SteamDeckTransport.Export) QueuePlanExport();
        }

        async void OnBrowseExport(object sender, RoutedEventArgs e)
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose a USB flash drive, microSD card, or local folder",
                AllowMultiple = false,
            });
            if (picked != null && picked.Count > 0 && picked[0].TryGetLocalPath() is string path && !string.IsNullOrWhiteSpace(path))
            {
                ExportPathBox.Text = path;
                model.ExportFolder = path;
                QueuePlanExport();
                Render();
            }
        }

        void OnExportModeChanged(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            model.ExportMode = ExportFullRadio.IsChecked == true ? SteamDeckDeployMode.FullInstall : SteamDeckDeployMode.UpdateOnly;
            runner.InvalidateExportPlan();
            QueuePlanExport();
            Render();
        }

        void OnExportSavesChanged(object sender, RoutedEventArgs e)
        {
            if (updating) return;
            model.ExportIncludeSaves = ExportSavesBox.IsChecked == true;
            runner.InvalidateExportPlan();
            QueuePlanExport();
            Render();
        }

        void OnProbe(object sender, RoutedEventArgs e) => StartBackground(token => runner.ProbeSsh(ConfirmHostKey, token));
        void OnDeploy(object sender, RoutedEventArgs e) => StartBackground(token => runner.DeploySsh(ConfirmHostKey, token));
        void OnExport(object sender, RoutedEventArgs e) => StartBackground(token => runner.Export(token));

        async void OnRemoveIncomplete(object sender, RoutedEventArgs e)
        {
            string pkg = model.ExportPlan?.PackageDir;
            if (string.IsNullOrEmpty(pkg) || !SteamDeckPackage.IsIncompleteExport(pkg)) return;

            var yesBtn = new Button { Content = "Remove folder" };
            yesBtn.Classes.Add("primary");
            var noBtn = new Button { Content = Texts.Cancel, IsCancel = true };
            noBtn.Classes.Add("secondary");
            var confirm = new Window
            {
                Title = "Remove incomplete export",
                Width = 440,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(24),
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = "Remove this incomplete SoloStone export folder?\n\n" + pkg, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { noBtn, yesBtn },
                        },
                    },
                },
            };
            yesBtn.Click += (_, _) => confirm.Close(true);
            noBtn.Click += (_, _) => confirm.Close(false);
            if (!await confirm.ShowDialog<bool>(this)) return;
            try
            {
                SteamDeckPackage.RemoveIncompleteExport(pkg);
                if (model.CanPlanExport) runner.PlanExport();
                else model.ExportPlan = null;
            }
            catch (Exception ex)
            {
                model.EndError(Messages.Friendly(ex));
            }
            Render();
        }

        void OnCancel(object sender, RoutedEventArgs e)
        {
            if (model.CanCancel && cts != null)
            {
                model.CancelRequested = true;
                cts.Cancel();
                Render();
            }
        }

        void OnClose(object sender, RoutedEventArgs e) => Close();

        void StartBackground(Action<CancellationToken> work)
        {
            cts?.Dispose();
            cts = new CancellationTokenSource();
            var token = cts.Token;
            Task.Run(() => work(token));
        }

        bool ConfirmHostKey(HostKeyChallenge challenge)
        {
            return Dispatcher.UIThread.InvokeAsync(async () =>
            {
                string verifyHelp = Texts.SteamDeckHostKeyHelp + "\nTo verify on your Deck, open Konsole and run:\n  " + SteamDeckSshClient.HostKeyVerifyCommandFor(challenge.Algorithm);
                string body = challenge.Changed
                    ? "WARNING: The identity key for " + challenge.Host + ":" + challenge.Port + " has CHANGED!\n\n"
                      + "Algorithm: " + challenge.Algorithm + "\n"
                      + "Previous:  " + challenge.PreviousFingerprint + "\n"
                      + "New:       " + challenge.Fingerprint + "\n\n"
                      + verifyHelp + "\n\n"
                      + "Only continue if you reinstalled SteamOS or replaced this Deck."
                    : "Verify your Steam Deck before connecting:\n\n"
                      + verifyHelp + "\n\n"
                      + "Host: " + challenge.Host + ":" + challenge.Port + "\n"
                      + "Algorithm: " + challenge.Algorithm + "\n"
                      + "Fingerprint: " + challenge.Fingerprint;

                var trustBtn = new Button { Content = "I verified this Deck" };
                trustBtn.Classes.Add("primary");
                var cancelBtn = new Button { Content = Texts.Cancel, IsCancel = true };
                cancelBtn.Classes.Add("secondary");

                var dialog = new Window
                {
                    Title = challenge.Changed ? "Steam Deck Identity Changed" : "Verify Steam Deck Host Key",
                    Width = 480,
                    SizeToContent = SizeToContent.Height,
                    CanResize = false,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = new StackPanel
                    {
                        Margin = new Thickness(24),
                        Spacing = 12,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = challenge.Changed ? "Steam Deck identity changed" : "Verify your Steam Deck",
                                FontSize = 15,
                                FontWeight = FontWeight.SemiBold,
                                Foreground = challenge.Changed ? SolidColorBrush.Parse("#FF453A") : Brushes.White,
                            },
                            new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                HorizontalAlignment = HorizontalAlignment.Right,
                                Spacing = 8,
                                Children = { cancelBtn, trustBtn },
                            },
                        },
                    },
                };
                trustBtn.Click += (_, _) => dialog.Close(true);
                cancelBtn.Click += (_, _) => dialog.Close(false);
                return await dialog.ShowDialog<bool>(this);
            }).GetAwaiter().GetResult();
        }

        void Render()
        {
            if (BundleNoticePanel == null) return;
            updating = true;
            try
            {
                bool isSsh = model.Transport == SteamDeckTransport.Ssh;
                bool free = !model.Busy;

                BundleNoticePanel.IsVisible = !model.BundleReady;
                BundleNoticeText.Text = model.BundleProblem ?? "";
                SshRadio.IsEnabled = ExportRadio.IsEnabled = free;

                SshPanel.IsVisible = isSsh;
                ExportPanel.IsVisible = !isSsh;

                CopySshCommandButton.IsEnabled = free;
                HostBox.IsEnabled = PortBox.IsEnabled = UserBox.IsEnabled = UseKeyBox.IsEnabled = AdvancedToggleButton.IsEnabled = free;
                AdvancedToggleButton.Content = model.AdvancedExpanded ? "Advanced (Port, User, SSH key) ▾" : "Advanced (Port, User, SSH key) ▸";
                AdvancedPanel.IsVisible = model.AdvancedExpanded;
                PasswordRow.IsVisible = !model.UseKey;
                PasswordBox.IsEnabled = free;
                KeyRow.IsVisible = model.UseKey;
                KeyPathBox.IsEnabled = BrowseKeyButton.IsEnabled = KeyPassphraseBox.IsEnabled = free;
                SshModeCombo.IsEnabled = free;
                SshExternalClientPanel.IsVisible = model.NeedsExternalClientForSsh;
                SshExternalClientBox.IsEnabled = SshBrowseClientButton.IsEnabled = free;
                SshSavesBox.IsEnabled = free && model.CanExportSaves;
                SshSavesBox.IsChecked = model.CanExportSaves && model.SshIncludeSaves;
                SshSavesNoteText.IsVisible = model.CanExportSaves && model.SshIncludeSaves;
                ProbeButton.IsEnabled = model.CanProbe;
                DeployButton.IsVisible = model.HasCheckedDeck;
                DeployButton.IsEnabled = model.CanDeploySsh;
                DeployButton.Content = model.EffectiveSshMode == SteamDeckDeployMode.UpdateOnly ? "Update Steam Deck (~45 MB)" : "Install on Steam Deck (~13 GB)";

                if (model.HasCheckedDeck)
                {
                    ProbeButton.Classes.Remove("primary");
                    if (!ProbeButton.Classes.Contains("secondary")) ProbeButton.Classes.Add("secondary");
                    DeployButton.Classes.Remove("secondary");
                    if (!DeployButton.Classes.Contains("primary")) DeployButton.Classes.Add("primary");
                }
                else
                {
                    ProbeButton.Classes.Remove("secondary");
                    if (!ProbeButton.Classes.Contains("primary")) ProbeButton.Classes.Add("primary");
                    DeployButton.Classes.Remove("primary");
                    if (!DeployButton.Classes.Contains("secondary")) DeployButton.Classes.Add("secondary");
                }

                RemoteSummaryText.IsVisible = !string.IsNullOrEmpty(model.RemoteSummaryText) && model.SuccessText != model.RemoteSummaryText;
                RemoteSummaryText.Text = model.RemoteSummaryText;
                DetailsToggleButton.IsVisible = model.HasCheckedDeck;
                DetailsToggleButton.Content = detailsExpanded ? "Details ▾" : "Details ▸";
                RemoteDetailsText.IsVisible = model.HasCheckedDeck && detailsExpanded;
                RemoteDetailsText.Text = model.RemoteDetailsText;

                ExportPathBox.IsEnabled = BrowseExportButton.IsEnabled = free;
                ExportUpdateRadio.IsEnabled = ExportFullRadio.IsEnabled = free;
                ExportExternalClientPanel.IsVisible = model.NeedsExternalClientForExport;
                ExportExternalClientBox.IsEnabled = ExportBrowseClientButton.IsEnabled = free;
                ExportSavesBox.IsEnabled = free && model.CanExportSaves;
                ExportSavesBox.IsChecked = model.CanExportSaves && model.ExportIncludeSaves;
                ExportSavesNoteText.IsVisible = model.CanExportSaves && model.ExportIncludeSaves;
                ExportSummaryText.Text = model.ExportSummaryText;
                ExportSummaryText.Foreground = model.ExportPlan != null && !model.ExportPlan.Ready
                    ? SolidColorBrush.Parse("#FF453A")
                    : SolidColorBrush.Parse("#C8C8CC");
                ExportGoButton.IsEnabled = model.CanExport;
                RemoveIncompleteButton.IsVisible = free && model.ExportPlan != null && !model.ExportPlan.Ready && SteamDeckPackage.IsIncompleteExport(model.ExportPlan.PackageDir);

                ProgressBar.IsVisible = model.Busy;
                if (model.Busy)
                {
                    if (model.ProgressPercent >= 0)
                    {
                        ProgressBar.IsIndeterminate = false;
                        ProgressBar.Value = Math.Clamp(model.ProgressPercent, 0, 100);
                    }
                    else
                    {
                        ProgressBar.IsIndeterminate = true;
                    }
                }
                StatusText.Text = model.StatusText ?? "";
                WarningText.IsVisible = !string.IsNullOrEmpty(model.WarningText);
                WarningText.Text = model.WarningText ?? "";
                ErrorText.IsVisible = !string.IsNullOrEmpty(model.ErrorText);
                ErrorText.Text = model.ErrorText ?? "";
                SuccessText.IsVisible = !string.IsNullOrEmpty(model.SuccessText);
                SuccessText.Text = model.SuccessText ?? "";
                CancelButton.IsVisible = model.Busy;
                CancelButton.IsEnabled = model.CanCancel;
                CloseButton.IsEnabled = model.CanClose;
            }
            finally { updating = false; }
        }
    }
}
