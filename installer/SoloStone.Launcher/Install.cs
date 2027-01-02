using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;

namespace SoloStone
{
    [DataContract] public sealed class KeptClientRecord
    {
        public const int CurrentSchema=1;
        [DataMember(Name="schema")] public int Schema;
        [DataMember(Name="installId")] public string InstallId;
        [DataMember(Name="clientPath")] public string ClientPath;
        [DataMember(Name="source",EmitDefaultValue=false)] public string Source;
        [DataMember(Name="clientVersion")] public string ClientVersion;
        [DataMember(Name="files")] public Dictionary<string,string> Files;
        [DataMember(Name="identityFiles",EmitDefaultValue=false)] public Dictionary<string,string> IdentityFiles;
    }
    public sealed class KeptClientInspection
    {
        public KeptClientRecord Record;
        public ClientFacts Facts;
        public Verdict Verdict;
        public Dictionary<string,string> IdentityHashes;
        public string[] AllFiles;
        public string Problem;
        public bool Valid => Problem==null && Record!=null && Facts!=null;
    }
    // Marks and verifies a SoloStone client copy intentionally kept across uninstall so a clean setup can reuse it
    // without re-copying ~12 GB. Never weakens location safety: registered game folders and overlaps are still refused.
    public static class KeptClient
    {
        public const string Marker=".solostone-kept.json";
        public const int MaxRecordedFiles=4096;
        public static string MarkerPath(string folder) => Path.Combine(folder,Marker);
        public static bool HasMarker(string folder) {
            if(string.IsNullOrWhiteSpace(folder)) return false;
            try {
                if(!Directory.Exists(folder)) return false;
                Safety.NoLinks(folder);
                string path=MarkerPath(folder);
                Safety.NoLinks(path);
                return File.Exists(path);
            } catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return false; }
        }
        // Writes a file through a unique CreateNew temp path so an existing hard-linked scratch file can never be truncated.
        internal static void WriteUnique(string path,byte[] bytes) {
            Safety.NoLinks(path);
            if(File.Exists(path)) ConfigRepair.RequireSingleLink(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            Safety.NoLinks(temp);
            bool created=false;
            try {
                Atomic.Transient(()=>{
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        created=true;
                        stream.Write(bytes,0,bytes.Length);
                        stream.Flush(Atomic.FlushToDisk);
                    }
                });
                Atomic.Publish(temp,path);
                created=false;
            } finally {
                if(created) { try { Atomic.DeleteWritable(temp); } catch { } }
            }
        }
        public static bool ValidRecordedFiles(IDictionary<string,string> files) {
            if(files==null || files.Count==0 || files.Count>MaxRecordedFiles || !files.ContainsKey("Hearthstone.exe")) return false;
            foreach(var row in files) {
                string key=row.Key, val=row.Value;
                if(string.IsNullOrEmpty(key) || key.Length>260 || key.Contains(":") || key.Contains("\\") || key.StartsWith("/")
                    || key.Split('/').Any(p=>p.Length==0 || p=="." || p=="..")) return false;
                if(val==null || val.Length!=64 || !val.All(Uri.IsHexDigit)) return false;
            }
            return true;
        }
        public static void Save(string folder,KeptClientRecord record) {
            Safety.NoLinks(folder);
            WriteUnique(MarkerPath(folder),JsonBytes.ToBytes(record));
        }
        public static KeptClientRecord Read(string folder) {
            folder=Safety.Canonical(folder);
            Safety.NoLinks(folder);
            string path=MarkerPath(folder); Safety.NoLinks(path);
            if(!File.Exists(path)) throw new InvalidOperationException("No kept SoloStone copy record exists in "+folder+".");
            if(new FileInfo(path).Length>PlainJson.MaxBytes) throw new InvalidOperationException("Kept SoloStone copy metadata is too large.");
            var record=Json.Read<KeptClientRecord>(path);
            Guid id;
            if(record==null || record.Schema!=KeptClientRecord.CurrentSchema
                || !Guid.TryParseExact(record.InstallId,"N",out id)
                || string.IsNullOrEmpty(record.ClientPath) || !Safety.Same(Safety.Canonical(record.ClientPath),folder)
                || !ValidRecordedFiles(record.Files))
                throw new InvalidOperationException("Kept SoloStone copy metadata is invalid or does not belong to this folder.");
            if(record.IdentityFiles==null || record.IdentityFiles.Count!=ClientIdentity.Paths.Length
                || ClientIdentity.Paths.Any(p=>!record.IdentityFiles.TryGetValue(p,out string h) || h==null || h.Length!=64 || !h.All(Uri.IsHexDigit)))
                throw new InvalidOperationException("Kept SoloStone copy settings metadata is missing or invalid.");
            return record;
        }
        // allowActiveInstallId: when recovering an interrupted reuse, permits the pending record's own .solostone-client marker.
        public static KeptClientInspection Inspect(string folder,Func<ClientFacts,Verdict> check=null,string allowActiveInstallId=null) {
            folder=Safety.Canonical(folder);
            string[] allFiles=Safety.Tree(folder).ToArray();
            var record=Read(folder);
            string activeMarker=Path.Combine(folder,InstallRecord.Marker);
            Safety.NoLinks(activeMarker);
            if(File.Exists(activeMarker)) {
                string activeId=new FileInfo(activeMarker).Length<=64 ? File.ReadAllText(activeMarker).Trim() : null;
                bool interruptedKeepUninstall=activeId==record.InstallId;
                bool ownPendingReuse=allowActiveInstallId!=null && activeId==allowActiveInstallId;
                if(!interruptedKeepUninstall && !ownPendingReuse)
                    throw new InvalidOperationException("This folder carries an active SoloStone ownership marker from another installation and cannot be reused.");
            }
            Hashes.Verify(folder,record.Files);
            ClientIdentity.Verify(folder,record.IdentityFiles);
            var identityHashes=new Dictionary<string,string>(record.IdentityFiles,StringComparer.Ordinal);
            var facts=ClientFacts.Read(folder);
            if(facts.Missing.Count!=0)
                throw new InvalidOperationException("The kept Hearthstone copy is missing required game files ("+string.Join(", ",facts.Missing)+").");
            Verdict verdict=check?.Invoke(facts);
            return new KeptClientInspection { Record=record, Facts=facts, Verdict=verdict, IdentityHashes=identityHashes, AllFiles=allFiles };
        }
        public static KeptClientInspection TryInspect(string folder,Func<ClientFacts,Verdict> check=null,string allowActiveInstallId=null) {
            try { return Inspect(folder,check,allowActiveInstallId); }
            catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException) {
                return new KeptClientInspection { Problem=e.Message };
            }
        }
    }
    public sealed class TargetFacts
    {
        public string Target, Root, Source, SaveRoot, LinkProblem, KeptCopyProblem, KeptCopyVersion;
        public KeptClientInspection KeptInspection;
        public IEnumerable<string> Registered=new string[0];
        public Func<string,string> Resolve=PhysicalPaths.Resolve;
        public bool TargetIsFile, TargetHasContent, KeptCopyFound, StageExists, StageOwned;
        public long FreeBytes, RequiredBytes; public int LongestRelative;
    }
    public static class TargetCheck
    {
        public const long Headroom=512L*1024*1024;
        public const int MaxPath=259;
        // Pure: wizard step 3 shows this sentence live. Null means the folder is usable.
        public static string Problem(TargetFacts f) {
            string spelled=Safety.ClientPathProblem(f.Target,f.Root,f.Source,f.SaveRoot);
            if(spelled!=null) return spelled;
            if(f.LinkProblem!=null) return f.LinkProblem;
            string target=Safety.Canonical(f.Target);
            try {
                // Resolved paths look like \\?\Volume{...}\x, which the spelling rules rightly refuse, so these compare by containment only.
                string physical=Safety.OverlapProblem(f.Resolve(target),f.Resolve(Safety.Canonical(f.Root)),string.IsNullOrEmpty(f.Source)?null:f.Resolve(Safety.Canonical(f.Source)),string.IsNullOrEmpty(f.SaveRoot)?null:f.Resolve(Safety.Canonical(f.SaveRoot)));
                if(physical!=null) return physical;
                Safety.DestinationLocations(target,f.Registered,f.Resolve);
            } catch(InvalidOperationException e) { return e.Message; }
            if(f.TargetIsFile) return "That path is a file. Choose a folder.";
            if(f.TargetHasContent) {
                if(!f.KeptCopyFound) return "That folder already contains files. Choose an empty folder or a new one.";
                if(f.KeptCopyProblem!=null) return f.KeptCopyProblem;
            }
            if(f.StageExists && !f.StageOwned) return "A folder named "+Path.GetFileName(InstallRecord.StageOf(target))+" already sits next to that location and SoloStone does not own it. Move it away or choose another folder.";
            if(!f.KeptCopyFound && f.LongestRelative>0 && target.Length+".solostone-staging".Length+1+f.LongestRelative>MaxPath) return "That folder's path is too long for the game's deepest file. Choose a shorter path.";
            if(f.FreeBytes<f.RequiredBytes) return "Not enough available space: "+Gb(f.RequiredBytes)+" needed, "+Gb(Math.Max(0,f.FreeBytes))+" available on that drive.";
            return null;
        }
        static string Gb(long bytes) => (bytes/(1024.0*1024*1024)).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" GB";
        public static TargetFacts Gather(string target,string root,string source,IEnumerable<string> registered,string saveRoot,string ownerId=null) {
            var f=new TargetFacts { Target=target, Root=root, Source=source, SaveRoot=saveRoot, Registered=registered };
            bool sourceIsKept=false, targetIsKept=false;
            try {
                if(!string.IsNullOrWhiteSpace(source)) sourceIsKept=KeptClient.HasMarker(Safety.Canonical(source));
                if(!string.IsNullOrWhiteSpace(target)) targetIsKept=KeptClient.HasMarker(Safety.Canonical(target));
            } catch(InvalidOperationException) { } catch(IOException) { } catch(UnauthorizedAccessException) { }
            if(sourceIsKept && targetIsKept) { f.Source=null; source=null; }
            if(Safety.ClientPathProblem(target,root,source,saveRoot)!=null) return f;
            string full=Safety.Canonical(target);
            if(!string.IsNullOrEmpty(source)) source=Safety.Canonical(source);
            try {
                Safety.NoLinks(full);
                f.TargetIsFile=File.Exists(full);
                f.TargetHasContent=Directory.Exists(full) && Directory.GetFileSystemEntries(full).Length!=0;
                if(f.TargetHasContent && KeptClient.HasMarker(full)) {
                    f.KeptCopyFound=true;
                    var inspected=KeptClient.TryInspect(full);
                    f.KeptInspection=inspected;
                    if(!inspected.Valid) {
                        f.KeptCopyProblem="The kept Hearthstone copy in this folder could not be verified ("+inspected.Problem+") Delete it or choose a different empty folder to copy fresh.";
                    } else {
                        f.KeptCopyVersion=Texts.Version(inspected.Facts.Version,inspected.Facts.Build);
                        f.RequiredBytes=Headroom;
                    }
                } else if(sourceIsKept) {
                    f.LinkProblem="The folder selected in step 2 is a kept SoloStone copy, so it can only be reused in place. Choose that kept folder here, or go back and choose an unpatched Hearthstone folder to make a new copy.";
                }
                string stage=InstallRecord.StageOf(full);
                Safety.NoLinks(stage);
                f.StageExists=File.Exists(stage) || Directory.Exists(stage);
                f.StageOwned=ownerId!=null && Directory.Exists(stage) && InstallRecord.OwnsCopy(stage,ownerId);
                if(!f.KeptCopyFound && !string.IsNullOrEmpty(source) && Directory.Exists(source)) {
                    var files=Installer.SourceFiles(source);
                    f.RequiredBytes=files.Sum(p=>new FileInfo(p).Length)+Headroom;
                    f.LongestRelative=files.Select(p=>p.Length-source.Length-1).DefaultIfEmpty(0).Max();
                }
                f.FreeBytes=FsOps.DriveFor(full).AvailableFreeSpace;
            }
            catch(InvalidOperationException e) { f.LinkProblem=e.Message; }
            catch(IOException) { f.LinkProblem="That folder could not be read. Choose another folder."; }
            catch(UnauthorizedAccessException) { f.LinkProblem="Windows denied access to that folder. Choose a folder your account owns."; }
            catch(ArgumentException) { f.LinkProblem="That drive could not be read. Choose a local drive folder."; }
            return f;
        }
        public static string SuggestedFolder(string target,string ownerId=null) {
            if(string.IsNullOrWhiteSpace(target)) return target;
            string full=Safety.Canonical(target);
            Safety.NoLinks(full);
            if(!Directory.Exists(full) || string.Equals(Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)),"SoloStone",StringComparison.OrdinalIgnoreCase)) return target;
            if(ownerId!=null && InstallRecord.OwnsCopy(full,ownerId)) return target;
            if(KeptClient.HasMarker(full)) return target;
            return Directory.GetFileSystemEntries(full).Length==0 ? target : Path.Combine(target,"SoloStone");
        }
        public static string Run(string target,string root,string source,IEnumerable<string> registered,string saveRoot,string ownerId=null)
            => Problem(Gather(target,root,source,registered,saveRoot,ownerId));
    }
    public enum SetupStep { CheckClient, CheckTarget, CopyClient, VerifyCopy, InstallMods, Finish }
    public sealed class SetupProgress
    {
        public SetupStep Step; public string Message; public long Done, Total;
    }
    public sealed class SetupOptions
    {
        public string Source, Root, ClientPath, Bundle, SaveRoot, Sandbox;
        public IEnumerable<string> Registered=new string[0];
        public Func<ClientFacts,Verdict> Check;
        public bool AcceptedWarning;
        public Action<SetupProgress> Progress=_=>{};
        public CancellationToken Cancel;
    }
    // A live update holds the lease. Setup shows its own sentence for this exit code.
    public sealed class SetupBusyException : InvalidOperationException { public SetupBusyException(string message) : base(message) { } }
    public sealed class SetupOccupiedException : InvalidOperationException { public SetupOccupiedException(string message) : base(message) { } }
    public static class Installer
    {
        public static string DefaultClient(string root) => Path.Combine(root,"client");

        internal static void PreparePreviewFolders(InstallRecord record) {
            // BepInEx creates this directory even when no patchers are installed.
            // Prepare it before each start so the sandbox only needs read access to code.
            Directory.CreateDirectory(Safety.Child(record.Client,"BepInEx/patchers"));
            if (record.Sandbox == SandboxIdentity.Mods)
                Directory.CreateDirectory(Safety.Child(record.Client,"BepInEx/plugins/Custom"));
        }
        public static void Preflight(string root,string app,IEnumerable<string> registered,bool uninstall) {
            root=Safety.Canonical(root); app=Safety.Canonical(app);
            Safety.Destination(root,registered); Safety.NoLinks(app);
            if(!Safety.Same(app,Path.Combine(root,"app")))
                throw new InvalidOperationException("The actual app destination must be the SoloStone app folder.");
            // Check every descendant before Inno extracts or deletes even its first file.
            string[] files=Directory.Exists(app) ? Safety.Tree(app).ToArray() : new string[0];
            if(!uninstall) {
                Safety.NoLinks(Path.Combine(root,"install.json"));
                Safety.NoLinks(Path.Combine(root,"install.pending.json"));
                Safety.NoLinks(Path.Combine(root,"install.pending.json.tmp"));
                if(!File.Exists(Path.Combine(root,"install.json")) && !File.Exists(Path.Combine(root,"install.pending.json")) && !File.Exists(Path.Combine(root,"install.pending.json.tmp")) && Directory.Exists(app) && files.Length!=0) {
                    try { AppOnlyOwned(root,app); return; }
                    catch(InvalidOperationException e) { throw new SetupOccupiedException("The app destination already contains files or a previous installation. Existing content will not be overwritten. " + e.Message); }
                }
                if(files.Length!=0 || (Directory.Exists(app) && Directory.GetFileSystemEntries(app).Length!=0)
                    || File.Exists(app) || File.Exists(Path.Combine(root,"install.json")) || File.Exists(Path.Combine(root,"install.pending.json")) || File.Exists(Path.Combine(root,"install.pending.json.tmp")))
                    throw new SetupOccupiedException("The app destination already contains files or a previous installation. Existing content will not be overwritten. " + RecoveryStep(root));
                return;
            }
            if(!File.Exists(Path.Combine(root,"install.json"))) { AppOnlyOwned(root,app); return; }
            var record=InstallRecord.Load(root); Safety.Destinations(record,registered);
            string marker=Path.Combine(app,".solostone-app"); Safety.NoLinks(marker);
            if(!File.Exists(marker) || new FileInfo(marker).Length>64 || File.ReadAllText(marker).Trim()!=record.InstallId)
                throw new InvalidOperationException("App ownership could not be verified. Uninstall stopped; existing content was preserved. " + RecoveryStep(root));
        }
        // Returns true only when root holds a complete, owned installation strictly older than newVersion
        // and safe to upgrade in place via UpdateEngine without overwriting files from Inno Setup.
        public static bool CanUpgradeInPlace(string root,string app,string newVersion,IEnumerable<string> registered) {
            if(!SemVer.Valid(newVersion)) return false;
            root=Safety.Canonical(root); app=Safety.Canonical(app);
            Safety.Destination(root,registered); Safety.NoLinks(app);
            if(!Safety.Same(app,Path.Combine(root,"app"))) return false;
            if(Directory.Exists(app)) Safety.Tree(app).ToArray();
            string installPath=Path.Combine(root,"install.json");
            string pendingPath=Path.Combine(root,"install.pending.json");
            string pendingTmpPath=Path.Combine(root,"install.pending.json.tmp");
            Safety.NoLinks(installPath); Safety.NoLinks(pendingPath); Safety.NoLinks(pendingTmpPath);
            if(!File.Exists(installPath) || File.Exists(pendingPath) || File.Exists(pendingTmpPath)) return false;
            InstallRecord record;
            try { record=InstallRecord.Load(root); }
            catch(InvalidOperationException) { return false; }
            Safety.Destinations(record,registered);
            string marker=Path.Combine(app,".solostone-app"); Safety.NoLinks(marker);
            if(!File.Exists(marker) || new FileInfo(marker).Length>64 || File.ReadAllText(marker).Trim()!=record.InstallId)
                return false;
            if(!SemVer.Valid(record.ReleaseVersion) || !SemVer.Newer(newVersion,record.ReleaseVersion))
                return false;
            string journalPath=Path.Combine(root,"updates","journal.json");
            Safety.NoLinks(journalPath);
            if(File.Exists(journalPath)) {
                var journal=Atomic.TryRead<SwapJournal>(journalPath);
                if(journal==null || journal.Phase!=SwapJournal.Swapped) return false;
            }
            return true;
        }
        // No install record: the player closed the wizard, or removed a partial copy. The app is still ours if it holds a verified bundle.
        static void AppOnlyOwned(string root,string app) {
            string incomplete="Installation is incomplete. " + RecoveryStep(root);
            if(!Directory.Exists(app) || !File.Exists(Path.Combine(app,"SoloStone.exe")) || !File.Exists(Path.Combine(app,"payload.json"))) throw new InvalidOperationException(incomplete);
            Payload payload;
            try { payload=Json.Read<Payload>(Path.Combine(app,"payload.json")); payload.Verify(Path.Combine(app,"payload")); }
            catch(InvalidOperationException) { throw new InvalidOperationException(incomplete); }
            string pending=Path.Combine(root,"install.pending.json"), marker=Path.Combine(app,".solostone-app");
            Safety.NoLinks(marker); Safety.NoLinks(pending);
            if(File.Exists(marker) && File.Exists(pending) && File.ReadAllText(marker).Trim()!=InstallRecord.ReadRecord(root,"install.pending.json").InstallId)
                throw new InvalidOperationException("App ownership could not be verified. Existing content was preserved. " + RecoveryStep(root));
        }
        // Uninstall with no install record. A partial copy without our marker stays where it is; it was never ours to delete.
        public static void UninstallAppOnly(string root,IEnumerable<string> registered) {
            root=Safety.Canonical(root); var folders=registered.ToArray();
            string app=Path.Combine(root,"app");
            if(File.Exists(Path.Combine(root,"install.json"))) throw new InvalidOperationException("SoloStone has a full installation here. Use the normal uninstall.");
            Preflight(root,app,folders,true);
            if(File.Exists(Path.Combine(root,"install.pending.json"))) {
                try { RemovePartial(root,folders); }
                catch(InvalidOperationException e) when(e.Message.Contains("does not carry SoloStone's marker")) {
                    Atomic.DeleteWritable(Path.Combine(root,"install.pending.json"));
                }
            }
            foreach(string name in new[]{"updates","releases","state"}) FsOps.DeleteTree(Path.Combine(root,name));
        }
        static readonly string[] SoloStoneDirs={"BepInEx","Logs","reports"};
        static readonly string[] SoloStoneRootFiles={"client.config","winhttp.dll","doorstop_config.ini",".doorstop_version",".solostone-app"};
        static bool Excluded(string relative) {
            string first=relative.Split('/')[0]; string name=Path.GetFileName(relative);
            return SoloStoneDirs.Any(v=>Safety.Same(first,v))
                || name.EndsWith(".log",StringComparison.OrdinalIgnoreCase)
                || SoloStoneRootFiles.Any(v=>Safety.Same(name,v))
                || Safety.Same(name,InstallRecord.Marker) || Safety.Same(name,KeptClient.Marker);
        }
        // Removes SoloStone's loader, plugin, config and runtime logs from a client copy while keeping Hearthstone's own files and identity intact.
        // Always validates recorded payload paths against PayloadRules and protected client files before deleting anything.
        internal static void CleanSoloStoneFiles(string client,Payload payload,IEnumerable<string> protectedClientFiles=null) {
            if(payload?.Files!=null && payload.Files.Count>0) {
                string problem=PayloadRules.Problem(payload.Files.Keys,protectedClientFiles);
                if(problem!=null) throw new InvalidOperationException(problem);
                var protectedSet=new HashSet<string>((protectedClientFiles??Array.Empty<string>()).Concat(ClientIdentity.Paths),StringComparer.OrdinalIgnoreCase);
                var targets=new List<string>();
                foreach(string relative in payload.Files.Keys) {
                    string name=Path.GetFileName(relative);
                    string target=Safety.Child(client,relative);
                    if(Safety.Same(name,InstallRecord.Marker) || Safety.Same(name,KeptClient.Marker) || protectedSet.Contains(relative)) continue;
                    targets.Add(target);
                }
                foreach(string target in targets)
                    if(File.Exists(target)) Atomic.DeleteWritable(target);
            }
            foreach(string dir in SoloStoneDirs) FsOps.DeleteTree(Path.Combine(client,dir));
            foreach(string file in SoloStoneRootFiles) {
                string path=Path.Combine(client,file);
                if(File.Exists(path)) { Safety.NoLinks(path); Atomic.DeleteWritable(path); }
            }
            foreach(string entry in Directory.GetFiles(client,"*.log")) {
                Safety.NoLinks(entry); Atomic.DeleteWritable(entry);
            }
        }
        public static string[] SourceFiles(string source) {
            string prefix=source+Path.DirectorySeparatorChar;
            return Safety.Tree(source).Where(p=>!Excluded(p.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/'))).ToArray();
        }
        public static string RecoveryStep(string root,string sandbox=null) => InstallRecord.RecoveryStep(root,sandbox);
        static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
        static void Say(Action<SetupProgress> progress,SetupStep step,string message,long done=0,long total=0)
            => progress(new SetupProgress { Step=step, Message=message, Done=done, Total=total });
        internal static Payload ReadBundlePayload(string bundle) => BundlePayload(bundle);
        static Payload BundlePayload(string bundle) {
            var payload=Json.Read<Payload>(Path.Combine(bundle,"payload.json")); payload.Verify(Path.Combine(bundle,"payload"));
            string problem=PayloadRules.Problem(payload.Files.Keys,null);
            if(problem!=null) throw new InvalidOperationException(problem);
            return payload;
        }
        // Everything before the first write refuses with the destination untouched, so wizard Cancel leaves nothing behind.
        public static InstallRecord Setup(SetupOptions o) {
            string root=Safety.Canonical(o.Root), client=Safety.Canonical(o.ClientPath??DefaultClient(root));
            var registered=o.Registered.ToArray();
            if(o.Sandbox==null && Directory.Exists(client) && KeptClient.HasMarker(client))
                return SetupReuseKept(o,root,client,registered);
            string source=Safety.Canonical(o.Source);
            Safety.Pair(source,root,registered);
            if(new[]{"install.json","install.pending.json","install.pending.json.tmp"}.Any(name=>Exists(Path.Combine(root,name))))
                throw new InvalidOperationException("SoloStone is already installed or a previous copy is incomplete. " + RecoveryStep(root,o.Sandbox));
            if(Exists(Path.Combine(root,"app",".solostone-app"))) throw new InvalidOperationException("An app ownership marker already exists. " + RecoveryStep(root,o.Sandbox));
            Say(o.Progress,SetupStep.CheckClient,"Checking your client…");
            var facts=ClientFacts.Read(source);
            var verdict=o.Check(facts);
            if(verdict.Kind==VerdictKind.Block) throw new InvalidOperationException(verdict.Message);
            if(verdict.Kind==VerdictKind.Warning && !o.AcceptedWarning) throw new InvalidOperationException(verdict.Message+(o.Sandbox!=null?LaunchGate.PreviewWarning:" Confirm the warning to continue."));
            var payload=BundlePayload(o.Bundle);
            // The copy gets its own company name in two data files. A source that doesn't hold exactly one old name in each is refused with nothing written.
            string identity=ClientIdentity.SourceProblem(source);
            if(identity!=null) throw new InvalidOperationException(identity+" No files were changed.");
            Say(o.Progress,SetupStep.CheckTarget,"Checking the copy location…");
            string problem=TargetCheck.Run(client,root,source,registered,o.SaveRoot);
            if(problem!=null) throw new InvalidOperationException(problem);
            o.Cancel.ThrowIfCancellationRequested();
            var record=new InstallRecord { Schema=InstallRecord.CurrentSchema, InstallId=Guid.NewGuid().ToString("N"), Root=root, Source=source, ClientPath=client,
                Sandbox=o.Sandbox, ClientVersion=facts.Version, ReleaseVersion=ReleaseInfo.TryRead(o.Bundle)?.Version, Files=new Dictionary<string,string>(facts.Files), Payload=payload };
            // Publish recovery ownership before creating a stage or copying any client bytes.
            Directory.CreateDirectory(root);
            try {
                Json.Save(Path.Combine(root,"install.pending.json"),record);
                return Complete(record,o.Bundle,registered,o.SaveRoot,o.Progress,o.Cancel);
            } catch(Exception error) when(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException) {
                throw new InvalidOperationException("Setup stopped; files and saves were preserved. " + RecoveryStep(root,o.Sandbox),error);
            }
        }
        static InstallRecord SetupReuseKept(SetupOptions o,string root,string client,string[] registered) {
            Safety.Destination(root,registered);
            if(new[]{"install.json","install.pending.json","install.pending.json.tmp"}.Any(name=>Exists(Path.Combine(root,name))))
                throw new InvalidOperationException("SoloStone is already installed or a previous copy is incomplete. " + RecoveryStep(root,o.Sandbox));
            if(Exists(Path.Combine(root,"app",".solostone-app"))) throw new InvalidOperationException("An app ownership marker already exists. " + RecoveryStep(root,o.Sandbox));
            string sourceArg=string.IsNullOrWhiteSpace(o.Source)?null:Safety.Canonical(o.Source);
            if(sourceArg!=null && (Safety.Same(sourceArg,client) || KeptClient.HasMarker(sourceArg))) sourceArg=null;
            if(sourceArg!=null) Safety.Pair(sourceArg,root,registered);
            Say(o.Progress,SetupStep.CheckTarget,"Checking the kept Hearthstone copy…");
            string stagePath=InstallRecord.StageOf(client); Safety.NoLinks(stagePath);
            var pathFacts=new TargetFacts { Target=client, Root=root, Source=sourceArg, SaveRoot=o.SaveRoot, Registered=registered,
                TargetHasContent=true, KeptCopyFound=true, StageExists=Exists(stagePath), StageOwned=false,
                RequiredBytes=TargetCheck.Headroom, FreeBytes=FsOps.DriveFor(client).AvailableFreeSpace };
            string problem=TargetCheck.Problem(pathFacts);
            if(problem!=null) throw new InvalidOperationException(problem);
            Say(o.Progress,SetupStep.CheckClient,"Verifying the kept Hearthstone copy…");
            var inspected=KeptClient.Inspect(client,o.Check);
            if(inspected.Verdict.Kind==VerdictKind.Block) throw new InvalidOperationException(inspected.Verdict.Message);
            if(inspected.Verdict.Kind==VerdictKind.Warning && !o.AcceptedWarning) throw new InvalidOperationException(inspected.Verdict.Message+" Confirm the warning to continue.");
            var payload=BundlePayload(o.Bundle);
            var files=new Dictionary<string,string>(inspected.Record.Files,StringComparer.Ordinal);
            var existingKeys=new HashSet<string>(files.Keys,StringComparer.OrdinalIgnoreCase);
            foreach(var row in inspected.Facts.Files) {
                if(!existingKeys.Contains(row.Key)) { files[row.Key]=row.Value; existingKeys.Add(row.Key); }
            }
            string prefix=client+Path.DirectorySeparatorChar;
            foreach(string exe in inspected.AllFiles.Where(path=>path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))) {
                string rel=exe.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/');
                if(Excluded(rel) || existingKeys.Contains(rel)) continue;
                files[rel]=Hashes.FileHash(exe);
                existingKeys.Add(rel);
            }
            string payloadProblem=PayloadRules.Problem(payload.Files.Keys,files.Keys);
            if(payloadProblem!=null) throw new InvalidOperationException(payloadProblem);
            string resolvedSource=sourceArg;
            if(resolvedSource==null && !string.IsNullOrWhiteSpace(inspected.Record.Source)) {
                string keptSourceProblem=Safety.ClientPathProblem(client,root,inspected.Record.Source,o.SaveRoot);
                if(keptSourceProblem==null) resolvedSource=inspected.Record.Source;
            }
            o.Cancel.ThrowIfCancellationRequested();
            var record=new InstallRecord { Schema=InstallRecord.CurrentSchema, InstallId=Guid.NewGuid().ToString("N"), Root=root, Source=resolvedSource, ClientPath=client,
                Sandbox=null, ClientVersion=inspected.Facts.Version, ReleaseVersion=ReleaseInfo.TryRead(o.Bundle)?.Version, Files=files, IdentityFiles=inspected.IdentityHashes, Payload=payload };
            Directory.CreateDirectory(root);
            try {
                Json.Save(Path.Combine(root,"install.pending.json"),record);
                return CompleteKeptReuse(record,o.Bundle,o.Progress,o.Cancel,alreadyVerified:true);
            } catch(Exception error) when(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException) {
                throw new InvalidOperationException("Setup stopped; your kept Hearthstone copy and saves were preserved. " + RecoveryStep(root,o.Sandbox),error);
            }
        }
        static InstallRecord CompleteKeptReuse(InstallRecord record,string bundle,Action<SetupProgress> progress,CancellationToken cancel,bool alreadyVerified=false) {
            BundlePayload(bundle); record.Payload.Verify(Path.Combine(bundle,"payload"));
            AppOwnership(record);
            if(!alreadyVerified) {
                Say(progress,SetupStep.VerifyCopy,"Verifying the kept Hearthstone copy…");
                Hashes.Verify(record.Client,record.Files);
                ClientIdentity.Verify(record.Client,record.IdentityFiles);
            }
            cancel.ThrowIfCancellationRequested();
            KeptClient.WriteUnique(Path.Combine(record.Client,InstallRecord.Marker),new System.Text.UTF8Encoding(false).GetBytes(record.InstallId));
            Say(progress,SetupStep.InstallMods,"Installing verified offline loader and plugin…");
            CleanSoloStoneFiles(record.Client,record.Payload,record.Files.Keys);
            foreach(var row in record.Payload.Files) {
                cancel.ThrowIfCancellationRequested();
                string target=Safety.Child(record.Client,row.Key); Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(Safety.Child(Path.Combine(bundle,"payload"),row.Key),target,false);
            }
            record.Payload.Verify(record.Client);
            Say(progress,SetupStep.Finish,"Finishing…");
            string pending=Path.Combine(record.Root,"install.pending.json"), committed=Path.Combine(record.Root,"install.json");
            Json.Save(pending,record);
            // Publish install.json BEFORE removing .solostone-kept.json so a crash or transient lock never orphans the kept copy.
            Atomic.Publish(pending,committed);
            Atomic.DeleteWritable(KeptClient.MarkerPath(record.Client));
            return record;
        }
        static void AppOwnership(InstallRecord record) {
            string app=Path.Combine(record.Root,"app");
            if(!Directory.Exists(app)) return; // Unpacked launcher.
            string marker=Path.Combine(app,".solostone-app"); Safety.NoLinks(marker);
            if(File.Exists(marker)) {
                if(new FileInfo(marker).Length>64 || File.ReadAllText(marker).Trim()!=record.InstallId)
                    throw new InvalidOperationException("App ownership marker does not match. Preserve this root and rerun the installer at a fresh root.");
                return;
            }
            // Interrupted installs publish app ownership last. Adopt only their matching verified bundle.
            Safety.Tree(app).ToArray();
            record.Payload.Verify(Path.Combine(app,"payload"));
            File.WriteAllText(marker,record.InstallId);
        }
        static InstallRecord Complete(InstallRecord record,string bundle,string[] registered,string saveRoot,Action<SetupProgress> progress,CancellationToken cancel) {
            Safety.Pair(record.Source,record.Root,registered); // Only a recopy needs the source. A finished copy works without it.
            BundlePayload(bundle); record.Payload.Verify(Path.Combine(bundle,"payload"));
            Hashes.Verify(record.Source,record.Files);
            // A recopy never saw setup's check. A source that changed since is refused here, before any stage exists; recovery has already removed an old one, so no claim about it.
            string identity=ClientIdentity.SourceProblem(record.Source);
            if(identity!=null) throw new InvalidOperationException(identity+" Your own Hearthstone was not changed and no new copy was started.");
            string prefix=record.Source+Path.DirectorySeparatorChar, stage=record.Stage;
            Safety.NoLinks(stage);
            if(Exists(stage)) throw new InvalidOperationException("A client copy already exists. " + RecoveryStep(record.Root,record.Sandbox));
            string problem=TargetCheck.Run(record.Client,record.Root,record.Source,registered,saveRoot);
            if(problem!=null) throw new InvalidOperationException(problem+" Then " + RecoveryStep(record.Root,record.Sandbox));
            AppOwnership(record);
            var files=SourceFiles(record.Source);
            long total=files.Sum(p=>new FileInfo(p).Length), done=0;
            Directory.CreateDirectory(stage); File.WriteAllText(Path.Combine(stage,InstallRecord.Marker),record.InstallId);
            for(int i=0;i<files.Length;i++) {
                cancel.ThrowIfCancellationRequested();
                string relative=files[i].Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/');
                Say(progress,SetupStep.CopyClient,"Copying and verifying client files " + (i+1) + " of " + files.Length + "…",done,total);
                string target=Safety.Child(stage,relative); Directory.CreateDirectory(Path.GetDirectoryName(target));
                var before=new FileInfo(files[i]); long length=before.Length; DateTime written=before.LastWriteTimeUtc;
                string hash=FsOps.CopyHashed(files[i],target,cancel,n=>done+=n);
                before.Refresh();
                if(before.Length!=length || before.LastWriteTimeUtc!=written || Hashes.FileHash(target)!=hash) throw new InvalidOperationException("Client changed during copying. Quit Battle.net. " + RecoveryStep(record.Root,record.Sandbox));
                if(record.Files.ContainsKey(relative) && !Safety.Same(record.Files[relative],hash)) throw new InvalidOperationException("Client changed during copying. Quit Battle.net. " + RecoveryStep(record.Root,record.Sandbox));
                if(relative.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) record.Files[relative]=hash;
            }
            Say(progress,SetupStep.VerifyCopy,"Verifying the copy…",total,total);
            Hashes.Verify(record.Source,record.Files); Hashes.Verify(stage,record.Files);
            cancel.ThrowIfCancellationRequested();
            // Before the payload: recovery calls a stage with a good payload complete, so the patch must already be in it.
            record.IdentityFiles=ClientIdentity.Apply(stage);
            Say(progress,SetupStep.InstallMods,"Installing verified offline loader and plugin…");
            foreach(var row in record.Payload.Files) {
                string target=Safety.Child(stage,row.Key); Directory.CreateDirectory(Path.GetDirectoryName(target));
                FsOps.CopyFresh(Safety.Child(Path.Combine(bundle,"payload"),row.Key),target);
            }
            record.Payload.Verify(stage);
            Say(progress,SetupStep.Finish,"Finishing…");
            Json.Save(Path.Combine(record.Root,"install.pending.json"),record);
            if(Directory.Exists(record.Client)) Directory.Delete(record.Client); // The target check proved it empty.
            Directory.Move(stage,record.Client);
            File.Move(Path.Combine(record.Root,"install.pending.json"),Path.Combine(record.Root,"install.json"));
            return record;
        }
        internal const string RecoveryComplete = "Recovery complete. Open the SoloStone launcher and select Play. The launcher will check your offline protection.";
        public static InstallRecord Recover(string root,string bundle,IEnumerable<string> registered,string saveRoot,Action<SetupProgress> progress,CancellationToken cancel=default(CancellationToken)) {
            root=Safety.Canonical(root); var folders=registered.ToArray(); Safety.Destination(root,folders);
            bool committed=File.Exists(Path.Combine(root,"install.json"));
            string pending=Path.Combine(root,"install.pending.json");
            if(committed && File.Exists(pending)) throw new InvalidOperationException("Conflicting installation records. Preserve this root and rerun the installer at a fresh root.");
            if(!committed && !File.Exists(pending)) throw new InvalidOperationException("No ownership record exists. No files were changed. " + InstallRecord.MoveAside(root));
            var record=InstallRecord.ReadRecord(root,committed?"install.json":"install.pending.json");
            Safety.Destinations(record,folders);
            Safety.Tree(root).ToArray();
            string stage=record.Stage;
            bool hasClient=Exists(record.Client) && (committed || File.Exists(record.Client) || Directory.GetFileSystemEntries(record.Client).Length!=0);
            if(Exists(stage) && hasClient) throw new InvalidOperationException("Both the client copy and its staging folder exist. Preserve this root and rerun the installer at a fresh root.");
            string copy=hasClient?record.Client:stage;
            if((committed && !Directory.Exists(record.Client)) || (Exists(copy) && !Directory.Exists(copy)))
                throw new InvalidOperationException("Client directory ownership could not be verified. No files were changed. " + InstallRecord.MoveAside(root,record.Sandbox));
            InstallRecord FinishRecovery(InstallRecord recovered) {
                if(recovered.Sandbox!=null) PreparePreviewFolders(recovered);
                Say(progress,SetupStep.Finish,recovered.Sandbox==null ? RecoveryComplete
                    : "Preview recovered. Run SoloStone.exe launch " + InstallRecord.CommandTarget(root,recovered.Sandbox) + ".");
                return recovered;
            }
            if(Directory.Exists(copy)) {
                Safety.Tree(copy).ToArray();
                bool hasKeptMarker=record.Sandbox==null && copy==record.Client && KeptClient.HasMarker(copy);
                bool reusingKept=!committed && hasKeptMarker;
                if(!InstallRecord.OwnsCopy(copy,record.InstallId)) {
                    if(reusingKept) {
                        KeptClient.Inspect(copy,allowActiveInstallId:record.InstallId);
                        Hashes.Verify(copy,record.Files);
                        return FinishRecovery(CompleteKeptReuse(record,bundle,progress,cancel));
                    }
                    throw new InvalidOperationException("Copy ownership could not be verified for "+copy+". No files were changed. " + InstallRecord.MoveAside(root,record.Sandbox));
                }
                bool complete=true;
                try { Hashes.Verify(copy,record.Files); record.Payload.Verify(copy); ClientIdentity.Verify(copy,record.IdentityFiles); }
                catch(InvalidOperationException) { complete=false; }
                if(complete) {
                    AppOwnership(record);
                    // Every copied EXE needs a recorded firewall rule, including ones a pending record has not listed yet.
                    var existingKeys=new HashSet<string>(record.Files.Keys,StringComparer.OrdinalIgnoreCase);
                    foreach(string exe in Safety.Tree(copy).Where(path=>path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))) {
                        string rel=exe.Substring(copy.Length+1).Replace(Path.DirectorySeparatorChar,'/');
                        if(!Excluded(rel) && !existingKeys.Contains(rel)) { record.Files[rel]=Hashes.FileHash(exe); existingKeys.Add(rel); }
                    }
                    Json.Save(committed?Path.Combine(root,"install.json"):pending,record);
                    if(copy==stage) { if(Directory.Exists(record.Client)) Directory.Delete(record.Client); Directory.Move(stage,record.Client); }
                    if(!committed) Atomic.Publish(pending,Path.Combine(root,"install.json"));
                    if(hasKeptMarker) Atomic.DeleteWritable(KeptClient.MarkerPath(copy));
                    return FinishRecovery(record);
                }
                if(reusingKept) {
                    KeptClient.Inspect(copy,allowActiveInstallId:record.InstallId);
                    Hashes.Verify(copy,record.Files);
                    return FinishRecovery(CompleteKeptReuse(record,bundle,progress,cancel));
                }
                // A crash can leave the final directory in place before install.json is published.
                // Uninstall requires that record, so sending the player there would loop back to recovery.
                if(!committed && copy==record.Client)
                    throw new InvalidOperationException("The interrupted copy failed verification. No files were changed. " + InstallRecord.MoveAside(root,record.Sandbox));
                if(committed) {
                    string setup=record.Sandbox==null ? "Then rerun the installer." : "Then run SoloStone.exe setup "+InstallRecord.CommandTarget(root,record.Sandbox)+".";
                    throw new InvalidOperationException("Committed client integrity failed. No files were changed. Run SoloStone.exe uninstall " + InstallRecord.CommandTarget(root,record.Sandbox) + ". Saves stay. "+setup);
                }
            }
            // An owned incomplete stage holds only recopyable bytes. Keeping it would strand 12 GB.
            if(Directory.Exists(stage)) FsOps.DeleteTree(stage);
            try {
                return FinishRecovery(Complete(record,bundle,folders,saveRoot,progress,cancel));
            } catch(Exception error) when(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException) {
                if(record.Sandbox!=null && !Exists(record.Client) && !Exists(stage)) {
                    string mode=InstallRecord.CommandTarget(root,record.Sandbox);
                    throw new InvalidOperationException("Recovery could not rebuild the preview. Check the original Hearthstone and launcher files. "
                        + "If the originals changed, run SoloStone.exe uninstall "+mode+" to clear the partial setup. Saves stay. "
                        + "Then run SoloStone.exe setup "+mode+" --source "+FirewallPlan.Quote(record.Source)+".",error);
                }
                throw new InvalidOperationException("Recovery stopped. Saves were preserved. " + RecoveryStep(root,record.Sandbox),error);
            }
        }
        // Wizard's "Remove partial copy": only an uncommitted record and a stage carrying its marker.
        public static void RemovePartial(string root,IEnumerable<string> registered) {
            root=Safety.Canonical(root); var folders=registered.ToArray(); Safety.Destination(root,folders);
            string pending=Path.Combine(root,"install.pending.json");
            if(File.Exists(Path.Combine(root,"install.json"))) throw new InvalidOperationException("SoloStone is fully installed. Use uninstall instead.");
            if(!File.Exists(pending)) return;
            var record=InstallRecord.ReadRecord(root,"install.pending.json");
            // Json.Save can leave its scratch file beside a valid pending record after a crash.
            // A scratch file alone never establishes ownership.
            string scratch=pending+".tmp";
            Safety.NoLinks(scratch);
            if(Directory.Exists(scratch)) throw new InvalidOperationException(InstallRecord.MoveAside(root,record.Sandbox));
            string stage=record.Stage; Safety.NoLinks(stage);
            if(Exists(stage)) {
                if(!Directory.Exists(stage) || !InstallRecord.OwnsCopy(stage,record.InstallId))
                    throw new InvalidOperationException("The partial copy at "+stage+" does not carry SoloStone's marker. It was left in place.");
                FsOps.DeleteTree(stage);
            }
            // Interrupted kept-copy reuse: never delete the kept Hearthstone copy; do not swallow link/access checks on the kept marker.
            if(record.Sandbox==null && Directory.Exists(record.Client)) {
                Safety.NoLinks(record.Client);
                string keptPath=KeptClient.MarkerPath(record.Client);
                Safety.NoLinks(keptPath);
                if(File.Exists(keptPath) && InstallRecord.OwnsCopy(record.Client,record.InstallId)) {
                    Safety.Destinations(record,folders);
                    Safety.Tree(record.Client).ToArray();
                    CleanSoloStoneFiles(record.Client,record.Payload,record.Files.Keys);
                    Atomic.DeleteWritable(Path.Combine(record.Client,InstallRecord.Marker));
                }
            }
            // Setup writes this before copying. Left behind, it blocks the next setup, recovery and Inno's checks.
            string marker=Path.Combine(root,"app",".solostone-app"); Safety.NoLinks(marker);
            if(File.Exists(marker) && File.ReadAllText(marker).Trim()==record.InstallId) Atomic.DeleteWritable(marker);
            if(File.Exists(scratch)) { ConfigRepair.RequireSingleLink(scratch); Atomic.DeleteWritable(scratch); }
            Atomic.DeleteWritable(pending);
        }
        // A launcher can't delete the folder it runs from, and by then the journal may be gone. Null when this place is safe.
        public static string UninstallProblem(string root,string ownFolder) {
            foreach(string name in new[]{"updates","releases"})
                if(Safety.Within(ownFolder,Path.Combine(root,name))) return "SoloStone can't uninstall itself from "+name+". Use Apps & Features in Windows Settings.";
            return null;
        }
        // Setup's own launcher finishing an update a kill cut short. A live helper holds the lease, and undoing beside it would mix two versions.
        public static void ResumeInterrupted(string root,Func<UpdateEngine> engine) {
            if(!File.Exists(Path.Combine(Safety.Canonical(root),"updates","journal.json"))) return;
            IDisposable lease;
            try { lease=Lease.Open(root); }
            catch(InvalidOperationException) { throw new SetupBusyException("SoloStone is finishing an update. Wait for its window to close, then run setup again."); }
            using(lease) engine().Resume();
        }
        // The options folder of our -uid and nothing else: exactly this path, never its parent or another uid, which belong to the player's own Hearthstone or the lab.
        public static void RemoveGameOptions(string localData) {
            string folder=Path.Combine(localData,"Blizzard","Hearthstone",ClientIdentity.GameUid);
            Safety.NoLinks(folder); FsOps.DeleteTree(folder);
        }
        // Everything the account-level removal would refuse (a link in either folder, or inside), found before the caller removes firewall rules or anything else.
        public static void PrecheckAccountTraces(string localData,IUserRegistry registry,string localLow) {
            if(localData==null) return;
            string options=Path.Combine(localData,"Blizzard","Hearthstone",ClientIdentity.GameUid);
            Safety.NoLinks(options); if(Directory.Exists(options)) Safety.Tree(options).ToArray();
            if(registry!=null && localLow!=null) ClientIdentity.Precheck(localLow);
        }
        // Persists the player's keep-client choice before handing off to Inno's unins000.exe, so upgraded installations
        // still running an older unins000.exe (which ignores /KEEPCLIENT=1) honor Keep instead of deleting the copy.
        internal static string KeepClientIntentPath(string root) => Path.Combine(Safety.Canonical(root),"state","uninstall-keep-client.txt");
        public static void SaveKeepClientIntent(string root,string installId) {
            Guid id;
            if(!Guid.TryParseExact(installId,"N",out id)) throw new InvalidOperationException("Invalid installation id.");
            KeptClient.WriteUnique(KeepClientIntentPath(root),new System.Text.UTF8Encoding(false).GetBytes(installId));
        }
        public static void ClearKeepClientIntent(string root) {
            string path=KeepClientIntentPath(root); Safety.NoLinks(path);
            if(File.Exists(path)) { ConfigRepair.RequireSingleLink(path); Atomic.DeleteWritable(path); }
        }
        public static bool HasKeepClientIntent(string root,string installId) {
            string path=KeepClientIntentPath(root); Safety.NoLinks(path);
            if(!File.Exists(path) || new FileInfo(path).Length>64) return false;
            return string.Equals(File.ReadAllText(path).Trim(),installId,StringComparison.Ordinal);
        }
        // Verifies every keep-client requirement BEFORE removing firewall rules, account traces, backups, or state.
        public static void PrecheckKeepClient(string root,InstallRecord record,IEnumerable<string> registered) {
            var folders=registered.ToArray();
            Safety.Destinations(record,folders);
            Safety.Tree(record.Client).ToArray();
            if(record.IdentityFiles==null || record.IdentityFiles.Count!=ClientIdentity.Paths.Length)
                throw new InvalidOperationException("This older copy predates separate settings and cannot be kept across uninstall. Uninstall normally, then run setup again.");
            if(!KeptClient.ValidRecordedFiles(record.Files))
                throw new InvalidOperationException("This installation's file record cannot be saved for kept-copy reuse. Uninstall normally, then run setup again.");
            Hashes.Verify(record.Client,record.Files);
            ClientIdentity.Verify(record.Client,record.IdentityFiles);
            string keptMarker=KeptClient.MarkerPath(record.Client);
            Safety.NoLinks(keptMarker);
            if(File.Exists(keptMarker)) ConfigRepair.RequireSingleLink(keptMarker);
            if(record.Payload?.Files!=null && record.Payload.Files.Count>0) {
                string problem=PayloadRules.Problem(record.Payload.Files.Keys,record.Files.Keys);
                if(problem!=null) throw new InvalidOperationException(problem);
                foreach(string relative in record.Payload.Files.Keys) Safety.Child(record.Client,relative);
            }
        }
        // Removes what SoloStone owns; the marker goes last so an interrupted uninstall can run again.
        // registry and localLow (the account's own HKCU and LocalLow) are used only when localData is: the three belong to the account running this, never one named in a record.
        // When keepClient is true, SoloStone's loader/mod files are stripped from record.Client and a verified .solostone-kept.json marker is written so a clean setup can reuse the ~12 GB copy.
        public static void Uninstall(string root,IEnumerable<string> registered,string localData=null,IUserRegistry registry=null,string localLow=null,bool keepClient=false) {
            root=Safety.Canonical(root); var folders=registered.ToArray();
            if(!File.Exists(Path.Combine(root,"install.json"))) throw new InvalidOperationException("SoloStone is not installed here. " + RecoveryStep(root));
            var record=InstallRecord.Load(root); Safety.Destinations(record,folders);
            Safety.Tree(record.Client).ToArray();
            ConfigRepair.ResumeBackup(record);
            PrecheckAccountTraces(localData,registry,localLow);
            if(keepClient) PrecheckKeepClient(root,record,folders);
            if(localData!=null) {
                RemoveGameOptions(localData);
                if(registry!=null && localLow!=null) ClientIdentity.RemoveTraces(registry,localLow);
            }
            foreach(string name in new[]{"updates","releases","state"}) FsOps.DeleteTree(Path.Combine(root,name));
            ClientUpgrade.RemoveOwnedBackupIfPresent(root,record);
            string stage=record.Stage; Safety.NoLinks(stage);
            if(Directory.Exists(stage) && InstallRecord.OwnsCopy(stage,record.InstallId)) FsOps.DeleteTree(stage);
            string marker=Path.Combine(record.Client,InstallRecord.Marker);
            if(keepClient) {
                CleanSoloStoneFiles(record.Client,record.Payload,record.Files.Keys);
                KeptClient.Save(record.Client,new KeptClientRecord {
                    Schema=KeptClientRecord.CurrentSchema,
                    InstallId=record.InstallId,
                    ClientPath=record.Client,
                    Source=record.Source,
                    ClientVersion=record.ClientVersion,
                    Files=new Dictionary<string,string>(record.Files,StringComparer.Ordinal),
                    IdentityFiles=new Dictionary<string,string>(record.IdentityFiles,StringComparer.Ordinal)
                });
                // Delete install.json before .solostone-client so an interrupted uninstall before this point can retry cleanly.
                Atomic.DeleteWritable(Path.Combine(root,"install.json"));
                Atomic.DeleteWritable(marker);
                return;
            }
            foreach(string entry in Directory.GetFileSystemEntries(record.Client))
                if(!Safety.Same(entry,marker)) FsOps.DeleteTree(entry);
            // #493: a read-only marker or record file (the same tools that lock client.config) must not stop the
            // uninstall either; both are SoloStone's own files, so clear the attribute and delete.
            Atomic.DeleteWritable(marker); Directory.Delete(record.Client);
            Atomic.DeleteWritable(Path.Combine(root,"install.json"));
        }
        // Explicit "delete saves" only. Backups hold the same progress, so they go with it.
        public static void DeleteSaves(string root,string saveRoot) {
            string saves=Safety.Canonical(saveRoot); Safety.NoLinks(saves);
            FsOps.DeleteTree(saves);
            FsOps.DeleteTree(Path.Combine(Safety.Canonical(root),"backups"));
        }
    }
}
