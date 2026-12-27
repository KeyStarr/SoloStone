using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;

namespace SoloStone
{
    [DataContract] internal sealed class DeckProbeResult
    {
        [DataMember(Name="installed")] public bool Installed;
        [DataMember(Name="releaseVersion")] public string ReleaseVersion;
        [DataMember(Name="clientVersion")] public string ClientVersion;
        [DataMember(Name="running")] public bool Running;
        [DataMember(Name="pendingSaveProblem")] public string PendingSaveProblem;
        [DataMember(Name="runtime")] public string Runtime;
        [DataMember(Name="protonFound")] public bool ProtonFound;
        [DataMember(Name="protonName")] public string ProtonName;
        [DataMember(Name="sniperFound")] public bool SniperFound;
        [DataMember(Name="bwrapFound")] public bool BwrapFound;
        [DataMember(Name="freeBytes")] public long FreeBytes;
        [DataMember(Name="installDir")] public string InstallDir;
    }

    // solostone [command] [options]. The same lifecycle as the Windows launcher's command line, on the shared install and update code.
    internal static class LinuxProgram
    {
        const string Usage=@"Usage: solostone [command] [options]

Commands:
  play                     Start SoloStone (the default).
  setup --source <folder>  Copy your Hearthstone folder into SoloStone's Wine/Proton prefix and add the mod.
  update --from <folder>   Update SoloStone's mod and launcher in place from a bundle folder (keeps your client & saves).
  export-deck --out <dir>  Export a self-contained SoloStone-SteamDeck folder for USB drive, microSD, or LocalSend.
  deploy-deck              Deploy or update SoloStone on a Steam Deck over Wi-Fi/LAN (SSH).
  steam-shortcut           Add SoloStone to Steam as a Non-Steam Game (SteamOS).
  deck-probe --json        Report installed version, Proton/runtime availability, running state and free space.
  desktop-entry            Add SoloStone to your applications menu again, e.g. after moving this folder.
  find-clients             List Hearthstone folders found in the usual Wine, Lutris, Bottles and Steam places.
  status                   Show the installed version and whether this client can play.
  check-client [--source <folder>]
  recover                  Finish or remove a copy an interrupted setup left.
  backup-saves [--out <file>]
                           Back up your saves now. With --out, a portable .zip you choose;
                           without it, a backup solostone can restore by ID.
  list-backups             List verified save backups, newest first.
  restore-backup --id <id> Restore a save backup.
  restore-saves (--file <file> | --id <id>)
                           Restore a portable backup .zip, a profile .xml, or a backup by ID.
  uninstall [--delete-saves]

Options:
  --prefix <folder>  The Wine/Proton compat prefix (setup only; default ~/.local/share/SoloStone/prefix or ~/Games/SoloStone/compat for --steam-deck).
  --wine <program>   The wine program that runs the game (setup only; default: wine on PATH).
  --steam-deck       Set up using Steam's Proton + SteamLinuxRuntime_sniper in ~/Games/SoloStone (Steam Deck / SteamOS).
  --proton <name>    Preferred Proton name or folder path (setup only, with --steam-deck).
  --steam <folder>   Override Steam install folder (setup only, with --steam-deck).
  --from <folder>    Bundle folder containing payload.json, payload/ and optionally solostone (update only).
  --saves <zip>      Optional portable saves .zip to restore after setup or update.
  --host <host>      Steam Deck hostname or IP (deploy-deck; default: steamdeck.local).
  --port <port>      Steam Deck SSH port (deploy-deck; default: 22).
  --user <user>      Steam Deck SSH user (deploy-deck; default: deck).
  --password <pass>  SSH password (deploy-deck; or set SOLOSTONE_DECK_PASSWORD, or enter interactively).
  --key <path>       SSH private key file (deploy-deck).
  --update-only      Update mod and launcher only, keeping Deck client and saves (export-deck, deploy-deck).
  --full             Force Full Install copying the game client (export-deck, deploy-deck).
  --include-saves    Include your local SoloStone saves in export-deck or deploy-deck.
  --trust-host-key   Accept a first-time Steam Deck SSH host key without prompting (changed keys still prompt).
  --accept-warning   Continue past a client warning (setup, play).
  --json             Machine-readable output (status, check-client, deck-probe).
  --desktop          No terminal (play only; the applications-menu entry uses it): a notification when the game
                     starts, dialogs for errors and client warnings, and the messages in ~/.local/state/solostone/launcher.log.";

        internal static int Main(string[] args) => RunCli(args,prefix=>new LinuxUpdateHost(prefix));

        internal static int RunCli(string[] args,Func<WinePrefix,IUpdateHost> updateHost) {
            string command="play", source=null, prefixPath=null, wine=null, backupId=null, file=null, outPath=null, fromDir=null, savesZip=null, protonArg=null, steamDir=null;
            string host=null, user=null, password=null, keyPath=null;
            int? port=null;
            bool json=false, acceptWarning=false, deleteSaves=false, desktop=false, steamDeck=false;
            bool updateOnly=false, fullInstall=false, includeSaves=false, trustHostKey=false;
            Action<string> progress=line=>Console.WriteLine(LinuxMessages.Adapt(line));
            try {
                int i=0;
                Func<string,string> value=name=>{ if(++i>=args.Length) throw new InvalidOperationException(name+" needs a value."); return args[i]; };
                if(args.Length>0 && !args[0].StartsWith("-")) { command=args[0]; i=1; }
                for(;i<args.Length;i++) switch(args[i]) {
                    case "--source": source=value("--source"); break;
                    case "--prefix": prefixPath=value("--prefix"); break;
                    case "--wine": wine=value("--wine"); break;
                    case "--proton": protonArg=value("--proton"); break;
                    case "--steam": steamDir=value("--steam"); break;
                    case "--from": fromDir=value("--from"); break;
                    case "--saves": savesZip=value("--saves"); break;
                    case "--host": host=value("--host"); break;
                    case "--port":
                        string portRaw=value("--port");
                        if(!int.TryParse(portRaw,out int parsedPort) || parsedPort<=0 || parsedPort>65535)
                            throw new InvalidOperationException("--port must be a number between 1 and 65535.");
                        port=parsedPort;
                        break;
                    case "--user": user=value("--user"); break;
                    case "--password": password=value("--password"); break;
                    case "--key": keyPath=value("--key"); break;
                    case "--id": backupId=value("--id"); break;
                    case "--file": file=value("--file"); break;
                    case "--out": outPath=value("--out"); break;
                    case "--json": json=true; break;
                    case "--accept-warning": acceptWarning=true; break;
                    case "--delete-saves": deleteSaves=true; break;
                    case "--desktop": desktop=true; break;
                    case "--steam-deck": steamDeck=true; break;
                    case "--update-only": updateOnly=true; break;
                    case "--full": fullInstall=true; break;
                    case "--include-saves": includeSaves=true; break;
                    case "--trust-host-key": trustHostKey=true; break;
                    case "-h": case "--help":
                        Console.WriteLine(Usage + "\n\n" + Texts.FreeNoticeWithUrl);
                        return 0;
                    default: throw new InvalidOperationException("Unknown option: "+args[i]+"\n\n"+Usage);
                }
                if(command=="launch") command="play";
                if(!new[]{"play","setup","update","export-deck","deploy-deck","steam-shortcut","deck-probe","desktop-entry","find-clients","status","check-client","recover","backup-saves","list-backups","restore-backup","restore-saves","uninstall"}.Contains(command)) throw new InvalidOperationException("Unknown command: "+command+"\n\n"+Usage);
                if((prefixPath!=null || wine!=null || steamDeck || protonArg!=null || steamDir!=null) && command!="setup") throw new InvalidOperationException("--prefix, --wine, --steam-deck, --proton and --steam are only valid with setup.");
                if(fromDir!=null && command!="update") throw new InvalidOperationException("--from is only valid with update.");
                if(command=="update" && string.IsNullOrWhiteSpace(fromDir)) throw new InvalidOperationException("Use update --from <bundle folder>.");
                if(savesZip!=null && command!="setup" && command!="update") throw new InvalidOperationException("--saves is only valid with setup or update.");
                if(source!=null && command!="setup" && command!="check-client" && command!="export-deck" && command!="deploy-deck") throw new InvalidOperationException("--source is only valid with setup, check-client, export-deck or deploy-deck.");
                if(command=="restore-backup" && backupId==null) throw new InvalidOperationException("Use restore-backup --id <backup id>.");
                if(file!=null && command!="restore-saves") throw new InvalidOperationException("--file is only valid with restore-saves.");
                if(outPath!=null && command!="backup-saves" && command!="export-deck") throw new InvalidOperationException("--out is only valid with backup-saves or export-deck.");
                if(command=="export-deck" && string.IsNullOrWhiteSpace(outPath)) throw new InvalidOperationException("Use export-deck --out <folder>.");
                if(updateOnly && fullInstall) throw new InvalidOperationException("Use either --update-only or --full, not both.");
                if((updateOnly || fullInstall || includeSaves) && command!="export-deck" && command!="deploy-deck") throw new InvalidOperationException("--update-only, --full and --include-saves are only valid with export-deck or deploy-deck.");
                if((host!=null || port!=null || user!=null || password!=null || keyPath!=null || trustHostKey) && command!="deploy-deck") throw new InvalidOperationException("--host, --port, --user, --password, --key and --trust-host-key are only valid with deploy-deck.");
                if(command=="restore-saves" && (file==null)==(backupId==null)) throw new InvalidOperationException("Use restore-saves --file <file> or --id <backup id>, not both.");
                if(desktop && command!="play") throw new InvalidOperationException("--desktop is only valid with play.");
                bool steamLaunched=command=="play" && !desktop && !json && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamGameId"));
                bool uiDesktop=desktop || steamLaunched;
                if(uiDesktop) { var log=Desktop.OpenLog(); progress=line=>log(LinuxMessages.Adapt(line)); }
                if(command=="play" && !uiDesktop && !json) Console.Error.WriteLine(Texts.FreeNoticeWithUrl);
                var deckOpts=new DeckCliOptions { Host=host, Port=port, User=user, Password=password, KeyPath=keyPath, UpdateOnly=updateOnly, FullInstall=fullInstall, IncludeSaves=includeSaves, TrustHostKey=trustHostKey };
                return Run(command,source,prefixPath,wine,backupId,file,outPath,fromDir,savesZip,protonArg,steamDir,steamDeck,json,acceptWarning,deleteSaves,progress,uiDesktop,updateHost,deckOpts);
            } catch(Exception e) {
                string message=LinuxMessages.Adapt(Messages.Friendly(e));
                if(desktop || (command=="play" && !json && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamGameId")))) { progress(message); Desktop.Error(message,Icon); }
                else Console.Error.WriteLine(message);
                return e is IOException || e is UnauthorizedAccessException ? 5 : 1;
            }
        }

        internal sealed class DeckCliOptions
        {
            public string Host, User, Password, KeyPath;
            public int? Port;
            public bool UpdateOnly, FullInstall, IncludeSaves, TrustHostKey;
        }

        static string Icon => Path.Combine(AppContext.BaseDirectory,"solostone.png");

        static int Run(string command,string source,string prefixPath,string wine,string backupId,string file,string outPath,string fromDir,string savesZip,string protonArg,string steamDir,bool steamDeck,bool json,bool acceptWarning,bool deleteSaves,Action<string> progress,bool desktop,Func<WinePrefix,IUpdateHost> updateHost,DeckCliOptions deckOpts) {
            if(command=="desktop-entry") { DesktopEntry.Write(Environment.ProcessPath,Icon); progress("Added SoloStone to your applications menu: "+DesktopEntry.FilePath); return 0; }
            if(command=="steam-shortcut") {
                try { DesktopEntry.Write(Environment.ProcessPath,Icon); }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { progress("SoloStone could not write its desktop entry: "+e.Message); }
                string steamRoot=null;
                try {
                    var cfg=LinuxConfig.Load();
                    steamRoot=cfg?.Steam??ProtonRuntime.FindSteamRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                } catch { }
                SteamDeckIntegration.AddToSteam(Environment.ProcessPath,progress,DesktopEntry.FilePath,steamRoot,AppContext.BaseDirectory.TrimEnd('/'));
                return 0;
            }
            if(command=="find-clients") { foreach(string found in LinuxHost.FindClients()) Console.WriteLine(found); return 0; }
            string bundle=AppContext.BaseDirectory.TrimEnd('/');
            var config=LinuxConfig.Load();
            if(command=="deck-probe") { return DeckProbe(config,json,progress); }
            if(command=="export-deck") { return ExportDeck(bundle,config,source,outPath,deckOpts,updateHost,progress); }
            if(command=="deploy-deck") { return DeployDeck(bundle,config,source,deckOpts,updateHost,progress); }
            if(command=="setup") {
                var existing=config==null?null:config.ToPrefix();
                if(existing!=null && existing.HasInstall())
                    throw new InvalidOperationException("SoloStone is already set up in "+config.Prefix+". Uninstall it first to set it up again.");
                bool useProton=steamDeck || protonArg!=null || steamDir!=null;
                if(useProton) {
                    string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string compat=Path.GetFullPath(prefixPath??LinuxConfig.DefaultDeckCompatData).TrimEnd('/');
                    var spec=ProtonRuntime.Resolve(home,compat,protonArg,steamDir,deckMode:true);
                    config=new LinuxConfig {
                        Prefix=Path.Combine(compat,"pfx"),
                        Wine=Path.Combine(spec.ProtonDir,"proton"),
                        Runtime="proton",
                        Steam=spec.SteamRoot,
                        Proton=spec.ProtonDir,
                        Sniper=spec.SniperEntry,
                        CompatData=compat,
                        DeckMode=true,
                    };
                } else {
                    config=new LinuxConfig { Prefix=Path.GetFullPath(prefixPath??config?.Prefix??LinuxConfig.DefaultPrefix), Wine=LinuxConfig.FindWine(wine??config?.Wine??"wine"), Runtime="wine" };
                }
            }
            else if(config==null) throw new InvalidOperationException("SoloStone is not set up yet. Run: solostone setup --source <your Hearthstone folder>");
            var prefix=config.ToPrefix();
            if(command=="setup" && !prefix.Exists) {
                if(prefix.Proton!=null) _=Sandbox.ProtonCommand; else _=Sandbox.Command;
                prefix.Create(progress);
            }
            if(command=="uninstall" && !prefix.Exists) {
                DesktopEntry.Remove();
                progress("SoloStone's "+(prefix.Proton!=null?"Proton":"Wine")+" prefix is already missing ("+prefix.Path+"). Applications menu entry removed.");
                return 0;
            }
            if(!prefix.Exists) throw new InvalidOperationException("SoloStone's "+(prefix.Proton!=null?"Proton":"Wine")+" prefix is missing: "+prefix.Path+". Uninstall, then set SoloStone up again.");
            prefix.CheckDrives();
            // install.json keeps the game's spelling of its paths (C:\users\...), which the plugin reads inside the game.
            RecordPaths.ToDisk=prefix.ToWine; RecordPaths.FromDisk=prefix.FromWine;
            string root=prefix.Root;
            if(command=="check-client") {
                var verdict=CheckClient.Run(root,source,TestedClient.Compiled(),UpdateConfig.Compiled(),new NoBindingManifest(),source!=null?LinuxHost.IdleFailures(prefix):new string[0]);
                progress(json?verdict.ToJson():verdict.Message); return 0;
            }
            Directory.CreateDirectory(root);
            using(Lease.Open(root,command=="play"?"SoloStone is already running.":null)) {
                var engine=new UpdateEngine(root,updateHost(prefix),progress) { MaxSaveSchema=ReleaseInfo.TryRead(bundle)?.SaveSchema };
                if(command=="status") {
                    var report=StatusReport.Build(root,engine,TestedClient.Compiled(),UpdateConfig.Compiled(),new NoBindingManifest(),LinuxHost.IdleFailures(prefix));
                    progress(json?report.ToJson():(report.Installed?"Installed: "+report.ReleaseVersion+". Client: "+report.ClientVersion+". "+report.Verdict?.Message:"Not installed. "+report.InstallProblem));
                    if(!json) progress((prefix.Proton!=null?"Proton":"Wine")+" prefix: "+prefix.Path+"\n"+(prefix.Proton!=null?"Proton: "+prefix.Proton.ProtonName:"Wine: "+prefix.Wine));
                    return 0;
                }
                if(command=="list-backups") {
                    var backups=engine.ListSaveBackups();
                    if(backups.Length==0) progress(Texts.NoSaveBackups);
                    foreach(var backup in backups) Console.WriteLine(backup.Id+"\t"+Texts.BackupLabel(backup)+"\t"+backup.Path);
                    return 0;
                }
                if(command=="setup") {
                    LinuxHost.RequireIdle(prefix,allowStaleProtonServer:true);
                    if(source==null) {
                        string[] found=LinuxHost.FindClients();
                        if(found.Length!=1) throw new InvalidOperationException(found.Length==0
                            ? "No Hearthstone folder was found. Pass it with --source <folder> (the folder that holds Hearthstone.exe)."
                            : "Several Hearthstone folders were found; choose one with --source:\n  "+string.Join("\n  ",found));
                        source=found[0];
                    }
                    // Saved before the first write, so recover and uninstall can find a copy this setup leaves half done.
                    config.Save();
                    progress("Preparing your offline copy of "+source+"…");
                    string last=null;
                    Installer.Setup(new SetupOptions { Source=source, Root=root, Bundle=bundle, SaveRoot=prefix.SaveRoot, Registered=LinuxHost.Registered,
                        Check=facts=>ClientGate.Evaluate(facts,TestedClient.Compiled(),new ManifestStore(root,UpdateConfig.Compiled()).Current(),new NoBindingManifest(),LinuxHost.IdleFailures(prefix)),
                        AcceptedWarning=acceptWarning, Progress=step=>{ if(step.Message!=last) progress(last=step.Message); } });
                    if(prefix.InstallDxvk(bundle)) progress("Installed DXVK in SoloStone's Wine prefix.");
                    prefix.InstallImguiFont(bundle);
                    if(savesZip!=null) {
                        progress("Importing saves…");
                        progress(engine.RestoreSavesFromFile(Path.GetFullPath(savesZip)).Message);
                    }
                    try { DesktopEntry.Write(Environment.ProcessPath,Icon); progress("Added SoloStone to your applications menu."); }
                    catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { progress("SoloStone could not add itself to your applications menu: "+e.Message); }
                    if(prefix.Proton!=null && prefix.Proton.DeckMode) {
                        SteamDeckIntegration.AddToSteam(Environment.ProcessPath,progress,DesktopEntry.FilePath,prefix.Proton.SteamRoot,bundle);
                        progress("Setup complete. In Steam Game Mode, open SoloStone and set Controller Layout to \"Mouse Only\".");
                    } else {
                        progress("Setup complete. Start SoloStone from your applications menu, or with: solostone play");
                    }
                    return 0;
                }
                if(command=="recover") { LinuxHost.RequireIdle(prefix); Installer.Recover(root,bundle,LinuxHost.Registered,prefix.SaveRoot,step=>progress(step.Message)); return 0; }
                if(command=="uninstall") {
                    if(engine.RestorePending) engine.FinishRestore();
                    else LinuxHost.RequireIdle(prefix);
                    if(File.Exists(Path.Combine(root,"install.json"))) {
                        // The prefix's registry holds the copy's settings; deleting the prefix removes them. LocalLow is a folder like any other.
                        Installer.Uninstall(root,LinuxHost.Registered,prefix.LocalData,null,prefix.LocalLow);
                    }
                    else if(File.Exists(Path.Combine(root,"install.pending.json"))) {
                        Installer.RemovePartial(root,LinuxHost.Registered);
                    }
                    if(deleteSaves) Installer.DeleteSaves(root,prefix.SaveRoot);
                    DesktopEntry.Remove();
                    progress("Copied client removed. "+(deleteSaves?"Saves removed.":"Saves kept in "+prefix.SaveRoot+".")+" The "+(prefix.Proton!=null?"Proton":"Wine")+" prefix stays in "+prefix.Path+".");
                    return 0;
                }
                if(engine.Resume()==ResumeOutcome.HandedOff) { progress(Messages.UpdateFinishing); return 0; }
                if(!File.Exists(Path.Combine(root,"install.json"))) throw new InvalidOperationException("Installation is incomplete. Run: solostone recover");
                var record=InstallRecord.Load(root);
                Safety.Destinations(record,LinuxHost.Registered);
                if(command=="update") { return UpdateInPlace(prefix,record,engine,Path.GetFullPath(fromDir),savesZip,bundle,progress); }
                if(command=="backup-saves") { progress((outPath!=null?engine.BackupSavesToFile(record,outPath):engine.BackupSaves(record)).Message); return 0; }
                if(command=="restore-backup") { progress(engine.RestoreBackup(backupId).Message); return 0; }
                if(command=="restore-saves") { progress((file!=null?engine.RestoreSavesFromFile(file):engine.RestoreBackup(backupId)).Message); return 0; }
                // Only now, holding the lease, is this the one launcher starting the game.
                if(prefix.Proton!=null && prefix.Proton.DeckMode) {
                    try { SteamDeckIntegration.InstallSteamArt(Environment.ProcessPath,prefix.Proton.SteamRoot,bundle); } catch { }
                }
                if(desktop) Desktop.Notify("Checking your copy and starting the game…",Icon);
                return LinuxHost.Launch(prefix,record,bundle,engine,acceptWarning,progress,desktop?Desktop.Confirm:(Func<string,bool>)null);
            }
        }

        internal static (WinePrefix Prefix, InstallRecord Record, IDisposable Lease) TryOpenLocalInstall(LinuxConfig config,bool needLease) {
            if(config==null) return (null,null,null);
            var prefix=config.ToPrefix();
            if(!prefix.Exists || !prefix.HasInstall()) return (null,null,null);
            prefix.CheckDrives();
            RecordPaths.ToDisk=prefix.ToWine; RecordPaths.FromDisk=prefix.FromWine;
            IDisposable lease=needLease?Lease.Open(prefix.Root):null;
            try {
                var record=InstallRecord.Load(prefix.Root);
                return (prefix,record,lease);
            } catch {
                lease?.Dispose();
                throw;
            }
        }

        internal static int ExportDeck(string bundle,LinuxConfig config,string source,string outPath,DeckCliOptions opts,Func<WinePrefix,IUpdateHost> updateHost,Action<string> progress) {
            var deckBundle=SteamDeckBundle.Load(bundle);
            var mode=opts.UpdateOnly?SteamDeckDeployMode.UpdateOnly:SteamDeckDeployMode.FullInstall;
            string externalClient=!string.IsNullOrWhiteSpace(source)?Path.GetFullPath(source):null;
            bool needLocal=opts.IncludeSaves || (mode==SteamDeckDeployMode.FullInstall && externalClient==null);
            var local=needLocal?TryOpenLocalInstall(config,needLease:true):(Prefix:(WinePrefix)null,Record:(InstallRecord)null,Lease:(IDisposable)null);
            using(local.Lease) {
                if(opts.IncludeSaves && local.Record==null)
                    throw new InvalidOperationException("No local SoloStone installation was found to export saves from. Omit --include-saves or set up SoloStone first.");
                var plan=SteamDeckPackage.Plan(
                    outPath,
                    local.Record,
                    deckBundle,
                    local.Prefix?.SaveRoot,
                    LinuxHost.Registered,
                    mode,
                    opts.IncludeSaves,
                    externalWindowsClient:externalClient);
                if(!plan.Ready) throw new InvalidOperationException(plan.Problem);
                Action<string> exportSaves=null;
                if(opts.IncludeSaves) {
                    var engine=new UpdateEngine(local.Prefix.Root,updateHost(local.Prefix),progress) { MaxSaveSchema=ReleaseInfo.TryRead(bundle)?.SaveSchema };
                    exportSaves=zip=>engine.BackupSavesToFile(local.Record,zip);
                }
                string lastMsg=null;
                int lastPct=-1;
                var result=SteamDeckPackage.Export(plan,local.Record,deckBundle,exportSaves,p=>{
                    if(p==null) return;
                    if(p.Message!=lastMsg || (p.Percent>=0 && p.Percent!=lastPct && p.Percent%5==0)) {
                        lastMsg=p.Message; lastPct=p.Percent;
                        progress(p.Percent>=0?"["+p.Percent+"%] "+p.Message:p.Message);
                    }
                },CancellationToken.None);
                progress("Package exported to "+result.PackageDir+". Copy or LocalSend this folder to your Deck, then double-click \""+SteamDeckPackage.DesktopFileName+"\".");
                return 0;
            }
        }

        internal static int DeployDeck(string bundle,LinuxConfig config,string source,DeckCliOptions opts,Func<WinePrefix,IUpdateHost> updateHost,Action<string> progress) {
            var deckBundle=SteamDeckBundle.Load(bundle);
            string configDir=Path.GetDirectoryName(LinuxConfig.FilePath);
            var settings=SteamDeckSettings.Load(configDir);
            if(!string.IsNullOrWhiteSpace(opts.Host)) settings.Host=opts.Host.Trim();
            if(opts.Port.HasValue) settings.Port=opts.Port.Value;
            if(!string.IsNullOrWhiteSpace(opts.User)) settings.User=opts.User.Trim();
            if(!string.IsNullOrWhiteSpace(opts.KeyPath)) settings.KeyPath=Path.GetFullPath(opts.KeyPath);
            settings.Save(configDir);

            bool useKey=!string.IsNullOrWhiteSpace(opts.KeyPath) || (opts.Password==null && !string.IsNullOrWhiteSpace(settings.KeyPath));
            string password=opts.Password;
            if(!useKey && password==null) {
                password=Environment.GetEnvironmentVariable("SOLOSTONE_DECK_PASSWORD");
                if(password==null) {
                    if(Console.IsInputRedirected)
                        throw new InvalidOperationException("No SSH password provided. Pass --password, set SOLOSTONE_DECK_PASSWORD, or pass --key <private key>.");
                    password=ReadHiddenPassword("SSH password for "+settings.User+"@"+settings.Host+": ");
                }
            }
            var conn=new SteamDeckConnection {
                Host=settings.Host,
                Port=settings.Port,
                User=settings.User,
                Password=password,
                KeyPath=useKey?settings.KeyPath:null,
                UseKey=useKey,
            };
            bool ConfirmHostKey(HostKeyChallenge challenge) {
                if(challenge.Changed) {
                    Console.Error.WriteLine("WARNING: The SSH host key for "+challenge.Host+":"+challenge.Port+" has CHANGED!");
                    Console.Error.WriteLine("  Algorithm: "+challenge.Algorithm);
                    Console.Error.WriteLine("  Previous:  "+challenge.PreviousFingerprint);
                    Console.Error.WriteLine("  New:       "+challenge.Fingerprint);
                    if(Console.IsInputRedirected) {
                        Console.Error.WriteLine("Refusing changed host key in non-interactive mode.");
                        return false;
                    }
                    Console.Error.Write("Type 'yes' to trust the new key anyway: ");
                    return string.Equals((Console.ReadLine()??"").Trim(),"yes",StringComparison.OrdinalIgnoreCase);
                }
                if(opts.TrustHostKey) {
                    progress("Trusting first-time host key for "+challenge.Host+":"+challenge.Port+" ("+challenge.Algorithm+" "+challenge.Fingerprint+").");
                    return true;
                }
                Console.Error.WriteLine("First-time SSH host key for "+challenge.Host+":"+challenge.Port+":");
                Console.Error.WriteLine("  Algorithm:   "+challenge.Algorithm);
                Console.Error.WriteLine("  Fingerprint: "+challenge.Fingerprint);
                if(Console.IsInputRedirected) {
                    Console.Error.WriteLine("Pass --trust-host-key to accept this first-time key non-interactively.");
                    return false;
                }
                Console.Error.Write("Trust this Steam Deck host key? [y/N]: ");
                string answer=(Console.ReadLine()??"").Trim();
                return string.Equals(answer,"y",StringComparison.OrdinalIgnoreCase) || string.Equals(answer,"yes",StringComparison.OrdinalIgnoreCase);
            }

            string externalClient=!string.IsNullOrWhiteSpace(source)?Path.GetFullPath(source):null;
            bool needLocal=opts.IncludeSaves || (!opts.UpdateOnly && externalClient==null);
            var local=needLocal?TryOpenLocalInstall(config,needLease:true):(Prefix:(WinePrefix)null,Record:(InstallRecord)null,Lease:(IDisposable)null);
            using(local.Lease) {
                if(opts.IncludeSaves && local.Record==null)
                    throw new InvalidOperationException("No local SoloStone installation was found to export saves from. Omit --include-saves or set up SoloStone first.");
                var sshClient=new SteamDeckSshClient(configDir);
                SteamDeckDeployMode mode;
                if(opts.UpdateOnly) mode=SteamDeckDeployMode.UpdateOnly;
                else if(opts.FullInstall) mode=SteamDeckDeployMode.FullInstall;
                else {
                    progress("Checking "+conn.Host+"…");
                    var remote=sshClient.Probe(conn,ConfirmHostKey,CancellationToken.None);
                    mode=local.Record!=null
                        ? remote.RecommendedMode(local.Record.ClientVersion)
                        : (remote.Installed?SteamDeckDeployMode.UpdateOnly:SteamDeckDeployMode.FullInstall);
                    progress("Selected mode: "+(mode==SteamDeckDeployMode.UpdateOnly?"Update Only":"Full Install")+".");
                }
                Action<string> exportSaves=null;
                if(opts.IncludeSaves) {
                    var engine=new UpdateEngine(local.Prefix.Root,updateHost(local.Prefix),progress) { MaxSaveSchema=ReleaseInfo.TryRead(bundle)?.SaveSchema };
                    exportSaves=zip=>engine.BackupSavesToFile(local.Record,zip);
                }
                string lastMsg=null;
                int lastPct=-1;
                sshClient.Deploy(conn,local.Record,deckBundle,mode,opts.IncludeSaves,exportSaves,ConfirmHostKey,p=>{
                    if(p==null) return;
                    if(p.Message!=lastMsg || (p.Percent>=0 && p.Percent!=lastPct && p.Percent%5==0)) {
                        lastMsg=p.Message; lastPct=p.Percent;
                        progress(p.Percent>=0?"["+p.Percent+"%] "+p.Message:p.Message);
                    }
                },CancellationToken.None,externalWindowsClient:externalClient);
                return 0;
            }
        }

        static string ReadHiddenPassword(string prompt) {
            Console.Write(prompt);
            var chars=new List<char>();
            while(true) {
                var key=Console.ReadKey(intercept:true);
                if(key.Key==ConsoleKey.Enter) { Console.WriteLine(); break; }
                if(key.Key==ConsoleKey.Backspace) {
                    if(chars.Count>0) chars.RemoveAt(chars.Count-1);
                } else if(key.KeyChar!='\0') {
                    chars.Add(key.KeyChar);
                }
            }
            return new string(chars.ToArray());
        }

        internal static int DeckProbe(LinuxConfig config,bool json,Action<string> progress) {
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string installDir=Path.Combine(home,"Games","SoloStone");
            var result=new DeckProbeResult { InstallDir=installDir, Runtime=config?.Runtime??"proton", BwrapFound=Sandbox.HasBwrap() };
            try {
                string steamRoot=ProtonRuntime.FindSteamRoot(home,config?.Steam);
                string[] libs=ProtonRuntime.SteamLibraryRoots(steamRoot);
                try { ProtonRuntime.FindSniper(libs); result.SniperFound=true; } catch { result.SniperFound=false; }
                try { var p=ProtonRuntime.FindProton(libs,null); result.ProtonFound=true; result.ProtonName=p.Name; } catch { result.ProtonFound=false; }
            } catch { }
            try {
                string spacePath=Directory.Exists(installDir)?installDir:home;
                result.FreeBytes=FsOps.DriveFor(spacePath).AvailableFreeSpace;
            } catch { }
            if(config!=null) {
                try {
                    var prefix=config.ToPrefix();
                    if(prefix.Exists && prefix.HasInstall()) {
                        RecordPaths.ToDisk=prefix.ToWine; RecordPaths.FromDisk=prefix.FromWine;
                        var record=InstallRecord.Load(prefix.Root);
                        result.Installed=true;
                        result.ReleaseVersion=record.ReleaseVersion;
                        result.ClientVersion=record.ClientVersion;
                        result.Running=LinuxHost.IdleFailures(prefix).Length>0;
                        result.PendingSaveProblem=SteamDeckIntegration.PendingSaveProblem(prefix.SaveRoot);
                    }
                } catch(Exception e) {
                    result.PendingSaveProblem=result.PendingSaveProblem??e.Message;
                }
            }
            if(json) Console.WriteLine(System.Text.Encoding.UTF8.GetString(JsonBytes.ToBytes(result)));
            else progress("Installed: "+result.Installed+" | Version: "+(result.ReleaseVersion??"none")+" | Client: "+(result.ClientVersion??"none")
                +" | Proton: "+(result.ProtonFound?result.ProtonName:"missing")+" | Sniper: "+result.SniperFound+" | bwrap: "+result.BwrapFound);
            return 0;
        }

        // Updates SoloStone's mod payload and launcher binary in place while leaving the copied Hearthstone client intact.
        internal static int UpdateInPlace(WinePrefix prefix,InstallRecord record,UpdateEngine engine,string fromDir,string savesZip,string launcherDir,Action<string> progress,Action requireIdle=null) {
            (requireIdle??(()=>LinuxHost.RequireIdle(prefix,allowStaleProtonServer:true)))();
            string pending=SteamDeckIntegration.PendingSaveProblem(prefix.SaveRoot);
            if(pending!=null) throw new InvalidOperationException(pending);
            string payloadJsonPath=Path.Combine(fromDir,"payload.json");
            string payloadDir=Path.Combine(fromDir,"payload");
            if(!File.Exists(payloadJsonPath) || !Directory.Exists(payloadDir))
                throw new InvalidOperationException("Update bundle is incomplete (missing payload.json or payload folder): "+fromDir);
            var incomingPayload=Json.Read<Payload>(payloadJsonPath);
            incomingPayload.Verify(payloadDir);
            string payloadProblem=PayloadRules.Problem(incomingPayload.Files.Keys,record.Files?.Keys);
            if(payloadProblem!=null) throw new InvalidOperationException(payloadProblem);
            if(savesZip!=null && !File.Exists(Path.GetFullPath(savesZip)))
                throw new InvalidOperationException("Save archive not found: "+savesZip);

            // Always back up existing saves before changing the mod payload.
            if(Directory.Exists(prefix.SaveRoot) && Directory.GetFiles(prefix.SaveRoot,"*",SearchOption.AllDirectories).Length>0) {
                progress("Backing up existing saves…");
                progress(engine.BackupNow(record).Message);
            }

            progress("Updating mod payload…");
            var oldPayloadFiles=record.Payload?.Files?.Keys??Enumerable.Empty<string>();
            var newPayloadSet=new HashSet<string>(incomingPayload.Files.Keys,StringComparer.OrdinalIgnoreCase);
            foreach(var kv in incomingPayload.Files.OrderBy(k=>k.Key,StringComparer.Ordinal)) {
                string src=Path.Combine(payloadDir,kv.Key.Replace('/',Path.DirectorySeparatorChar));
                string dst=Path.Combine(record.Client,kv.Key.Replace('/',Path.DirectorySeparatorChar));
                Safety.NoLinks(dst);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                string tmp=dst+".solostone-tmp";
                File.Copy(src,tmp,true);
                if(!Safety.Same(Hashes.FileHash(tmp),kv.Value)) {
                    try { File.Delete(tmp); } catch { }
                    throw new InvalidOperationException("Copied mod file failed hash verification: "+kv.Key);
                }
                File.Move(tmp,dst,true);
            }
            // Remove obsolete mod files from the previous payload without touching any client file.
            foreach(string oldRel in oldPayloadFiles) {
                if(newPayloadSet.Contains(oldRel)) continue;
                if(record.Files!=null && record.Files.ContainsKey(oldRel)) continue;
                if(PayloadRules.IsClientFile(oldRel)) continue;
                string stale=Path.Combine(record.Client,oldRel.Replace('/',Path.DirectorySeparatorChar));
                Safety.NoLinks(stale);
                if(File.Exists(stale)) File.Delete(stale);
            }

            var releaseInfo=ReleaseInfo.TryRead(fromDir);
            record.Payload=incomingPayload;
            if(releaseInfo!=null && !string.IsNullOrEmpty(releaseInfo.Version)) record.ReleaseVersion=releaseInfo.Version;
            Json.Save(Path.Combine(record.Root,"install.json"),record);

            // Sync launcher directory files when updating from a separate staging folder.
            string targetLauncher=Path.GetFullPath(launcherDir).TrimEnd('/');
            string sourceBundle=Path.GetFullPath(fromDir).TrimEnd('/');
            if(!string.Equals(targetLauncher,sourceBundle,StringComparison.Ordinal)) {
                Directory.CreateDirectory(targetLauncher);
                foreach(string file in new[]{"payload.json","release.json","NOTICE.txt","NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt","solostone.png"}) {
                    string src=Path.Combine(sourceBundle,file);
                    if(!File.Exists(src)) continue;
                    string dst=Path.Combine(targetLauncher,file);
                    File.Copy(src,dst+".solostone-tmp",true);
                    File.Move(dst+".solostone-tmp",dst,true);
                }
                string srcLic=Path.Combine(sourceBundle,"LICENSES");
                if(Directory.Exists(srcLic)) CopyDirectory(srcLic,Path.Combine(targetLauncher,"LICENSES"));
                string srcArt=Path.Combine(sourceBundle,"steam-art");
                if(Directory.Exists(srcArt)) CopyDirectory(srcArt,Path.Combine(targetLauncher,"steam-art"));
                CopyDirectory(payloadDir,Path.Combine(targetLauncher,"payload"));
                string srcBin=Path.Combine(sourceBundle,"solostone");
                string dstBin=Path.Combine(targetLauncher,"solostone");
                if(File.Exists(srcBin) && (!File.Exists(dstBin) || !Safety.Same(Hashes.FileHash(srcBin),Hashes.FileHash(dstBin)))) {
                    string tmpBin=dstBin+".solostone-new";
                    File.Copy(srcBin,tmpBin,true);
                    TryChmod755(tmpBin);
                    File.Move(tmpBin,dstBin,true);
                }
            }
            if(prefix.Proton!=null && prefix.Proton.DeckMode) {
                try { SteamDeckIntegration.InstallSteamArt(Path.Combine(targetLauncher,"solostone"),prefix.Proton.SteamRoot,targetLauncher,progress); } catch { }
            }

            if(savesZip!=null) {
                progress("Importing saves…");
                progress(engine.RestoreSavesFromFile(Path.GetFullPath(savesZip)).Message);
            }
            progress("SoloStone updated to "+(record.ReleaseVersion??"latest")+" (client and saves kept).");
            return 0;
        }

        static void CopyDirectory(string source,string destination) {
            Directory.CreateDirectory(destination);
            foreach(string dir in Directory.GetDirectories(source,"*",SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(destination,dir.Substring(source.Length+1)));
            foreach(string file in Directory.GetFiles(source,"*",SearchOption.AllDirectories)) {
                string rel=file.Substring(source.Length+1);
                string dst=Path.Combine(destination,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(file,dst+".solostone-tmp",true);
                File.Move(dst+".solostone-tmp",dst,true);
            }
        }

        static void TryChmod755(string path) {
            try {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            } catch(Exception e) when(e is PlatformNotSupportedException || e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
