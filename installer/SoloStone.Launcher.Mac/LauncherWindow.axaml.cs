using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace SoloStone
{
    public partial class LauncherWindow : Window
    {
        readonly MacLauncherBackend backend;
        InstallRecord record;
        Verdict verdict;
        bool busy;

        public LauncherWindow() : this(new MacLauncherBackend()) { }

        public LauncherWindow(MacLauncherBackend backend)
        {
            this.backend = backend;
            InitializeComponent();
            RefreshStatus();
        }

        void RefreshStatus()
        {
            busy = true;
            PlayButton.IsEnabled = false;
            HeadlineText.Text = "Checking installation…";
            NoticeText.IsVisible = false;

            Task.Run(() =>
            {
                var status = backend.LoadStatus();
                Dispatcher.UIThread.Post(() =>
                {
                    busy = false;
                    record = status.Record;
                    verdict = status.Verdict;

                    if (record == null)
                    {
                        SetPill("Not set up", "#FF453A");
                        VersionLine.Text = "SoloStone";
                        HeadlineText.Text = status.Error ?? Texts.NotInstalled;
                        DetailText.Text = "";
                        TestedLine.Text = "";
                        YourLine.Text = "";
                        PlayButton.Content = "Run Setup";
                        PlayButton.IsEnabled = true;
                        UninstallButton.IsVisible = false;
                        return;
                    }

                    VersionLine.Text = Texts.SoloStoneLine(record.ReleaseVersion);
                    TestedLine.Text = Texts.TestedLine(Texts.Version(verdict?.TestedVersion, verdict?.TestedBuild));
                    YourLine.Text = Texts.YourLine(Texts.Version(verdict?.FoundVersion ?? record.ClientVersion, verdict?.FoundBuild));
                    HeadlineText.Text = verdict != null ? Texts.Headline(verdict) : "";
                    DetailText.Text = Texts.Detail(verdict);
                    WarningConfirm.IsVisible = verdict?.Kind == VerdictKind.Warning;
                    UninstallButton.IsVisible = true;
                    PlayButton.Content = "Play";

                    if (verdict?.Kind == VerdictKind.Allow)
                        SetPill("Ready", "#34C759");
                    else if (verdict?.Kind == VerdictKind.Warning)
                        SetPill("Warning", "#E5A00D");
                    else
                        SetPill("Blocked", "#FF453A");

                    UpdatePlayEnabled();
                });
            });
        }

        void SetPill(string label, string hex)
        {
            StatusPillText.Text = label;
            var color = Color.Parse(hex);
            StatusPillText.Foreground = new SolidColorBrush(color);
            StatusPill.Background = new SolidColorBrush(Color.FromArgb(36, color.R, color.G, color.B));
        }

        void UpdatePlayEnabled()
        {
            if (busy || UninstallPanel.IsVisible)
            {
                PlayButton.IsEnabled = false;
                return;
            }
            if (record == null)
            {
                PlayButton.IsEnabled = true;
                return;
            }
            PlayButton.IsEnabled = verdict != null
                && (verdict.Kind == VerdictKind.Allow
                    || (verdict.Kind == VerdictKind.Warning && WarningConfirm.IsChecked == true));
        }

        void OnWarningChanged(object sender, RoutedEventArgs e) => UpdatePlayEnabled();

        void OnPlay(object sender, RoutedEventArgs e)
        {
            if (record == null)
            {
                var wizard = new WizardWindow(backend);
                wizard.Show();
                Close();
                return;
            }

            busy = true;
            PlayButton.IsEnabled = false;
            UninstallButton.IsEnabled = false;
            NoticeText.IsVisible = false;
            PlayButton.Content = "Starting SoloStone…";
            SetPill("Running", "#C88A1E");
            bool acceptWarning = WarningConfirm.IsChecked == true;

            Task.Run(() =>
            {
                try
                {
                    int exitCode = backend.Launch(acceptWarning, msg =>
                    {
                        Dispatcher.UIThread.Post(() => PlayButton.Content = msg);
                    });

                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        UninstallButton.IsEnabled = true;
                        PlayButton.Content = "Play";
                        if (exitCode != 0)
                        {
                            NoticeText.Text = "SoloStone exited with code " + exitCode + ". Check Logs for details.";
                            NoticeText.Foreground = SolidColorBrush.Parse("#FF453A");
                            NoticeText.IsVisible = true;
                        }
                        RefreshStatus();
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        UninstallButton.IsEnabled = true;
                        PlayButton.Content = "Play";
                        NoticeText.Text = ex.Message;
                        NoticeText.Foreground = SolidColorBrush.Parse("#FF453A");
                        NoticeText.IsVisible = true;
                        RefreshStatus();
                    });
                }
            });
        }

        void OnOpenSaves(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(MacHost.SaveRoot);
            MacHost.RevealInFinder(MacHost.SaveRoot);
        }

        void OnOpenLogs(object sender, RoutedEventArgs e)
        {
            string reports = Path.Combine(backend.Root, "reports");
            Directory.CreateDirectory(reports);
            MacHost.RevealInFinder(reports);
        }

        void OnUninstall(object sender, RoutedEventArgs e)
        {
            UninstallPanel.IsVisible = true;
            DeleteSavesCheck.IsChecked = false;
            UpdatePlayEnabled();
        }

        void OnCancelUninstall(object sender, RoutedEventArgs e)
        {
            UninstallPanel.IsVisible = false;
            UpdatePlayEnabled();
        }

        void OnConfirmUninstall(object sender, RoutedEventArgs e)
        {
            bool deleteSaves = DeleteSavesCheck.IsChecked == true;
            busy = true;
            UninstallPanel.IsVisible = false;
            PlayButton.IsEnabled = false;
            HeadlineText.Text = "Removing SoloStone copy…";

            Task.Run(() =>
            {
                try
                {
                    backend.Uninstall(deleteSaves);
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        RefreshStatus();
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        NoticeText.Text = ex.Message;
                        NoticeText.Foreground = SolidColorBrush.Parse("#FF453A");
                        NoticeText.IsVisible = true;
                        RefreshStatus();
                    });
                }
            });
        }
    }
}
