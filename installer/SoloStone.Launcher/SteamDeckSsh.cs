using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace SoloStone
{
    [DataContract] public sealed class SteamDeckSettings
    {
        public const string FileName="steamdeck.json";
        [DataMember(Name="schema")] public int Schema=1;
        [DataMember(Name="host")] public string Host="steamdeck.local";
        [DataMember(Name="port")] public int Port=22;
        [DataMember(Name="user")] public string User="deck";
        [DataMember(Name="keyPath", EmitDefaultValue=false)] public string KeyPath;

        public static string PathFor(string root) => Path.Combine(root,FileName);
        public static SteamDeckSettings Load(string root) {
            string path=PathFor(root);
            if(!File.Exists(path)) return new SteamDeckSettings();
            try {
                var s=Json.Read<SteamDeckSettings>(path);
                if(string.IsNullOrWhiteSpace(s.Host)) s.Host="steamdeck.local";
                if(s.Port<=0 || s.Port>65535) s.Port=22;
                if(string.IsNullOrWhiteSpace(s.User)) s.User="deck";
                return s;
            } catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                return new SteamDeckSettings();
            }
        }
        // Passwords are never saved to disk.
        public void Save(string root) {
            Directory.CreateDirectory(root);
            Json.Save(PathFor(root),this);
        }
    }

    public sealed class SteamDeckConnection
    {
        public string Host="steamdeck.local";
        public int Port=22;
        public string User="deck";
        public string Password;
        public string KeyPath;
        public bool UseKey;
        public string Endpoint => (Host??"").Trim()+":"+Port;
    }

    public sealed class HostKeyChallenge
    {
        public string Host;
        public int Port;
        public string Algorithm;
        public string Fingerprint;
        public string PreviousFingerprint;
        public bool Changed => !string.IsNullOrEmpty(PreviousFingerprint);
    }

    [DataContract] public sealed class SteamDeckKnownHosts
    {
        public const string FileName="steamdeck-known-hosts.json";
        [DataMember(Name="schema")] public int Schema=1;
        [DataMember(Name="hosts")] public Dictionary<string,string> Hosts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

        public static string PathFor(string root) => Path.Combine(root,FileName);
        public static SteamDeckKnownHosts Load(string root) {
            string path=PathFor(root);
            if(!File.Exists(path)) return new SteamDeckKnownHosts();
            try {
                var db=Json.Read<SteamDeckKnownHosts>(path);
                if(db.Hosts==null) db.Hosts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                return db;
            } catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                return new SteamDeckKnownHosts();
            }
        }
        public void Save(string root) {
            Directory.CreateDirectory(root);
            Json.Save(PathFor(root),this);
        }

        public static string KeyFor(string host, int port) => (host??"").Trim().ToLowerInvariant()+":"+port;

        // Returns true if trusted as-is. If unknown or changed, sets previousFingerprint and returns false.
        public bool IsTrusted(string host, int port, string fingerprint, out string previousFingerprint) {
            if(Hosts==null) Hosts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            string key=KeyFor(host,port);
            if(Hosts.TryGetValue(key,out string saved)) {
                if(string.Equals(saved,fingerprint,StringComparison.Ordinal)) { previousFingerprint=null; return true; }
                previousFingerprint=saved;
                return false;
            }
            previousFingerprint=null;
            return false;
        }

        public void Trust(string host, int port, string fingerprint) {
            if(Hosts==null) Hosts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Hosts[KeyFor(host,port)]=fingerprint;
        }
    }

    [DataContract] public sealed class SteamDeckRemoteStatus
    {
        [DataMember(Name="reachable")] public bool Reachable;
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
        [DataMember(Name="error")] public string Error;

        public SteamDeckDeployMode RecommendedMode(string localClientVersion)
            => Installed && !string.IsNullOrEmpty(ClientVersion) && string.Equals(ClientVersion,localClientVersion,StringComparison.OrdinalIgnoreCase)
                ? SteamDeckDeployMode.UpdateOnly
                : SteamDeckDeployMode.FullInstall;
    }

    public sealed class SteamDeckSshClient
    {
        readonly string root;
        public SteamDeckSshClient(string root) { this.root=root; }

        // Pure helper: returns the subset of local files that are missing or differ in size on the remote side.
        public static (string Relative, string FullPath, long Length)[] DiffFiles(
            IEnumerable<(string Relative, string FullPath, long Length)> localFiles,
            IDictionary<string,long> remoteSizes) {
            var missing=new List<(string Relative, string FullPath, long Length)>();
            foreach(var file in localFiles) {
                if(remoteSizes!=null && remoteSizes.TryGetValue(file.Relative,out long remoteSize) && remoteSize==file.Length) continue;
                missing.Add(file);
            }
            return missing.ToArray();
        }

        // Pure helper: parses "relative/path\tsize" lines returned by the remote find listing.
        public static Dictionary<string,long> ParseRemoteFileSizes(string output) {
            var map=new Dictionary<string,long>(StringComparer.Ordinal);
            if(string.IsNullOrEmpty(output)) return map;
            foreach(string raw in output.Split('\n')) {
                string line=raw.TrimEnd('\r');
                int tab=line.LastIndexOf('\t');
                if(tab<=0) continue;
                string rel=line.Substring(0,tab).TrimStart('.','/');
                if(long.TryParse(line.Substring(tab+1).Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out long size))
                    map[rel]=size;
            }
            return map;
        }

        public static string ShellQuote(string value) => "'"+(value??"").Replace("'","'\"'\"'")+"'";

        public static string FriendlyError(Exception error, string host) {
            if(error is OperationCanceledException) return "Cancelled.";
            if(error is SshAuthenticationException) return "SSH login failed. Check your Steam Deck username, password (set with `passwd` in Konsole), or SSH key.";
            if(error is SshConnectionException sce && sce.Message.IndexOf("host key",StringComparison.OrdinalIgnoreCase)>=0)
                return "Connection stopped: Steam Deck host key was not trusted.";
            if(error is SocketException sock) {
                if(sock.SocketErrorCode==SocketError.ConnectionRefused)
                    return "SSH is not enabled on "+host+". On your Steam Deck (Desktop Mode Konsole), run:\n  passwd && sudo systemctl enable --now sshd";
                if(sock.SocketErrorCode==SocketError.HostNotFound || sock.SocketErrorCode==SocketError.TryAgain)
                    return "Could not find "+host+". Make sure the Deck is awake, on the same Wi-Fi, or enter its IP address.";
                return "Could not connect to "+host+" ("+sock.Message+"). Make sure the Deck is awake and on the same network.";
            }
            if(error is TimeoutException || error is SshOperationTimeoutException)
                return "Timed out connecting to "+host+". Make sure the Deck is awake and on the same Wi-Fi.";
            return error.Message;
        }

        ConnectionInfo BuildConnectionInfo(SteamDeckConnection conn, Func<HostKeyChallenge,bool> confirmHostKey) {
            if(string.IsNullOrWhiteSpace(conn.Host)) throw new InvalidOperationException("Enter your Steam Deck hostname or IP address.");
            if(string.IsNullOrWhiteSpace(conn.User)) throw new InvalidOperationException("Enter your Steam Deck username (usually \"deck\").");
            AuthenticationMethod auth;
            if(conn.UseKey) {
                if(string.IsNullOrWhiteSpace(conn.KeyPath) || !File.Exists(conn.KeyPath))
                    throw new InvalidOperationException("Choose an existing SSH private key file.");
                var keyFile=string.IsNullOrEmpty(conn.Password)
                    ? new PrivateKeyFile(conn.KeyPath)
                    : new PrivateKeyFile(conn.KeyPath,conn.Password);
                auth=new PrivateKeyAuthenticationMethod(conn.User,keyFile);
            } else {
                auth=new PasswordAuthenticationMethod(conn.User,conn.Password??"");
            }
            var info=new ConnectionInfo(conn.Host.Trim(),conn.Port>0?conn.Port:22,conn.User.Trim(),auth) {
                Timeout=TimeSpan.FromSeconds(15),
            };
            return info;
        }

        void AttachHostKeyCheck(BaseClient client, SteamDeckConnection conn, Func<HostKeyChallenge,bool> confirmHostKey) {
            var known=SteamDeckKnownHosts.Load(root);
            client.HostKeyReceived+=(sender,e)=>{
                string fp=e.FingerPrintSHA256;
                if(known.IsTrusted(conn.Host,conn.Port,fp,out string previous)) { e.CanTrust=true; return; }
                bool accepted=confirmHostKey!=null && confirmHostKey(new HostKeyChallenge {
                    Host=conn.Host, Port=conn.Port, Algorithm=e.HostKeyName, Fingerprint=fp, PreviousFingerprint=previous
                });
                e.CanTrust=accepted;
                if(accepted) { known.Trust(conn.Host,conn.Port,fp); known.Save(root); }
            };
        }

        public SteamDeckRemoteStatus Probe(SteamDeckConnection conn, Func<HostKeyChallenge,bool> confirmHostKey, CancellationToken cancel=default(CancellationToken)) {
            cancel.ThrowIfCancellationRequested();
            var info=BuildConnectionInfo(conn,confirmHostKey);
            using(var ssh=new SshClient(info)) {
                AttachHostKeyCheck(ssh,conn,confirmHostKey);
                ssh.Connect();
                try {
                    const string script=
                        "if [ -x \"$HOME/Games/SoloStone/launcher/solostone\" ]; then " +
                        "\"$HOME/Games/SoloStone/launcher/solostone\" deck-probe --json; " +
                        "else " +
                        "bwrap_ok=0; command -v bwrap >/dev/null 2>&1 && bwrap_ok=1; " +
                        "hs_run=0; pgrep -x Hearthstone.exe >/dev/null 2>&1 && hs_run=1; " +
                        "sniper=0; for s in \"$HOME/.local/share/Steam\" \"$HOME/.steam/steam\"; do " +
                        "  [ -f \"$s/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point\" ] && sniper=1; " +
                        "done; " +
                        "proton=''; for s in \"$HOME/.local/share/Steam\" \"$HOME/.steam/steam\"; do " +
                        "  for d in \"$s/steamapps/common/\"Proton*; do " +
                        "    [ -f \"$d/proton\" ] && proton=\"$(basename \"$d\")\"; " +
                        "  done; " +
                        "done; " +
                        "free_kb=$(df -Pk \"$HOME\" | awk 'NR==2{print $4}'); " +
                        "printf 'FALLBACK|%s|%s|%s|%s|%s\\n' \"$bwrap_ok\" \"$hs_run\" \"$sniper\" \"$proton\" \"$free_kb\"; " +
                        "fi";
                    var cmd=ssh.CreateCommand(script);
                    cmd.CommandTimeout=TimeSpan.FromSeconds(25);
                    string stdout=(cmd.Execute()??"").Trim();
                    string stderr=(cmd.Error??"").Trim();
                    if(cmd.ExitStatus!=0) throw new InvalidOperationException(string.IsNullOrEmpty(stderr)?"Remote probe failed.":stderr);
                    if(stdout.StartsWith("{",StringComparison.Ordinal)) {
                        var status=JsonBytes.Parse<SteamDeckRemoteStatus>(Encoding.UTF8.GetBytes(stdout));
                        status.Reachable=true;
                        return status;
                    }
                    if(stdout.StartsWith("FALLBACK|",StringComparison.Ordinal)) {
                        string[] parts=stdout.Split('|');
                        long freeKb=parts.Length>5 && long.TryParse(parts[5],out long kb)?kb:0;
                        return new SteamDeckRemoteStatus {
                            Reachable=true,
                            Installed=false,
                            BwrapFound=parts.Length>1 && parts[1]=="1",
                            Running=parts.Length>2 && parts[2]=="1",
                            SniperFound=parts.Length>3 && parts[3]=="1",
                            ProtonFound=parts.Length>4 && !string.IsNullOrEmpty(parts[4]),
                            ProtonName=parts.Length>4?parts[4]:null,
                            FreeBytes=freeKb*1024L,
                            InstallDir="~/Games/SoloStone",
                        };
                    }
                    throw new InvalidOperationException("Unexpected response from Steam Deck: "+stdout);
                } finally { ssh.Disconnect(); }
            }
        }

        public void Deploy(
            SteamDeckConnection conn,
            InstallRecord record,
            SteamDeckBundle bundle,
            SteamDeckDeployMode mode,
            bool includeSaves,
            Action<string> exportSavesZip,
            Func<HostKeyChallenge,bool> confirmHostKey,
            Action<SteamDeckProgress> progress=null,
            CancellationToken cancel=default(CancellationToken),
            string externalWindowsClient=null) {
            void Report(string msg, long done=0, long total=0)
                => progress?.Invoke(new SteamDeckProgress { Message=msg, DoneBytes=done, TotalBytes=total });

            Report("Checking Steam Deck…");
            var remote=Probe(conn,confirmHostKey,cancel);
            if(remote.Running) throw new InvalidOperationException("SoloStone or Hearthstone is currently running on your Steam Deck. Quit it first, then retry.");
            if(!string.IsNullOrEmpty(remote.PendingSaveProblem)) throw new InvalidOperationException(remote.PendingSaveProblem);
            if(!remote.BwrapFound) throw new InvalidOperationException("bubblewrap (bwrap) was not found on the Steam Deck.");
            if(mode==SteamDeckDeployMode.FullInstall && !remote.ProtonFound)
                throw new InvalidOperationException("No Proton version found in Steam on the Deck. Install \"Proton 10.0\" (or Experimental) in Steam first.");
            if(mode==SteamDeckDeployMode.FullInstall && !remote.SniperFound)
                throw new InvalidOperationException("SteamLinuxRuntime_sniper was not found in Steam on the Deck. Install \"Steam Linux Runtime 3.0 (sniper)\" first.");
            if(mode==SteamDeckDeployMode.UpdateOnly && !remote.Installed)
                throw new InvalidOperationException("SoloStone is not installed on this Steam Deck yet. Choose Full Install.");

            bool isExternal=!string.IsNullOrWhiteSpace(externalWindowsClient);
            string sourceClient=null;
            if(mode==SteamDeckDeployMode.FullInstall) {
                if(isExternal) {
                    Report("Verifying Windows Hearthstone folder…");
                    string err=SteamDeckPackage.ValidateWindowsClientFolder(externalWindowsClient);
                    if(err!=null) throw new InvalidOperationException(err);
                    sourceClient=Path.GetFullPath(externalWindowsClient).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                } else if(record!=null && !string.IsNullOrEmpty(record.Client)) {
                    Report("Verifying local Hearthstone copy…");
                    Hashes.Verify(record.Client,record.Files);
                    ClientIdentity.Verify(record.Client,record.IdentityFiles);
                    sourceClient=record.Client;
                } else {
                    throw new InvalidOperationException("Choose a Windows Hearthstone folder (containing Hearthstone.exe) for a Full Install, or select Update Only.");
                }
            }

            var clientFiles=mode==SteamDeckDeployMode.FullInstall
                ? SteamDeckPackage.EnumerateCleanClientFiles(sourceClient,isExternal?null:record?.Payload?.Files?.Keys)
                : new (string Relative, string FullPath, long Length)[0];
            long required=bundle.BundleBytes()+clientFiles.Sum(f=>f.Length)+SteamDeckPackage.DeckMinExtraBytes;
            if(remote.FreeBytes>0 && remote.FreeBytes<required)
                throw new InvalidOperationException("Not enough free space on Steam Deck: about "+ClientUpgrade.Gb(required)+" needed, "+ClientUpgrade.Gb(remote.FreeBytes)+" available.");

            string tempSaves=null;
            try {
                if(includeSaves && exportSavesZip!=null) {
                    Report("Preparing saves archive…");
                    tempSaves=Path.Combine(Path.GetTempPath(),"solostone-deck-saves-"+Guid.NewGuid().ToString("N")+".zip");
                    exportSavesZip(tempSaves);
                }

                var info=BuildConnectionInfo(conn,confirmHostKey);
                using(var ssh=new SshClient(info))
                using(var sftp=new SftpClient(info)) {
                    AttachHostKeyCheck(ssh,conn,confirmHostKey);
                    AttachHostKeyCheck(sftp,conn,confirmHostKey);
                    ssh.Connect();
                    sftp.Connect();
                    try {
                        string home=RunChecked(ssh,"printf '%s' \"$HOME\"",20).Trim();
                        string baseDir=home+"/Games/SoloStone";
                        string incomingBundle=baseDir+"/.incoming-bundle";
                        string incomingClient=baseDir+"/.incoming-client";
                        string incomingSaves=baseDir+"/.incoming-saves.zip";
                        string launcherDir=baseDir+"/launcher";
                        RunChecked(ssh,"mkdir -p "+ShellQuote(baseDir)+" "+ShellQuote(incomingBundle)+" "+ShellQuote(launcherDir),20);

                        // Upload launcher + mod payload bundle.
                        var bundleList=BuildBundleUploadList(bundle);
                        long totalBytes=bundleList.Sum(x=>x.Length);
                        var clientToUpload=clientFiles;
                        if(mode==SteamDeckDeployMode.FullInstall) {
                            RunChecked(ssh,"mkdir -p "+ShellQuote(incomingClient),20);
                            string existingOut=RunChecked(ssh,"find "+ShellQuote(incomingClient)+" -type f -printf '%P\\t%s\\n'",60);
                            var remoteSizes=ParseRemoteFileSizes(existingOut);
                            clientToUpload=DiffFiles(clientFiles,remoteSizes);
                            totalBytes+=clientToUpload.Sum(x=>x.Length);
                        }
                        if(tempSaves!=null) totalBytes+=new FileInfo(tempSaves).Length;

                        long doneBytes=0;
                        var createdRemoteDirs=new HashSet<string>(StringComparer.Ordinal);
                        // Hold sleep/idle inhibit while copying (best effort; continues if unavailable).
                        using(var inhibit=TryStartSleepInhibit(ssh)) {
                            foreach(var item in bundleList) {
                                cancel.ThrowIfCancellationRequested();
                                string remotePath=incomingBundle+"/"+item.Relative;
                                UploadFile(sftp,createdRemoteDirs,item.FullPath,remotePath,ref doneBytes,totalBytes,Report,"Uploading mod bundle: "+item.Relative,cancel);
                            }
                            string remoteBinHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingBundle+"/solostone")+" | cut -d' ' -f1",30).Trim();
                            if(!Safety.Same(remoteBinHash,bundle.SolostoneSha256))
                                throw new InvalidOperationException("Uploaded Steam Deck launcher failed hash verification.");
                            string remotePayloadHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingBundle+"/payload.json")+" | cut -d' ' -f1",30).Trim();
                            if(!Safety.Same(remotePayloadHash,Hashes.FileHash(bundle.PayloadJsonPath)))
                                throw new InvalidOperationException("Uploaded payload.json failed hash verification.");

                            if(mode==SteamDeckDeployMode.FullInstall) {
                                int index=0;
                                foreach(var file in clientToUpload) {
                                    cancel.ThrowIfCancellationRequested();
                                    index++;
                                    string remotePath=incomingClient+"/"+file.Relative;
                                    string label="Uploading game ("+index+"/"+clientToUpload.Length+"): "+file.Relative;
                                    if(SteamDeckPackage.IsIdentityFile(file.Relative)) {
                                        byte[] unpatched=SteamDeckPackage.RestoreOriginalIdentity(file.Relative,File.ReadAllBytes(file.FullPath));
                                        UploadBytes(sftp,createdRemoteDirs,unpatched,remotePath,ref doneBytes,totalBytes,Report,label,cancel);
                                    } else {
                                        UploadFile(sftp,createdRemoteDirs,file.FullPath,remotePath,ref doneBytes,totalBytes,Report,label,cancel);
                                    }
                                }
                                // Verify critical file hash after upload (leaves .incoming-client intact on error so retries resume).
                                string localExeHash=Hashes.FileHash(Path.Combine(sourceClient,"Hearthstone.exe"));
                                string remoteExeHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingClient+"/Hearthstone.exe")+" | cut -d' ' -f1",60).Trim();
                                if(!Safety.Same(remoteExeHash,localExeHash))
                                    throw new InvalidOperationException("Uploaded Hearthstone.exe failed hash verification. Click Deploy again to resume.");
                            }

                            if(tempSaves!=null) {
                                cancel.ThrowIfCancellationRequested();
                                UploadFile(sftp,createdRemoteDirs,tempSaves,incomingSaves,ref doneBytes,totalBytes,Report,"Uploading PC saves…",cancel);
                                string remoteSavesHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingSaves)+" | cut -d' ' -f1",30).Trim();
                                if(!Safety.Same(remoteSavesHash,Hashes.FileHash(tempSaves)))
                                    throw new InvalidOperationException("Uploaded saves archive failed hash verification.");
                            }
                        }

                        string savesArg=tempSaves!=null?" --saves "+ShellQuote(incomingSaves):"";
                        string installCmd;
                        if(mode==SteamDeckDeployMode.UpdateOnly) {
                            Report("Updating SoloStone on Steam Deck…",doneBytes,totalBytes);
                            installCmd=ShellQuote(launcherDir+"/solostone")+" update --from "+ShellQuote(incomingBundle)+savesArg;
                        } else {
                            Report("Setting up SoloStone on Steam Deck (Proton)…",doneBytes,totalBytes);
                            installCmd="cp -a "+ShellQuote(incomingBundle+"/." )+" "+ShellQuote(launcherDir)
                                +" && chmod 755 "+ShellQuote(launcherDir+"/solostone")
                                +" && "+ShellQuote(launcherDir+"/solostone")+" setup --steam-deck --source "+ShellQuote(incomingClient)+savesArg;
                        }
                        StreamCommand(ssh,installCmd,line=>Report(line,doneBytes,totalBytes),cancel);
                        RunChecked(ssh,"rm -rf "+ShellQuote(incomingBundle)+" "+ShellQuote(incomingClient)+" "+ShellQuote(incomingSaves),60);
                        Report("Steam Deck is ready! Open SoloStone in Gaming Mode and set Controller Layout to \"Mouse Only\".",totalBytes,totalBytes);
                    } finally {
                        if(sftp.IsConnected) sftp.Disconnect();
                        if(ssh.IsConnected) ssh.Disconnect();
                    }
                }
            } finally {
                if(tempSaves!=null && File.Exists(tempSaves)) { try { File.Delete(tempSaves); } catch { } }
            }
        }

        static List<(string Relative, string FullPath, long Length)> BuildBundleUploadList(SteamDeckBundle bundle) {
            var list=new List<(string Relative, string FullPath, long Length)> {
                ("solostone", bundle.SolostonePath, new FileInfo(bundle.SolostonePath).Length),
                ("payload.json", bundle.PayloadJsonPath, new FileInfo(bundle.PayloadJsonPath).Length),
            };
            if(bundle.IconPath!=null) list.Add(("solostone.png", bundle.IconPath, new FileInfo(bundle.IconPath).Length));
            if(bundle.SteamArtDir!=null && Directory.Exists(bundle.SteamArtDir)) {
                foreach(string file in Directory.GetFiles(bundle.SteamArtDir,"*",SearchOption.AllDirectories))
                    list.Add(("steam-art/"+file.Substring(bundle.SteamArtDir.Length+1).Replace('\\','/'),file,new FileInfo(file).Length));
            }
            if(bundle.ReleaseJsonPath!=null) list.Add(("release.json", bundle.ReleaseJsonPath, new FileInfo(bundle.ReleaseJsonPath).Length));
            string legalBase=bundle.LegalFolder??bundle.AppFolder;
            foreach(string legal in new[]{"NOTICE.txt","NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt"}) {
                string src=Path.Combine(legalBase,legal);
                if(File.Exists(src)) list.Add((legal,src,new FileInfo(src).Length));
            }
            string licDir=Path.Combine(legalBase,"LICENSES");
            if(Directory.Exists(licDir)) {
                foreach(string file in Directory.GetFiles(licDir,"*",SearchOption.AllDirectories))
                    list.Add(("LICENSES/"+file.Substring(licDir.Length+1).Replace('\\','/'),file,new FileInfo(file).Length));
            }
            foreach(string file in Directory.GetFiles(bundle.PayloadDir,"*",SearchOption.AllDirectories))
                list.Add(("payload/"+file.Substring(bundle.PayloadDir.Length+1).Replace('\\','/'),file,new FileInfo(file).Length));
            return list;
        }

        static string RunChecked(SshClient ssh, string command, int timeoutSeconds) {
            var cmd=ssh.CreateCommand(command);
            cmd.CommandTimeout=TimeSpan.FromSeconds(timeoutSeconds);
            string output=cmd.Execute()??"";
            if(cmd.ExitStatus!=0) {
                string err=(cmd.Error??"").Trim();
                throw new InvalidOperationException(string.IsNullOrEmpty(err)?"Remote command failed (exit "+cmd.ExitStatus+").":err);
            }
            return output;
        }

        static void StreamCommand(SshClient ssh, string command, Action<string> onLine, CancellationToken cancel) {
            var cmd=ssh.CreateCommand(command);
            cmd.CommandTimeout=TimeSpan.FromMinutes(30);
            var async=cmd.BeginExecute();
            using(var reader=new StreamReader(cmd.OutputStream)) {
                while(!async.IsCompleted) {
                    if(cancel.IsCancellationRequested) { try { cmd.CancelAsync(); } catch { } cancel.ThrowIfCancellationRequested(); }
                    while(!reader.EndOfStream) {
                        string line=reader.ReadLine();
                        if(!string.IsNullOrWhiteSpace(line)) onLine(line);
                    }
                    Thread.Sleep(150);
                }
                while(!reader.EndOfStream) {
                    string line=reader.ReadLine();
                    if(!string.IsNullOrWhiteSpace(line)) onLine(line);
                }
            }
            cmd.EndExecute(async);
            if(cmd.ExitStatus!=0) {
                string err=(cmd.Error??"").Trim();
                throw new InvalidOperationException(string.IsNullOrEmpty(err)?"Remote setup failed (exit "+cmd.ExitStatus+").":err);
            }
        }

        static void EnsureRemoteDirectory(SftpClient sftp, string remoteDir, HashSet<string> created) {
            if(string.IsNullOrEmpty(remoteDir) || remoteDir=="/") return;
            if(created.Contains(remoteDir)) return;
            int slash=remoteDir.LastIndexOf('/');
            if(slash>0) EnsureRemoteDirectory(sftp,remoteDir.Substring(0,slash),created);
            if(!sftp.Exists(remoteDir)) sftp.CreateDirectory(remoteDir);
            created.Add(remoteDir);
        }

        static void UploadBytes(SftpClient sftp, HashSet<string> createdRemoteDirs, byte[] data, string remotePath, ref long doneBytes, long totalBytes, Action<string,long,long> report, string label, CancellationToken cancel) {
            int slash=remotePath.LastIndexOf('/');
            if(slash>0) EnsureRemoteDirectory(sftp,remotePath.Substring(0,slash),createdRemoteDirs);
            string tmpPath=remotePath+".solostone-tmp";
            using(var output=sftp.Create(tmpPath)) {
                cancel.ThrowIfCancellationRequested();
                output.Write(data,0,data.Length);
                doneBytes+=data.Length;
            }
            if(sftp.Exists(remotePath)) sftp.DeleteFile(remotePath);
            sftp.RenameFile(tmpPath,remotePath);
            report(label,doneBytes,totalBytes);
        }

        static void UploadFile(SftpClient sftp, HashSet<string> createdRemoteDirs, string localPath, string remotePath, ref long doneBytes, long totalBytes, Action<string,long,long> report, string label, CancellationToken cancel) {
            int slash=remotePath.LastIndexOf('/');
            if(slash>0) EnsureRemoteDirectory(sftp,remotePath.Substring(0,slash),createdRemoteDirs);
            string tmpPath=remotePath+".solostone-tmp";
            var buffer=new byte[256*1024];
            long lastReport=doneBytes;
            using(var input=new FileStream(localPath,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=sftp.Create(tmpPath)) {
                int read;
                while((read=input.Read(buffer,0,buffer.Length))>0) {
                    cancel.ThrowIfCancellationRequested();
                    output.Write(buffer,0,read);
                    doneBytes+=read;
                    if(doneBytes-lastReport>=2*1024*1024) { lastReport=doneBytes; report(label,doneBytes,totalBytes); }
                }
            }
            if(sftp.Exists(remotePath)) sftp.DeleteFile(remotePath);
            sftp.RenameFile(tmpPath,remotePath);
            report(label,doneBytes,totalBytes);
        }

        static IDisposable TryStartSleepInhibit(SshClient ssh) {
            try {
                var cmd=ssh.CreateCommand("if command -v systemd-inhibit >/dev/null 2>&1; then exec systemd-inhibit --what=sleep:idle --who=SoloStone --why='Deploying SoloStone' sleep 7200; fi");
                cmd.BeginExecute();
                return new CommandDisposer(cmd);
            } catch {
                return NoopDisposable.Instance;
            }
        }

        sealed class NoopDisposable : IDisposable { internal static readonly NoopDisposable Instance=new NoopDisposable(); public void Dispose() { } }
        sealed class CommandDisposer : IDisposable {
            readonly SshCommand cmd;
            internal CommandDisposer(SshCommand cmd) { this.cmd=cmd; }
            public void Dispose() { try { cmd.CancelAsync(); } catch { } try { cmd.Dispose(); } catch { } }
        }
    }
}
