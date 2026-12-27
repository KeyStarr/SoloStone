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
        public string KeyPassphrase;
        public bool UseKey;
        public string Endpoint => (Host??"").Trim()+":"+Port;
    }

    public sealed class SteamDeckDeployResult
    {
        public SteamDeckDeployMode AppliedMode;
        public bool ShortcutAdded=true;
        public bool SavesImported;
        public string LauncherPath="~/Games/SoloStone/launcher/solostone";
        public string Message;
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
        // Fail closed if an existing trust store is linked, unreadable, malformed, or uses an unexpected schema.
        public static SteamDeckKnownHosts Load(string root) {
            string path=PathFor(root);
            Safety.NoLinks(path);
            if(!File.Exists(path)) return new SteamDeckKnownHosts();
            try {
                var db=Json.Read<SteamDeckKnownHosts>(path);
                if(db==null || db.Schema!=1 || db.Hosts==null)
                    throw new InvalidOperationException("Known hosts file ("+path+") is invalid or uses an unsupported schema. Remove or repair it only if you intend to re-verify your Steam Deck.");
                foreach(var kv in db.Hosts) {
                    if(string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                        throw new InvalidOperationException("Known hosts file ("+path+") contains an empty host or fingerprint entry. Remove or repair it only if you intend to re-verify your Steam Deck.");
                }
                return db;
            } catch(InvalidOperationException) {
                throw;
            } catch(Exception e) when(e is IOException || e is UnauthorizedAccessException) {
                throw new InvalidOperationException("Could not read known hosts file ("+path+"): "+e.Message+". Refusing to connect without verifying the Steam Deck host key.",e);
            }
        }
        public void Save(string root) {
            Directory.CreateDirectory(root);
            string path=PathFor(root);
            Safety.NoLinks(path);
            Json.Save(path,this);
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

        // Always recommend UpdateOnly for existing installs (game client replacement is not supported in place).
        public SteamDeckDeployMode RecommendedMode(string localClientVersion)
            => Installed ? SteamDeckDeployMode.UpdateOnly : SteamDeckDeployMode.FullInstall;

        public bool ClientVersionDiffers(string localClientVersion)
            => Installed && !string.IsNullOrEmpty(ClientVersion) && !string.IsNullOrEmpty(localClientVersion)
                && !string.Equals(ClientVersion,localClientVersion,StringComparison.OrdinalIgnoreCase);
    }

    public sealed class SteamDeckSshClient
    {
        public const string HostKeyVerifyCommand="ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub";
        public static string HostKeyVerifyCommandFor(string algorithm) {
            string alg=(algorithm??"").ToLowerInvariant();
            if(alg.IndexOf("ed25519",StringComparison.Ordinal)>=0) return "ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub";
            if(alg.IndexOf("ecdsa",StringComparison.Ordinal)>=0) return "ssh-keygen -lf /etc/ssh/ssh_host_ecdsa_key.pub";
            if(alg.IndexOf("rsa",StringComparison.Ordinal)>=0) return "ssh-keygen -lf /etc/ssh/ssh_host_rsa_key.pub";
            return "ssh-keygen -lf /etc/ssh/ssh_host_*.pub";
        }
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

        // Pure helper: compares local files against remote sizes + SHA-256 hashes for safe resumable uploads.
        // Files missing remotely, differing in size, or failing hash match are returned in ToUpload.
        // Remote files not present in localFiles are returned in Stale for deletion.
        public static ((string Relative, string FullPath, long Length)[] ToUpload, string[] Stale, long VerifiedBytes) DiffFilesByHash(
            IEnumerable<(string Relative, string FullPath, long Length)> localFiles,
            IDictionary<string,long> remoteSizes,
            IDictionary<string,string> remoteHashes,
            Func<string,string> localSha256=null) {
            localSha256=localSha256??Hashes.FileHash;
            var toUpload=new List<(string Relative, string FullPath, long Length)>();
            var localSet=new HashSet<string>(StringComparer.Ordinal);
            long verifiedBytes=0;
            foreach(var file in localFiles) {
                SteamDeckPackage.ValidateRelativePath(file.Relative);
                localSet.Add(file.Relative);
                if(remoteSizes!=null && remoteSizes.TryGetValue(file.Relative,out long remoteSize) && remoteSize==file.Length
                    && remoteHashes!=null && remoteHashes.TryGetValue(file.Relative,out string remoteHash)
                    && !string.IsNullOrEmpty(remoteHash)) {
                    string localHash=localSha256(file.FullPath);
                    if(Safety.Same(localHash,remoteHash)) {
                        verifiedBytes+=file.Length;
                        continue;
                    }
                }
                toUpload.Add(file);
            }
            var stale=new List<string>();
            if(remoteSizes!=null) {
                foreach(string rel in remoteSizes.Keys) {
                    if(!localSet.Contains(rel)) stale.Add(rel);
                }
            }
            if(remoteHashes!=null) {
                foreach(string rel in remoteHashes.Keys) {
                    if(!localSet.Contains(rel) && !stale.Contains(rel)) stale.Add(rel);
                }
            }
            stale.Sort(StringComparer.Ordinal);
            return (toUpload.ToArray(), stale.ToArray(), verifiedBytes);
        }

        // Pure helper: parses "relative/path\tsize" lines returned by the remote find listing.
        public static Dictionary<string,long> ParseRemoteFileSizes(string output) {
            var map=new Dictionary<string,long>(StringComparer.Ordinal);
            if(string.IsNullOrEmpty(output)) return map;
            foreach(string raw in output.Split('\n')) {
                string line=raw.TrimEnd('\r');
                int tab=line.LastIndexOf('\t');
                if(tab<=0) continue;
                string rel=line.Substring(0,tab);
                if(rel.StartsWith("./",StringComparison.Ordinal)) rel=rel.Substring(2);
                if(long.TryParse(line.Substring(tab+1).Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out long size))
                    map[rel]=size;
            }
            return map;
        }

        // Pure helper: parses "sha256  path" lines returned by remote sha256sum.
        public static Dictionary<string,string> ParseRemoteFileHashes(string output, string stripPrefix=null) {
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            if(string.IsNullOrEmpty(output)) return map;
            string prefix=stripPrefix;
            if(!string.IsNullOrEmpty(prefix) && !prefix.EndsWith("/",StringComparison.Ordinal)) prefix+="/";
            foreach(string raw in output.Split('\n')) {
                string line=raw.TrimEnd('\r');
                if(line.Length<66) continue;
                string hash=line.Substring(0,64);
                string rest=line.Substring(64).TrimStart(' ','*');
                if(!string.IsNullOrEmpty(prefix) && rest.StartsWith(prefix,StringComparison.Ordinal))
                    rest=rest.Substring(prefix.Length);
                if(rest.StartsWith("./",StringComparison.Ordinal)) rest=rest.Substring(2);
                if(rest.Length>0) map[rest]=hash;
            }
            return map;
        }

        public static string ShellQuote(string value) => "'"+(value??"").Replace("'","'\"'\"'")+"'";

        public static string FriendlyError(Exception error, string host) {
            if(error is OperationCanceledException) return "Cancelled.";
            if(error is SshAuthenticationException) return "SSH login failed. Check your Steam Deck username, Desktop Mode password (set with passwd in Konsole), or SSH key.";
            if(error is SshConnectionException sce && sce.Message.IndexOf("host key",StringComparison.OrdinalIgnoreCase)>=0)
                return "Connection stopped: Steam Deck host key was not trusted.";
            if(error is SocketException sock) {
                if(sock.SocketErrorCode==SocketError.ConnectionRefused)
                    return "SSH is not enabled on "+host+". On your Steam Deck (Desktop Mode Konsole), run:\n  "+Texts.SteamDeckEnableSshCommand;
                if(sock.SocketErrorCode==SocketError.HostNotFound || sock.SocketErrorCode==SocketError.TryAgain)
                    return "Could not find "+host+". Make sure your Deck is awake on the same Wi-Fi, leave Port as 22 and User as deck, and try the Deck's IP address (STEAM → Settings → Internet → your Wi-Fi → IP Address).";
                return "Could not connect to "+host+" ("+sock.Message+"). Make sure the Deck is awake and on the same network.";
            }
            if(error is TimeoutException || error is SshOperationTimeoutException)
                return "Timed out connecting to "+host+". Make sure the Deck is awake on the same Wi-Fi, or try its IP address (STEAM → Settings → Internet → your Wi-Fi → IP Address).";
            return error.Message;
        }

        ConnectionInfo BuildConnectionInfo(SteamDeckConnection conn) {
            if(string.IsNullOrWhiteSpace(conn.Host)) throw new InvalidOperationException("Enter your Steam Deck hostname or IP address.");
            if(string.IsNullOrWhiteSpace(conn.User)) throw new InvalidOperationException("Enter your Steam Deck username (usually \"deck\").");
            AuthenticationMethod auth;
            if(conn.UseKey) {
                if(string.IsNullOrWhiteSpace(conn.KeyPath) || !File.Exists(conn.KeyPath))
                    throw new InvalidOperationException("Choose an existing SSH private key file.");
                string passphrase=!string.IsNullOrEmpty(conn.KeyPassphrase)?conn.KeyPassphrase:null;
                var keyFile=passphrase==null
                    ? new PrivateKeyFile(conn.KeyPath)
                    : new PrivateKeyFile(conn.KeyPath,passphrase);
                auth=new PrivateKeyAuthenticationMethod(conn.User.Trim(),keyFile);
            } else {
                if(string.IsNullOrEmpty(conn.Password))
                    throw new InvalidOperationException("Enter your Steam Deck Desktop Mode password first.");
                auth=new PasswordAuthenticationMethod(conn.User.Trim(),conn.Password);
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
            var info=BuildConnectionInfo(conn);
            using(var ssh=new SshClient(info)) {
                AttachHostKeyCheck(ssh,conn,confirmHostKey);
                ssh.Connect();
                try {
                    return ProbeOnConnection(ssh);
                } finally { ssh.Disconnect(); }
            }
        }

        static SteamDeckRemoteStatus ProbeOnConnection(SshClient ssh) {
            const string script=
                "if [ -x \"$HOME/Games/SoloStone/launcher/solostone\" ]; then " +
                "\"$HOME/Games/SoloStone/launcher/solostone\" deck-probe --json; " +
                "else " +
                "bwrap_ok=0; command -v bwrap >/dev/null 2>&1 && bwrap_ok=1; " +
                "hs_run=0; pgrep -x Hearthstone.exe >/dev/null 2>&1 && hs_run=1; " +
                "libs=\"$HOME/.local/share/Steam\n$HOME/.steam/steam\"; " +
                "if command -v python3 >/dev/null 2>&1; then " +
                "  extra=$(python3 - <<'PY'\n" +
                "import os, re\n" +
                "home = os.path.expanduser('~')\n" +
                "roots = [os.path.join(home, '.local/share/Steam'), os.path.join(home, '.steam/steam')]\n" +
                "found = []\n" +
                "for r in roots:\n" +
                "    vdf = os.path.join(r, 'steamapps', 'libraryfolders.vdf')\n" +
                "    if os.path.isfile(vdf):\n" +
                "        try:\n" +
                "            txt = open(vdf, 'r', encoding='utf-8', errors='ignore').read()\n" +
                "            for m in re.finditer(r'\"path\"\\s+\"([^\"]+)\"', txt):\n" +
                "                found.append(m.group(1).replace('\\\\\\\\', '/'))\n" +
                "        except Exception:\n" +
                "            pass\n" +
                "for p in found:\n" +
                "    print(p)\n" +
                "PY\n" +
                "  ); " +
                "  [ -n \"$extra\" ] && libs=\"$libs\n$extra\"; " +
                "fi; " +
                "sniper=0; proton=''; " +
                "while IFS= read -r s; do " +
                "  [ -z \"$s\" ] && continue; " +
                "  [ -f \"$s/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point\" ] && sniper=1; " +
                "  for d in \"$s/steamapps/common/\"Proton*; do " +
                "    [ -f \"$d/proton\" ] && proton=\"$(basename \"$d\")\"; " +
                "  done; " +
                "done <<< \"$libs\"; " +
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
        }

        static SteamDeckDeployMode ValidateRemoteAndResolveMode(SteamDeckRemoteStatus remote, SteamDeckDeployMode? requestedMode) {
            if(remote.Running) throw new InvalidOperationException("SoloStone or Hearthstone is currently running on your Steam Deck. Quit it first, then retry.");
            if(!string.IsNullOrEmpty(remote.PendingSaveProblem)) throw new InvalidOperationException(remote.PendingSaveProblem);
            if(!remote.BwrapFound) throw new InvalidOperationException("A required SteamOS component (bubblewrap / bwrap) was not found on this Steam Deck.");
            SteamDeckDeployMode mode=requestedMode ?? (remote.Installed ? SteamDeckDeployMode.UpdateOnly : SteamDeckDeployMode.FullInstall);
            if(mode==SteamDeckDeployMode.FullInstall && remote.Installed)
                throw new InvalidOperationException("SoloStone is already installed on this Steam Deck. Use Update Only to keep your client and saves, or uninstall SoloStone on the Deck first to replace the game client.");
            if(mode==SteamDeckDeployMode.UpdateOnly && !remote.Installed)
                throw new InvalidOperationException("SoloStone is not installed on this Steam Deck yet. Choose Full Install.");
            if(mode==SteamDeckDeployMode.FullInstall && !remote.ProtonFound)
                throw new InvalidOperationException("Proton is not installed in Steam on your Deck yet. In Steam on the Deck, search for \"Proton 10.0\" (or \"Proton Experimental\") and install it, then try again.");
            if(mode==SteamDeckDeployMode.FullInstall && !remote.SniperFound)
                throw new InvalidOperationException("Steam Linux Runtime 3.0 (sniper) is not installed in Steam on your Deck yet. Search for \"Steam Linux Runtime 3.0 (sniper)\" in your Deck's Steam Library and install it, then try again.");
            return mode;
        }

        public static string ManifestRootFor(string settingsRoot, InstallRecord record)
            => record!=null && !string.IsNullOrEmpty(record.Root) ? record.Root : settingsRoot;

        public static Verdict EvaluateLocalClient(string settingsRoot, InstallRecord record, string sourceClient, TestedClient compiled=null, UpdateConfig config=null)
            => ClientGate.Evaluate(
                ClientFacts.Read(sourceClient),
                compiled??TestedClient.Compiled(),
                new ManifestStore(ManifestRootFor(settingsRoot,record),config??UpdateConfig.Compiled()).Current(),
                new NoBindingManifest(),
                Array.Empty<string>());

        public static bool ResolveClientVerdict(Verdict verdict, Func<string,bool> confirmClientWarning, out bool acceptedWarning) {
            acceptedWarning=false;
            if(verdict==null || verdict.Kind==VerdictKind.Block)
                throw new InvalidOperationException(verdict?.Message ?? "The Hearthstone client check failed.");
            if(verdict.Kind==VerdictKind.Allow) return true;
            if(confirmClientWarning!=null && confirmClientWarning(verdict.Message)) {
                acceptedWarning=true;
                return true;
            }
            throw new InvalidOperationException(verdict.Message+" Confirm the warning to continue.");
        }

        public SteamDeckDeployResult Deploy(
            SteamDeckConnection conn,
            InstallRecord record,
            SteamDeckBundle bundle,
            SteamDeckDeployMode? requestedMode,
            bool includeSaves,
            Action<string> exportSavesZip,
            Func<HostKeyChallenge,bool> confirmHostKey,
            Action<SteamDeckProgress> progress=null,
            CancellationToken cancel=default(CancellationToken),
            string externalWindowsClient=null,
            Action onCommitStart=null,
            Func<string,bool> confirmClientWarning=null) {
            void Report(string msg, long done=0, long total=0)
                => progress?.Invoke(new SteamDeckProgress { Message=msg, DoneBytes=done, TotalBytes=total });

            Report("Checking Steam Deck…");
            var remote=Probe(conn,confirmHostKey,cancel);
            SteamDeckDeployMode mode=ValidateRemoteAndResolveMode(remote,requestedMode);

            bool isExternal=!string.IsNullOrWhiteSpace(externalWindowsClient);
            string sourceClient=null;
            bool preAcceptedWarning=false;
            if(mode==SteamDeckDeployMode.FullInstall) {
                if(isExternal) {
                    Report("Verifying Windows Hearthstone folder…");
                    string err=SteamDeckPackage.ValidateWindowsClientFolder(externalWindowsClient);
                    if(err!=null) throw new InvalidOperationException(err);
                    sourceClient=SteamDeckPackage.NormalizeFolderPath(externalWindowsClient);
                } else if(record!=null && !string.IsNullOrEmpty(record.Client)) {
                    Report("Verifying local Hearthstone copy…");
                    Hashes.Verify(record.Client,record.Files);
                    ClientIdentity.Verify(record.Client,record.IdentityFiles);
                    sourceClient=record.Client;
                } else {
                    throw new InvalidOperationException("Choose a Windows Hearthstone folder (containing Hearthstone.exe) for a Full Install, or select Update Only.");
                }
                var localVerdict=EvaluateLocalClient(root,record,sourceClient);
                ResolveClientVerdict(localVerdict,confirmClientWarning,out preAcceptedWarning);
            }

            var clientFiles=mode==SteamDeckDeployMode.FullInstall
                ? SteamDeckPackage.EnumerateCleanClientFiles(sourceClient,isExternal?null:record?.Payload?.Files?.Keys)
                : new (string Relative, string FullPath, long Length)[0];
            long totalClientBytes=clientFiles.Sum(f=>f.Length);
            long bundleBytes=bundle.BundleBytes();

            string tempSaves=null;
            try {
                if(includeSaves && exportSavesZip!=null) {
                    Report("Preparing saves archive…");
                    tempSaves=Path.Combine(Path.GetTempPath(),"solostone-deck-saves-"+Guid.NewGuid().ToString("N")+".zip");
                    exportSavesZip(tempSaves);
                }
                long savesBytes=tempSaves!=null?new FileInfo(tempSaves).Length:0;

                var info=BuildConnectionInfo(conn);
                using(var ssh=new SshClient(info))
                using(var sftp=new SftpClient(info)) {
                    sftp.OperationTimeout=TimeSpan.FromSeconds(60);
                    AttachHostKeyCheck(ssh,conn,confirmHostKey);
                    AttachHostKeyCheck(sftp,conn,confirmHostKey);
                    ssh.Connect();
                    sftp.Connect();
                    string home=null, baseDir=null, incomingBundle=null, incomingClient=null, incomingSaves=null;
                    IDisposable remoteLock=null;
                    try {
                        home=RunChecked(ssh,"printf '%s' \"$HOME\"",20).Trim();
                        baseDir=home+"/Games/SoloStone";
                        incomingClient=baseDir+"/.incoming-client";
                        string launcherDir=baseDir+"/launcher";
                        string lockFile=baseDir+"/.deploy.flock";

                        // Ensure remote directories are not symlinks before creating or staging inside them.
                        RunChecked(ssh,
                            "for d in "+ShellQuote(baseDir)+" "+ShellQuote(launcherDir)+" "+ShellQuote(incomingClient)+"; do " +
                            "  if [ -L \"$d\" ]; then echo \"Linked remote directory is not allowed: $d\" >&2; exit 2; fi; " +
                            "done; " +
                            "mkdir -p "+ShellQuote(baseDir)+" "+ShellQuote(launcherDir),20);

                        // Acquire a connection-bound flock on the Steam Deck (automatically released on disconnect).
                        remoteLock=AcquireRemoteLock(ssh,lockFile);

                        // Re-probe and re-validate UNDER the lock so a concurrent deploy finishing earlier cannot make our mode stale.
                        remote=ProbeOnConnection(ssh);
                        mode=ValidateRemoteAndResolveMode(remote,mode);

                        incomingBundle=RunChecked(ssh,"mktemp -d "+ShellQuote(baseDir+"/.incoming-bundle.XXXXXX"),20).Trim();
                        if(tempSaves!=null)
                            incomingSaves=RunChecked(ssh,"mktemp "+ShellQuote(baseDir+"/.incoming-saves.XXXXXX.zip"),20).Trim();

                        // Upload launcher + mod payload bundle.
                        var bundleList=BuildBundleUploadList(bundle);
                        long totalBytes=bundleList.Sum(x=>x.Length)+savesBytes;
                        var clientToUpload=clientFiles;
                        long verifiedStagingBytes=0;
                        string[] staleRemote=new string[0];
                        // Ownership marker sits OUTSIDE .incoming-client so it is never copied into the installed Hearthstone client.
                        string ownerMarker=baseDir+"/.incoming-client.owner";
                        string validOwnerCheck="[ -f "+ShellQuote(ownerMarker)+" ] && [ ! -L "+ShellQuote(ownerMarker)+" ] && printf 'solostone-deck-staging\\n' | cmp -s - "+ShellQuote(ownerMarker);

                        if(mode==SteamDeckDeployMode.FullInstall) {
                            string stagingCheck=RunChecked(ssh,
                                "if [ -L "+ShellQuote(ownerMarker)+" ] || ( [ -e "+ShellQuote(ownerMarker)+" ] && ! ("+validOwnerCheck+") ); then echo UNOWNED; " +
                                "elif [ -d "+ShellQuote(incomingClient)+" ]; then " +
                                "  if "+validOwnerCheck+"; then echo OWNED; " +
                                "  elif [ -z \"$(ls -A "+ShellQuote(incomingClient)+")\" ]; then echo EMPTY; " +
                                "  else echo UNOWNED; fi; " +
                                "else echo ABSENT; fi",20).Trim();
                            if(stagingCheck=="UNOWNED")
                                throw new InvalidOperationException("An unrelated non-empty .incoming-client folder exists on your Steam Deck. Move or remove ~/Games/SoloStone/.incoming-client and retry.");
                            RunChecked(ssh,
                                "mkdir -p "+ShellQuote(incomingClient)+" && printf 'solostone-deck-staging\\n' > "+ShellQuote(ownerMarker),20);
                            Report("Checking previously uploaded files on Steam Deck…");
                            string existingOut=RunChecked(ssh,"find "+ShellQuote(incomingClient)+" -type f -printf '%P\\t%s\\n'",60);
                            var remoteSizes=ParseRemoteFileSizes(existingOut);
                            var remoteHashes=new Dictionary<string,string>(StringComparer.Ordinal);
                            if(remoteSizes.Count>0) {
                                string hashOut=RunChecked(ssh,"find "+ShellQuote(incomingClient)+" -type f -exec sha256sum -- {} +",300);
                                remoteHashes=ParseRemoteFileHashes(hashOut,incomingClient);
                            }
                            var diff=DiffFilesByHash(clientFiles,remoteSizes,remoteHashes,Hashes.FileHash);
                            clientToUpload=diff.ToUpload;
                            staleRemote=diff.Stale;
                            verifiedStagingBytes=diff.VerifiedBytes;
                            totalBytes+=clientToUpload.Sum(x=>x.Length);
                        }

                        // Peak space during FullInstall: incoming bundle + incoming client + final client copy + saves + 1 GiB headroom.
                        long required=mode==SteamDeckDeployMode.FullInstall
                            ? bundleBytes+totalClientBytes+Math.Max(0,totalClientBytes-verifiedStagingBytes)+savesBytes+SteamDeckPackage.DeckMinExtraBytes
                            : bundleBytes+savesBytes+SteamDeckPackage.DeckMinExtraBytes;
                        if(remote.FreeBytes>0 && remote.FreeBytes<required)
                            throw new InvalidOperationException("Not enough free space on Steam Deck: about "+ClientUpgrade.Gb(required)+" needed (internal staging + final copy), "+ClientUpgrade.Gb(remote.FreeBytes)+" available.");

                        // Remove unexpected stale files from our verified staging directory only.
                        if(staleRemote.Length>0) {
                            RunChecked(ssh,validOwnerCheck,15);
                            foreach(string staleRel in staleRemote) {
                                SteamDeckPackage.ValidateRelativePath(staleRel);
                                RunChecked(ssh,"rm -f -- "+ShellQuote(incomingClient+"/"+staleRel),20);
                            }
                        }

                        long doneBytes=0;
                        var createdRemoteDirs=new HashSet<string>(StringComparer.Ordinal);
                        string TransferLabel(long done, long total, string phase)
                            => total>0 ? "Transferred "+ClientUpgrade.Gb(done)+" / "+ClientUpgrade.Gb(total)+" — "+phase : phase;

                        // Hold sleep/idle inhibit and disconnect SFTP promptly if cancelled during a stalled upload.
                        using(var sftpCancelReg=cancel.Register(()=>{ try { if(sftp.IsConnected) sftp.Disconnect(); } catch { } }))
                        using(var inhibit=TryStartSleepInhibit(ssh)) {
                            foreach(var item in bundleList) {
                                cancel.ThrowIfCancellationRequested();
                                SteamDeckPackage.ValidateRelativePath(item.Relative);
                                string remotePath=incomingBundle+"/"+item.Relative;
                                UploadFile(sftp,createdRemoteDirs,item.FullPath,remotePath,ref doneBytes,totalBytes,
                                    (m,d,t)=>Report(TransferLabel(d,t,"mod & launcher files"),d,t),"mod & launcher files",cancel);
                            }
                            string remoteBinHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingBundle+"/solostone")+" | cut -d' ' -f1",30).Trim();
                            if(!Safety.Same(remoteBinHash,bundle.SolostoneSha256))
                                throw new InvalidOperationException("Uploaded Steam Deck launcher failed hash verification.");
                            string remotePayloadHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingBundle+"/payload.json")+" | cut -d' ' -f1",30).Trim();
                            if(!Safety.Same(remotePayloadHash,Hashes.FileHash(bundle.PayloadJsonPath)))
                                throw new InvalidOperationException("Uploaded payload.json failed hash verification.");
                            if(bundle.ReleaseJsonPath!=null) {
                                string remoteRelHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingBundle+"/release.json")+" | cut -d' ' -f1",30).Trim();
                                if(!Safety.Same(remoteRelHash,Hashes.FileHash(bundle.ReleaseJsonPath)))
                                    throw new InvalidOperationException("Uploaded release.json failed hash verification.");
                            }

                            if(mode==SteamDeckDeployMode.FullInstall) {
                                int index=0;
                                foreach(var file in clientToUpload) {
                                    cancel.ThrowIfCancellationRequested();
                                    index++;
                                    SteamDeckPackage.ValidateRelativePath(file.Relative);
                                    string remotePath=incomingClient+"/"+file.Relative;
                                    string phase="game file "+index+" of "+clientToUpload.Length;
                                    if(SteamDeckPackage.IsIdentityFile(file.Relative)) {
                                        byte[] unpatched=SteamDeckPackage.RestoreOriginalIdentity(file.Relative,File.ReadAllBytes(file.FullPath));
                                        UploadBytes(sftp,createdRemoteDirs,unpatched,remotePath,ref doneBytes,totalBytes,
                                            (m,d,t)=>Report(TransferLabel(d,t,phase),d,t),phase,cancel);
                                    } else {
                                        UploadFile(sftp,createdRemoteDirs,file.FullPath,remotePath,ref doneBytes,totalBytes,
                                            (m,d,t)=>Report(TransferLabel(d,t,phase),d,t),phase,cancel);
                                    }
                                }
                                string localExeHash=Hashes.FileHash(Path.Combine(sourceClient,"Hearthstone.exe"));
                                string remoteExeHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingClient+"/Hearthstone.exe")+" | cut -d' ' -f1",60).Trim();
                                if(!Safety.Same(remoteExeHash,localExeHash))
                                    throw new InvalidOperationException("Uploaded Hearthstone.exe failed hash verification. Click Resume / Try again to re-upload the mismatched file.");
                            }

                            if(tempSaves!=null) {
                                cancel.ThrowIfCancellationRequested();
                                UploadFile(sftp,createdRemoteDirs,tempSaves,incomingSaves,ref doneBytes,totalBytes,
                                    (m,d,t)=>Report(TransferLabel(d,t,"saves backup"),d,t),"saves backup",cancel);
                                string remoteSavesHash=RunChecked(ssh,"sha256sum "+ShellQuote(incomingSaves)+" | cut -d' ' -f1",30).Trim();
                                if(!Safety.Same(remoteSavesHash,Hashes.FileHash(tempSaves)))
                                    throw new InvalidOperationException("Uploaded saves archive failed hash verification.");
                            }
                        }

                        // Last chance to honour cancellation before entering the non-cancellable commit phase.
                        cancel.ThrowIfCancellationRequested();
                        bool acceptedWarning=false;
                        if(mode==SteamDeckDeployMode.FullInstall) {
                            Report("Checking Hearthstone client compatibility on Steam Deck…",doneBytes,totalBytes);
                            string checkJson=RunChecked(ssh,"chmod 755 "+ShellQuote(incomingBundle+"/solostone")+" && "+ShellQuote(incomingBundle+"/solostone")+" check-client --source "+ShellQuote(incomingClient)+" --json",60);
                            var remoteVerdict=Verdict.FromJson(checkJson);
                            if(remoteVerdict.Kind==VerdictKind.Block)
                                throw new InvalidOperationException(remoteVerdict.Message);
                            if(remoteVerdict.Kind==VerdictKind.Warning) {
                                if(preAcceptedWarning) acceptedWarning=true;
                                else ResolveClientVerdict(remoteVerdict,confirmClientWarning,out acceptedWarning);
                            }
                        }
                        cancel.ThrowIfCancellationRequested();
                        string savesArg=incomingSaves!=null?" --saves "+ShellQuote(incomingSaves):"";
                        string acceptArg=acceptedWarning?" --accept-warning":"";
                        string installCmd;
                        onCommitStart?.Invoke();
                        if(mode==SteamDeckDeployMode.UpdateOnly) {
                            Report("Finishing installation on Steam Deck (do not unplug)…",doneBytes,totalBytes);
                            installCmd=ShellQuote(launcherDir+"/solostone")+" update --from "+ShellQuote(incomingBundle)+savesArg;
                        } else {
                            Report("Finishing installation on Steam Deck (do not unplug)…",doneBytes,totalBytes);
                            installCmd="cp -r "+ShellQuote(incomingBundle+"/." )+" "+ShellQuote(launcherDir)
                                +" && chmod 755 "+ShellQuote(launcherDir+"/solostone")
                                +" && "+ShellQuote(launcherDir+"/solostone")+" setup --steam-deck --source "+ShellQuote(incomingClient)+acceptArg+savesArg;
                        }
                        bool shortcutAdded=true;
                        bool savesImported=false;
                        // Commit phase is non-cancellable so an in-place update/setup cannot be terminated mid-commit.
                        StreamCommand(ssh,installCmd,line=>{
                            if(line.IndexOf("SOLOSTONE_SHORTCUT_MISSING",StringComparison.Ordinal)>=0) shortcutAdded=false;
                            if(line.IndexOf("SOLOSTONE_SAVES_REPLACED",StringComparison.Ordinal)>=0) savesImported=true;
                            Report("Installing on Steam Deck: "+line,doneBytes,totalBytes);
                        },CancellationToken.None);
                        if(mode==SteamDeckDeployMode.FullInstall && incomingClient!=null)
                            RunChecked(ssh,"if "+validOwnerCheck+"; then rm -rf "+ShellQuote(incomingClient)+" && rm -f "+ShellQuote(ownerMarker)+"; fi",60);
                        string doneMsg=!shortcutAdded
                            ? "Installed — Steam shortcut still needed. See manual shortcut steps."
                            : (mode==SteamDeckDeployMode.UpdateOnly
                                ? (savesImported?"Steam Deck updated (Deck saves replaced; previous saves backed up).":"Steam Deck updated (client and saves kept).")
                                : "Steam Deck is ready! Open SoloStone in Gaming Mode and set Controller Layout to \"Mouse Only\".");
                        Report(doneMsg,totalBytes,totalBytes);
                        return new SteamDeckDeployResult {
                            AppliedMode=mode,
                            ShortcutAdded=shortcutAdded,
                            SavesImported=savesImported,
                            LauncherPath=launcherDir+"/solostone",
                            Message=doneMsg,
                        };
                    } finally {
                        if(incomingBundle!=null) { try { RunChecked(ssh,"rm -rf "+ShellQuote(incomingBundle),20); } catch { } }
                        if(incomingSaves!=null) { try { RunChecked(ssh,"rm -f "+ShellQuote(incomingSaves),20); } catch { } }
                        remoteLock?.Dispose();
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
                string artPrefix=SteamDeckPackage.NormalizeFolderPath(bundle.SteamArtDir)+Path.DirectorySeparatorChar;
                foreach(string file in Safety.Tree(bundle.SteamArtDir)) {
                    string rel="steam-art/"+SteamDeckPackage.NormalizeRelativePath(file.Substring(artPrefix.Length));
                    list.Add((rel,file,new FileInfo(file).Length));
                }
            }
            if(bundle.FontsDir!=null && Directory.Exists(bundle.FontsDir)) {
                string fontsPrefix=SteamDeckPackage.NormalizeFolderPath(bundle.FontsDir)+Path.DirectorySeparatorChar;
                foreach(string file in Safety.Tree(bundle.FontsDir)) {
                    string rel="fonts/"+SteamDeckPackage.NormalizeRelativePath(file.Substring(fontsPrefix.Length));
                    list.Add((rel,file,new FileInfo(file).Length));
                }
            }
            if(bundle.ReleaseJsonPath!=null) list.Add(("release.json", bundle.ReleaseJsonPath, new FileInfo(bundle.ReleaseJsonPath).Length));
            string legalBase=bundle.LegalFolder??bundle.AppFolder;
            foreach(string legal in new[]{"NOTICE.txt","NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt"}) {
                string src=Safety.Child(legalBase,legal);
                if(File.Exists(src)) { Safety.NoLinks(src); list.Add((legal,src,new FileInfo(src).Length)); }
            }
            string licDir=Path.Combine(legalBase,"LICENSES");
            if(Directory.Exists(licDir)) {
                string licPrefix=SteamDeckPackage.NormalizeFolderPath(licDir)+Path.DirectorySeparatorChar;
                foreach(string file in Safety.Tree(licDir)) {
                    string rel="LICENSES/"+SteamDeckPackage.NormalizeRelativePath(file.Substring(licPrefix.Length));
                    list.Add((rel,file,new FileInfo(file).Length));
                }
            }
            string payloadPrefix=SteamDeckPackage.NormalizeFolderPath(bundle.PayloadDir)+Path.DirectorySeparatorChar;
            foreach(string file in Safety.Tree(bundle.PayloadDir)) {
                string rel="payload/"+SteamDeckPackage.NormalizeRelativePath(file.Substring(payloadPrefix.Length));
                list.Add((rel,file,new FileInfo(file).Length));
            }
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
            using(var reg=cancel.Register(()=>{ try { cmd.CancelAsync(); } catch { } }))
            using(var reader=new StreamReader(cmd.OutputStream)) {
                var readTask=reader.ReadLineAsync();
                while(!async.IsCompleted || readTask!=null) {
                    if(cancel.IsCancellationRequested) {
                        try { cmd.CancelAsync(); } catch { }
                        cancel.ThrowIfCancellationRequested();
                    }
                    if(readTask!=null && readTask.Wait(150)) {
                        string line=readTask.Result;
                        if(line==null) {
                            readTask=null;
                        } else {
                            if(!string.IsNullOrWhiteSpace(line)) onLine(line);
                            readTask=reader.ReadLineAsync();
                        }
                    } else if(readTask==null && async.IsCompleted) {
                        break;
                    }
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
            if(sftp.Exists(remoteDir)) {
                if(sftp.GetAttributes(remoteDir).IsSymbolicLink)
                    throw new InvalidOperationException("Linked remote directory is not allowed: "+remoteDir);
            } else {
                sftp.CreateDirectory(remoteDir);
            }
            created.Add(remoteDir);
        }

        static void UploadBytes(SftpClient sftp, HashSet<string> createdRemoteDirs, byte[] data, string remotePath, ref long doneBytes, long totalBytes, Action<string,long,long> report, string label, CancellationToken cancel) {
            int slash=remotePath.LastIndexOf('/');
            if(slash>0) EnsureRemoteDirectory(sftp,remotePath.Substring(0,slash),createdRemoteDirs);
            string tmpPath=remotePath+"."+Guid.NewGuid().ToString("N")+".solostone-tmp";
            using(var output=sftp.Open(tmpPath,FileMode.CreateNew,FileAccess.Write)) {
                cancel.ThrowIfCancellationRequested();
                output.Write(data,0,data.Length);
                doneBytes+=data.Length;
            }
            if(sftp.Exists(remotePath)) {
                if(sftp.GetAttributes(remotePath).IsSymbolicLink)
                    throw new InvalidOperationException("Linked remote file is not allowed: "+remotePath);
                sftp.DeleteFile(remotePath);
            }
            sftp.RenameFile(tmpPath,remotePath);
            report(label,doneBytes,totalBytes);
        }

        static void UploadFile(SftpClient sftp, HashSet<string> createdRemoteDirs, string localPath, string remotePath, ref long doneBytes, long totalBytes, Action<string,long,long> report, string label, CancellationToken cancel) {
            int slash=remotePath.LastIndexOf('/');
            if(slash>0) EnsureRemoteDirectory(sftp,remotePath.Substring(0,slash),createdRemoteDirs);
            string tmpPath=remotePath+"."+Guid.NewGuid().ToString("N")+".solostone-tmp";
            var buffer=new byte[256*1024];
            long lastReport=doneBytes;
            using(var input=new FileStream(localPath,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=sftp.Open(tmpPath,FileMode.CreateNew,FileAccess.Write)) {
                int read;
                while((read=input.Read(buffer,0,buffer.Length))>0) {
                    cancel.ThrowIfCancellationRequested();
                    output.Write(buffer,0,read);
                    doneBytes+=read;
                    if(doneBytes-lastReport>=2*1024*1024) { lastReport=doneBytes; report(label,doneBytes,totalBytes); }
                }
            }
            if(sftp.Exists(remotePath)) {
                if(sftp.GetAttributes(remotePath).IsSymbolicLink)
                    throw new InvalidOperationException("Linked remote file is not allowed: "+remotePath);
                sftp.DeleteFile(remotePath);
            }
            sftp.RenameFile(tmpPath,remotePath);
            report(label,doneBytes,totalBytes);
        }

        static IDisposable AcquireRemoteLock(SshClient ssh, string lockFile) {
            // flock holds an OS file lock tied to this SSH channel's lifetime — SSH.NET sends stdin EOF on exec,
            // so write a lightweight heartbeat newline every 5s; if Wi-Fi drops, SIGPIPE/write failure exits and releases the lock.
            string script="if command -v flock >/dev/null 2>&1; then " +
                "exec 9>"+ShellQuote(lockFile)+"; " +
                "flock -n 9 || { echo BUSY; exit 42; }; " +
                "echo LOCKED; " +
                "while sleep 5; do printf '\\n' || exit 0; done; " +
                "else echo NOFLOCK; fi";
            var cmd=ssh.CreateCommand(script);
            cmd.CommandTimeout=TimeSpan.FromHours(4);
            cmd.BeginExecute();
            var reader=new StreamReader(cmd.OutputStream);
            var lineTask=reader.ReadLineAsync();
            if(!lineTask.Wait(15000)) {
                try { cmd.CancelAsync(); } catch { }
                try { reader.Dispose(); } catch { }
                try { cmd.Dispose(); } catch { }
                throw new InvalidOperationException("Timed out acquiring remote deploy lock on Steam Deck.");
            }
            string status=(lineTask.Result??"").Trim();
            if(status=="BUSY") {
                try { reader.Dispose(); } catch { }
                try { cmd.Dispose(); } catch { }
                throw new InvalidOperationException("Another SoloStone transfer is already running on this Steam Deck. Wait for it to finish, then retry.");
            }
            if(status=="LOCKED") return new CommandDisposer(cmd,reader);
            try { cmd.CancelAsync(); } catch { }
            try { reader.Dispose(); } catch { }
            try { cmd.Dispose(); } catch { }
            // Fallback for environments without flock: atomic mkdir lock released on dispose.
            string fallbackDir=lockFile+".dir";
            var mk=ssh.CreateCommand("mkdir "+ShellQuote(fallbackDir));
            mk.CommandTimeout=TimeSpan.FromSeconds(15);
            mk.Execute();
            if(mk.ExitStatus!=0)
                throw new InvalidOperationException("Another SoloStone transfer is already running on this Steam Deck. Wait for it to finish, then retry.");
            return new DirLockDisposer(ssh,fallbackDir);
        }

        sealed class DirLockDisposer : IDisposable {
            readonly SshClient ssh;
            readonly string dir;
            internal DirLockDisposer(SshClient ssh, string dir) { this.ssh=ssh; this.dir=dir; }
            public void Dispose() {
                try {
                    if(ssh.IsConnected) {
                        var cmd=ssh.CreateCommand("rmdir "+ShellQuote(dir));
                        cmd.CommandTimeout=TimeSpan.FromSeconds(10);
                        cmd.Execute();
                    }
                } catch { }
            }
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
            readonly IDisposable extra;
            internal CommandDisposer(SshCommand cmd, IDisposable extra=null) { this.cmd=cmd; this.extra=extra; }
            public void Dispose() {
                try { cmd.CancelAsync(); } catch { }
                try { extra?.Dispose(); } catch { }
                try { cmd.Dispose(); } catch { }
            }
        }
    }
}
