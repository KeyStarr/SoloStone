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
  uninstall [--delete-saves] [--keep-client]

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
  --password <pass>  SSH password (avoid on shared systems; prefer SOLOSTONE_DECK_PASSWORD or hidden prompt).
  --key <path>       SSH private key file (deploy-deck).
  --key-passphrase <p>
                     Passphrase for an encrypted SSH private key (or set SOLOSTONE_DECK_KEY_PASSPHRASE).
  --update-only      Update mod and launcher only, keeping Deck client and saves (export-deck, deploy-deck).
  --full             Force Full Install copying the game client (export-deck, deploy-deck).
  --include-saves    Include your local SoloStone saves (replaces Deck saves; backs up Deck saves first).
  --trust-host-key   Accept a first-time Steam Deck SSH host key without prompting (changed keys still prompt).
  --accept-warning   Continue past a client warning (setup, play, deploy-deck).
  --json             Machine-readable output (status, check-client, deck-probe).
  --desktop          No terminal (play only; the applications-menu entry uses it): a notification when the game
                     starts, dialogs for errors and client warnings, and the messages in ~/.local/state/solostone/launcher.log.

Steam Deck examples:
  First install (USB drive):   solostone export-deck --out /run/media/deck/USB
  First install (over Wi-Fi):  solostone deploy-deck --host steamdeck.local --full
  Update later (over Wi-Fi):   solostone deploy-deck --host steamdeck.local --update-only";

        internal static int Main(string[] args) => RunCli(args,prefix=>new LinuxUpdateHost(prefix));

        internal static int RunCli(string[] args,Func<WinePrefix,IUpdateHost> updateHost) {
            string command="play", source=null, prefixPath=null, wine=null, backupId=null, file=null, outPath=null, fromDir=null, savesZip=null, protonArg=null, steamDir=null;
            string host=null, user=null, password=null, keyPath=null, keyPassphrase=null;
            int? port=null;
            bool json=false, acceptWarning=false, deleteSaves=false, keepClient=false, desktop=false, steamDeck=false;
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
                    case "--key-passphrase": keyPassphrase=value("--key-passphrase"); break;
                    case "--id": backupId=value("--id"); break;
                    case "--file": file=value("--file"); break;
                    case "--out": outPath=value("--out"); break;
                    case "--json": json=true; break;
                    case "--accept-warning": acceptWarning=true; break;
                    case "--delete-saves": deleteSaves=true; break;
                    case "--keep-client": keepClient=true; break;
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
                if((host!=null || port!=null || user!=null || password!=null || keyPath!=null || keyPassphrase!=null || trustHostKey) && command!="deploy-deck") throw new InvalidOperationException("--host, --port, --user, --password, --key, --key-passphrase and --trust-host-key are only valid with deploy-deck.");
                if(command=="restore-saves" && (file==null)==(backupId==null)) throw new InvalidOperationException("Use restore-saves --file <file> or --id <backup id>, not both.");
                if(desktop && command!="play") throw new InvalidOperationException("--desktop is only valid with play.");
                if((deleteSaves || keepClient) && command!="uninstall") throw new InvalidOperationException("--delete-saves and --keep-client are only valid with uninstall.");
                bool steamLaunched=command=="play" && !desktop && !json && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamGameId"));
                bool uiDesktop=desktop || steamLaunched;
                if(uiDesktop) { var log=Desktop.OpenLog(); progress=line=>log(LinuxMessages.Adapt(line)); }
                if(command=="play" && !uiDesktop && !json) Console.Error.WriteLine(Texts.FreeNoticeWithUrl);
                var deckOpts=new DeckCliOptions { Host=host, Port=port, User=user, Password=password, KeyPath=keyPath, KeyPassphrase=keyPassphrase, UpdateOnly=updateOnly, FullInstall=fullInstall, IncludeSaves=includeSaves, TrustHostKey=trustHostKey, AcceptWarning=acceptWarning };
                return Run(command,source,prefixPath,wine,backupId,file,outPath,fromDir,savesZip,protonArg,steamDir,steamDeck,json,acceptWarning,deleteSaves,keepClient,progress,uiDesktop,updateHost,deckOpts);
            } catch(Exception e) {
                string message=command=="deploy-deck"
                    ? LinuxMessages.Adapt(SteamDeckSshClient.FriendlyError(e,host??"steamdeck.local"))
                    : LinuxMessages.Adapt(Messages.Friendly(e));
                if(desktop || (command=="play" && !json && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamGameId")))) { progress(message); Desktop.Error(message,Icon); }
                else Console.Error.WriteLine(message);
                return e is IOException || e is UnauthorizedAccessException ? 5 : 1;
            }
        }

        internal sealed class DeckCliOptions
        {
            public string Host, User, Password, KeyPath, KeyPassphrase;
            public int? Port;
            public bool UpdateOnly, FullInstall, IncludeSaves, TrustHostKey, AcceptWarning;
        }

        static string Icon => Path.Combine(AppContext.BaseDirectory,"solostone.png");

        static int Run(string command,string source,string prefixPath,string wine,string backupId,string file,string outPath,string fromDir,string savesZip,string protonArg,string steamDir,bool steamDeck,bool json,bool acceptWarning,bool deleteSaves,bool keepClient,Action<string> progress,bool desktop,Func<WinePrefix,IUpdateHost> updateHost,DeckCliOptions deckOpts) {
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
            if(command=="check-client" && source!=null) {
                string checkRoot=config!=null?config.ToPrefix().Root:Path.Combine(LinuxConfig.DefaultDeckCompatData,"pfx","drive_c","users","steamuser","AppData","Local","SoloStone");
                string[] idle=config!=null && config.ToPrefix().Exists?LinuxHost.IdleFailures(config.ToPrefix()):new string[0];
                var verdict=CheckClient.Run(checkRoot,source,TestedClient.Compiled(),UpdateConfig.Compiled(),new NoBindingManifest(),idle);
                progress(json?verdict.ToJson():verdict.Message); return 0;
            }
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
                    bool reusingKept=KeptClient.HasMarker(Installer.DefaultClient(root));
                    if(source==null && !reusingKept) {
                        string[] found=LinuxHost.FindClients();
                        if(found.Length!=1) throw new InvalidOperationException(found.Length==0
                            ? "No Hearthstone folder was found. Pass it with --source <folder> (the folder that holds Hearthstone.exe)."
                            : "Several Hearthstone folders were found; choose one with --source:\n  "+string.Join("\n  ",found));
                        source=found[0];
                    }
                    // Saved before the first write, so recover and uninstall can find a copy this setup leaves half done.
                    config.Save();
                    progress(reusingKept?"Verifying your kept offline copy…":"Preparing your offline copy of "+source+"…");
                    string last=null;
                    Installer.Setup(new SetupOptions { Source=source, Root=root, Bundle=bundle, SaveRoot=prefix.SaveRoot, Registered=LinuxHost.Registered,
                        Check=facts=>ClientGate.Evaluate(facts,TestedClient.Compiled(),new ManifestStore(root,UpdateConfig.Compiled()).Current(),new NoBindingManifest(),LinuxHost.IdleFailures(prefix)),
                        AcceptedWarning=acceptWarning, Progress=step=>{ if(step.Message!=last) progress(last=step.Message); } });
                    if(prefix.InstallDxvk(bundle)) progress("Installed DXVK in SoloStone's Wine prefix.");
                    prefix.InstallImguiFont(bundle);
                    if(savesZip!=null) {
                        string pendingSave=SteamDeckIntegration.PendingSaveProblem(prefix.SaveRoot);
                        if(pendingSave!=null) throw new InvalidOperationException(pendingSave);
                        progress("Importing saves (replacing any existing saves; previous saves are backed up first)…");
                        progress(engine.RestoreSavesFromFile(Path.GetFullPath(savesZip)).Message);
                        progress("SOLOSTONE_SAVES_REPLACED");
                    }
                    try { DesktopEntry.Write(Environment.ProcessPath,Icon); progress("Added SoloStone to your applications menu."); }
                    catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { progress("SoloStone could not add itself to your applications menu: "+e.Message); }
                    if(prefix.Proton!=null && prefix.Proton.DeckMode) {
                        bool shortcutOk=SteamDeckIntegration.AddToSteam(Environment.ProcessPath,progress,DesktopEntry.FilePath,prefix.Proton.SteamRoot,bundle);
                        if(shortcutOk)
                            progress("Setup complete. In Steam Game Mode, open SoloStone -> Controller icon -> Current Layout -> Templates -> \"Mouse Only\".");
                        else
                            progress("Setup complete, but the Steam shortcut was not added automatically. Add "+Environment.ProcessPath+" as a Non-Steam Game in Steam.");
                    } else {
                        progress("Setup complete. Start SoloStone from your applications menu, or with: solostone play");
                    }
                    return 0;
                }
                if(command=="recover") { LinuxHost.RequireIdle(prefix); Installer.Recover(root,bundle,LinuxHost.Registered,prefix.SaveRoot,step=>progress(step.Message)); return 0; }
                if(command=="uninstall") {
                    if(engine.RestorePending) engine.FinishRestore();
                    else LinuxHost.RequireIdle(prefix);
                    string keptPath=null;
                    if(File.Exists(Path.Combine(root,"install.json"))) {
                        if(keepClient) keptPath=InstallRecord.Load(root).Client;
                        // The prefix's registry holds the copy's settings; deleting the prefix removes them. LocalLow is a folder like any other.
                        Installer.Uninstall(root,LinuxHost.Registered,prefix.LocalData,null,prefix.LocalLow,keepClient);
                    }
                    else if(File.Exists(Path.Combine(root,"install.pending.json"))) {
                        Installer.RemovePartial(root,LinuxHost.Registered);
                    }
                    if(deleteSaves) Installer.DeleteSaves(root,prefix.SaveRoot);
                    DesktopEntry.Remove();
                    progress((keptPath!=null?"SoloStone removed. Copied Hearthstone folder kept in "+keptPath+". ":"Copied client removed. ")+(deleteSaves?"Saves removed.":"Saves kept in "+prefix.SaveRoot+".")+" The "+(prefix.Proton!=null?"Proton":"Wine")+" prefix stays in "+prefix.Path+".");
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

            string envPassword=Environment.GetEnvironmentVariable("SOLOSTONE_DECK_PASSWORD");
            string envKeyPassphrase=Environment.GetEnvironmentVariable("SOLOSTONE_DECK_KEY_PASSPHRASE");
            if(opts.Password!=null)
                Console.Error.WriteLine("Warning: --password can be visible to other users/history. Prefer SOLOSTONE_DECK_PASSWORD or the hidden prompt.");
            if(opts.KeyPassphrase!=null)
                Console.Error.WriteLine("Warning: --key-passphrase can be visible to other users/history. Prefer SOLOSTONE_DECK_KEY_PASSPHRASE.");

            // Auth precedence: explicit --key > explicit --password/env password > saved settings.KeyPath > hidden prompt.
            bool useKey=!string.IsNullOrWhiteSpace(opts.KeyPath)
                || (opts.Password==null && envPassword==null && !string.IsNullOrWhiteSpace(settings.KeyPath));
            string password=null;
            string keyPassphrase=opts.KeyPassphrase??envKeyPassphrase;
            if(!useKey) {
                password=opts.Password??envPassword;
                if(password==null) {
                    if(Console.IsInputRedirected)
                        throw new InvalidOperationException("No SSH password provided. Set SOLOSTONE_DECK_PASSWORD, pass --key <private key>, or run interactively.");
                    password=ReadHiddenPassword("SSH password for "+settings.User+"@"+settings.Host+": ");
                }
            }
            var conn=new SteamDeckConnection {
                Host=settings.Host,
                Port=settings.Port,
                User=settings.User,
                Password=password,
                KeyPath=useKey?settings.KeyPath:null,
                KeyPassphrase=useKey?keyPassphrase:null,
                UseKey=useKey,
            };
            bool ConfirmHostKey(HostKeyChallenge challenge) {
                if(challenge.Changed) {
                    Console.Error.WriteLine("WARNING: The SSH host key for "+challenge.Host+":"+challenge.Port+" has CHANGED!");
                    Console.Error.WriteLine("  Algorithm: "+challenge.Algorithm);
                    Console.Error.WriteLine("  Previous:  "+challenge.PreviousFingerprint);
                    Console.Error.WriteLine("  New:       "+challenge.Fingerprint);
                    Console.Error.WriteLine("  Verify on Deck (Konsole): "+SteamDeckSshClient.HostKeyVerifyCommandFor(challenge.Algorithm));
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
                Console.Error.WriteLine("  Verify on Deck (Konsole): "+SteamDeckSshClient.HostKeyVerifyCommandFor(challenge.Algorithm));
                if(Console.IsInputRedirected) {
                    Console.Error.WriteLine("Pass --trust-host-key to accept this first-time key non-interactively.");
                    return false;
                }
                Console.Error.Write("Trust this Steam Deck host key? [y/N]: ");
                string answer=(Console.ReadLine()??"").Trim();
                return string.Equals(answer,"y",StringComparison.OrdinalIgnoreCase) || string.Equals(answer,"yes",StringComparison.OrdinalIgnoreCase);
            }

            bool ConfirmClientWarning(string message) {
                if(opts.AcceptWarning) {
                    progress("Accepting client warning (--accept-warning): "+message);
                    return true;
                }
                Console.Error.WriteLine("WARNING: "+message);
                if(Console.IsInputRedirected) {
                    Console.Error.WriteLine("Pass --accept-warning to continue with this client non-interactively.");
                    return false;
                }
                Console.Error.Write("Continue with this Hearthstone version anyway? [y/N]: ");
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
                SteamDeckDeployMode? requestedMode=null;
                if(opts.UpdateOnly) requestedMode=SteamDeckDeployMode.UpdateOnly;
                else if(opts.FullInstall) requestedMode=SteamDeckDeployMode.FullInstall;
                Action<string> exportSaves=null;
                if(opts.IncludeSaves) {
                    var engine=new UpdateEngine(local.Prefix.Root,updateHost(local.Prefix),progress) { MaxSaveSchema=ReleaseInfo.TryRead(bundle)?.SaveSchema };
                    exportSaves=zip=>engine.BackupSavesToFile(local.Record,zip);
                }
                string lastMsg=null;
                int lastPct=-1;
                var deployResult=sshClient.Deploy(conn,local.Record,deckBundle,requestedMode,opts.IncludeSaves,exportSaves,ConfirmHostKey,p=>{
                    if(p==null) return;
                    if(p.Message!=lastMsg || (p.Percent>=0 && p.Percent!=lastPct && p.Percent%5==0)) {
                        lastMsg=p.Message; lastPct=p.Percent;
                        progress(p.Percent>=0?"["+p.Percent+"%] "+p.Message:p.Message);
                    }
                },CancellationToken.None,externalWindowsClient:externalClient,confirmClientWarning:ConfirmClientWarning);
                if(!deployResult.ShortcutAdded) {
                    Console.Error.WriteLine("Installed, but adding the Steam shortcut failed. Add "+deployResult.LauncherPath+" as a Non-Steam Game manually.");
                    return 2;
                }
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
        // Uses a transactional rollback folder covering client payload, install.json, AND launcher files so failures
        // leave the installation consistent. Never swallows rollback errors or deletes failed rollback snapshots.
        internal static int UpdateInPlace(WinePrefix prefix,InstallRecord record,UpdateEngine engine,string fromDir,string savesZip,string launcherDir,Action<string> progress,Action requireIdle=null,Func<string,Verdict> checkCompatibility=null) {
            (requireIdle??(()=>LinuxHost.RequireIdle(prefix,allowStaleProtonServer:true)))();
            string pending=SteamDeckIntegration.PendingSaveProblem(prefix.SaveRoot);
            if(pending!=null) throw new InvalidOperationException(pending);
            string payloadJsonPath=Path.Combine(fromDir,"payload.json");
            string payloadDir=Path.Combine(fromDir,"payload");
            if(!File.Exists(payloadJsonPath) || !Directory.Exists(payloadDir))
                throw new InvalidOperationException("Update bundle is incomplete (missing payload.json or payload folder): "+fromDir);

            // Require valid incoming release metadata and block downgrades / incompatible save schemas before mutating.
            var releaseInfo=ReleaseInfo.TryRead(fromDir);
            if(releaseInfo==null)
                throw new InvalidOperationException("Update bundle is missing a valid release.json (schema 1, SemVer version, saveSchema > 0).");
            if(!string.IsNullOrEmpty(record.ReleaseVersion) && SemVer.Valid(record.ReleaseVersion)
                && SemVer.Compare(releaseInfo.Version,record.ReleaseVersion)<0)
                throw new InvalidOperationException("Refusing to downgrade SoloStone from "+record.ReleaseVersion+" to "+releaseInfo.Version+".");

            var incomingPayload=Json.Read<Payload>(payloadJsonPath);
            incomingPayload.Verify(payloadDir);
            string payloadProblem=PayloadRules.Problem(incomingPayload.Files.Keys,record.Files?.Keys);
            if(payloadProblem!=null) throw new InvalidOperationException(payloadProblem);
            if(savesZip!=null && !File.Exists(Path.GetFullPath(savesZip)))
                throw new InvalidOperationException("Save archive not found: "+savesZip);

            // Check compatibility with the installed Hearthstone client before mutating anything.
            // When updating from a real staged launcher binary, ask THAT incoming binary's compiled policy.
            Verdict compatVerdict;
            if(checkCompatibility!=null) {
                compatVerdict=checkCompatibility(record.Client);
            } else {
                string stagedBin=Safety.Child(fromDir,"solostone");
                compatVerdict=File.Exists(stagedBin)
                    ? CheckCompatibilityWithBinary(stagedBin,record.Client)
                    : ClientGate.Evaluate(ClientFacts.Read(record.Client),TestedClient.Compiled(),new ManifestStore(record.Root,UpdateConfig.Compiled()).Current(),new NoBindingManifest(),new string[0]);
            }
            if(compatVerdict!=null && compatVerdict.Kind==VerdictKind.Block)
                throw new InvalidOperationException("This update is incompatible with your installed Hearthstone client: "+compatVerdict.Message);

            if(Directory.Exists(prefix.SaveRoot)) {
                var existingScan=Saves.Scan(prefix.SaveRoot);
                if(existingScan.Count>0 && existingScan.MaxVersion>releaseInfo.SaveSchema)
                    throw new InvalidOperationException("Existing saves use schema "+existingScan.MaxVersion+", which is newer than this update supports ("+releaseInfo.SaveSchema+").");
            }

            // Validate ALL old and new payload keys for strict containment, link safety, ownership, and unmodified state before mutating.
            var oldPayloadMap=record.Payload?.Files??new Dictionary<string,string>();
            var oldPayloadFiles=oldPayloadMap.Keys.ToArray();
            var validatedNew=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string rel in incomingPayload.Files.Keys) {
                SteamDeckPackage.ValidateRelativePath(rel);
                string dst=Safety.Child(record.Client,rel);
                string oldKey=oldPayloadMap.Keys.FirstOrDefault(k=>Safety.Same(k,rel));
                if(File.Exists(dst)) {
                    if(oldKey==null)
                        throw new InvalidOperationException("The update would overwrite a file it does not own ("+rel+"). Nothing was changed.");
                    if(!Safety.Same(Hashes.FileHash(dst),oldPayloadMap[oldKey]))
                        throw new InvalidOperationException("An installed mod file was modified ("+rel+"). Refusing to overwrite it; nothing was changed.");
                }
                validatedNew[rel]=dst;
            }
            var newPayloadSet=new HashSet<string>(incomingPayload.Files.Keys,StringComparer.OrdinalIgnoreCase);
            var obsoleteTargets=new List<(string Rel, string FullPath)>();
            foreach(string oldRel in oldPayloadFiles) {
                SteamDeckPackage.ValidateRelativePath(oldRel);
                string oldFull=Safety.Child(record.Client,oldRel);
                if(newPayloadSet.Contains(oldRel)) continue;
                if(record.Files!=null && record.Files.ContainsKey(oldRel)) continue;
                if(PayloadRules.IsClientFile(oldRel)) continue;
                if(File.Exists(oldFull) && !Safety.Same(Hashes.FileHash(oldFull),oldPayloadMap[oldRel]))
                    throw new InvalidOperationException("An obsolete mod file was modified ("+oldRel+"). Refusing to delete it; nothing was changed.");
                obsoleteTargets.Add((oldRel,oldFull));
            }

            // Always back up existing saves before changing the mod payload.
            string backupLocation=null;
            if(Directory.Exists(prefix.SaveRoot) && Safety.Tree(prefix.SaveRoot).Any()) {
                progress("Backing up existing saves…");
                var backupResult=engine.BackupNow(record);
                backupLocation=backupResult.BackupDirectory;
                progress(backupResult.Message);
            }

            // Snapshot replaced/deleted payload files, launcher files, and install.json for full rollback on error.
            string rollbackDir=Path.Combine(record.Root,".deck-update-rollback-"+Guid.NewGuid().ToString("N"));
            Safety.NoLinks(rollbackDir);
            Directory.CreateDirectory(rollbackDir);
            string installJsonPath=Path.Combine(record.Root,"install.json");
            Safety.NoLinks(installJsonPath);
            string installJsonBackup=Path.Combine(rollbackDir,"install.json.bak");
            CopyExclusive(installJsonPath,installJsonBackup);

            var backedUpFiles=new List<(string Original, string Backup)>();
            var newlyCreatedFiles=new List<string>();
            var launcherModes=new Dictionary<string,UnixFileMode>(StringComparer.Ordinal);
            int? previousMaxSaveSchema=engine.MaxSaveSchema;
            string previousReleaseVersion=record.ReleaseVersion;
            Payload previousPayload=record.Payload;
            bool committed=false;
            bool rollbackSucceeded=false;

            void SnapshotForRollback(string dst, string backupGroup, string rel) {
                if(File.Exists(dst)) {
                    string bak=Safety.Child(rollbackDir,backupGroup+"/"+rel);
                    CopyExclusive(dst,bak);
                    backedUpFiles.Add((dst,bak));
                    if(Path.DirectorySeparatorChar=='/')
                        launcherModes[dst]=File.GetUnixFileMode(dst);
                } else {
                    newlyCreatedFiles.Add(dst);
                }
            }

            try {
                foreach(var kv in incomingPayload.Files.OrderBy(k=>k.Key,StringComparer.Ordinal))
                    SnapshotForRollback(validatedNew[kv.Key],"payload",kv.Key);
                foreach(var obs in obsoleteTargets) {
                    if(File.Exists(obs.FullPath)) SnapshotForRollback(obs.FullPath,"obsolete",obs.Rel);
                }

                string targetLauncher=Path.GetFullPath(launcherDir).TrimEnd('/');
                string sourceBundle=Path.GetFullPath(fromDir).TrimEnd('/');
                bool syncLauncher=!string.Equals(targetLauncher,sourceBundle,StringComparison.Ordinal);
                var launcherCopies=new List<(string Src, string Dst, string Rel, bool IsExecutable)>();
                if(syncLauncher) {
                    Safety.NoLinks(targetLauncher);
                    foreach(string file in new[]{"payload.json","release.json","NOTICE.txt","NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt","solostone.png"}) {
                        string src=Safety.Child(sourceBundle,file);
                        if(File.Exists(src)) launcherCopies.Add((src,Safety.Child(targetLauncher,file),file,false));
                    }
                    foreach(string sub in new[]{"LICENSES","steam-art","fonts","payload"}) {
                        string subSrc=Path.Combine(sourceBundle,sub);
                        if(!Directory.Exists(subSrc)) continue;
                        string subPrefix=subSrc.TrimEnd('/')+"/";
                        foreach(string file in Safety.Tree(subSrc)) {
                            string rel=sub+"/"+SteamDeckPackage.NormalizeRelativePath(file.Substring(subPrefix.Length));
                            launcherCopies.Add((file,Safety.Child(targetLauncher,rel),rel,false));
                        }
                    }
                    string srcBin=Safety.Child(sourceBundle,"solostone");
                    string dstBin=Safety.Child(targetLauncher,"solostone");
                    if(File.Exists(srcBin) && (!File.Exists(dstBin) || !Safety.Same(Hashes.FileHash(srcBin),Hashes.FileHash(dstBin))))
                        launcherCopies.Add((srcBin,dstBin,"solostone",true));

                    foreach(var item in launcherCopies)
                        SnapshotForRollback(item.Dst,"launcher",item.Rel);
                }

                progress("Updating mod payload…");
                foreach(var kv in incomingPayload.Files.OrderBy(k=>k.Key,StringComparer.Ordinal)) {
                    string src=Safety.Child(payloadDir,kv.Key);
                    string dst=validatedNew[kv.Key];
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    string tmp=dst+"."+Guid.NewGuid().ToString("N")+".solostone-tmp";
                    Safety.NoLinks(tmp);
                    CopyExclusive(src,tmp);
                    if(!Safety.Same(Hashes.FileHash(tmp),kv.Value)) {
                        try { File.Delete(tmp); } catch { }
                        throw new InvalidOperationException("Copied mod file failed hash verification: "+kv.Key);
                    }
                    Atomic.Publish(tmp,dst);
                }
                foreach(var obs in obsoleteTargets) {
                    if(File.Exists(obs.FullPath)) File.Delete(obs.FullPath);
                }

                record.Payload=incomingPayload;
                record.ReleaseVersion=releaseInfo.Version;
                Json.Save(installJsonPath,record);

                // Sync launcher directory files when updating from a separate staging folder.
                if(syncLauncher) {
                    Directory.CreateDirectory(targetLauncher);
                    foreach(var item in launcherCopies) {
                        Directory.CreateDirectory(Path.GetDirectoryName(item.Dst));
                        string tmp=item.Dst+"."+Guid.NewGuid().ToString("N")+(item.IsExecutable?".solostone-new":".solostone-tmp");
                        CopyExclusive(item.Src,tmp);
                        if(item.IsExecutable) TryChmod755(tmp);
                        Atomic.Publish(tmp,item.Dst);
                    }
                }
                if(prefix.Proton!=null && prefix.Proton.DeckMode) {
                    try { SteamDeckIntegration.InstallSteamArt(Path.Combine(targetLauncher,"solostone"),prefix.Proton.SteamRoot,targetLauncher,progress); } catch { }
                }

                // Validate incoming save archive against the incoming release's save schema.
                engine.MaxSaveSchema=releaseInfo.SaveSchema;
                if(savesZip!=null) {
                    progress("Importing saves (replacing Deck saves; previous saves are backed up first)…");
                    progress(engine.RestoreSavesFromFile(Path.GetFullPath(savesZip)).Message);
                    progress("SOLOSTONE_SAVES_REPLACED");
                }
                committed=true;
            } catch(Exception updateError) {
                // Roll back client payload, launcher files, AND install.json; retain rollbackDir if any step fails.
                engine.MaxSaveSchema=previousMaxSaveSchema;
                record.ReleaseVersion=previousReleaseVersion;
                record.Payload=previousPayload;
                var rollbackErrors=new List<string>();
                foreach(string created in newlyCreatedFiles) {
                    try { if(File.Exists(created)) File.Delete(created); }
                    catch(Exception re) { rollbackErrors.Add("delete "+created+": "+re.Message); }
                }
                foreach(var pair in backedUpFiles) {
                    try {
                        Directory.CreateDirectory(Path.GetDirectoryName(pair.Original));
                        string tmp=pair.Original+"."+Guid.NewGuid().ToString("N")+".rollback-tmp";
                        CopyExclusive(pair.Backup,tmp);
                        Atomic.Publish(tmp,pair.Original);
                        // Restore original Unix permissions AFTER publishing so Atomic.Publish's read/write flush never hits read-only modes.
                        if(launcherModes.TryGetValue(pair.Original,out UnixFileMode mode))
                            File.SetUnixFileMode(pair.Original,mode);
                    } catch(Exception re) {
                        rollbackErrors.Add("restore "+pair.Original+": "+re.Message);
                    }
                }
                try {
                    string tmp=installJsonPath+"."+Guid.NewGuid().ToString("N")+".rollback-tmp";
                    CopyExclusive(installJsonBackup,tmp);
                    Atomic.Publish(tmp,installJsonPath);
                } catch(Exception re) {
                    rollbackErrors.Add("restore install.json: "+re.Message);
                }
                if(rollbackErrors.Count>0) {
                    throw new InvalidOperationException(
                        updateError.Message+" — Rollback also encountered errors (backup kept at "+rollbackDir+"): "+string.Join("; ",rollbackErrors),
                        updateError);
                }
                rollbackSucceeded=true;
                throw;
            } finally {
                if(committed || rollbackSucceeded) {
                    try { FsOps.DeleteTree(rollbackDir); } catch { }
                }
            }

            if(savesZip!=null) {
                progress("SoloStone updated to "+record.ReleaseVersion+" (replaced Deck saves; previous saves backed up"+(backupLocation!=null?" at "+backupLocation:"")+").");
            } else {
                progress("SoloStone updated to "+record.ReleaseVersion+" (client and saves kept).");
            }
            return 0;
        }

        static Verdict CheckCompatibilityWithBinary(string stagedBin, string clientDir) {
            Safety.NoLinks(stagedBin);
            TryChmod755(stagedBin);
            // Omit --source so check-client validates the already-installed (patched) Deck copy instead of expecting unpatched retail identity.
            var start=new System.Diagnostics.ProcessStartInfo(stagedBin) { UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true };
            start.ArgumentList.Add("check-client");
            start.ArgumentList.Add("--json");
            using(var proc=System.Diagnostics.Process.Start(start)) {
                if(proc==null) throw new InvalidOperationException("Could not run incoming launcher compatibility check.");
                var stdoutTask=proc.StandardOutput.ReadToEndAsync();
                var stderrTask=proc.StandardError.ReadToEndAsync();
                if(!proc.WaitForExit(30000)) {
                    try { proc.Kill(); } catch { }
                    throw new InvalidOperationException("Incoming launcher compatibility check timed out.");
                }
                string stdout=stdoutTask.Wait(2000)?stdoutTask.Result.Trim():"";
                string stderr=stderrTask.Wait(2000)?stderrTask.Result.Trim():"";
                if(string.IsNullOrEmpty(stdout))
                    throw new InvalidOperationException("Incoming launcher compatibility check returned no result"+(string.IsNullOrEmpty(stderr)?".":": "+stderr));
                return Verdict.FromJson(stdout);
            }
        }

        static void CopyExclusive(string source,string destination) {
            Safety.NoLinks(source);
            Safety.NoLinks(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                input.CopyTo(output);
        }

        static void CopyDirectory(string source,string destination) {
            Safety.NoLinks(source);
            Safety.NoLinks(destination);
            Directory.CreateDirectory(destination);
            string prefix=source.TrimEnd('/')+"/";
            foreach(string file in Safety.Tree(source)) {
                string rawRel=file.Substring(prefix.Length);
                string rel=SteamDeckPackage.NormalizeRelativePath(rawRel);
                string dst=Safety.Child(destination,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                string tmp=dst+"."+Guid.NewGuid().ToString("N")+".solostone-tmp";
                CopyExclusive(file,tmp);
                Atomic.Publish(tmp,dst);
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
