using System;
using System.Linq;
using System.Threading;
using Avalonia;

namespace SoloStone
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string root = ArgValue(args, "--root");
            string bundle = ArgValue(args, "--bundle");
            string source = ArgValue(args, "--source");
            string target = ArgValue(args, "--client");
            bool quiet = args.Contains("--quiet");
            bool acceptWarning = args.Contains("--accept-warning");
            bool deleteSaves = args.Contains("--delete-saves");
            string command = args.FirstOrDefault(a => !a.StartsWith("-", StringComparison.Ordinal)) ?? "launch";

            var backend = new MacLauncherBackend(root, bundle);

            if (quiet)
            {
                try
                {
                    if (command == "status")
                    {
                        var (record, verdict, err) = backend.LoadStatus();
                        if (record == null)
                        {
                            Console.WriteLine(err != null ? "Error: " + err : "Not installed.");
                            return err != null ? 1 : 0;
                        }
                        Console.WriteLine("Installed: " + record.ReleaseVersion + " | Client: " + record.ClientVersion + " | " + verdict?.KindName);
                        return 0;
                    }
                    if (command == "check-client")
                    {
                        var v = backend.CheckSourceClient(source ?? backend.FindClients().FirstOrDefault() ?? "");
                        Console.WriteLine(v.KindName + ": " + v.Message);
                        return v.Kind == VerdictKind.Block ? 1 : 0;
                    }
                    if (command == "setup")
                    {
                        string src = source ?? backend.FindClients().FirstOrDefault()
                            ?? throw new InvalidOperationException("No Hearthstone folder found. Pass --source <folder>.");
                        string dst = target ?? backend.DefaultClientTarget;
                        backend.Setup(src, dst, acceptWarning, (step, msg, _, _) => Console.WriteLine("[" + (step + 1) + "/5] " + msg), CancellationToken.None);
                        Console.WriteLine("Setup complete.");
                        return 0;
                    }
                    if (command == "launch")
                    {
                        return backend.Launch(acceptWarning, Console.WriteLine);
                    }
                    if (command == "uninstall")
                    {
                        backend.Uninstall(deleteSaves);
                        Console.WriteLine("Uninstalled.");
                        return 0;
                    }
                    Console.Error.WriteLine("Unknown command: " + command);
                    return 1;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return 1;
                }
            }

            App.Backend = backend;
            App.ForceWizard = command == "wizard";
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }

        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();

        static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }
    }
}
