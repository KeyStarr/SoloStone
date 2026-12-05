using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SoloStone
{
    public sealed class App : Application
    {
        public static MacLauncherBackend Backend { get; set; }
        public static bool ForceWizard { get; set; }

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var backend = Backend ?? new MacLauncherBackend();
                if (ForceWizard || !backend.IsInstalled)
                    desktop.MainWindow = new WizardWindow(backend);
                else
                    desktop.MainWindow = new LauncherWindow(backend);
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
