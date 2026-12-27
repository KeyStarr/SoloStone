using System;
using System.Collections.Generic;
using System.IO;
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
            string deckBundle = ArgValue(args, "--deck-bundle");
            string source = ArgValue(args, "--source");
            string target = ArgValue(args, "--client");
            string outPath = ArgValue(args, "--out");
            string host = ArgValue(args, "--host");
            string portRaw = ArgValue(args, "--port");
            string user = ArgValue(args, "--user");
            string password = ArgValue(args, "--password");
            string keyPath = ArgValue(args, "--key");
            string keyPassphrase = ArgValue(args, "--key-passphrase");
            bool quiet = args.Contains("--quiet");
            bool acceptWarning = args.Contains("--accept-warning");
            bool allowNoRollback = args.Contains("--no-rollback");
            bool deleteSaves = args.Contains("--delete-saves");
            bool updateOnly = args.Contains("--update-only");
            bool fullInstall = args.Contains("--full");
            bool includeSaves = args.Contains("--include-saves");
            bool trustHostKey = args.Contains("--trust-host-key");
            string command = args.FirstOrDefault(a => !a.StartsWith("-", StringComparison.Ordinal)) ?? "launch";

            var backend = new MacLauncherBackend(root, bundle, deckBundleDir: deckBundle);

            if (quiet)
            {
                try
                {
                    if (command == "status")
                    {
                        var status = backend.LoadStatus();
                        if (status.Record == null)
                        {
                            Console.WriteLine(status.Error != null ? "Error: " + status.Error : "Not installed.");
                            return status.Error != null ? 1 : 0;
                        }
                        Console.WriteLine("Installed: " + status.Record.ReleaseVersion + " | Client: " + status.Record.ClientVersion + " | " + status.Verdict?.KindName);
                        if (status.ClientBackup != null)
                            Console.WriteLine("Backup: " + status.ClientBackup.ClientVersion + " (" + ClientUpgrade.Gb(status.ClientBackup.Bytes) + ")");
                        return 0;
                    }
                    if (command == "check-client")
                    {
                        var v = backend.CheckSourceClient(source ?? backend.FindClients().FirstOrDefault() ?? "");
                        Console.WriteLine(v.KindName + ": " + v.Message);
                        return v.Kind == VerdictKind.Block ? 1 : 0;
                    }
                    if (command == "check-updates")
                    {
                        var u = backend.CheckUpdates(CancellationToken.None);
                        Console.WriteLine(u.State + ": " + u.Message);
                        return u.State == UpdateState.Failed ? 1 : 0;
                    }
                    if (command == "recover")
                    {
                        string note = backend.Recover();
                        Console.WriteLine(note ?? "Nothing to recover.");
                        return 0;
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
                    if (command == "upgrade-client")
                    {
                        string src = source ?? backend.FindClients().FirstOrDefault()
                            ?? throw new InvalidOperationException("No Hearthstone folder found. Pass --source <folder>.");
                        var res = backend.UpgradeClient(src, acceptWarning, allowNoRollback, Console.WriteLine, CancellationToken.None);
                        Console.WriteLine("Client updated to " + res.Record.ClientVersion + (res.BackupCreated ? " (rollback backup saved)." : "."));
                        return 0;
                    }
                    if (command == "rollback")
                    {
                        var res = backend.RollbackClient();
                        Console.WriteLine("Restored previous client copy: " + res.RestoredVersion);
                        return 0;
                    }
                    if (command == "delete-backup")
                    {
                        long freed = backend.DeleteClientBackup();
                        Console.WriteLine(freed > 0 ? "Deleted backup (" + ClientUpgrade.Gb(freed) + ")." : "No client backup present.");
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
                    if (command == "export-deck")
                    {
                        if (string.IsNullOrWhiteSpace(outPath))
                            throw new InvalidOperationException("Use export-deck --out <folder>.");
                        if (updateOnly && fullInstall)
                            throw new InvalidOperationException("Use either --update-only or --full, not both.");
                        var mode = fullInstall ? SteamDeckDeployMode.FullInstall : SteamDeckDeployMode.UpdateOnly;
                        if (mode == SteamDeckDeployMode.FullInstall && string.IsNullOrWhiteSpace(source))
                            throw new InvalidOperationException("Full Install for Steam Deck on macOS requires --source <Windows Hearthstone folder> (containing Hearthstone.exe).");
                        if (includeSaves && !backend.IsInstalled)
                            throw new InvalidOperationException("No local SoloStone installation found to export Mac saves from. Omit --include-saves.");
                        var ops = backend.SteamDeckOps();
                        string ext = mode == SteamDeckDeployMode.FullInstall ? Path.GetFullPath(source) : null;
                        var plan = ops.PlanExport(outPath, mode, includeSaves, ext);
                        if (!plan.Ready) throw new InvalidOperationException(plan.Problem);
                        string lastMsg = null;
                        int lastPct = -1;
                        var result = ops.Export(plan, p =>
                        {
                            if (p == null) return;
                            if (p.Message != lastMsg || (p.Percent >= 0 && p.Percent != lastPct && p.Percent % 5 == 0))
                            {
                                lastMsg = p.Message;
                                lastPct = p.Percent;
                                Console.WriteLine(p.Percent >= 0 ? "[" + p.Percent + "%] " + p.Message : p.Message);
                            }
                        }, CancellationToken.None);
                        Console.WriteLine("Package exported to " + result.PackageDir + ". Copy or LocalSend this folder to your Deck, then double-click \"" + SteamDeckPackage.DesktopFileName + "\".");
                        return 0;
                    }
                    if (command == "deploy-deck")
                    {
                        if (updateOnly && fullInstall)
                            throw new InvalidOperationException("Use either --update-only or --full, not both.");
                        if (includeSaves && !backend.IsInstalled)
                            throw new InvalidOperationException("No local SoloStone installation found to export Mac saves from. Omit --include-saves.");
                        int? port = null;
                        if (portRaw != null)
                        {
                            if (!int.TryParse(portRaw, out int parsedPort) || parsedPort <= 0 || parsedPort > 65535)
                                throw new InvalidOperationException("--port must be a number between 1 and 65535.");
                            port = parsedPort;
                        }
                        var ops = backend.SteamDeckOps();
                        var settings = ops.LoadSettings();
                        if (!string.IsNullOrWhiteSpace(host)) settings.Host = host.Trim();
                        if (port.HasValue) settings.Port = port.Value;
                        if (!string.IsNullOrWhiteSpace(user)) settings.User = user.Trim();
                        if (!string.IsNullOrWhiteSpace(keyPath)) settings.KeyPath = Path.GetFullPath(keyPath);
                        ops.SaveSettings(settings);

                        string envPassword = Environment.GetEnvironmentVariable("SOLOSTONE_DECK_PASSWORD");
                        string envKeyPassphrase = Environment.GetEnvironmentVariable("SOLOSTONE_DECK_KEY_PASSPHRASE");
                        if (password != null)
                            Console.Error.WriteLine("Warning: --password can be visible to other users/history. Prefer SOLOSTONE_DECK_PASSWORD or the hidden prompt.");
                        if (keyPassphrase != null)
                            Console.Error.WriteLine("Warning: --key-passphrase can be visible to other users/history. Prefer SOLOSTONE_DECK_KEY_PASSPHRASE.");

                        // Auth precedence: explicit --key > explicit --password/env password > saved keyPath > hidden prompt.
                        bool useKey = !string.IsNullOrWhiteSpace(keyPath)
                            || (password == null && envPassword == null && !string.IsNullOrWhiteSpace(settings.KeyPath));
                        string resolvedPassword = null;
                        string resolvedPassphrase = keyPassphrase ?? envKeyPassphrase;
                        if (!useKey)
                        {
                            resolvedPassword = password ?? envPassword;
                            if (resolvedPassword == null)
                            {
                                if (Console.IsInputRedirected)
                                    throw new InvalidOperationException("No SSH password provided. Set SOLOSTONE_DECK_PASSWORD, pass --key <private key>, or run interactively.");
                                resolvedPassword = ReadHiddenPassword("SSH password for " + settings.User + "@" + settings.Host + ": ");
                            }
                        }
                        var conn = new SteamDeckConnection
                        {
                            Host = settings.Host,
                            Port = settings.Port,
                            User = settings.User,
                            Password = resolvedPassword,
                            KeyPath = useKey ? settings.KeyPath : null,
                            KeyPassphrase = useKey ? resolvedPassphrase : null,
                            UseKey = useKey,
                        };
                        bool ConfirmHostKey(HostKeyChallenge challenge)
                        {
                            if (challenge.Changed)
                            {
                                Console.Error.WriteLine("WARNING: The SSH host key for " + challenge.Host + ":" + challenge.Port + " has CHANGED!");
                                Console.Error.WriteLine("  Algorithm: " + challenge.Algorithm);
                                Console.Error.WriteLine("  Previous:  " + challenge.PreviousFingerprint);
                                Console.Error.WriteLine("  New:       " + challenge.Fingerprint);
                                Console.Error.WriteLine("  Verify on Deck (Konsole): ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub");
                                if (Console.IsInputRedirected)
                                {
                                    Console.Error.WriteLine("Refusing changed host key in non-interactive mode.");
                                    return false;
                                }
                                Console.Error.Write("Type 'yes' to trust the new key anyway: ");
                                return string.Equals((Console.ReadLine() ?? "").Trim(), "yes", StringComparison.OrdinalIgnoreCase);
                            }
                            if (trustHostKey)
                            {
                                Console.WriteLine("Trusting first-time host key for " + challenge.Host + ":" + challenge.Port + " (" + challenge.Algorithm + " " + challenge.Fingerprint + ").");
                                return true;
                            }
                            Console.Error.WriteLine("First-time SSH host key for " + challenge.Host + ":" + challenge.Port + ":");
                            Console.Error.WriteLine("  Algorithm:   " + challenge.Algorithm);
                            Console.Error.WriteLine("  Fingerprint: " + challenge.Fingerprint);
                            Console.Error.WriteLine("  Verify on Deck (Konsole): ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub");
                            if (Console.IsInputRedirected)
                            {
                                Console.Error.WriteLine("Pass --trust-host-key to accept this first-time key non-interactively.");
                                return false;
                            }
                            Console.Error.Write("Trust this Steam Deck host key? [y/N]: ");
                            string answer = (Console.ReadLine() ?? "").Trim();
                            return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
                        }

                        SteamDeckDeployMode? requestedMode = null;
                        if (updateOnly) requestedMode = SteamDeckDeployMode.UpdateOnly;
                        else if (fullInstall) requestedMode = SteamDeckDeployMode.FullInstall;
                        string ext = !string.IsNullOrWhiteSpace(source) ? Path.GetFullPath(source) : null;
                        if (requestedMode == SteamDeckDeployMode.FullInstall && string.IsNullOrWhiteSpace(ext))
                            throw new InvalidOperationException("Full Install for Steam Deck on macOS requires --source <Windows Hearthstone folder> (containing Hearthstone.exe).");
                        string lastMsg = null;
                        int lastPct = -1;
                        var deployResult = ops.DeploySsh(conn, requestedMode, includeSaves, ConfirmHostKey, p =>
                        {
                            if (p == null) return;
                            if (p.Message != lastMsg || (p.Percent >= 0 && p.Percent != lastPct && p.Percent % 5 == 0))
                            {
                                lastMsg = p.Message;
                                lastPct = p.Percent;
                                Console.WriteLine(p.Percent >= 0 ? "[" + p.Percent + "%] " + p.Message : p.Message);
                            }
                        }, CancellationToken.None, ext);
                        if (!deployResult.ShortcutAdded)
                        {
                            Console.Error.WriteLine("Installed, but adding the Steam shortcut failed. Add " + deployResult.LauncherPath + " as a Non-Steam Game manually.");
                            return 2;
                        }
                        return 0;
                    }
                    Console.Error.WriteLine("Unknown command: " + command);
                    return 1;
                }
                catch (Exception ex)
                {
                    string message = command == "deploy-deck"
                        ? SteamDeckSshClient.FriendlyError(ex, host ?? "steamdeck.local")
                        : ex.Message;
                    Console.Error.WriteLine(message);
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

        static string ReadHiddenPassword(string prompt)
        {
            Console.Write(prompt);
            var chars = new List<char>();
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); break; }
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (chars.Count > 0) chars.RemoveAt(chars.Count - 1);
                }
                else if (key.KeyChar != '\0')
                {
                    chars.Add(key.KeyChar);
                }
            }
            return new string(chars.ToArray());
        }
    }
}
