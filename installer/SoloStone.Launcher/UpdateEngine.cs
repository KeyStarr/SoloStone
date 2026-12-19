using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace SoloStone
{
    // Shared with the build step: nothing from Blizzard's client can ship, whatever a build folder holds.
    public static class PayloadRules
    {
        static readonly string[] Names={"hearthstone.exe","hearthstone beta launcher.exe","unityplayer.dll","unitycrashhandler64.exe","unitycrashhandler32.exe","mono-2.0-bdwgc.dll","baselib.dll","gameassembly.dll",".product.db",".build.info"};
        static readonly string[] Prefixes={"blizzard.","unityengine.","unityengine-","assembly-csharp","pegasus","hearthstone.","hearthstone_"};
        static readonly string[] Folders={"hearthstone_data","monobleedingedge"};
        static readonly string[] Extensions={".unity3d",".assets",".ress",".resource",".assetbundle"};
        public static bool IsClientFile(string relative) {
            string[] parts=relative.ToLowerInvariant().Split('/','\\');
            string name=parts[parts.Length-1];
            return Names.Contains(name) || Prefixes.Any(p=>name.StartsWith(p,StringComparison.Ordinal))
                || parts.Any(Folders.Contains) || Extensions.Any(e=>name.EndsWith(e,StringComparison.Ordinal));
        }
        // Files bound for the client folder. recordedClientFiles comes from install.json when one exists. The two files setup patches are always protected, recorded or not.
        public static string Problem(IEnumerable<string> payloadFiles,IEnumerable<string> recordedClientFiles) {
            var recorded=new HashSet<string>((recordedClientFiles??new string[0]).Concat(ClientIdentity.Paths),StringComparer.OrdinalIgnoreCase);
            foreach(string file in payloadFiles) {
                if(file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) return "The mod payload contains a program ("+file+"), which SoloStone never ships.";
                if(recorded.Contains(file) || IsClientFile(file)) return "The mod payload contains a Hearthstone client file ("+file+"), which SoloStone never ships.";
            }
            return null;
        }
        // Files bound for the app folder: our launcher and its libraries only.
        public static string AppProblem(IEnumerable<string> appFiles) {
            foreach(string file in appFiles) {
                string name=Path.GetFileName(file);
                if(IsClientFile(file)) return "The update contains a Hearthstone client file ("+file+"), which SoloStone never ships.";
                if(name.StartsWith("unins",StringComparison.OrdinalIgnoreCase) || Safety.Same(name,".solostone-app") || Safety.Same(name,InstallRecord.Marker)) return "The update contains a file SoloStone manages itself ("+file+").";
                if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && !Safety.Same(file,"SoloStone.exe")) return "The update contains an unexpected program ("+file+").";
            }
            return null;
        }
    }
    // What a release binary must not carry. The words are assembled at run time so this file can ship without tripping its own scan.
    [DataContract] public sealed class BuildResult
    {
        [DataContract] public sealed class Artifact
        {
            [DataMember(Name="name")] public string Name;
            [DataMember(Name="sha256")] public string Sha256;
        }
        [DataMember(Name="hookBuild")] public bool? HookBuild;
        [DataMember(Name="version")] public string Version;
        [DataMember(Name="zip")] public Artifact Zip;
        [DataMember(Name="setup")] public Artifact Setup;
    }
    public static class ReleaseScan
    {
        static string W(params string[] parts) => string.Concat(parts);
        static string[] Lab() => new[]{W("BattleNet","\\","Hearthstone"),W("HSOffline","Probe")};
        public static string[] LauncherTokens() => Lab().Concat(new[]{W("SOLOSTONE_","TEST_CONTROL"),W("SOLOSTONE_","TEST_DISCOVERY"),W("SOLOSTONE_","TEST_UPDATE_BASE"),W("elevate-","request.txt"),W("Test","Control"),W("Test","Elevation"),W("Test","Discovery"),W("BF","FM")}).ToArray();
        public static string[] PluginTokens() => Lab().Concat(new[]{W("client-check","-plant"),W("restore-","request"),W("enable-test","-control"),W("Tcp","Listener"),W("HS test ","control"),W("enable-","playtest"),W("benchmark-","ranks"),W("playtest-","opponent"),W("guide-cards-","fail.txt"),W("test-loaner-","group"),W("screenshot-","request"),W("hs-native-ui-","prototype"),W("HSNative","UIProbe"),W("Hearthstone","Offline"),W("local.hs.","native.ui.probe"),W("local.hs.","offline.probe")}).ToArray();
        public static string[] Found(byte[] binary,IEnumerable<string> tokens) => tokens.Where(token=>Has(binary,System.Text.Encoding.ASCII.GetBytes(token)) || Has(binary,System.Text.Encoding.Unicode.GetBytes(token))).ToArray();
        static bool Has(byte[] data,byte[] token) {
            for(int i=0;i+token.Length<=data.Length;i++) {
                if(data[i]!=token[0]) continue;
                int j=1; while(j<token.Length && data[i+j]==token[j]) j++;
                if(j==token.Length) return true;
            }
            return false;
        }
        // The whole release check for a built app folder: run by build.ps1 through the launcher itself, on every path including -Staged.
        public static string PayloadProblem(string app,string clientReference,bool hookBuild) {
            if(string.IsNullOrWhiteSpace(clientReference)) return "The payload check needs --client-reference, a Hearthstone client folder to compare against.";
            try { clientReference=Safety.Canonical(clientReference); } // In a hook build this is also the lab guard.
            catch(InvalidOperationException e) { return e.Message; }
            if(!Directory.Exists(clientReference)) return "The payload check needs --client-reference, a Hearthstone client folder to compare against.";
            string[] inClient;
            try { inClient=ClientFilesInPayload(Path.Combine(app,"payload"),clientReference); }
            catch(InvalidOperationException e) { return e.Message; }
            if(inClient.Length!=0) return "The payload holds files identical to the client's, which SoloStone never ships: "+string.Join(", ",inClient.Take(5))+".";
            var launcher=Found(File.ReadAllBytes(Path.Combine(app,"SoloStone.exe")),LauncherTokens());
            if(hookBuild) return launcher.Length>=3?null:"A hook build should carry the test hooks, but its launcher has "+launcher.Length+" of them.";
            if(launcher.Length!=0) return "A release launcher carries test hooks or lab paths: "+string.Join(", ",launcher)+".";
            var plugin=Found(File.ReadAllBytes(Path.Combine(app,"payload","BepInEx","plugins",PublicNames.PluginFile)),PluginTokens());
            if(plugin.Length!=0) return "A release plugin carries test control or lab paths: "+string.Join(", ",plugin)+".";
            return null;
        }
        // The licence texts and the source pointer travel with every download: the AGPL wants them with the binary.
        // build.ps1 puts them in the app folder, so they are in the update zip too. Paths are zip entries.
        public static readonly string[] LicenceFiles={"NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt",
            "LICENSES/AGPL-3.0-or-later.txt","LICENSES/CC-BY-4.0.txt","LICENSES/LGPL-2.1-only.txt","LICENSES/MIT.txt"};
        public const string HookLabel="TEST-HOOKS";
        public static string ArtifactBase(bool hookBuild) => hookBuild?"SoloStone-"+HookLabel:"SoloStone";
        // Mandatory before publishing, and the last step of build.ps1's release path: the folder of finished files, as they would be uploaded.
        // Inno compresses the setup exe, so its contents can't be scanned: the same build's app folder and update zip are, and the file names say which build it came from.
        public static string ReleaseProblem(string folder,string version,bool expectSetup) {
            if(!Directory.Exists(folder)) return "No build folder at "+folder+".";
            string zipName="SoloStone-"+version+".zip", setupName="SoloStone-Setup-"+version+".exe";
            foreach(string file in Directory.GetFiles(folder).Select(Path.GetFileName)) {
                if(file.IndexOf(HookLabel,StringComparison.OrdinalIgnoreCase)>=0) return "This folder holds a live-test build ("+file+"). It can never be published.";
                bool artifact=file.EndsWith(".zip",StringComparison.OrdinalIgnoreCase) || file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
                if(artifact && !Safety.Same(file,zipName) && !(expectSetup && Safety.Same(file,setupName))) return "Unexpected file name for version "+version+": "+file+".";
            }
            string zip=Path.Combine(folder,zipName), setup=Path.Combine(folder,setupName);
            if(!File.Exists(zip)) return "The update zip "+zipName+" is missing.";
            if(expectSetup && !File.Exists(setup)) return "The setup "+setupName+" is missing.";
            try {
                // The build's own record. A file renamed into place has another hash, and a hook build's record says what it is.
                string recorded=Path.Combine(folder,"build-result.json");
                if(!File.Exists(recorded)) return "build-result.json is missing, so these files can't be tied to a build.";
                var result=JsonBytes.Parse<BuildResult>(File.ReadAllBytes(recorded));
                if(result.HookBuild!=false) return "build-result.json marks this as a live-test build, or does not say. It can never be published.";
                if(result.Version!=version) return "build-result.json is for version "+result.Version+", not "+version+".";
                Func<BuildResult.Artifact,string,string,string> bound=(row,name,path)=>row==null || row.Name!=name?"build-result.json does not list "+name+".":Safety.Same(row.Sha256,Hashes.FileHash(path))?null:name+" is not the file this build made.";
                string unbound=bound(result.Zip,zipName,zip)??(expectSetup?bound(result.Setup,setupName,setup):null);
                if(unbound!=null) return unbound;
                using(var archive=ZipFile.OpenRead(zip)) {
                    Func<string,byte[]> read=name=>{
                        var entry=archive.Entries.FirstOrDefault(row=>row.FullName==name);
                        if(entry==null) return null;
                        using(var stream=entry.Open()) using(var bytes=new MemoryStream()) { stream.CopyTo(bytes); return bytes.ToArray(); }
                    };
                    byte[] notice=read("NOTICE.txt"), launcher=read("SoloStone.exe"), plugin=read("payload/"+PublicNames.PluginPayloadPath), release=read("release.json");
                    if(notice==null || notice.Length==0) return "The update zip has no NOTICE.txt.";
                    foreach(string licence in LicenceFiles) {
                        byte[] text=read(licence);
                        if(text==null || text.Length==0) return "The update zip has no "+licence+".";
                    }
                    if(launcher==null) return "The update zip has no SoloStone.exe.";
                    if(plugin==null) return "The update zip has no plugin.";
                    if(release==null) return "The update zip has no release.json.";
                    var info=JsonBytes.Parse<ReleaseInfo>(release);
                    if(info.Version!=version) return "The update zip's release.json says "+info.Version+", not "+version+".";
                    var inLauncher=Found(launcher,LauncherTokens());
                    if(inLauncher.Length!=0) return "A release launcher carries test hooks or lab paths: "+string.Join(", ",inLauncher)+".";
                    var inPlugin=Found(plugin,PluginTokens());
                    if(inPlugin.Length!=0) return "A release plugin carries test control or lab paths: "+string.Join(", ",inPlugin)+".";
                    string problem=PayloadRules.AppProblem(archive.Entries.Select(row=>row.FullName).Where(name=>!name.StartsWith("payload/",StringComparison.Ordinal)));
                    if(problem!=null) return problem;
                    string app=Path.Combine(folder,"app");
                    if(Directory.Exists(app)) {
                        string own=Path.Combine(app,"SoloStone.exe");
                        if(!File.Exists(own) || !File.ReadAllBytes(own).SequenceEqual(launcher)) return "The app folder and the update zip hold different launchers, so the setup can't be vouched for.";
                    }
                }
            }
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is InvalidOperationException) { return "The update zip can't be read: "+e.Message; }
            return null;
        }
        // A payload file with the same bytes as a file of this client copy would be Blizzard's to ship. Sizes first, because a client is 12 GB.
        // This catches only that client's bytes: a file from a different client build can't be caught by hash, so provenance stays a release decision.
        public static string[] ClientFilesInPayload(string payloadFolder,string clientReference) {
            if(!File.Exists(Path.Combine(clientReference,"Hearthstone.exe")) || !File.Exists(Path.Combine(clientReference,"Hearthstone_Data","Managed","Assembly-CSharp.dll")))
                throw new InvalidOperationException("The client reference folder is not a Hearthstone client: "+clientReference);
            var bySize=Installer.SourceFiles(clientReference).ToLookup(path=>new FileInfo(path).Length);
            var found=new List<string>();
            string prefix=payloadFolder.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            foreach(string file in Safety.Tree(payloadFolder.TrimEnd(Path.DirectorySeparatorChar))) {
                string hash=null;
                foreach(string candidate in bySize[new FileInfo(file).Length]) {
                    hash=hash??Hashes.FileHash(file);
                    if(Safety.Same(hash,Hashes.FileHash(candidate))) { found.Add(file.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/')); break; }
                }
            }
            return found.ToArray();
        }
    }
    [DataContract] public sealed class ReleaseInfo
    {
        [DataMember(Name="schema")] public int Schema;
        [DataMember(Name="version")] public string Version;
        [DataMember(Name="saveSchema")] public int SaveSchema;
        [DataMember(Name="sourceRevision")] public string SourceRevision;
        public static ReleaseInfo TryRead(string appFolder) {
            var info=Atomic.TryRead<ReleaseInfo>(Path.Combine(appFolder,"release.json"));
            return info!=null && info.Schema==1 && SemVer.Valid(info.Version) && info.SaveSchema>0 && !string.IsNullOrEmpty(info.SourceRevision)?info:null;
        }
    }
    public sealed class SaveScan
    {
        public int MinVersion, MaxVersion, Count; public string Pending, Unreadable;
        public bool HasSandboxData, HasAllDecksReceipts, HasLegendOneCreation, HasSandboxPortraitGrants;
        public string Problem => Pending??Unreadable;
    }
    public static class Saves
    {
        const int MaxProfile=32*1024*1024;
        internal const string NoSavePayload="There are no saves to back up yet. Start the game once first.";
        internal static bool IsProfilePath(string path) {
            if(Safety.Same(path,"profile.xml")) return true;
            string[] parts=path.Split('/');
            return parts.Length==3 && Safety.Same(parts[0],"profiles") && !parts[1].StartsWith(".",StringComparison.Ordinal)
                && Safety.Same(parts[2],"profile.xml");
        }
        // Reads only. DTDs are prohibited because a save is local data, not ours to trust.
        public static SaveScan Scan(string saveRoot) {
            var scan=new SaveScan();
            List<string> profiles;
            try {
                Safety.NoLinks(saveRoot);
                profiles=new List<string>();
                string rootProfile=Path.Combine(saveRoot,"profile.xml"), slots=Path.Combine(saveRoot,"profiles");
                if(File.Exists(rootProfile)) profiles.Add(rootProfile);
                if(Directory.Exists(slots)) foreach(string slot in Directory.GetDirectories(slots).OrderBy(p=>p,StringComparer.Ordinal)) {
                    if(Path.GetFileName(slot).StartsWith(".",StringComparison.Ordinal)) continue; // .deleted and .creating-* are not live saves.
                    string profile=Path.Combine(slot,"profile.xml");
                    if(File.Exists(profile)) profiles.Add(profile);
                }
            }
            catch(IOException) { scan.Unreadable=scan.Unreadable??"A save could not be read. Close anything using it and try again."; return scan; }
            catch(UnauthorizedAccessException) { scan.Unreadable=scan.Unreadable??"Windows denied access to a save."; return scan; }
            catch(InvalidOperationException e) { scan.Unreadable=scan.Unreadable??e.Message; return scan; }
            foreach(string profile in profiles) Read(profile,scan);
            return scan;
        }
        static bool HasContent(XmlNode field) => field!=null && (field.SelectNodes("*").Count!=0 || !string.IsNullOrWhiteSpace(field.InnerText));
        internal static readonly HashSet<string> KnownGrindTiers=new HashSet<string>(StringComparer.Ordinal) {
            "relaxed","standard","relaxed-2x","standard-2x","grinder","retail","relaxed-6x"
        };
        internal static readonly HashSet<string> SelectableNpcDifficulties=new HashSet<string>(StringComparer.Ordinal) {
            "easy","medium","hard"
        };
        const string XsiNil="http://www.w3.org/2001/XMLSchema-instance";
        static bool ValidNil(XmlNode field) => field.SelectNodes("*").Count==0 && string.IsNullOrWhiteSpace(field.InnerText);
        // Parses XML Schema boolean xsi:nil (true/1 vs false/0), rejecting malformed values and non-empty nil elements.
        static bool CheckNil(XmlNode field,out bool isNil) {
            isNil=false;
            if(!(field is XmlElement element) || !element.HasAttribute("nil",XsiNil)) return true;
            string raw=element.GetAttribute("nil",XsiNil)?.Trim();
            if(raw=="true" || raw=="1") { isNil=true; return ValidNil(field); }
            if(raw=="false" || raw=="0") return true;
            return false;
        }
        // Mirrors the XmlSerializer contract of plugin/LocalProfile.cs: a scalar field the game would refuse (or read
        // as a silent default) makes the whole save unreadable, so a backup or restore never carries it.
        static bool ValidScalar(XmlNode field,bool nullable,Func<string,bool> parse) {
            if(field==null) return true;
            if(!CheckNil(field,out bool isNil)) return false;
            if(isNil) return nullable;
            return field.SelectNodes("*").Count==0 && parse(field.InnerText);
        }
        static bool IsInt(string text) => int.TryParse(text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out _);
        static bool IsLong(string text) => long.TryParse(text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out _);
        static bool IsFiniteNumber(string text) => double.TryParse(text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)
            && !double.IsNaN(value) && !double.IsInfinity(value);
        // The game's serializer accepts "true"/"false"/"1"/"0" with surrounding whitespace for bool leaves.
        static bool IsBool(string text) { string t=text.Trim(); return t=="true" || t=="false" || t=="1" || t=="0"; }
        static readonly string[] ProfileSingletons={"Version","Pending","PackRevealPending","PendingRewardPresentationId","LadderCalibration",
            "GoldBalance","DustBalance","CraftSequence","CoreScheduleVersion","LadderRuleVersion","ClassicLadderRuleVersion","WildLadderRuleVersion",
            "PurchaseSequence","SelectedBoard","PackSeed","PackSequence","NextCustomDeckId","SeenDeathKnightTips","RegularArenaLifetimeWins",
            "UndergroundArenaRating","RegularArenaRating","ClassicCasualRating","WildCasualRating","CasualRating","SeenMassPackTooltip",
            "SeenRemoveCardTip","SelectedCardBack","UnopenedPacks"};
        internal static void ReadSingle(string profile,SaveScan scan) => Read(profile,scan);
        // Per-save failure is tracked locally and merged into the scan first-error-wins, so a later healthy save
        // still records its own Count, versions, sandbox flags and Pending instead of returning early. The same
        // three exception kinds Scan's listing catch uses become this save's error text, with the same wording.
        static void Read(string profile,SaveScan scan) {
            string error;
            try { error=ReadOne(profile,scan); }
            catch(IOException) { error="A save could not be read. Close anything using it and try again."; }
            catch(UnauthorizedAccessException) { error="Windows denied access to a save."; }
            catch(InvalidOperationException e) { error=e.Message; }
            if(error!=null) scan.Unreadable=scan.Unreadable??error;
        }
        static string ReadOne(string profile,SaveScan scan) {
            string profileError=null;
            string name=Path.GetFileName(Path.GetDirectoryName(profile));
            Func<string,string> bad=why=>profileError=profileError??("The save in "+name+" cannot be read ("+why+"). Nothing was changed.");
            Safety.NoLinks(profile);
            // The lock check runs before the size limit: a save a running game is writing may look oversized (or
            // refuse to report its length at all) and must be reported as in use, not as corrupt.
            if(File.Exists(profile+".lock")) {
                Safety.NoLinks(profile+".lock");
                try { using(new FileStream(profile+".lock",FileMode.Open,FileAccess.Read,FileShare.None)) { } }
                catch(IOException) { scan.Pending=scan.Pending??"A running game is using a save. Quit it first."; return null; }
            }
            if(new FileInfo(profile).Length>MaxProfile) { bad("too large"); return profileError; }
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=MaxProfile };
            // Whitespace-only leaf text is kept (PreserveWhitespace): the game's serializer reads <GrindTier>   </GrindTier>
            // as three spaces (an unknown tier id, an unreadable save), and the launcher must see the same text.
            var doc=new XmlDocument { XmlResolver=null, PreserveWhitespace=true };
            try { using(var reader=XmlReader.Create(profile,settings)) doc.Load(reader); }
            catch(XmlException) { bad("damaged"); return profileError; }
            var node=doc.DocumentElement;
            if(node==null || node.Name!="LocalProfileData") { bad("unknown format"); return profileError; }
            foreach(string field in ProfileSingletons)
                if(node.SelectNodes(field).Count>1) { bad("duplicate "+field); return profileError; }
            int version=0;
            if(!ValidScalar(node.SelectSingleNode("Version"),false,text=>int.TryParse(text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out version)) || version<=0) { bad("unknown version"); return profileError; }
            foreach(string field in new[]{"GoldBalance","CoreScheduleVersion","LadderRuleVersion","ClassicLadderRuleVersion","WildLadderRuleVersion",
                    "SelectedBoard","PackSeed","PackSequence","SeenDeathKnightTips","RegularArenaLifetimeWins"})
                if(!ValidScalar(node.SelectSingleNode(field),false,IsInt)) { bad("invalid "+field); return profileError; }
            if(!ValidScalar(node.SelectSingleNode("SelectedCardBack"),true,IsInt)) { bad("invalid SelectedCardBack"); return profileError; }
            foreach(string field in new[]{"DustBalance","CraftSequence","PurchaseSequence","NextCustomDeckId"})
                if(!ValidScalar(node.SelectSingleNode(field),false,IsLong)) { bad("invalid "+field); return profileError; }
            foreach(string field in new[]{"UndergroundArenaRating","RegularArenaRating"})
                if(!ValidScalar(node.SelectSingleNode(field),false,IsFiniteNumber)) { bad("invalid "+field); return profileError; }
            foreach(string field in new[]{"ClassicCasualRating","WildCasualRating","CasualRating"})
                if(!ValidScalar(node.SelectSingleNode(field),true,IsFiniteNumber)) { bad("invalid "+field); return profileError; }
            foreach(string field in new[]{"SeenMassPackTooltip","SeenRemoveCardTip"})
                if(!ValidScalar(node.SelectSingleNode(field),false,IsBool)) { bad("invalid "+field); return profileError; }
            // The game maps a null or empty tier id to Standard (GrindTiers.Find), so a missing element, an empty
            // one and a nil one are all valid; an unknown id still is not. Whitespace-only text is preserved by the
            // load above, so it reads exactly as the game reads it: an unknown tier id, an unreadable save.
            var grindNode=node.SelectSingleNode("GrindTier");
            if(!ValidScalar(grindNode,true,text=>text=="" || KnownGrindTiers.Contains(text))) { bad("invalid GrindTier"); return profileError; }
            var diffNode=node.SelectSingleNode("NpcDifficulty");
            if(!ValidScalar(diffNode,false,SelectableNpcDifficulties.Contains)) { bad("invalid NpcDifficulty"); return profileError; }
            // UnopenedPacks (LocalProfileData.UnopenedPacksXml plus the checks in LocalProfile.ValidateCurrent and
            // LocalShop.ValidateV10): an element with no child elements is a scalar count read with int.Parse
            // (whitespace and a leading sign accepted, empty or whitespace is 0), one with children must hold only
            // <Pack> rows of exactly PackType+Count. The game refuses a count or row Count below 0 or above 1000000,
            // a non-zero count on a Version >= 10 save, a blank PackType (never a stored type), two rows sharing a
            // PackType, and rows whose Counts sum above 1000000.
            var packs=node.SelectSingleNode("UnopenedPacks");
            if(packs!=null) {
                if(!CheckNil(packs,out bool packsNil)) { bad("invalid UnopenedPacks"); return profileError; }
                if(!packsNil) {
                    var rows=packs.SelectNodes("*");
                    if(rows.Count==0) {
                        int scalar;
                        if(!string.IsNullOrWhiteSpace(packs.InnerText)
                            && (!IsInt(packs.InnerText) || (scalar=int.Parse(packs.InnerText,System.Globalization.CultureInfo.InvariantCulture))<0
                                || scalar>1000000 || (version>=10 && scalar!=0))) { bad("invalid UnopenedPacks"); return profileError; }
                    } else {
                        var seen=new HashSet<string>(StringComparer.Ordinal); long sum=0;
                        foreach(XmlNode row in rows) {
                            var type=row.SelectSingleNode("PackType"); var count=row.SelectSingleNode("Count");
                            if(row.Name!="Pack" || row.SelectNodes("*").Count!=2 || type==null || count==null
                                || !ValidScalar(type,false,text=>!string.IsNullOrWhiteSpace(text))
                                || !CheckNil(count,out bool countNil) || countNil || count.SelectNodes("*").Count!=0 || !IsInt(count.InnerText)) { bad("invalid UnopenedPacks"); return profileError; }
                            int c=int.Parse(count.InnerText,System.Globalization.CultureInfo.InvariantCulture);
                            if(c<0 || c>1000000 || !seen.Add(type.InnerText)) { bad("invalid UnopenedPacks"); return profileError; }
                            sum+=c;
                        }
                        if(sum>1000000) { bad("invalid UnopenedPacks"); return profileError; }
                    }
                }
            }
            foreach(string field in new[]{"OwnedCoins","FavoriteCoins","OwnedCardBacks","FavoriteCardBacks","OwnedBoards"}) {
                var list=node.SelectSingleNode(field);
                if(list==null) continue;
                if(!CheckNil(list,out bool listNil)) { bad("invalid "+field); return profileError; }
                if(listNil) continue;
                foreach(XmlNode item in list.SelectNodes("*"))
                    if(item.NamespaceURI!="" || item.Name!="int" || !CheckNil(item,out bool itemNil) || itemNil
                        || item.SelectNodes("*").Count!=0 || !IsInt(item.InnerText)) { bad("invalid "+field); return profileError; }
            }
            // Mandatory V13+ progression/deck-library invariants required by LocalProfile.Validate (ClassXp for all 11
            // heroes and NextCustomDeckId >= FirstAllocatedCustomDeckId).
            if(version>=13) {
                var deckIdNode=node.SelectSingleNode("NextCustomDeckId");
                long nextDeckId;
                if(deckIdNode==null || !long.TryParse(deckIdNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out nextDeckId)
                    || nextDeckId<910000010L || nextDeckId==long.MaxValue) { bad("invalid NextCustomDeckId"); return profileError; }
                var classXpNode=node.SelectSingleNode("ClassXp");
                if(classXpNode==null || !CheckNil(classXpNode,out bool xpNil) || xpNil) { bad("invalid ClassXp"); return profileError; }
                var heroes=new HashSet<string>(StringComparer.Ordinal);
                foreach(XmlNode row in classXpNode.SelectNodes("*")) {
                    if(row.NamespaceURI!="" || row.Name!="LocalClassXp") { bad("invalid ClassXp"); return profileError; }
                    string hero=row.SelectSingleNode("Hero")?.InnerText;
                    // Xp is a plain int field: a row without an <Xp> element reads as 0 and is valid, while a nil or
                    // non-integer Xp makes the save unreadable and a negative one is refused.
                    var xpNode=row.SelectSingleNode("Xp");
                    int xp=0;
                    if(hero==null || !RequiredHeroes.Contains(hero) || !heroes.Add(hero)
                        || (xpNode!=null && (!CheckNil(xpNode,out bool xpFieldNil) || xpFieldNil || xpNode.SelectNodes("*").Count!=0
                            || !int.TryParse(xpNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out xp)))
                        || xp<0) { bad("invalid ClassXp"); return profileError; }
                }
                if(heroes.Count!=RequiredHeroes.Count) { bad("invalid ClassXp"); return profileError; }
            }
            var rewardNode=node.SelectSingleNode("PendingRewardPresentationId");
            if(version>=5 && rewardNode!=null) {
                if(!CheckNil(rewardNode,out bool rewardNil) || rewardNil || rewardNode.SelectNodes("*").Count!=0
                    || string.IsNullOrWhiteSpace(rewardNode.InnerText)) { bad("invalid PendingRewardPresentationId"); return profileError; }
            }
            ValidateProfileChildren(node,"LocalProfileData",bad);
            if(profileError!=null) return profileError;
            // The typed pack ledger (LocalShop.ValidateV10): every profile of Version >= 10 carries a non-empty list of
            // distinct rows, exactly one of them LEGACY, a STANDARD row (FairPackRules' stored list always contains it),
            // whose counters obey the pity rules and whose PacksOpened sum fits under PackSequence. PackType values
            // beyond LEGACY/CLASSIC/WILD are accepted as they are: the pack catalogue lives inside the plugin assembly,
            // which the launcher cannot read.
            if(version>=10) {
                var ledger=node.SelectSingleNode("PackCounters");
                if(ledger==null || !CheckNil(ledger,out bool ledgerNil) || ledgerNil || ledger.SelectNodes("*").Count==0) { bad("invalid PackCounters"); return profileError; }
                var seqNode=node.SelectSingleNode("PackSequence");
                long sequence=0, opened=0;
                if(seqNode!=null && !long.TryParse(seqNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out sequence)) { bad("invalid PackCounters"); return profileError; }
                var types=new HashSet<string>(StringComparer.Ordinal); bool sawLegacy=false, sawStandard=false;
                foreach(XmlNode row in ledger.SelectNodes("*")) {
                    var type=row.SelectSingleNode("PackType");
                    if(type==null || !CheckNil(type,out bool typeNil) || typeNil || type.SelectNodes("*").Count!=0
                        || string.IsNullOrWhiteSpace(type.InnerText) || !types.Add(type.InnerText)) { bad("invalid PackCounters"); return profileError; }
                    sawLegacy|=type.InnerText=="LEGACY"; sawStandard|=type.InnerText=="STANDARD";
                    int packsOpened=0, sinceLegendary=0, sinceEpic=0; bool firstLegendary=false;
                    var counters=row.SelectSingleNode("Counters");
                    if(counters!=null) {
                        // A row without a <Counters> element deserializes as all-zero counters (a field initializer in
                        // the game), and a nil one reads as a freshly constructed zero object, so both are valid; a nil
                        // element with children reads its children like any other.
                        var o=counters.SelectSingleNode("PacksOpened"); var l=counters.SelectSingleNode("PacksSinceLegendary"); var e=counters.SelectSingleNode("PacksSinceEpic"); var f=counters.SelectSingleNode("FirstLegendaryReceived");
                        if((o!=null && !int.TryParse(o.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out packsOpened))
                            || (l!=null && !int.TryParse(l.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out sinceLegendary))
                            || (e!=null && !int.TryParse(e.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out sinceEpic))
                            || (f!=null && !IsBool(f.InnerText))) { bad("invalid PackCounters"); return profileError; }
                        if(f!=null) firstLegendary=IsBool(f.InnerText) && (f.InnerText.Trim()=="true" || f.InnerText.Trim()=="1");
                        if(packsOpened<0 || sinceLegendary<0 || sinceEpic<0 || sinceLegendary>packsOpened || sinceEpic>packsOpened
                            || (!firstLegendary && sinceLegendary!=packsOpened) || (firstLegendary && sinceLegendary>=packsOpened)) { bad("invalid PackCounters"); return profileError; }
                    }
                    opened+=packsOpened;
                }
                if(!sawLegacy || !sawStandard || opened>sequence) { bad("invalid PackCounters"); return profileError; }
            }
            // The mandatory LocalMatchRecord fields the game refuses a save without (plugin/LocalProfile.ValidateMatch,
            // ValidateTerminal, ValidateMatchList and LocalEconomy.ValidateFacts): a Pending interrupted match or a
            // settled Matches row missing or mis-typing one makes the save unreadable, while a valid Pending record
            // still reads as idle (#149). Mirrored here: the reward-version gate (1, 2 or rolled 4..7, rolled-only on a
            // CurrentVersion save), RewardFacts ranges, the pending zero-fields record, the terminal checks, and the
            // nullable coin/NPC/class fields. Gold, BonusGold, PackReward and DustReward of rolled records are
            // recomputed by the game from its random roll, so the launcher does NOT re-derive them, and arena records
            // (ArenaRules.IsArena) are not checked either.
            if(version>=13) {
                bool MatchName(string text) { if(text==null || text.Length>64) return false; foreach(char c in text) if(char.IsControl(c)) return false; return !string.IsNullOrWhiteSpace(text); }
                bool MatchDate(XmlNode field,bool utc) => field!=null && CheckNil(field,out bool nil) && !nil && field.SelectNodes("*").Count==0 && field.InnerText.Length<=64
                    && DateTimeOffset.TryParse(field.InnerText,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out var date) && (!utc || date.Offset==TimeSpan.Zero);
                // A bool leaf the serializer accepts: "true"/"false"/"1"/"0" after trimming; true is "true" or "1".
                bool BoolText(string text) { string t=text.Trim(); return t=="true" || t=="1"; }
                var matchIds=new HashSet<string>(StringComparer.Ordinal);
                bool MatchOk(XmlNode row,bool pending,int profileVersion) {
                    const int CurrentSaveVersion=23; // plugin/LocalProfile.cs CurrentVersion
                    const int RolledFrom=4, RolledTo=7;
                    var id=row.SelectSingleNode("Id");
                    if(id==null || !CheckNil(id,out bool idNil) || idNil || id.SelectNodes("*").Count!=0
                        || !Guid.TryParse(id.InnerText,out _) || !matchIds.Add(id.InnerText)) return false;
                    foreach(string field in new[]{"Deck","Opponent"}) {
                        var text=row.SelectSingleNode(field);
                        if(text==null || !CheckNil(text,out bool textNil) || textNil || text.SelectNodes("*").Count!=0 || !MatchName(text.InnerText)) return false;
                    }
                    if(!MatchDate(row.SelectSingleNode("StartedUtc"),false)) return false;
                    var first=row.SelectSingleNode("FirstPlayer");
                    int firstPlayer=0;
                    if(first!=null && (!CheckNil(first,out bool firstNil) || firstNil || first.SelectNodes("*").Count!=0
                        || !int.TryParse(first.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out firstPlayer)
                        || (firstPlayer!=1 && firstPlayer!=2))) return false;
                    var seed=row.SelectSingleNode("Seed");
                    if(seed!=null && (!CheckNil(seed,out bool seedNil) || seedNil || seed.SelectNodes("*").Count!=0
                        || !int.TryParse(seed.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int value) || value<0)) return false;
                    // SettledUtc: whenever a value is present at all (empty or nil reads as "") the record must be
                    // settled and carry a parseable UTC date; a missing element reads as null and is fine for either.
                    var settled=row.SelectSingleNode("SettledUtc");
                    if(settled!=null && (!CheckNil(settled,out bool settledNil) || settledNil || settled.SelectNodes("*").Count!=0
                        || pending || !MatchDate(settled,true))) return false;
                    var result=row.SelectSingleNode("Result");
                    if(pending) { if(result!=null && (!CheckNil(result,out bool resultNil) || !resultNil && result.InnerText!="")) return false; }
                    else if(result==null || !CheckNil(result,out bool terminalNil) || terminalNil
                        || !(result.InnerText=="Won" || result.InnerText=="Lost" || result.InnerText=="Tied" || result.InnerText=="Abandoned")) return false;
                    string resultText=result?.InnerText;
                    var turnsNode=row.SelectSingleNode("Turns");
                    int turns=0;
                    if(turnsNode!=null && (!CheckNil(turnsNode,out bool turnsNil) || turnsNil || turnsNode.SelectNodes("*").Count!=0
                        || !int.TryParse(turnsNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out turns))) return false;
                    var concededNode=row.SelectSingleNode("Conceded");
                    bool conceded=false;
                    if(concededNode!=null && (!CheckNil(concededNode,out bool concededNil) || concededNil || concededNode.SelectNodes("*").Count!=0
                        || !IsBool(concededNode.InnerText))) return false;
                    else if(concededNode!=null) conceded=BoolText(concededNode.InnerText);
                    var goldNode=row.SelectSingleNode("Gold");
                    int gold=0;
                    if(goldNode!=null && (!CheckNil(goldNode,out bool goldNil) || goldNil || goldNode.SelectNodes("*").Count!=0
                        || !int.TryParse(goldNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out gold))) return false;
                    var bonusNode=row.SelectSingleNode("BonusGold");
                    int bonusGold=0;
                    if(bonusNode!=null && (!CheckNil(bonusNode,out bool bonusNil) || bonusNil || bonusNode.SelectNodes("*").Count!=0
                        || !int.TryParse(bonusNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out bonusGold))) return false;
                    var packRewardNode=row.SelectSingleNode("PackReward");
                    bool packReward=false;
                    if(packRewardNode!=null && (!CheckNil(packRewardNode,out bool packRewardNil) || packRewardNil || packRewardNode.SelectNodes("*").Count!=0
                        || !IsBool(packRewardNode.InnerText))) return false;
                    else if(packRewardNode!=null) packReward=BoolText(packRewardNode.InnerText);
                    var dustNode=row.SelectSingleNode("DustReward");
                    int dustReward=0;
                    if(dustNode!=null && (!CheckNil(dustNode,out bool dustNil) || dustNil || dustNode.SelectNodes("*").Count!=0
                        || !int.TryParse(dustNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out dustReward))) return false;
                    // RewardVersion must be present and 1, 2 or rolled (4..7); a CurrentVersion save carries rolled only.
                    var rewardVersionNode=row.SelectSingleNode("RewardVersion");
                    int rewardVersion=0;
                    if(rewardVersionNode==null || !CheckNil(rewardVersionNode,out bool rewardVersionNil) || rewardVersionNil
                        || rewardVersionNode.SelectNodes("*").Count!=0
                        || !int.TryParse(rewardVersionNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out rewardVersion)
                        || (rewardVersion!=1 && rewardVersion!=2 && (rewardVersion<RolledFrom || rewardVersion>RolledTo))
                        || (profileVersion>=CurrentSaveVersion && (rewardVersion<RolledFrom || rewardVersion>RolledTo))) return false;
                    // RewardFacts (LocalEconomy.ValidateFacts): a missing element reads as null and the game throws; a
                    // nil one (or missing children) is the all-defaults object. Each present child must be a non-nil
                    // int leaf in its range, otherwise it keeps its default (0, 0, 30, 0, 0).
                    var facts=row.SelectSingleNode("RewardFacts");
                    if(facts==null || !CheckNil(facts,out bool factsNil)) return false;
                    int distinct=0, enemies=0, minHealth=30, activeTurns=0, playMs=0; bool factsBad=false;
                    foreach(var range in new[]{(Name:"DistinctCardsPlayed",Lo:0,Hi:1000000,Slot:0),(Name:"EnemyMinionsDefeated",Lo:0,Hi:1000000,Slot:1),
                        (Name:"MinimumHealth",Lo:0,Hi:30,Slot:2),(Name:"ActiveTurns",Lo:0,Hi:5,Slot:3),(Name:"PlayMilliseconds",Lo:0,Hi:540000,Slot:4)}) {
                        var f=facts.SelectSingleNode(range.Name);
                        if(f==null || !CheckNil(f,out bool fNil) || fNil || f.SelectNodes("*").Count!=0
                            || !int.TryParse(f.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int fact)
                            || fact<range.Lo || fact>range.Hi) { if(f!=null) { factsBad=true; break; } }
                        else if(range.Slot==0) distinct=fact; else if(range.Slot==1) enemies=fact;
                        else if(range.Slot==2) minHealth=fact; else if(range.Slot==3) activeTurns=fact; else playMs=fact;
                    }
                    if(factsBad) return false;
                    var tier=row.SelectSingleNode("GrindTier");
                    if(tier!=null && (!CheckNil(tier,out bool tierNil) || tier.SelectNodes("*").Count!=0
                        || !tierNil && tier.InnerText!="" && !KnownGrindTiers.Contains(tier.InnerText))) return false;
                    var hero=row.SelectSingleNode("DeckHero");
                    if(hero!=null && (!CheckNil(hero,out bool heroNil) || hero.SelectNodes("*").Count!=0 || !RequiredHeroes.Contains(hero.InnerText))) return false;
                    var coinNode=row.SelectSingleNode("CosmeticCoin");
                    int? coin=null;
                    if(coinNode!=null) {
                        if(!CheckNil(coinNode,out bool coinNil) || coinNode.SelectNodes("*").Count!=0) return false;
                        int cv=0;
                        if(!coinNil && (!int.TryParse(coinNode.InnerText,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out cv)
                            || cv<=0 || cv>=10000000)) return false;
                        if(!coinNil) coin=cv;
                    }
                    var coinIdNode=row.SelectSingleNode("CosmeticCoinCardId");
                    if(coinIdNode!=null && (!CheckNil(coinIdNode,out bool coinIdNil) || coinIdNil || coinIdNode.SelectNodes("*").Count!=0
                        || !coin.HasValue || coin.Value==1 || !Regex.IsMatch(coinIdNode.InnerText,"^[A-Za-z0-9_]{1,64}$"))) return false;
                    var npcConcededNode=row.SelectSingleNode("NpcConceded");
                    if(npcConcededNode!=null) {
                        if(!CheckNil(npcConcededNode,out bool npcConcededNil)) return false;
                        if(!npcConcededNil) {
                            if(npcConcededNode.SelectNodes("*").Count!=0 || !IsBool(npcConcededNode.InnerText)) return false;
                            if(pending || BoolText(npcConcededNode.InnerText) && (resultText!="Won" || conceded)) return false;
                        }
                    }
                    var npcDiffNode=row.SelectSingleNode("NpcDifficulty");
                    if(npcDiffNode!=null && (!CheckNil(npcDiffNode,out bool npcDiffNil) || npcDiffNil || npcDiffNode.SelectNodes("*").Count!=0
                        || row.SelectSingleNode("NpcId")==null || !(npcDiffNode.InnerText=="easy" || npcDiffNode.InnerText=="medium"))) return false;
                    // A pending record is the zero-fields record the game settles itself; a settled one is checked
                    // terminally. Rolled rewards' payout fields are the game's own recomputation, not re-derived here.
                    if(pending) {
                        if(turns!=0 || gold!=0 || conceded || bonusGold!=0 || packReward || dustReward!=0
                            || (rewardVersion!=2 && (rewardVersion<RolledFrom || rewardVersion>RolledTo))
                            || distinct!=0 || enemies!=0 || minHealth!=30 || activeTurns!=0 || playMs!=0) return false;
                    } else {
                        if(turns<0 || turns>1000000 || (conceded && resultText!="Lost") || activeTurns>turns) return false;
                        if(rewardVersion==1 && (bonusGold!=0 || packReward || distinct!=0 || enemies!=0 || minHealth!=30 || activeTurns!=0 || playMs!=0)) return false;
                    }
                    return true;
                }
                // A nil Pending deserializes as a freshly constructed empty record (never null), exactly like <Pending/>:
                // both are refused as records the game itself throws on.
                var pendingNode=node.SelectSingleNode("Pending");
                if(pendingNode!=null && !MatchOk(pendingNode,true,version)) { bad("invalid Pending record"); return profileError; }
                var matchesNode=node.SelectSingleNode("Matches");
                if(matchesNode!=null) {
                    if(!CheckNil(matchesNode,out bool matchesNil) || !matchesNil && matchesNode.SelectNodes("*").Cast<XmlNode>().Any(row=>!MatchOk(row,false,version)))
                        { bad("invalid Matches record"); return profileError; }
                }
            }
            scan.Count++;
            scan.MinVersion=scan.MinVersion==0?version:Math.Min(scan.MinVersion,version);
            scan.MaxVersion=Math.Max(scan.MaxVersion,version);
            bool allDecks=node.SelectNodes("Purchases/*/RequestId").Cast<XmlNode>().Any(n=>(n.InnerText??"").StartsWith("sandbox:all-decks:",StringComparison.Ordinal));
            bool legendOne=node.SelectNodes("MilestoneCatchUp/Id").Cast<XmlNode>().Any(n=>string.Equals(n.InnerText,"creation:v1",StringComparison.Ordinal));
            bool portraits=HasContent(node.SelectSingleNode("SandboxPortraitGrants"));
            if(allDecks) scan.HasAllDecksReceipts=true;
            if(legendOne) scan.HasLegendOneCreation=true;
            if(portraits) scan.HasSandboxPortraitGrants=true;
            if(allDecks || legendOne || portraits)
                scan.HasSandboxData=true;
            var packNode=node.SelectSingleNode("PackRevealPending");
            // Same scalar-leaf contract as above: the element must exist (a missing one is a save the game would
            // read as a silent default) and be a non-nil boolean leaf, so <PackRevealPending><x>true</x></...> is refused.
            if(packNode==null || !ValidScalar(packNode,false,IsBool)) { bad("unknown pack state"); return profileError; }
            string pack=packNode.InnerText;
            // #149: a stored <Pending> match alone never blocks an update, rollback or restore. The game settles an
            // interrupted match itself on its next start (a real match is booked Abandoned, a debug match dropped:
            // LocalProfile.RecoverInterrupted), and the running game is already refused by the .lock check above.
            // Rewards and pack reveals have no such settle-on-start path, so they still wait for the player.
            if(HasContent(rewardNode)) scan.Pending=scan.Pending??"Match rewards are still waiting. Open the game and collect them first.";
            // The serializer reads "1" or " true " as true too: whatever it reads as a pending reveal waits for the player.
            if(IsBool(pack) && (pack.Trim()=="true" || pack.Trim()=="1")) scan.Pending=scan.Pending??"A pack reveal is still pending. Open the game and finish it first.";
            return profileError;
        }
        static readonly HashSet<string> RequiredHeroes=new HashSet<string>(StringComparer.Ordinal) {
            "HERO_01","HERO_02","HERO_03","HERO_04","HERO_05","HERO_06","HERO_07","HERO_08","HERO_09","HERO_10","HERO_11"
        };
        // The nested typed fields of a profile save, mirroring the XmlSerializer contract of plugin/LocalProfile.cs,
        // LocalShop.cs, LocalAchievements.cs, LocalEconomy.cs, LocalDeckCards.cs, DeckStats.cs, FairPackRules.cs and
        // plugin/arena (add a class's fields here when it gains one). Per-child kinds: k checked above; s a string
        // leaf; i/I, l/L, d/D, b/B scalars (upper case = xsi:nil-able); e:<names> an enum leaf; il/ll int/long
        // lists; sl/lc string lists (lc: item "Card"); pp a List<List<string>>; cards LocalDeckCard-or-string rows;
        // x:<T> one complex child, xl:<T> an array of them. Any other child, duplicate, or non-parseable text is a
        // save the game's serializer would refuse or silently default, so the whole save reads as unreadable.
        static readonly Dictionary<string,string[]> ProfileChildren=new Dictionary<string,string[]>(StringComparer.Ordinal) {
            ["LocalProfileData"]=new[]{"Version k","ArenaRun x:ArenaRun","ClassicArenaRun x:ArenaRun","UndergroundArenaRun x:ArenaRun",
                "UndergroundArenaRating k","RegularArenaRating k","RegularArenaLifetimeWins k","ArenaReceipts xl:ArenaReceipt",
                "ArenaEntryRequestIds sl","GrindTier s","NpcDifficulty s","GoldBalance k","UnopenedPacks k","PackCounters xl:LocalPackProgress",
                "DustBalance k","CraftSequence k","LastCraft x:LocalCraftReceipt","LadderState x:LocalLadderState","LadderRuleVersion k",
                "LadderCalibration x:LocalLadderCalibration","ClassicLadderState x:LocalLadderState","ClassicLadderRuleVersion k",
                "ClassicLadderCalibration x:LocalLadderCalibration","ClassicLegendDeck x:LocalLegendDeck","ClassicCasualRating k",
                "WildLadderState x:LocalLadderState","WildLadderRuleVersion k","WildLadderCalibration x:LocalLadderCalibration",
                "WildLegendDeck x:LocalLegendDeck","WildCasualRating k","CasualRating k","PlayMode s","Achievements x:LocalAchievementState",
                "PendingNonMatchAchievementNoticeId s","DungeonRunFeatUnlocks xl:LocalDungeonRunFeatUnlock",
                "MonsterHuntFeatUnlocks xl:LocalMonsterHuntFeatUnlock","PendingAchievementToastMatchIds sl","CardTokens x:LocalCardTokens",
                "DeckKits xl:LocalDeckKit","Trophies xl:LocalTrophy","LegendDeck x:LocalLegendDeck","MilestoneCatchUp x:LocalMilestoneCatchUp",
                "PurchaseSequence k","Purchases xl:LocalPurchaseReceipt","OwnedRecipes sl","OwnedCoins k","FavoriteCoins k",
                "OwnedCardBacks k","OwnedHeroSkins sl","SandboxPortraitGrants sl","FavoriteCardBacks k","SelectedCardBack k",
                "FavoriteHeroSkins xl:LocalHeroFavorite","OwnedHubThemes sl","SelectedHubTheme s","OwnedBoards k","SelectedBoard k",
                "OwnedPets sl","SelectedPet s","PetProgress xl:LocalPetProgress","PackSeed k","PackSequence k","Collection xl:LocalCardCount",
                "CustomDeck x:LocalCustomDeck","CustomDecks xl:LocalCustomDeck","NextCustomDeckId k","LastPack x:LocalPackResult",
                "PackRevealPending k","PackBatch xl:LocalPackResult","PendingRewardPresentationId k","UnseenCards xl:LocalCardSeen",
                "Welcome x:LocalWelcome","HiddenLoaners sl","SeenMassPackTooltip k","SeenDeathKnightTips k","SeenRemoveCardTip k",
                "Runs xl:LocalRunSlot","CoreScheduleVersion k","CoreGrants xl:LocalCardCount","ClassXp xl:LocalClassXp",
                "Pending x:LocalMatchRecord","Matches xl:LocalMatchRecord","MasteryGrants xl:LocalMasteryGrant",
                "ClassRewardGrants xl:LocalClassRewardGrant","PortraitGrants xl:LocalPortraitGrant"},
            ["ArenaRun"]=new[]{"RunId s","Mode e:Legacy,Regular,Classic,Underground","Seed l","RulesVersion i","GrindTier s",
                "Phase e:None,ChoosingHero,Drafting,Ready,RedraftPending,Redrafting,Editing,RewardPending","HeroOffers sl","Hero s",
                "HeroIndex i","RedraftPicks xl:ArenaPick","DraftedPremiums il","Picks xl:ArenaPick","Deck sl","DeckPremiums il",
                "PremiumsDisabled b","PendingOffers sl","PendingPackages pp","Wins i","Losses i","EntryGold i","EntryRequestId s",
                "Reward x:ArenaReward","Retired b"},
            ["ArenaPick"]=new[]{"Offers sl","Index i","PackageCards sl"},
            ["ArenaReward"]=new[]{"RunId s","Wins i","Gold i","Dust i","PackTypes sl"},
            ["ArenaReceipt"]=new[]{"RunId s","Mode e:Legacy,Regular,Classic,Underground","EntryRequestId s","RulesVersion i",
                "GrindTier s","Wins i","Losses i","Reward x:ArenaReward","Retired b"},
            ["LocalMatchRecord"]=new[]{"Id s","Deck s","DeckHero s","Opponent s","Seed i","FirstPlayer i","StartedUtc s","SettledUtc s",
                "Result s","Turns i","Conceded b","Gold i","RewardVersion i","GrindTier s","BonusGold i","PackReward b",
                "Packs xl:LocalPackCount","DustReward i","Ladder x:LocalLadderReceipt","ClassXpBefore I","ClassXpAfter I",
                "UnlockedCardIds sl","MasteryGrants xl:LocalMasteryGrant","ClassRewardGrants xl:LocalClassRewardGrant",
                "PortraitGrants xl:LocalPortraitGrant","TierRewards xl:LocalTierReward","CosmeticCoin I","CosmeticCoinCardId s","Pet s",
                "PetXpBefore I","PetXpAfter I","PetRules s","PetSmall I","PetMedium I","PetLarge I","PetPacingPercent I",
                "ProgressionRuleVersion i","RewardFacts x:LocalRewardFacts","Unstarted b","DebugScenario b","NpcId s","NpcDeckId s",
                "NpcRating D","NpcConceded B","NpcDifficulty s","PlacementOpponent x:LocalPlacementOpponent","RivalGold i",
                "AchievementContext x:LocalAchievementPendingContext","AchievementEvidenceFingerprint s",
                "AchievementGrants xl:LocalAchievementGrantReceipt","Mode s","Casual x:LocalCasualReceipt",
                "ArenaMode e:Legacy,Regular,Classic,Underground","ArenaRunId s","ArenaWins i","ArenaLosses i",
                "ArenaPlayableRedraftCardId s","ArenaOrphaned b","CardStats x:LocalMatchCardStats","BonusCardId s","BonusCardBackId i",
                "BonusHeroSkinId s"},
            ["LocalCasualReceipt"]=new[]{"RatingBefore d","RatingAfter d","OpponentRating d"},
            ["LocalCardCount"]=new[]{"Premium i","Id s","Count i","Acquired i"},
            ["LocalClassXp"]=new[]{"Hero s","Xp i"},
            ["LocalMasteryGrant"]=new[]{"CardId s","Premium i","Copies i","Wins i","Points i","ThresholdVersion i","MatchId s","GrantedUtc s"},
            ["LocalClassRewardGrant"]=new[]{"Hero s","Level i","CardId s","Premium i","Copies i","ScheduleVersion i","ScheduledCardId s","Dust i","GrantedUtc s"},
            ["LocalPortraitGrant"]=new[]{"GrantedUtc s","Hero s","Kind s","CardId s"},
            ["LocalPackCount"]=new[]{"PackType s","Count i"},
            ["LocalPackProgress"]=new[]{"PackType s","Counters x:FairPackCounters"},
            ["FairPackCounters"]=new[]{"PacksOpened i","PacksSinceLegendary i","PacksSinceEpic i","FirstLegendaryReceived b"},
            ["LocalHeroFavorite"]=new[]{"Class s","HeroCardId s","HeroCardIds sl"},
            ["LocalCraftCard"]=new[]{"CardId s","CountDelta i","AcquiredBefore i","Premium i"},
            ["LocalCraftReceipt"]=new[]{"Sequence l","Op e:Craft,Disenchant,MassDisenchant,Undo,TokenCraft,Upgrade",
                "Cards xl:LocalCraftCard","DustDelta l","TokenRarity E:Common,Rare,Epic,Legendary","TokenDelta i","Undoable b"},
            ["LocalLadderCalibration"]=new[]{"Version i","MatchCount i"},
            ["LocalLadderState"]=new[]{"StarIndex i","Multiplier i","StreakWins i","HiddenRating D","PlacementGames i",
                "BestStarIndex i","LegendReached b","FloorsRewarded sl"},
            ["LocalLadderReceipt"]=new[]{"PlacementRatingAfter D","StarsBefore i","StarsAfter i","MultiplierBefore i","MultiplierAfter i",
                "StreakBefore i","StreakAfter i","RatingBefore D","RatingAfter D","StarsGained i","FloorsReached sl","LegendReached b",
                "LadderRuleVersion i","Outcome s","BestBefore i","BestAfter i","PlacementBefore i","PlacementAfter i","OpponentRating D",
                "StreakBonus b","StoppedAtDiamondFive b"},
            ["LocalCardTokens"]=new[]{"Common i","Rare i","Epic i","Legendary i"},
            ["LocalDeckKit"]=new[]{"Id s","MilestoneId s","GoldCap i","RedeemedPurchaseSequence L"},
            ["LocalTrophy"]=new[]{"Id s","MilestoneId s","MatchId s","Utc s"},
            ["LocalLegendDeck"]=new[]{"MatchId s","DeckName s","Hero s","Cards sl","Sideboards xl:LocalSideboard","Legacy b"},
            ["LocalTierGrant"]=new[]{"Kind e:Pack,Token,DeckKit,CardBack,Trophy,LegendDeck,Recipe,Challengers,Gold","Ref s","Count i"},
            ["LocalTierReward"]=new[]{"MilestoneId s","FirstTime b","OpponentNpcId s","OpponentName s","Grants xl:LocalTierGrant"},
            ["LocalMilestoneCatchUp"]=new[]{"Id s","TierRewards xl:LocalTierReward","Acknowledged b"},
            ["LocalPlacementOpponent"]=new[]{"NpcId s","DeckId s","Rating d"},
            ["LocalPurchaseCard"]=new[]{"CardId s","CountBefore i","CountAfter i","AcquiredBefore i"},
            ["LocalPurchaseGrants"]=new[]{"Packs xl:LocalPackCount","Cards xl:LocalPurchaseCard","RecipeId s","DeckId L","CardBack I",
                "Coin I","HeroSkin s","HubTheme s","Board I","Pet s"},
            ["LocalPurchaseReceipt"]=new[]{"Sequence l","RequestId s","CatalogVersion i","ProductId s","Kind s","Quantity i","GoldPaid i",
                "KitId s","PriceBeforeKit i","Granted x:LocalPurchaseGrants"},
            ["LocalPetProgress"]=new[]{"Pet s","Xp i","RunXp i"},
            ["LocalRewardFacts"]=new[]{"DistinctCardsPlayed i","EnemyMinionsDefeated i","MinimumHealth i","ActiveTurns i","PlayMilliseconds i"},
            ["LocalPackCard"]=new[]{"Id s","DuplicateGold i","AcquiredBefore i","Premium i"},
            ["LocalPackResult"]=new[]{"PoolVersion i","PackType s","PackRuleVersion i","CountersBefore x:FairPackCounters","Cards xl:LocalPackCard"},
            ["LocalCardSeen"]=new[]{"Id s","Premium i","Seen i"},
            ["LocalWelcome"]=new[]{"Version i","PackType s","Packs i","Gold i","Dust i","KitId s","KitGoldCap i","Seen b","Cards xl:LocalOwnedCardGrant"},
            ["LocalOwnedCardGrant"]=new[]{"CardId s","Premium i","Count i","OwnedBefore i"},
            ["LocalCustomDeck"]=new[]{"SourceRecipeId s","Id l","SortOrder l","Name s","Hero s","Sideboards xl:LocalSideboard","Coin I",
                "RandomCoinUseFavorite b","CardBack I","RandomCardBack b","HeroSkin s","RandomHeroUseFavorite b","PetFamily s","PetForm s",
                "RandomPetUseFavorite b","Format s","Cards cards"},
            ["LocalSideboard"]=new[]{"Source s","Cards cards"},
            ["LocalDeckCard"]=new[]{"Id s","Premium i"},
            ["LocalMatchCardStats"]=new[]{"OpponentClass s","Offered lc","Kept lc","Opening lc","Drawn lc","Played lc"},
            ["LocalRunSlot"]=new[]{"Definition s","Run x:LocalRunRecord","FightId s","BonusFightId s","BonusDefeated b","BonusDebugWin b",
                "UnlockedTreasures sl","Wins xl:LocalRunClassWins","ClientFlags xl:LocalRunFlag","RunRewards xl:LocalRunRewardReceipt",
                "CardBacks il","UnshownCardBacks il"},
            ["LocalRunRecord"]=new[]{"DefinitionVersion i","Class s","Hero s","Seed l","Step i","Status s","Deck sl","Passives sl",
                "ChosenBuckets sl","BossesFought sl","Defeated sl","BossesDefeated i","NextBoss s","LostTo s","PendingRewards sl",
                "Offer x:LocalRunOffer","RunEndSeen b","DebugRun b"},
            ["LocalRunOffer"]=new[]{"Kind s","Options xl:LocalRunOption"},
            ["LocalRunOption"]=new[]{"BucketId s","Title s","Cards sl"},
            ["LocalRunClassWins"]=new[]{"Class s","Bosses i","Runs i","DebugRuns i"},
            ["LocalRunFlag"]=new[]{"Subkey i","Values ll"},
            ["LocalRunRewardReceipt"]=new[]{"Id s","Definition s","Class s","Status s","BossesDefeated i","TableVersion i","GrindTier s",
                "Gold i","Dust i","PackTypes sl","Shown b"},
            ["LocalAchievementState"]=new[]{"CatalogVersion i","Unlocks xl:LocalAchievementUnlock",
                "Grants xl:LocalAchievementGrantReceipt","Career x:LocalAchievementCareer"},
            ["LocalAchievementUnlock"]=new[]{"Id s","CatalogVersion i","UnlockedUtc s","Unclaimed b","MatchId s","Provenance s",
                "ToastShown b","Witness x:LocalAchievementWitnessRecord"},
            ["LocalAchievementWitnessRecord"]=new[]{"Kind s","Sequence l","ResolutionId l","CastId l","AttackId l","EntityId i",
                "Incarnation l","Turn i","Value l","Identity s","EntityIds il","BaseCardIds sl"},
            ["LocalAchievementGrantReceipt"]=new[]{"AchievementId s","CatalogVersion i","Gold i","Dust i","StandardPacks i",
                "CardBackId i","HeroSkinId s","LinkedMilestoneId s"},
            ["LocalAchievementCareer"]=new[]{"EligibleWins i","ClassWins xl:LocalAchievementClassWins","PlayedCollectibleBaseCardIds sl",
                "CreditedEnemyMinionDeaths l","DefeatedNpcIds sl","CraftedBaseCardIds sl","CompletedExpansion s",
                "CompletedExpansionCatalogVersion i"},
            ["LocalAchievementClassWins"]=new[]{"Hero s","Wins i"},
            ["LocalAchievementPendingContext"]=new[]{"MatchId s","EligibleWorldMatch b","PersonalDeck b","StartingHero s",
                "StartingHeroClass s","MainDeck xl:LocalAchievementDeckCard","Sideboards xl:LocalAchievementDeckCard",
                "CraftedAndOwnedBaseCardIds sl","QueuedNpcId s","QueuedNpcRating d","QueuedNpcBand s"},
            ["LocalAchievementDeckCard"]=new[]{"BaseCardId s","Copies i","CardType s","CardClass s","BaseCost i","Rarity s","CardSet s","Premium i"},
            ["LocalDungeonRunFeatUnlock"]=new[]{"Id s","UnlockedUtc s","Unclaimed b","Shown b"},
            ["LocalMonsterHuntFeatUnlock"]=new[]{"Id s","UnlockedUtc s","Unclaimed b","Shown b"},
        };
        static bool IsListKind(string kind) => kind=="il" || kind=="ll" || kind=="sl" || kind=="lc" || kind=="pp" || kind=="cards" || kind.StartsWith("xl:",StringComparison.Ordinal);
        static void ValidateProfileChildren(XmlNode node,string type,Func<string,string> bad) {
            var spec=ProfileChildren[type];
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(XmlNode child in node.ChildNodes) {
                if(child.NodeType==XmlNodeType.Whitespace || child.NodeType==XmlNodeType.Comment) continue;
                string kind=spec.FirstOrDefault(t=>t.StartsWith(child.Name+" ",StringComparison.Ordinal));
                if(kind==null) continue; // LocalProfile.ReadFile uses XmlSerializer, which ignores additive optional elements.
                if(child.NamespaceURI!="") { bad("invalid "+child.Name); return; }
                kind=kind.Substring(child.Name.Length+1);
                if(!seen.Add(child.Name)) { bad("duplicate "+child.Name); return; }
                if(kind=="k") continue; // Already validated above (including structured UnopenedPacks and int lists).
                bool xChild=kind.StartsWith("x:",StringComparison.Ordinal);
                bool childNil=false;
                if(!xChild) { if(!CheckNil(child,out childNil)) { bad("invalid "+child.Name); return; } }
                // A nil attribute on a complex element that also has children is ignored: the children are read.
                else if(child is XmlElement xElement && xElement.HasAttribute("nil",XsiNil)) {
                    string raw=xElement.GetAttribute("nil",XsiNil)?.Trim();
                    if(!(raw=="true" || raw=="1" || raw=="false" || raw=="0")) { bad("invalid "+child.Name); return; }
                }
                if(kind=="i") { if(!ValidScalar(child,false,IsInt)) { bad("invalid "+child.Name); return; } }
                else if(kind=="l") { if(!ValidScalar(child,false,IsLong)) { bad("invalid "+child.Name); return; } }
                else if(kind=="d") { if(!ValidScalar(child,false,IsFiniteNumber)) { bad("invalid "+child.Name); return; } }
                else if(kind=="b") { if(!ValidScalar(child,false,IsBool)) { bad("invalid "+child.Name); return; } }
                else if(kind.StartsWith("e:",StringComparison.Ordinal)) {
                    if(childNil || child.SelectNodes("*").Count!=0 || !kind.Substring(2).Split(',').Contains(child.InnerText)) { bad("invalid "+child.Name); return; }
                }
                else if(kind.StartsWith("E:",StringComparison.Ordinal)) {
                    if(childNil) continue;
                    if(child.SelectNodes("*").Count!=0 || !kind.Substring(2).Split(',').Contains(child.InnerText)) { bad("invalid "+child.Name); return; }
                }
                else if(childNil && !xChild) continue; // Nullable scalars, strings and lists allow empty xsi:nil="true"/"1".
                else if(kind=="s") { if(child.SelectNodes("*").Count!=0) { bad("invalid "+child.Name); return; } }
                else if(kind=="I") { if(!ValidScalar(child,true,IsInt)) { bad("invalid "+child.Name); return; } }
                else if(kind=="L") { if(!ValidScalar(child,true,IsLong)) { bad("invalid "+child.Name); return; } }
                else if(kind=="D") { if(!ValidScalar(child,true,IsFiniteNumber)) { bad("invalid "+child.Name); return; } }
                else if(kind=="B") { if(!ValidScalar(child,true,IsBool)) { bad("invalid "+child.Name); return; } }
                else if(kind=="il" || kind=="ll") {
                    foreach(XmlNode item in child.SelectNodes("*"))
                        if(item.NamespaceURI!="" || item.Name!=(kind=="il"?"int":"long") || !CheckNil(item,out bool itemNil) || itemNil
                            || item.SelectNodes("*").Count!=0 || !(kind=="il"?IsInt(item.InnerText):IsLong(item.InnerText))) { bad("invalid "+child.Name); return; }
                }
                else if(kind=="sl" || kind=="lc") {
                    foreach(XmlNode item in child.SelectNodes("*")) {
                        if(item.NamespaceURI!="" || item.Name!=(kind=="sl"?"string":"Card") || !CheckNil(item,out bool itemNil)) { bad("invalid "+child.Name); return; }
                        if(!itemNil && item.SelectNodes("*").Count!=0) { bad("invalid "+child.Name); return; }
                    }
                }
                else if(kind=="pp") {
                    foreach(XmlNode row in child.SelectNodes("*")) {
                        if(row.NamespaceURI!="" || row.Name!="ArrayOfString" || !CheckNil(row,out bool rowNil)) { bad("invalid "+child.Name); return; }
                        if(rowNil) continue;
                        foreach(XmlNode item in row.SelectNodes("*")) {
                            if(item.NamespaceURI!="" || item.Name!="string" || !CheckNil(item,out bool itemNil)) { bad("invalid "+child.Name); return; }
                            if(!itemNil && item.SelectNodes("*").Count!=0) { bad("invalid "+child.Name); return; }
                        }
                    }
                }
                else if(kind=="cards") {
                    foreach(XmlNode item in child.SelectNodes("*")) {
                        if(item.NamespaceURI!="" || !CheckNil(item,out bool itemNil) || itemNil) { bad("invalid "+child.Name); return; }
                        if(item.Name=="string") { if(item.SelectNodes("*").Count!=0) { bad("invalid "+child.Name); return; } }
                        else if(item.Name=="Card") ValidateProfileChildren(item,"LocalDeckCard",bad);
                        else { bad("invalid "+child.Name); return; }
                    }
                }
                else if(xChild) ValidateProfileChildren(child,kind.Substring(2),bad);
                else if(kind.StartsWith("xl:",StringComparison.Ordinal)) {
                    string itemType=kind.Substring(3);
                    foreach(XmlNode item in child.SelectNodes("*")) {
                        if(item.NamespaceURI!="" || item.Name!=itemType || !CheckNil(item,out bool itemNil) || itemNil) { bad("invalid "+child.Name); return; }
                        ValidateProfileChildren(item,itemType,bad);
                    }
                }
            }
        }
    }
    [DataContract] public sealed class BackupManifest
    {
        [DataMember(Name="schema")] public int Schema;
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="from")] public string From;
        [DataMember(Name="utc")] public string Utc;
        [DataMember(Name="saveSchema")] public int SaveSchema;
        [DataMember(Name="files")] public Dictionary<string,string> Files;
        internal bool HasSavePayload => Files.Keys.Any(path=>path.StartsWith("saves/",StringComparison.Ordinal)
            && Saves.IsProfilePath(path.Substring("saves/".Length)));
        internal bool HasAnySaveEntries => Files!=null && Files.Keys.Any(path=>path.StartsWith("saves/",StringComparison.Ordinal));
    }
    [DataContract] internal sealed class SaveRestoreJournal
    {
        [DataMember] public string InstallId, Aside;
        [DataMember] public bool HadSaves, HadConfig;
        // Null (older journals) means the settings move with the saves. False: a profile-only restore leaves them alone.
        [DataMember(Name="restoreConfig", EmitDefaultValue=false)] public bool? RestoreConfig;
        [DataMember] public Dictionary<string,string> Files;
    }
    // Backups live outside the save tree and never write inside it. Replaced trees stay until the player removes them.
    public sealed class Backups
    {
        public const int Keep=3;
        static readonly Regex IdShape=new Regex(@"^\d{8}T\d{9}Z-[0-9A-Za-z.-]{1,64}$",RegexOptions.CultureInvariant);
        readonly string folder;
        public Backups(string root) { folder=Path.Combine(root,"backups"); }
        public string Folder => folder;
        public string PathOf(string id) {
            if(id==null || !IdShape.IsMatch(id) || id.Contains("..")) throw new InvalidOperationException("That backup name is not valid.");
            return Path.Combine(folder,id);
        }
        static void CopyTree(string from,string target,string prefix,Dictionary<string,string> files) {
            if(!Directory.Exists(from)) return;
            foreach(string file in Safety.Tree(from)) {
                string relative=file.Substring(from.Length+1).Replace(Path.DirectorySeparatorChar,'/');
                string destination=Safety.Child(target,prefix+"/"+relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                files[prefix+"/"+relative]=FsOps.CopyHashed(file,destination,CancellationToken.None);
            }
        }
        public string Create(string saveRoot,string clientConfig,string fromVersion)
            => Create(saveRoot,clientConfig,fromVersion,requireProfile:false);
        internal string Create(string saveRoot,string clientConfig,string fromVersion,bool requireProfile) {
            var scan=Saves.Scan(saveRoot);
            DateTime now=DateTime.UtcNow; string id;
            while(true) {
                id=now.ToString("yyyyMMdd'T'HHmmssfff'Z'",System.Globalization.CultureInfo.InvariantCulture)+"-"+(fromVersion??"unknown");
                if(!Directory.Exists(PathOf(id))) break;
                now=now.AddMilliseconds(1);
            }
            string partial=Path.Combine(folder,".partial-"+id), final=PathOf(id);
            FsOps.DeleteTree(partial); Directory.CreateDirectory(partial);
            var manifest=new BackupManifest { Schema=1, Id=id, From=fromVersion, Utc=now.ToString("o"), SaveSchema=scan.MaxVersion, Files=new Dictionary<string,string>() };
            CopyTree(saveRoot,partial,"saves",manifest.Files);
            if(requireProfile && !manifest.HasSavePayload) {
                FsOps.DeleteTree(partial);
                throw new InvalidOperationException(Saves.NoSavePayload);
            }
            CopyTree(clientConfig,partial,"config",manifest.Files);
            if(manifest.Files.Count!=0) Hashes.Verify(partial,manifest.Files);
            Atomic.Save(Path.Combine(partial,"backup.json"),manifest);
            Directory.Move(partial,final);
            Prune();
            return id;
        }
        IEnumerable<string> Ids() => Directory.Exists(folder)
            ? Directory.GetDirectories(folder).Select(Path.GetFileName).Where(n=>IdShape.IsMatch(n) && !n.Contains(".."))
                .OrderByDescending(n=>n,StringComparer.Ordinal)
            : Enumerable.Empty<string>();
        public BackupManifest[] List() => Ids().Select(id=> {
            var manifest=Atomic.TryRead<BackupManifest>(Path.Combine(PathOf(id),"backup.json"));
            return manifest?.Id==id?manifest:null;
        }).Where(m=>m!=null).ToArray();
        internal IEnumerable<BackupManifest> ListVerified() {
            foreach(string id in Ids()) {
                BackupManifest manifest;
                try { manifest=Verified(id); }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { continue; }
                yield return manifest;
            }
        }
        void Prune() {
            foreach(string partial in Directory.GetDirectories(folder,".partial-*")) FsOps.DeleteTree(partial);
            foreach(var old in List().Skip(Keep)) FsOps.DeleteTree(PathOf(old.Id));
        }
        // Would restoring this backup lose nothing? Same relative paths, sizes and hashes for every save. A file that can't be read counts as changed.
        public bool SavesUnchanged(BackupManifest manifest,string saveRoot) {
            const string prefix="saves/";
            try {
                var backedUp=manifest.Files.Where(row=>row.Key.StartsWith(prefix,StringComparison.Ordinal)).ToDictionary(row=>row.Key.Substring(prefix.Length),row=>row.Value,StringComparer.Ordinal);
                if(!Directory.Exists(saveRoot)) return backedUp.Count==0;
                string[] files=Safety.Tree(saveRoot).ToArray();
                if(files.Length!=backedUp.Count) return false;
                string backup=PathOf(manifest.Id);
                foreach(string file in files) {
                    string relative=file.Substring(saveRoot.Length+1).Replace(Path.DirectorySeparatorChar,'/'), hash;
                    if(!backedUp.TryGetValue(relative,out hash) || new FileInfo(file).Length!=new FileInfo(Safety.Child(backup,prefix+relative)).Length || !Safety.Same(Hashes.FileHash(file),hash)) return false;
                }
                return true;
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return false; }
        }
        public BackupManifest Verified(string id) {
            string path=PathOf(id);
            var manifest=Atomic.TryRead<BackupManifest>(Path.Combine(path,"backup.json"));
            if(manifest==null || manifest.Schema!=1 || manifest.Id!=id || manifest.Files==null) throw new InvalidOperationException("That backup is missing or damaged. Nothing was changed.");
            if(manifest.Files.Count!=0) Hashes.Verify(path,manifest.Files);
            return manifest;
        }
    }
    public interface IUpdateHost
    {
        string SaveRoot { get; }
        string IdleProblem(); // Game or Battle.net running. Null when clear.
        // Runs the STAGED launcher's check-client. A verdict or crashed launcher is a result. Throw when the check itself could not run: that is retried.
        Verdict CheckStaged(string stagedApp,string root,string source=null,bool prepared=false);
        IEnumerable<string> RegisteredFolders();
        // True when this process's own image is the app folder's launcher. That file can only be replaced from another process.
        bool RunningFrom(string folder);
        // These start another launcher and return. The caller's process then exits, and the other one waits for that before it touches anything.
        void HandOffSwap(string stagedApp,string version,string source=null,bool acceptWarning=false);
        void HandOffUndo(string helperFolder);
    }
    [DataContract] public sealed class HeldUpdate
    {
        [DataMember(Name="version")] public string Version;
        [DataMember(Name="reason")] public string Reason;
        [DataMember(Name="utc")] public string Utc;
        // Set only after a first start that timed out or crashed: one more try is allowed from this time on. Without it the hold is permanent.
        [DataMember(Name="retryAfter")] public string RetryAfter;
        [DataMember(Name="retries")] public int Retries;
        public bool BlocksAt(DateTime utc) {
            DateTime after;
            return RetryAfter==null || !DateTime.TryParse(RetryAfter,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out after) || utc<after.ToUniversalTime();
        }
    }
    [DataContract] public sealed class SwapMove
    {
        [DataMember(Name="op")] public string Op; // move | copy | keep (a copy that stays until the journal ends: the previous launcher)
        [DataMember(Name="src")] public string Src;
        [DataMember(Name="dst")] public string Dst;
        [DataMember(Name="sha")] public string Sha;
    }
    [DataContract] public sealed class ClientSwap
    {
        [DataMember(Name="started")] public int Started=-1;
        [DataMember(Name="hadBackup")] public bool HadBackup;
    }
    [DataContract] public sealed class SwapJournal
    {
        public const string Planned="planned", Moved="moved", Recorded="recorded", Swapped="swapped", Undoing="undoing";
        [DataMember(Name="schema")] public int Schema;
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="from")] public string From;
        [DataMember(Name="to")] public string To;
        [DataMember(Name="fromSaveSchema")] public int FromSaveSchema;
        [DataMember(Name="toSaveSchema")] public int ToSaveSchema;
        [DataMember(Name="phase")] public string Phase;
        [DataMember(Name="health")] public string Health;
        [DataMember(Name="holdReason")] public string HoldReason;
        [DataMember(Name="holdRetryAfter")] public string HoldRetryAfter;
        [DataMember(Name="retries")] public int Retries;
        // SoloStone.exe is not in Moves. It is replaced in one atomic step, last on the way in and last on the way out.
        [DataMember(Name="exeOld")] public string ExeOld;
        [DataMember(Name="exeNew")] public string ExeNew;
        [DataMember(Name="helper")] public string Helper;
        [DataMember(Name="helperSha")] public string HelperSha;
        [DataMember(Name="started")] public int Started=-1; // Highest move index begun. Moves run strictly in order, so this settles every overlap.
        [DataMember(Name="moves")] public List<SwapMove> Moves;
        [DataMember(Name="before")] public InstallRecord Before;
        [DataMember(Name="after")] public InstallRecord After;
        [DataMember(Name="clientSwap", EmitDefaultValue=false)] public ClientSwap ClientSwap;
    }
    public enum UpdateOutcome { Nothing, Swapped, Held, NeedsConfirmation, Refused, Failed, NewerOffered, NeedsClientUpgrade }
    public sealed class UpdateResult
    {
        public UpdateOutcome Outcome; public string Version, Message; public Verdict Verdict;
    }
    public enum ResumeOutcome { Nothing, HealthPending, Undone, HandedOff }
    // Failed: restore and hold for good. RetryLater: restore, hold a day, and for good the second time. NoEvidence: nothing changes and the check stays pending.
    public enum HealthOutcome { Confirmed, Failed, RetryLater, NoEvidence }
    // Swaps that failed, per version: what keeps a failing update from eating backups and downloads on every start, without ever stopping updates for good.
    [DataContract] public sealed class SwapAttempts
    {
        public const int FailuresBeforeWait=2, WaitHours=24;
        [DataMember(Name="version")] public string Version;
        [DataMember(Name="from")] public string From;
        [DataMember(Name="failures")] public int Failures;
        [DataMember(Name="lastFailedUtc")] public string LastFailedUtc;
        [DataMember(Name="backupId")] public string BackupId;
        // Null when nothing makes it wait. An unreadable time or one in the future (the clock moved) must not stop updates.
        public DateTime? WaitsUntil(DateTime utc) {
            DateTime failed;
            if(Failures<FailuresBeforeWait || !DateTime.TryParse(LastFailedUtc,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out failed)) return null;
            failed=failed.ToUniversalTime();
            return failed<=utc && utc<failed.AddHours(WaitHours)?failed.AddHours(WaitHours):(DateTime?)null;
        }
    }
    [DataContract] public sealed class UpdateNote
    {
        [DataMember(Name="version")] public string Version;
        [DataMember(Name="message")] public string Message;
    }
    // The launcher's own files just changed under it, so the only safe next step is a restart from the app folder.
    public sealed class UpdateRestoredException : InvalidOperationException { public UpdateRestoredException(string message) : base(message) { } }
    public sealed class HealthResult { public bool Restored; public string Message; }
    public enum RollbackOutcome { Done, NoPrevious, NotIdle, SaveSchemaTooNew }
    public sealed class RollbackResult
    {
        public RollbackOutcome Outcome; public string Message, Version; public SaveBackupInfo Backup;
        public bool OffersBackup => Backup!=null;
        public string BackupId => Backup?.Id;
    }
    public sealed class RestoreResult { public string BackupId, MovedAsideTo, Message; }
    public sealed class BackupResult { public string BackupId, BackupDirectory, Message; }
    // What a picker shows about one backup: its id, when it was taken, the release it was taken under, and where it lives.
    public sealed class SaveBackupInfo { public string Id, Utc, From, Path; }
    public static class Health
    {
        public const int ExitRejected=40, ExitCanary=41, ExitHooks=42, ExitSaveSwitch=46, ExitFirewallRefused=47, ExitRefused=48, ExitSetupFailed=49, ExitStartupError=50;
        // Marker wait. The retry comes after a first try that may have timed out on a slow PC, and it is the last one: a second timeout holds that version for good.
        // Waiting five minutes costs that PC nothing, and a game that truly hangs still fails.
        public const int FirstStartSeconds=120, RetryStartSeconds=300;
        // The plugin confirms only after its card check, and that can outlast a slow first start. While it reports a hold it is alive and working, so it gets this long, past its own limit.
        public const int ChecksWaitSeconds=330;
        // #197: while the client is alive and its log still advances (a first boot doing BepInEx extraction or
        // an antivirus scan), the marker wait extends to this bound instead of killing a slow healthy start.
        public const int SlowStartSeconds=600;
        // The extension lasts only this long past the log's last change: a log that writes even once a second
        // keeps the wait alive, and one that stopped ends it promptly instead of holding the full cap.
        public const int SlowQuietSeconds=3;
        // Health means the mod loaded: the plugin's marker. Its save picker can wait for a person, so a bound save is not part of it.
        // 40 and 42: the mod itself failed. A timeout, a startup error (50) or any other crash may be this machine: restore, wait a day, try once more.
        // Exit 0 means the player closed it. 41, 46, 47 and 48 are the plugin refusing this launch, and 49 a full disk or bad save, which say nothing about the release.
        public static HealthOutcome Classify(bool pluginConfirmed,bool markerTimedOut,int? exitCode) {
            if(pluginConfirmed) return HealthOutcome.Confirmed;
            if(markerTimedOut) return HealthOutcome.RetryLater;
            if(exitCode==null || exitCode==0 || exitCode==ExitCanary || exitCode==ExitSaveSwitch || exitCode==ExitFirewallRefused || exitCode==ExitRefused || exitCode==ExitSetupFailed) return HealthOutcome.NoEvidence;
            return exitCode==ExitRejected || exitCode==ExitHooks?HealthOutcome.Failed:HealthOutcome.RetryLater;
        }
    }
    // A launcher started mid-swap has lost its config and may have lost libraries. Its first job is Resume, which needs none of them and hands off to a staged launcher,
    // whose folder is whole. Should anything load a library before that, this finds it: beside the exe, or where the journal says it moved.
    public static class MovedLibraries
    {
        public static string Find(string ownFolder,string simpleName) {
            if(simpleName.IndexOfAny(new[]{'/','\\',':'})>=0 || simpleName.EndsWith(".resources",StringComparison.OrdinalIgnoreCase)) return null;
            string file=simpleName+".dll", beside=Path.Combine(ownFolder,file);
            if(File.Exists(beside)) return beside;
            var journal=Atomic.TryRead<SwapJournal>(Path.Combine(Path.GetDirectoryName(ownFolder),"updates","journal.json"));
            if(journal?.Moves==null || journal.Before==null || string.IsNullOrEmpty(journal.Before.Root)) return null;
            string app=Path.Combine(journal.Before.Root,"app"), releases=Path.Combine(journal.Before.Root,"releases");
            var move=journal.Moves.FirstOrDefault(row=>row.Op=="move" && !string.IsNullOrEmpty(row.Src) && !string.IsNullOrEmpty(row.Dst) && Safety.Same(row.Src,Path.Combine(app,file)));
            if(move==null || !Safety.Within(Path.GetFullPath(move.Dst),releases) || !File.Exists(move.Dst) || !Safety.Same(Hashes.FileHash(move.Dst),move.Sha)) return null;
            return move.Dst;
        }
    }
    public sealed class UpdateEngine
    {
        public const long MaxUnpacked=2L*1024*1024*1024; public const int MaxEntries=5000;
        const int MaxManifestBytes=1024*1024;
        const int MaxJournalBytes=2*1024*1024;
        const int MinSupportedSaveVersion=13;
        internal int? MaxSaveSchema { get; set; }
        readonly string root; readonly IUpdateHost host; readonly Action<string> progress;
        public Action<string> Fault; // Crash-point hook for tests. Never set in production.
        internal long? FreeClientBytes { get; set; } // Tests only.
        public Func<string,string,bool> SameVolume=DefaultSameVolume;
        public Func<string,bool> IsMountPoint=DefaultIsMountPoint;
        // A directory that is itself a mount point (including a Linux bind mount) cannot be moved aside by rename(2),
        // which fails with EBUSY after a journal is published. Detect mount points before staging or journaling.
        internal static bool DefaultIsMountPoint(string path) {
            if(string.IsNullOrEmpty(path)) return false;
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            if(string.IsNullOrEmpty(full)) return true;
            if(Path.DirectorySeparatorChar=='\\') return false;
            try {
                if(File.Exists("/proc/self/mountinfo") && IsMountedInInfo(full,File.ReadLines("/proc/self/mountinfo"))) return true;
            } catch(IOException) { } catch(UnauthorizedAccessException) { }
            try {
                foreach(var drive in DriveInfo.GetDrives()) {
                    string mount=drive.RootDirectory.FullName.TrimEnd('/');
                    if(mount.Length>0 && (mount==full || mount.StartsWith(full+"/",StringComparison.Ordinal))) return true;
                }
            } catch(IOException) { } catch(UnauthorizedAccessException) { }
            return false;
        }
        internal static bool IsMountedInInfo(string full,IEnumerable<string> lines) {
            string prefix=full+"/";
            foreach(string line in lines) {
                string[] fields=line.Split(' ');
                if(fields.Length<=4) continue;
                string mount=UnescapeMountPath(fields[4]).TrimEnd('/');
                if(mount==full || mount.StartsWith(prefix,StringComparison.Ordinal)) return true;
            }
            return false;
        }
        static string UnescapeMountPath(string value) =>
            Regex.Replace(value,@"\\([0-7]{3})",m=>((char)Convert.ToInt32(m.Groups[1].Value,8)).ToString());
        // On macOS/Linux, Path.GetPathRoot is "/" even across separate volumes (e.g. /Volumes/...). Probing a
        // temporary rename between the source and destination directories checks the real mount boundary before
        // publishing a restore journal that Directory.Move could never complete.
        internal static bool DefaultSameVolume(string a,string b) {
            if(Path.DirectorySeparatorChar=='\\') return Safety.Same(Path.GetPathRoot(a),Path.GetPathRoot(b));
            string dirA=ProbeDirectory(a), dirB=ProbeDirectory(b);
            if(dirA==null || dirB==null) return false;
            string name=".solostone-vol-"+Guid.NewGuid().ToString("N");
            string src=Path.Combine(dirA,name), dst=Path.Combine(dirB,name);
            try {
                Directory.CreateDirectory(src);
                Directory.Move(src,dst);
                return true;
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException) { return false; }
            finally {
                try { if(Directory.Exists(src)) Directory.Delete(src); } catch { }
                try { if(Directory.Exists(dst)) Directory.Delete(dst); } catch { }
            }
        }
        static string ProbeDirectory(string path) {
            if(string.IsNullOrEmpty(path)) return null;
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            string parent=Path.GetDirectoryName(full);
            if(!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) return parent;
            return Directory.Exists(full)?full:null;
        }
        public UpdateEngine(string root,IUpdateHost host,Action<string> progress=null) { this.root=Safety.Canonical(root); this.host=host; this.progress=progress??(_=>{}); }
        string App => Path.Combine(root,"app");
        string Updates => Path.Combine(root,"updates");
        string Releases => Path.Combine(root,"releases");
        string JournalPath => Path.Combine(Updates,"journal.json");
        string HeldPath => Path.Combine(root,"state","held.json");
        string AttemptsPath => Path.Combine(root,"state","swap-attempts.json");
        public SwapAttempts Attempts() => Atomic.TryRead<SwapAttempts>(AttemptsPath);
        // A failed swap's whole cost is here. The count must survive whatever the undo does next, and must never itself end the swap's reporting.
        int CountFailure(string version,string from) {
            try {
                var had=Attempts();
                if(from==null) { try { from=InstallRecord.Load(root).ReleaseVersion; } catch(InvalidOperationException) { } } // No journal yet: the launcher's wait compares this with the installed version.
                var attempts=had!=null && had.Version==version && (from==null || had.From==from)?had:new SwapAttempts { Version=version, From=from };
                attempts.Failures++; attempts.LastFailedUtc=DateTime.UtcNow.ToString("o");
                Atomic.Save(AttemptsPath,attempts);
                return attempts.Failures;
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { InstallerLog.Write(root,"The failed-swap count could not be saved: "+e.GetType().Name); return 0; }
        }
        static string WaitWords(int failures) => failures>=SwapAttempts.FailuresBeforeWait?" This was its second failure in a row, so SoloStone waits a day before trying again.":"";
        // One backup per version and release while the saves stand still. Backups keep 3, so a retry on every start would push out the one a rollback needs.
        // Saves played since then need their own: a schema-bump rollback restores this backup, and must not lose that play.
        void BackUpOnce(string version,InstallRecord record,string staged) {
            var had=Attempts();
            var backups=new Backups(root);
            if(had!=null && had.Version==version && had.From==record.ReleaseVersion && had.BackupId!=null) {
                try { if(backups.SavesUnchanged(backups.Verified(had.BackupId),host.SaveRoot)) { Say("Your saves were already backed up for this update."); return; } }
                catch(InvalidOperationException) { } // Gone or damaged: this try needs its own.
            }
            Say("Backing up your saves…");
            string id=backups.Create(host.SaveRoot,ClientConfig(record),record.ReleaseVersion);
            bool same=had!=null && had.Version==version && had.From==record.ReleaseVersion;
            Atomic.Save(AttemptsPath,new SwapAttempts { Version=version, From=record.ReleaseVersion, Failures=same?had.Failures:0, LastFailedUtc=same?had.LastFailedUtc:null, BackupId=id });
        }
        string RecordPath => Path.Combine(root,"install.json");
        string RestoreStage => host.SaveRoot+".solostone-restore";
        string RestoreJournalPath => RestoreStage+".json";
        internal bool RestorePending => File.Exists(RestoreJournalPath) || File.Exists(RestoreStage+".verified");
        string AppExe => Path.Combine(App,"SoloStone.exe");
        string HelperFolder => Path.Combine(Updates,"undo-helper");
        string NotePath => Path.Combine(root,"state","update-note.json");
        public string StagedApp(string version) => Path.Combine(Updates,version,"app");
        public string AssetPath(string version) => Path.Combine(Updates,version,"asset.zip");
        void Point(string label) => Fault?.Invoke(label);
        public bool JournalActive => File.Exists(JournalPath);
        public SwapJournal Journal => Atomic.TryRead<SwapJournal>(JournalPath);
        public HeldUpdate Held() => Atomic.TryRead<HeldUpdate>(HeldPath);
        void Hold(string version,string reason,string retryAfter=null,int retries=0) => Atomic.Save(HeldPath,new HeldUpdate { Version=version, Reason=reason, Utc=DateTime.UtcNow.ToString("o"), RetryAfter=retryAfter, Retries=retries });
        void Say(string message) => progress(message);
        // ---- Stage ----
        static string EntryPath(string unpack,string name) {
            string path=Safety.Child(unpack,name);
            foreach(string part in name.Split('/')) {
                string stem=part.Split('.')[0].ToUpperInvariant();
                if(part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(new[]{'*','?','<','>','|','"'})>=0 || part.Any(char.IsControl)
                    || new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(stem))
                    throw new InvalidOperationException("The update contains an unsafe file name.");
            }
            return path;
        }
        static void Unpack(string zip,string unpack,CancellationToken cancel) {
            long total=0; var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var stream=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
                if(archive.Entries.Count>MaxEntries) throw new InvalidOperationException("The update contains too many files.");
                foreach(var entry in archive.Entries) {
                    cancel.ThrowIfCancellationRequested();
                    string name=entry.FullName;
                    int unixMode=(entry.ExternalAttributes>>16)&0xF000;
                    if(unixMode==0xA000 || (entry.ExternalAttributes&0x400)!=0) throw new InvalidOperationException("The update contains a link, which SoloStone refuses.");
                    bool directory=name.EndsWith("/",StringComparison.Ordinal);
                    string target=EntryPath(unpack,directory?name.Substring(0,name.Length-1):name);
                    if(!seen.Add(name.TrimEnd('/'))) throw new InvalidOperationException("The update lists a file twice.");
                    if(directory) { if(entry.Length!=0) throw new InvalidOperationException("The update is malformed."); Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using(var input=entry.Open())
                    using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        var buffer=new byte[256*1024]; int read;
                        // Entry headers can lie, so the cap counts real bytes.
                        while((read=input.Read(buffer,0,buffer.Length))>0) {
                            total+=read; if(total>MaxUnpacked) throw new InvalidOperationException("The update is larger than SoloStone allows.");
                            output.Write(buffer,0,read);
                        }
                    }
                }
            }
        }
        // Everything here happens in Root\updates, so any refusal leaves the running version untouched.
        public string Stage(string zip,LatestRelease latest,CancellationToken cancel=default(CancellationToken)) {
            if(!NoSwapInProgress) throw new InvalidOperationException("Another update is still finishing. Start SoloStone again.");
            if(!File.Exists(zip) || new FileInfo(zip).Length!=latest.Asset.Size || !Safety.Same(Hashes.FileHash(zip),latest.Asset.Sha256))
                throw new InvalidOperationException("The downloaded update failed its size or hash check.");
            var record=InstallRecord.Load(root);
            string versionFolder=Path.Combine(Updates,latest.Version), staged=StagedApp(latest.Version), unpack=staged+".unpacking";
            if(Directory.Exists(Updates)) foreach(string other in Directory.GetDirectories(Updates)) if(!Safety.Same(other,versionFolder)) FsOps.DeleteTree(other);
            FsOps.DeleteTree(unpack); FsOps.DeleteTree(staged); Directory.CreateDirectory(unpack);
            try {
                Unpack(zip,unpack,cancel);
                CheckStagedFiles(unpack,latest,record);
                Directory.Move(unpack,staged);
            } catch { FsOps.DeleteTree(unpack); throw; }
            return staged;
        }
        static void CheckStagedFiles(string unpack,LatestRelease latest,InstallRecord record) {
            var info=ReleaseInfo.TryRead(unpack);
            if(info==null || info.Version!=latest.Version || info.SaveSchema!=latest.SaveSchema)
                throw new InvalidOperationException("The update's release file does not match its signed manifest.");
            if(!File.Exists(Path.Combine(unpack,"SoloStone.exe"))) throw new InvalidOperationException("The update does not contain the launcher.");
            string payloadJson=Path.Combine(unpack,"payload.json");
            if(!File.Exists(payloadJson)) throw new InvalidOperationException("The update does not contain its mod list.");
            var payload=Json.Read<Payload>(payloadJson);
            string folder=Path.Combine(unpack,"payload"); payload.Verify(folder);
            string prefix=folder+Path.DirectorySeparatorChar;
            var inFolder=Safety.Tree(folder).Select(p=>p.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/')).ToArray();
            if(!new HashSet<string>(inFolder,StringComparer.OrdinalIgnoreCase).SetEquals(payload.Files.Keys))
                throw new InvalidOperationException("The update's mod files do not match its mod list.");
            string problem=PayloadRules.Problem(inFolder,record.Files.Keys);
            if(problem!=null) throw new InvalidOperationException(problem);
            string appPrefix=unpack+Path.DirectorySeparatorChar;
            problem=PayloadRules.AppProblem(Safety.Tree(unpack).Select(p=>p.Substring(appPrefix.Length).Replace(Path.DirectorySeparatorChar,'/')).Where(p=>!p.StartsWith("payload/",StringComparison.Ordinal)));
            if(problem!=null) throw new InvalidOperationException(problem);
        }
        // ---- Apply ----
        // A release waiting for its first start is no obstacle: FinishSwap restores the last good version first, so that stays the rollback target.
        bool NoSwapInProgress => !JournalActive || Journal?.Phase==SwapJournal.Swapped;
        // Runs in the current launcher. It decides, then hands the swap to the new launcher, because a running exe cannot be replaced.
        public UpdateResult Apply(LatestRelease latest,bool acceptWarning,CancellationToken cancel=default(CancellationToken),Action committing=null,string source=null) {
            cancel.ThrowIfCancellationRequested();
            if(!NoSwapInProgress) return new UpdateResult { Outcome=UpdateOutcome.Refused, Version=latest.Version, Message="Another update is still finishing. Start SoloStone again." };
            string staged=StagedApp(latest.Version);
            if(!Directory.Exists(staged)) throw new InvalidOperationException("The update is not staged.");
            var installed=InstallRecord.Load(root);
            if(!SemVer.Valid(installed.ReleaseVersion) || !SemVer.Newer(latest.Version,installed.ReleaseVersion)) throw new InvalidOperationException("SoloStone never installs a version that is not newer.");
            Verdict verdict;
            try { verdict=host.CheckStaged(staged,root); }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { verdict=null; }
            cancel.ThrowIfCancellationRequested();
            if(verdict==null) return new UpdateResult { Outcome=UpdateOutcome.Failed, Version=latest.Version, Message="The new version's client check could not run, so the update waits. SoloStone will try again next time." };
            if(verdict.Kind==VerdictKind.Block && verdict.ClientMismatch && !verdict.RetryRunning) {
                string busy=IdleProblem();
                if(busy!=null) return new UpdateResult { Outcome=UpdateOutcome.Refused, Version=latest.Version, Verdict=verdict, Message=busy };
                if(source==null)
                    return new UpdateResult { Outcome=UpdateOutcome.NeedsClientUpgrade, Version=latest.Version, Verdict=verdict,
                        Message="SoloStone "+latest.Version+" needs an updated Hearthstone copy. Update Hearthstone in Battle.net, quit Battle.net, then check its folder." };
                var plan=PlanClientUpgrade(latest.Version,source);
                if(!plan.Ready || (plan.NeedsWarningConfirmation && !acceptWarning))
                    return new UpdateResult { Outcome=UpdateOutcome.Refused, Version=latest.Version, Verdict=plan.SourceVerdict, Message=plan.Problem??plan.SourceVerdict.Message };
                source=plan.Source;
            } else if(verdict.Kind==VerdictKind.Block) {
                string reason=verdict.Message;
                Hold(latest.Version,reason); FsOps.DeleteTree(Path.Combine(Updates,latest.Version));
                return new UpdateResult { Outcome=UpdateOutcome.Held, Version=latest.Version, Verdict=verdict, Message="SoloStone "+latest.Version+" was held back: "+reason+" Your current version keeps working." };
            }
            else if(source!=null)
                return new UpdateResult { Outcome=UpdateOutcome.Refused, Version=latest.Version, Verdict=verdict, Message="This update no longer requires a new copy. Choose Update now again." };
            if(verdict.Kind==VerdictKind.Warning && !acceptWarning)
                return new UpdateResult { Outcome=UpdateOutcome.NeedsConfirmation, Version=latest.Version, Verdict=verdict, Message=verdict.Message };
            string idle=IdleProblem();
            if(idle!=null) return new UpdateResult { Outcome=UpdateOutcome.Refused, Version=latest.Version, Verdict=verdict, Message=idle };
            committing?.Invoke();
            cancel.ThrowIfCancellationRequested();
            Say("Installing SoloStone "+latest.Version+"…");
            ClearNote(); // From here on only this attempt's result may speak.
            host.HandOffSwap(staged,latest.Version,source,acceptWarning);
            return new UpdateResult { Outcome=UpdateOutcome.Swapped, Version=latest.Version, Verdict=verdict, Message="Installing SoloStone "+latest.Version+". The launcher opens again when it finishes." };
        }
        public ClientUpgradePlan PlanClientUpgrade(string version,string source) {
            if(!SemVer.Valid(version) || !Directory.Exists(StagedApp(version)))
                return new ClientUpgradePlan { Source=source, Problem="The update is no longer staged. Choose Update now again." };
            return ClientUpgrade.Plan(root,source,folder=>host.CheckStaged(StagedApp(version),root,folder),
                host.RegisteredFolders(),host.SaveRoot,new[]{IdleProblem()},true,FreeClientBytes);
        }
        // Runs in the staged launcher once the old one has exited, so nothing here touches a running image.
        // Order: everything else first, then the record, then the atomic exe replace. Until that replace the old launcher is in place and undoes;
        // from then on the new one is in place and finishes. At no step is the shortcut's target missing.
        public UpdateResult FinishSwap(string version,string source=null,bool acceptWarning=false) {
            Func<UpdateOutcome,string,UpdateResult> stop=(outcome,message)=>{ Note(version,message); return new UpdateResult { Outcome=outcome, Version=version, Message=message }; };
            if(!SemVer.Valid(version)) return new UpdateResult { Outcome=UpdateOutcome.Failed, Message="The update's version is not valid." };
            string staged=StagedApp(version);
            var info=ReleaseInfo.TryRead(staged);
            if(info==null || info.Version!=version) { int bad=CountFailure(version,null); return stop(UpdateOutcome.Failed,"The staged update is damaged, so the previous version stayed in place."+WaitWords(bad)); }
            if(!NoSwapInProgress) return stop(UpdateOutcome.Refused,"Another update is still finishing. Start SoloStone again.");
            string idle=IdleProblem();
            if(idle!=null) return stop(UpdateOutcome.Refused,idle);
            SwapJournal journal=null;
            try {
                if(source!=null) {
                    var current=host.CheckStaged(staged,root);
                    if(current.Kind!=VerdictKind.Block || !current.ClientMismatch || current.RetryRunning)
                        return stop(UpdateOutcome.Refused,"The current copy no longer qualifies for this combined update. "+current.Message);
                }
                if(JournalActive) {
                    var pending=LoadJournal();
                    if(source!=null || pending.ClientSwap!=null || CannotDowngrade(pending,out _)) {
                        // Keep the installed pair when the update depends on its client. Also keep it if the earlier
                        // release cannot safely read current saves or the saves could not be checked.
                        string keep=Path.Combine(Releases,pending.From);
                        pending.Health=source!=null || pending.ClientSwap!=null?"kept-client-pair":"kept-incompatible-rollback"; pending.HoldReason=null; pending.HoldRetryAfter=null;
                        if(Directory.Exists(keep)) Atomic.Save(Path.Combine(keep,"rollback.json"),pending);
                        File.Delete(JournalPath);
                    } else {
                        pending.HoldReason=null; pending.HoldRetryAfter=null;
                        // This launcher stays the helper if a kill interrupts the restore. The pending release's own staged files are long gone.
                        pending.Helper=staged; pending.HelperSha=Hashes.FileHash(Path.Combine(staged,"SoloStone.exe"));
                        Undo(pending); Point("pending:restored");
                    }
                }
                var record=InstallRecord.Load(root);
                // Plan refuses first, so an update that cannot apply never spends one of the three kept backups.
                InstallRecord client=null;
                if(source!=null) {
                    ClientFacts facts=null;
                    var plan=ClientUpgrade.Plan(root,source,folder=>{
                        facts=ClientFacts.Read(folder);
                        return host.CheckStaged(staged,root,folder);
                    },host.RegisteredFolders(),host.SaveRoot,new[]{IdleProblem()},true,FreeClientBytes);
                    if(!plan.Ready || (plan.NeedsWarningConfirmation && !acceptWarning))
                        return stop(UpdateOutcome.Refused,plan.Problem??plan.SourceVerdict.Message);
                    ClientUpgrade.VerifyCopy(record.Client,record);
                    if(Directory.Exists(ClientUpgrade.PriorBackup(record)))
                        throw new InvalidOperationException("A previous client backup is still being cleared. Start SoloStone again.");
                    client=ClientUpgrade.PrepareCoupled(record,plan.Source,staged,version,facts,progress);
                    try {
                        ClientUpgrade.VerifyCopy(record.Stage,client);
                        var prepared=host.CheckStaged(staged,root,record.Stage,prepared:true);
                        if(prepared.Kind==VerdictKind.Block || prepared.Provisional || (prepared.Kind==VerdictKind.Warning && !acceptWarning))
                            throw new InvalidOperationException("The prepared copy did not pass the staged release's binding check. "+prepared.Message);
                    } catch {
                        ClientUpgrade.DeleteOwnedCopy(record.Stage,record.InstallId);
                        throw;
                    }
                    idle=IdleProblem();
                    if(idle!=null) {
                        ClientUpgrade.DeleteOwnedCopy(record.Stage,record.InstallId);
                        return stop(UpdateOutcome.Refused,idle);
                    }
                }
                journal=Plan(record,new LatestRelease { Version=version, SaveSchema=info.SaveSchema },staged,client);
                BackUpOnce(version,record,staged);
                Point("backup:done");
                Say("Installing SoloStone "+version+"…");
                Save(journal); Point("phase:"+journal.Phase);
                for(int i=0;i<journal.Moves.Count;i++) {
                    journal.Started=i; Save(journal); Point("start:"+i);
                    Forward(journal.Moves[i]);
                }
                if(journal.ClientSwap!=null) MoveClientForward(journal);
                VerifyForward(journal);
                journal.Phase=SwapJournal.Moved; Save(journal); Point("phase:"+journal.Phase);
                Atomic.Save(RecordPath,journal.After); Point("record:saved");
                ReplaceExe(Path.Combine(staged,"SoloStone.exe"),journal.ExeNew);
                journal.Phase=SwapJournal.Recorded; Save(journal); Point("phase:"+journal.Phase);
                FinishForward(journal);
            } catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                LogFailure("The swap to "+version+" failed",journal,e);
                int failures=CountFailure(version,journal?.From);
                if(journal==null) return stop(UpdateOutcome.Failed,"The update did not install, so the previous version stayed in place. "+FriendlyError(e)+WaitWords(failures));
                if(journal.ClientSwap!=null && Committed(journal))
                    return stop(UpdateOutcome.Failed,"The new release and client are installed. Start SoloStone again to finish the update.");
                Undo(journal);
                return stop(UpdateOutcome.Failed,"The update could not be installed, so the previous version stayed in place. "+FriendlyError(e)+WaitWords(failures));
            }
            ClearNote();
            return new UpdateResult { Outcome=UpdateOutcome.Swapped, Version=version, Message="SoloStone "+version+" is installed." };
        }
        void Note(string version,string message) => Atomic.Save(NotePath,new UpdateNote { Version=version, Message=message });
        public void RecordNote(string version,string message) => Note(version,message);
        // What a helper process had to say, for the launcher window it starts. Kept until the next successful game start.
        public UpdateNote LastNote() => Atomic.TryRead<UpdateNote>(NotePath);
        public void ClearNote() { if(File.Exists(NotePath)) File.Delete(NotePath); }
        // The player's sentence stays plain, so the cause has to be here.
        void LogFailure(string what,SwapJournal journal,Exception e) {
            string at="";
            if(journal?.Moves!=null && journal.Started>=0 && journal.Started<journal.Moves.Count) {
                var move=journal.Moves[journal.Started];
                at=" at move "+journal.Started+" of "+journal.Moves.Count+" ("+move.Op+" "+move.Src+" -> "+move.Dst+", phase "+journal.Phase+")";
            }
            InstallerLog.Write(root,what+at+": "+e.GetType().FullName+" (0x"+e.HResult.ToString("X8")+"): "+e.Message);
        }
        static string FriendlyError(Exception e) => e is InvalidOperationException?e.Message:"A file was busy or could not be changed.";
        string IdleProblem() {
            string busy=host.IdleProblem();
            if(busy!=null) return busy;
            return Saves.Scan(host.SaveRoot).Problem;
        }
        static string ClientConfig(InstallRecord record) => Path.Combine(record.Client,"BepInEx","config");
        SwapJournal Plan(InstallRecord record,LatestRelease latest,string staged,InstallRecord client=null) {
            if(!SemVer.Valid(record.ReleaseVersion)) throw new InvalidOperationException("The installed version is unknown. "+InstallRecord.StartOver);
            if(!SemVer.Newer(latest.Version,record.ReleaseVersion)) throw new InvalidOperationException("SoloStone never installs a version that is not newer.");
            ConfigRepair.ResumeBackup(record);
            record.Payload.Verify(record.Client);
            string oldRelease=Path.Combine(Releases,record.ReleaseVersion);
            FsOps.DeleteTree(oldRelease);
            var payload=Json.Read<Payload>(Path.Combine(staged,"payload.json"));
            var moves=new List<SwapMove>(); SwapMove keepExe=null;
            string appPrefix=App+Path.DirectorySeparatorChar;
            foreach(string file in Safety.Tree(App).OrderBy(p=>p,StringComparer.Ordinal)) {
                string relative=file.Substring(appPrefix.Length).Replace(Path.DirectorySeparatorChar,'/');
                string name=Path.GetFileName(relative);
                if(!relative.Contains("/") && (name.StartsWith("unins",StringComparison.OrdinalIgnoreCase) || name==".solostone-app")) continue;
                var row=new SwapMove { Op="move", Src=file, Dst=Safety.Child(Path.Combine(oldRelease,"app"),relative), Sha=Hashes.FileHash(file) };
                if(!relative.Contains("/") && Safety.Same(name,"SoloStone.exe")) { row.Op="keep"; keepExe=row; } else moves.Add(row);
            }
            // First of all: from here on a copy of the previous launcher exists, whatever happens to the file in place.
            if(keepExe==null) throw new InvalidOperationException("The launcher file is missing. "+InstallRecord.StartOver);
            moves.Insert(0,keepExe);
            if(client==null) foreach(var row in record.Payload.Files.OrderBy(r=>r.Key,StringComparer.Ordinal))
                moves.Add(new SwapMove { Op="move", Src=Safety.Child(record.Client,row.Key), Dst=Safety.Child(Path.Combine(oldRelease,"client"),row.Key), Sha=row.Value.ToUpperInvariant() });
            string stagedPrefix=staged+Path.DirectorySeparatorChar;
            foreach(string file in Safety.Tree(staged).OrderBy(p=>p,StringComparer.Ordinal)) {
                string relative=file.Substring(stagedPrefix.Length).Replace(Path.DirectorySeparatorChar,'/');
                if(Safety.Same(relative,"SoloStone.exe")) continue;
                // Copies, because the launcher doing this runs from the staged folder.
                moves.Add(new SwapMove { Op="copy", Src=file, Dst=Safety.Child(App,relative), Sha=Hashes.FileHash(file) });
            }
            if(client==null) foreach(var row in payload.Files.OrderBy(r=>r.Key,StringComparer.Ordinal)) {
                string target=Safety.Child(record.Client,row.Key);
                if(File.Exists(target) && !record.Payload.Files.Keys.Any(k=>Safety.Same(k,row.Key))) throw new InvalidOperationException("The update would overwrite a file it does not own ("+row.Key+"). Nothing was changed.");
                moves.Add(new SwapMove { Op="copy", Src=Safety.Child(App,"payload/"+row.Key), Dst=target, Sha=row.Value.ToUpperInvariant() });
            }
            var after=client??JsonBytes.Parse<InstallRecord>(JsonBytes.ToBytes(record));
            after.Payload=payload; after.ReleaseVersion=latest.Version;
            return new SwapJournal { Schema=1, Id=Guid.NewGuid().ToString("N"), From=record.ReleaseVersion, To=latest.Version, FromSaveSchema=ReleaseInfo.TryRead(App)?.SaveSchema??0,
                ToSaveSchema=latest.SaveSchema, Phase=SwapJournal.Planned, Started=-1, Moves=moves, Before=record, After=after,
                ClientSwap=client==null?null:new ClientSwap { HadBackup=Directory.Exists(record.Backup) },
                ExeOld=keepExe.Sha, ExeNew=Hashes.FileHash(Path.Combine(staged,"SoloStone.exe")) };
        }
        void Save(SwapJournal journal) => Atomic.Save(JournalPath,journal);
        // One file, idempotent from any crash state of this same move. Plan proved dst was absent, so a wrong dst is our own partial write.
        void MoveFile(string from,string to,string sha,string label) {
            string temp=to+".solostone-tmp", reverseTemp=from+".solostone-tmp";
            // Writable: a crash after the cross-volume copy can leave either temp read-only (File.Copy carries the
            // source's attributes, and client.config is read-only on some machines, #186), and Windows refuses to
            // delete a read-only file, which would stop the undo of an update that never happened.
            Atomic.DeleteWritable(temp);
            Atomic.DeleteWritable(reverseTemp); // A crash may have left it going the other way.
            bool hasFrom=File.Exists(from), hasTo=File.Exists(to);
            if(hasTo && Safety.Same(Hashes.FileHash(to),sha)) {
                if(hasFrom) { Point(label+":drop"); Atomic.DeleteWritable(from); Point(label+":dropped"); }
                return;
            }
            if(!hasFrom || !Safety.Same(Hashes.FileHash(from),sha)) throw new InvalidOperationException("An update file is missing or changed ("+Path.GetFileName(from)+"). "+InstallRecord.StartOver);
            if(hasTo) { Point(label+":clear"); Atomic.DeleteWritable(to); }
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if(SameVolume(from,to)) { Point(label+":rename"); Atomic.Transient(()=>File.Move(from,to)); Point(label+":renamed"); return; }
            Point(label+":copy"); CopyFresh(from,temp); Point(label+":copied");
            if(!Safety.Same(Hashes.FileHash(temp),sha)) { Atomic.DeleteWritable(temp); throw new InvalidOperationException("An update file changed while it was copied."); }
            Atomic.Transient(()=>File.Move(temp,to)); Point(label+":placed"); Atomic.DeleteWritable(from); Point(label+":dropped");
        }
        // DeleteWritable, not an inline clear+delete: a read-only leftover (client.config, #186) must not stop the retry.
        static void CopyFresh(string from,string to) => Atomic.Transient(()=>{ Atomic.DeleteWritable(to); File.Copy(from,to,false); });
        void Forward(SwapMove move) {
            if(move.Op=="move") { MoveFile(move.Src,move.Dst,move.Sha,"move:"+Path.GetFileName(move.Dst)); return; }
            string temp=move.Dst+".solostone-tmp";
            Atomic.DeleteWritable(temp);
            if(File.Exists(move.Dst) && Safety.Same(Hashes.FileHash(move.Dst),move.Sha)) return;
            Atomic.DeleteWritable(move.Dst);
            Directory.CreateDirectory(Path.GetDirectoryName(move.Dst));
            Point("copy:"+Path.GetFileName(move.Dst)); CopyFresh(move.Src,temp); Point("copied:"+Path.GetFileName(move.Dst));
            if(!Safety.Same(Hashes.FileHash(temp),move.Sha)) { Atomic.DeleteWritable(temp); throw new InvalidOperationException("An update file changed while it was copied."); }
            Atomic.Transient(()=>File.Move(temp,move.Dst)); Point("placed:"+Path.GetFileName(move.Dst));
        }
        void Backward(SwapMove move) {
            if(move.Op=="move") { MoveFile(move.Dst,move.Src,move.Sha,"undo:"+Path.GetFileName(move.Src)); return; }
            if(move.Op=="keep") return; // The previous launcher: Undo replaces the exe from this copy last.
            string temp=move.Dst+".solostone-tmp";
            Atomic.DeleteWritable(temp);
            if(File.Exists(move.Dst)) { Point("undo-copy:"+Path.GetFileName(move.Dst)); Atomic.DeleteWritable(move.Dst); Point("undo-copied:"+Path.GetFileName(move.Dst)); }
        }
        void VerifyForward(SwapJournal journal) {
            foreach(var move in journal.Moves)
                if(!File.Exists(move.Dst) || !Safety.Same(Hashes.FileHash(move.Dst),move.Sha)) throw new InvalidOperationException("The new files failed their hash check.");
            if(journal.ClientSwap!=null) ClientUpgrade.VerifyCopy(journal.After.Client,journal.After);
            else journal.After.Payload.Verify(journal.After.Client);
        }
        // One atomic step. Never run by a process whose image is this file: Windows will not replace a running exe.
        void ReplaceExe(string source,string sha) {
            string temp=AppExe+".solostone-new";
            Atomic.DeleteWritable(temp);
            if(File.Exists(AppExe) && Safety.Same(Hashes.FileHash(AppExe),sha)) return;
            Point("exe:copy"); CopyFresh(source,temp); Point("exe:copied");
            if(!Safety.Same(Hashes.FileHash(temp),sha)) { Atomic.DeleteWritable(temp); throw new InvalidOperationException("The launcher file failed its hash check."); }
            Point("exe:replace");
            Atomic.Publish(temp,AppExe); // Antivirus may still hold a file just written, or a process that just exited: Publish waits a moment for both.
            Point("exe:replaced");
        }
        // The whole client stays on its own volume. A directory move either happened or it didn't.
        (string From,string To) ClientMove(SwapJournal journal,int index) {
            var record=journal.Before;
            if(index==0) return (record.Backup,ClientUpgrade.PriorBackup(record));
            if(index==1) return (record.Client,record.Backup);
            return (record.Stage,record.Client);
        }
        void CheckClientSwap(SwapJournal journal,string finishingDelete=null) {
            var current=InstallRecord.ReadRecord(root,"install.json");
            var before=journal.Before;
            if(current.InstallId!=before.InstallId || !Safety.Same(current.Client,before.Client))
                throw new InvalidOperationException("The update journal names another client copy. No files were removed.");
            ClientUpgrade.CheckCoupledPaths(before,journal.After.Source,host.RegisteredFolders(),host.SaveRoot,finishingDelete);
        }
        void MoveClient(string from,string to,string installId) {
            Safety.NoLinks(from); Safety.NoLinks(to);
            if(!Directory.Exists(from) && !File.Exists(from) && Directory.Exists(to) && InstallRecord.OwnsCopy(to,installId)) return;
            if(!Directory.Exists(from) || !InstallRecord.OwnsCopy(from,installId) || Directory.Exists(to) || File.Exists(to))
                throw new InvalidOperationException("The client paths changed during the update. Close SoloStone and start it again.");
            Atomic.Transient(()=>Directory.Move(from,to));
        }
        void MoveClientForward(SwapJournal journal) {
            CheckClientSwap(journal);
            for(int i=journal.ClientSwap.HadBackup?0:1;i<=2;i++) {
                journal.ClientSwap.Started=i; Save(journal); Point("client:start:"+i);
                var move=ClientMove(journal,i);
                MoveClient(move.From,move.To,journal.Before.InstallId); Point("client:moved:"+i);
            }
        }
        void UndoClient(SwapJournal journal) {
            string stage=journal.Before.Stage;
            int first=journal.ClientSwap.HadBackup?0:1;
            CheckClientSwap(journal,journal.ClientSwap.Started<first?stage:null);
            if(journal.ClientSwap.Started>=1 && Directory.Exists(journal.Before.Backup))
                ClientUpgrade.VerifyCopy(journal.Before.Backup,journal.Before);
            for(int i=journal.ClientSwap.Started;i>=first;i--) {
                var move=ClientMove(journal,i);
                // After commit the older backup has been retired. The copy this update replaced is still kept.
                if(i!=0 || Directory.Exists(move.To)) MoveClient(move.To,move.From,journal.Before.InstallId);
                journal.ClientSwap.Started=i-1; Save(journal); Point("client:undone:"+i);
            }
            DeleteClientScratch(stage,journal.Before.InstallId);
        }
        // A kill after deleting the marker can leave an empty owned scratch directory.
        void DeleteClientScratch(string path,string installId) {
            if(Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
            else ClientUpgrade.DeleteOwnedCopy(path,installId);
        }
        void FinishForward(SwapJournal journal) {
            if(journal.ClientSwap!=null) {
                string prior=ClientUpgrade.PriorBackup(journal.Before);
                CheckClientSwap(journal,prior);
                Point("client:retire-prior");
                DeleteClientScratch(prior,journal.Before.InstallId);
                Point("client:retired-prior");
                Atomic.Delete(ClientUpgrade.BackupRecordPath(root));
                Point("client:retired-prior-record");
            }
            string keep=Path.Combine(Releases,journal.From);
            if(Directory.Exists(Releases)) foreach(string old in Directory.GetDirectories(Releases)) if(!Safety.Same(old,keep)) FsOps.DeleteTree(old);
            Point("cleanup:releases");
            TryDelete(Path.Combine(Updates,journal.To),"cleanup:staged"); // The launcher doing this runs from there on the way in. Resume clears it later.
            var held=Held();
            if(held!=null && held.Version==journal.To) { journal.Retries=held.Retries; Save(journal); Point("cleanup:retries"); }
            if(held!=null && SemVer.Valid(held.Version) && !SemVer.Newer(held.Version,journal.To)) { Atomic.Delete(HeldPath); Point("cleanup:held"); }
            Atomic.Delete(AttemptsPath);
            journal.Phase=SwapJournal.Swapped; journal.Health="pending"; Save(journal); Point("phase:"+journal.Phase);
        }
        // Everything back, then the record and hold, then the atomic exe replace. Until that replace the new launcher is in place, and its Resume hands
        // this to a helper again; after it the old one is in place, and only tidying is left, which needs no helper.
        void Undo(SwapJournal journal) {
            if(journal.Phase!=SwapJournal.Undoing) { journal.Phase=SwapJournal.Undoing; Save(journal); Point("phase:"+journal.Phase); }
            if(journal.ClientSwap!=null) UndoClient(journal);
            // Walk back from the last move begun. Saving the index each time keeps a re-run from touching a restored file.
            for(int i=journal.Started;i>=0;i--) {
                Backward(journal.Moves[i]);
                journal.Started=i-1; Save(journal); Point("undone:"+i);
            }
            Point("undo:moved");
            Atomic.Save(RecordPath,journal.Before); Point("undo:record");
            if(journal.HoldReason!=null) { Hold(journal.To,journal.HoldReason,journal.HoldRetryAfter,journal.Retries); Point("undo:held"); }
            var keep=journal.Moves.FirstOrDefault(move=>move.Op=="keep");
            if(keep!=null && !ExeIs(journal.ExeOld)) {
                if(!File.Exists(keep.Dst)) throw new InvalidOperationException("The previous launcher file is gone, so this update can't be undone. "+InstallRecord.StartOver);
                ReplaceExe(keep.Dst,journal.ExeOld);
            }
            string temp=AppExe+".solostone-new";
            Atomic.DeleteWritable(temp);
            Point("undo:exe");
            // Whichever process runs this may be in one of these folders, and Windows will not delete a running exe. Stage and Resume clear leftovers.
            // A version that may be tried again keeps its verified zip, so a retry downloads nothing. Stage unpacks it again, because the helper can't delete all of the folder it runs from.
            TryDelete(journal.HoldReason!=null?Path.Combine(Updates,journal.To):StagedApp(journal.To),"undo:staged"); Point("undo:staged-done");
            TryDelete(Path.Combine(Releases,journal.From),"undo:release"); Point("undo:release-done");
            Atomic.Delete(JournalPath);
        }
        // Restores from a release that may be running right now: the launcher files go to a helper folder, and that copy does the work.
        bool BeginUndo(SwapJournal journal) {
            ConfigRepair.ResumeBackup(journal.After);
            if(!host.RunningFrom(App)) { Undo(journal); return false; }
            string partial=HelperFolder+".partial";
            FsOps.DeleteTree(partial); FsOps.DeleteTree(HelperFolder);
            string prefix=App+Path.DirectorySeparatorChar;
            foreach(string file in Safety.Tree(App)) {
                string relative=file.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/');
                if(relative.StartsWith("payload/",StringComparison.Ordinal) || Path.GetFileName(relative).StartsWith("unins",StringComparison.OrdinalIgnoreCase) || relative==".solostone-app") continue;
                string target=Safety.Child(partial,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string hash=FsOps.CopyHashed(file,target,CancellationToken.None);
                if(!Safety.Same(Hashes.FileHash(target),hash)) throw new InvalidOperationException("The restore helper could not be prepared.");
            }
            Point("helper:copied");
            Directory.Move(partial,HelperFolder);
            journal.Helper=HelperFolder; journal.HelperSha=journal.ExeNew; journal.Phase=SwapJournal.Undoing; Save(journal); Point("helper:ready");
            host.HandOffUndo(HelperFolder);
            return true;
        }
        bool ExeIs(string sha) => File.Exists(AppExe) && Safety.Same(Hashes.FileHash(AppExe),sha);
        // A launcher able to finish a restore: the helper made for it, or the staged launcher of a swap that was cut short. Same code as the journal's writer.
        string HelperFor(SwapJournal journal) {
            Func<string,string,bool> holds=(folder,sha)=>!string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder,"SoloStone.exe")) && Safety.Same(Hashes.FileHash(Path.Combine(folder,"SoloStone.exe")),sha);
            if(holds(journal.Helper,journal.HelperSha)) return journal.Helper;
            return holds(StagedApp(journal.To),journal.ExeNew)?StagedApp(journal.To):null;
        }
        void TryDelete(string folder,string label) {
            try { Point(label); FsOps.DeleteTree(folder); }
            catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
        SwapJournal LoadJournal() {
            var journal=Atomic.TryRead<SwapJournal>(JournalPath);
            if(!ValidJournal(journal)) throw new InvalidOperationException("The update journal is damaged. "+InstallRecord.StartOver);
            return journal;
        }
        // A journal only ever names files in places SoloStone owns.
        bool ValidJournal(SwapJournal journal) {
            if(journal==null || journal.Schema!=1 || journal.Moves==null || journal.Before==null || journal.After==null || !SemVer.Valid(journal.From) || !SemVer.Valid(journal.To)
                || string.IsNullOrEmpty(journal.Before.ClientPath) || journal.Started>=journal.Moves.Count) return false;
            if(journal.ClientSwap!=null && (journal.ClientSwap.Started < -1 || journal.ClientSwap.Started > 2
                || !Safety.Same(journal.Before.Root,root) || !Safety.Same(journal.After.Root,root)
                || !Safety.Same(journal.Before.Client,journal.After.Client) || journal.Before.InstallId!=journal.After.InstallId
                || journal.Before.ReleaseVersion!=journal.From || journal.After.ReleaseVersion!=journal.To)) return false;
            Func<string,bool> owned=path=>!string.IsNullOrEmpty(path) && new[]{App,Releases,Updates,journal.Before.ClientPath}.Any(folder=>Safety.Within(Path.GetFullPath(path),folder));
            return (string.IsNullOrEmpty(journal.Helper) || Safety.Within(Path.GetFullPath(journal.Helper),Updates)) && journal.Moves.All(move=>owned(move.Src) && owned(move.Dst));
        }
        // Committed means the new launcher is in place. From then on the swap only goes forward. An identical exe has no replace, so there the phase decides.
        bool Committed(SwapJournal journal) => journal.Phase==SwapJournal.Recorded || journal.Phase==SwapJournal.Swapped
            || (journal.Phase==SwapJournal.Moved && !Safety.Same(journal.ExeOld,journal.ExeNew) && ExeIs(journal.ExeNew));
        // Runs on every launcher start, and from any other launcher (setup's, uninstall's). Whatever a kill left, one whole version results.
        // A launcher in the app folder never moves files itself: it hands that to one outside it and exits.
        public ResumeOutcome Resume() {
            FinishRestore();
            string temp=JournalPath+".tmp";
            if(File.Exists(temp)) File.Delete(temp);
            if(!File.Exists(JournalPath)) { TryDelete(HelperFolder,"resume:helper"); return ResumeOutcome.Nothing; }
            var journal=LoadJournal();
            // Only setup's launcher or a helper can get here with the exe gone, which takes a power cut or something outside SoloStone.
            if(!File.Exists(AppExe) && (journal.Phase==SwapJournal.Recorded || journal.Phase==SwapJournal.Swapped)) {
                string staged=Path.Combine(StagedApp(journal.To),"SoloStone.exe");
                if(File.Exists(staged) && Safety.Same(Hashes.FileHash(staged),journal.ExeNew)) ReplaceExe(staged,journal.ExeNew);
                else { journal.HoldReason=null; Undo(journal); return ResumeOutcome.Undone; }
            }
            if(journal.Phase==SwapJournal.Swapped) { TryDelete(Path.Combine(Updates,journal.To),"resume:staged"); return ResumeOutcome.HealthPending; }
            if(Committed(journal)) {
                if(journal.Phase!=SwapJournal.Recorded) { journal.Phase=SwapJournal.Recorded; Save(journal); Point("phase:"+journal.Phase); }
                FinishForward(journal); return ResumeOutcome.HealthPending;
            }
            bool tidyOnly=journal.Started<0 && ExeIs(journal.ExeOld);
            if(host.RunningFrom(App) && !tidyOnly) {
                string helper=HelperFor(journal);
                if(helper!=null) { host.HandOffUndo(helper); return ResumeOutcome.HandedOff; }
                if(!ExeIs(journal.ExeOld)) throw new InvalidOperationException("An update was interrupted and its restore files are gone. "+InstallRecord.StartOver);
            }
            Undo(journal);
            return ResumeOutcome.Undone;
        }
        // Runs in the helper process once the launcher that started it has exited.
        public void FinishUndo() {
            if(!File.Exists(JournalPath)) return;
            var journal=LoadJournal();
            if(journal.Phase==SwapJournal.Swapped || Committed(journal) && journal.Phase!=SwapJournal.Undoing) return;
            Undo(journal);
            ClearNote();
        }
        // The helper's whole job. A swap or restore still open would hand off again from the launcher it reopened, and again, so a failure here
        // does not reopen it. The caller's window shows the message; the note and log keep it.
        public void RunHelper(string command,string version,string source=null,bool acceptWarning=false) {
            try {
                if(command=="finish-undo") FinishUndo();
                else Say(FinishSwap(version,source,acceptWarning).Message);
            }
            catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) {
                LogFailure("The helper's "+command+" failed",Journal,e);
                string message="SoloStone could not finish its update. "+FriendlyError(e)+" Close this window, then start SoloStone again to retry. Your saves are safe.";
                Note(version,message); Say(message);
                throw new InvalidOperationException(message,e);
            }
        }
        public void RequireReadableJournal() {
            if(!File.Exists(JournalPath)) return;
            var journal=LoadJournal();
            if(journal.ClientSwap!=null && journal.Phase!=SwapJournal.Swapped)
                throw new InvalidOperationException("The update is still finishing. Start SoloStone again.");
        }
        // ---- Health ----
        public int MarkerSeconds() { var open=File.Exists(JournalPath)?Journal:null; return open!=null && open.Phase==SwapJournal.Swapped && open.Retries>=1?Health.RetryStartSeconds:Health.FirstStartSeconds; }
        public HealthResult ReportHealth(HealthOutcome outcome,string reason) {
            var none=new HealthResult();
            if(outcome==HealthOutcome.NoEvidence || !File.Exists(JournalPath)) return none;
            var journal=LoadJournal();
            if(journal.Phase!=SwapJournal.Swapped) return none;
            if(outcome==HealthOutcome.Confirmed) {
                string keep=Path.Combine(Releases,journal.From);
                journal.Health="confirmed"; journal.HoldReason=null; journal.HoldRetryAfter=null;
                Atomic.Save(Path.Combine(keep,"rollback.json"),journal); Point("health:kept");
                File.Delete(JournalPath);
                ClearNote();
                return none;
            }
            if(journal.ClientSwap!=null) {
                try { CheckClientSwap(journal); ClientUpgrade.VerifyCopy(journal.Before.Backup,journal.Before); }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                    throw new InvalidOperationException("The previous client copy is missing or damaged. SoloStone kept the current release and client together.",e);
                }
            }
            string why=reason??"The game did not start with this version.";
            if(CannotDowngrade(journal,out var scan)) {
                string note=scan.Unreadable!=null
                    ? "SoloStone "+journal.To+" failed its first start ("+why+"), and "+journal.From+" was not restored because a save could not be checked: "+scan.Unreadable
                    : scan.Pending!=null
                    ? "SoloStone "+journal.To+" failed its first start ("+why+"), and "+journal.From+" was not restored because a save could not be checked: "+scan.Pending
                    : "SoloStone "+journal.To+" failed its first start ("+why+"), but "+journal.From+" cannot read your current saves, so "+journal.To+" was kept. Use Rollback in the launcher if you want to restore a pre-update backup.";
                Note(journal.To,note); Say(note);
                return new HealthResult { Restored=false, Message=note };
            }
            journal.HoldReason=why;
            // A slow or unlucky machine gets one more try a day later. Without the wait the restart would apply the same version straight away, for ever.
            journal.HoldRetryAfter=null;
            if(outcome==HealthOutcome.RetryLater && ++journal.Retries<2) journal.HoldRetryAfter=DateTime.UtcNow.AddHours(24).ToString("o");
            // Only in memory so far. The restore saves this as it starts, so a failed helper copy or a kill before then spends no try.
            Point("health:counted");
            BeginUndo(journal);
            return new HealthResult { Restored=true, Message="SoloStone "+journal.To+" failed its first start, so "+journal.From+" is restored." };
        }
        bool CannotDowngrade(SwapJournal journal,out SaveScan scan) {
            scan=Saves.Scan(host.SaveRoot);
            return scan.Unreadable!=null || scan.Pending!=null || journal.FromSaveSchema<scan.MaxVersion;
        }
        // ---- Rollback ----
        static bool MatchesInstalledPair(InstallRecord current,InstallRecord after)
            => current.InstallId==after.InstallId && Safety.Same(current.Client,after.Client)
                && current.ReleaseVersion==after.ReleaseVersion && current.ClientVersion==after.ClientVersion
                && Hashes.SameSet(current.Files,after.Files) && Hashes.SameSet(current.IdentityFiles,after.IdentityFiles)
                && Hashes.SameSet(current.Payload?.Files,after.Payload?.Files);

        SwapJournal PreviousRelease() {
            if(File.Exists(JournalPath)) { var active=LoadJournal(); return active.Phase==SwapJournal.Swapped?active:null; }
            if(!Directory.Exists(Releases) || ClientUpgrade.BackupInfo(root)?.CanRestore==true) return null;
            var current=InstallRecord.Load(root);
            foreach(string folder in Directory.GetDirectories(Releases)) {
                var journal=Atomic.TryRead<SwapJournal>(Path.Combine(folder,"rollback.json"));
                if(!ValidJournal(journal) || !MatchesInstalledPair(current,journal.After)) continue;
                if(journal.ClientSwap!=null && !InstallRecord.OwnsCopy(current.Backup,current.InstallId)) continue;
                return journal;
            }
            return null;
        }
        public string PreviousVersion() {
            try { return PreviousRelease()?.From; }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return null; }
        }
        static bool HasExactManifestSaves(Backups backups,BackupManifest backup) {
            string saves=Path.Combine(backups.PathOf(backup.Id),"saves");
            var disk=Directory.Exists(saves)
                ?Safety.Tree(saves).Select(f=>"saves/"+f.Substring(saves.Length+1).Replace(Path.DirectorySeparatorChar,'/')).ToHashSet(StringComparer.Ordinal)
                :new HashSet<string>(StringComparer.Ordinal);
            return backup.Files.Keys.Where(k=>k.StartsWith("saves/",StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal).SetEquals(disk);
        }
        // A rollback candidate must be one the previous version can actually read: a damaged profile inside the
        // backup (recorded with SaveSchema 0) would otherwise be offered ahead of an older valid backup. Only a
        // genuinely empty backup (no saves/ entries at all) skips save validation; an incomplete tree holding a
        // catalog or sidecar without profiles is refused.
        bool RollbackCompatible(Backups backups,BackupManifest backup,int maxSchema) {
            if(backup.SaveSchema>maxSchema) return false;
            if(!HasExactManifestSaves(backups,backup)) return false;
            if(!backup.HasSavePayload) return !backup.HasAnySaveEntries;
            string saves=Path.Combine(backups.PathOf(backup.Id),"saves");
            var scan=Saves.Scan(saves);
            if(scan.Problem!=null || scan.MaxVersion>maxSchema) return false;
            try { ValidateSaveTree(saves,scan,"",maxSchema); return true; }
            catch(InvalidOperationException) { return false; }
        }
        public RollbackResult Rollback() {
            var journal=PreviousRelease();
            if(journal==null) return new RollbackResult { Outcome=RollbackOutcome.NoPrevious, Message="There is no previous version to roll back to." };
            string busy=host.IdleProblem();
            var scan=Saves.Scan(host.SaveRoot);
            if(busy!=null || scan.Problem!=null) return new RollbackResult { Outcome=RollbackOutcome.NotIdle, Version=journal.From, Message=busy??scan.Problem };
            if(journal.FromSaveSchema<scan.MaxVersion) {
                // Only a backup the previous version can read helps.
                var backups=new Backups(root);
                var latest=backups.ListVerified().FirstOrDefault(b=>RollbackCompatible(backups,b,journal.FromSaveSchema));
                return new RollbackResult { Outcome=RollbackOutcome.SaveSchemaTooNew, Version=journal.From, Backup=latest==null?null:BackupInfo(backups,latest),
                    Message=latest!=null?"SoloStone "+journal.From+" cannot read your current saves. Restoring this backup makes rollback possible, but progress since the update is lost."
                        +(latest.HasSavePayload?"":" This backup contains no saves.")
                        :"SoloStone "+journal.From+" cannot read your current saves, and no backup it can read remains." };
            }
            if(!ExeIs(journal.ExeNew)) return new RollbackResult { Outcome=RollbackOutcome.NoPrevious, Message="The current files changed since the update, so a rollback is not safe. "+InstallRecord.StartOver };
            foreach(var move in journal.Moves) {
                bool intact=File.Exists(move.Dst) && Safety.Same(Hashes.FileHash(move.Dst),move.Sha);
                if(!intact) return new RollbackResult { Outcome=RollbackOutcome.NoPrevious, Message="The current files changed since the update, so a rollback is not safe. "+InstallRecord.StartOver };
            }
            if(journal.ClientSwap!=null) {
                CheckClientSwap(journal);
                ClientUpgrade.VerifyCopy(journal.Before.Backup,journal.Before);
                ClientUpgrade.VerifyCopy(journal.After.Client,journal.After);
            }
            journal.HoldReason="You rolled back from this version."; journal.HoldRetryAfter=null;
            BeginUndo(journal);
            return new RollbackResult { Outcome=RollbackOutcome.Done, Version=journal.From, Message="SoloStone "+journal.From+" is restored. The launcher opens again when it finishes." };
        }
        // ---- Restore ----
        // The update path's backup, before a not-exactly-tested client starts. No save-state gates here: the game is
        // idle and must be allowed to start, so the backup holds whatever state the saves are in.
        public BackupResult BackupNow(InstallRecord record) => CreateBackup(record,requireProfile:false);
        BackupResult CreateBackup(InstallRecord record,bool requireProfile) {
            var backups=new Backups(root);
            string id=backups.Create(host.SaveRoot,ClientConfig(record),record.ReleaseVersion,requireProfile);
            backups.Verified(id); // Success is said only for a backup that reads back whole.
            return new BackupResult { BackupId=id, BackupDirectory=backups.PathOf(id), Message="Your saves were backed up to "+backups.PathOf(id)+"." };
        }
        // The launcher's on-demand Back up saves action: the same backup, but only from a settled save tree, and with
        // the same gates a restore has. The saves themselves are only read, never changed.
        public BackupResult BackupSaves(InstallRecord record) {
            FinishRestore();
            string busy=host.IdleProblem();
            if(busy!=null) throw new InvalidOperationException(busy);
            var scan=Saves.Scan(host.SaveRoot);
            if(scan.Problem!=null) throw new InvalidOperationException(scan.Problem);
            string saveRoot=host.SaveRoot;
            if(!Directory.Exists(saveRoot) || !Safety.Tree(saveRoot).Any(file=>Saves.IsProfilePath(
                file.Substring(saveRoot.Length+1).Replace(Path.DirectorySeparatorChar,'/'))))
                throw new InvalidOperationException(Saves.NoSavePayload);
            // The same gates a restore runs, before any backup is created: an unsupported schema or a damaged
            // catalog or slot options refuses without writing an unreadable backup or pruning older good ones.
            ValidateSaveTree(saveRoot,scan,Saves.NoSavePayload);
            return CreateBackup(record,requireProfile:true);
        }
        public SaveBackupInfo[] ListSaveBackups() {
            var backups=new Backups(root);
            return backups.ListVerified().Where(b=>HasReadableSaves(backups,b)).Select(b=>BackupInfo(backups,b)).ToArray();
        }
        bool HasReadableSaves(Backups backups,BackupManifest backup) {
            if(!backup.HasSavePayload) return false;
            try {
                string saves=Path.Combine(backups.PathOf(backup.Id),"saves");
                // Verified() checks only the manifest's own files, so an unlisted file sitting in the backup folder
                // would let a bare directory scan pass while a restore (which copies manifest entries only) fails.
                // Keep listing honest: the saves/ files on disk must be exactly the manifest's saves/ entries.
                if(!HasExactManifestSaves(backups,backup)) return false;
                ValidateSaveTree(saves,Saves.Scan(saves),Saves.NoSavePayload);
                return true;
            }
            catch(InvalidOperationException) { return false; }
        }
        static SaveBackupInfo BackupInfo(Backups backups,BackupManifest backup)
            => new SaveBackupInfo { Id=backup.Id, Utc=backup.Utc, From=backup.From, Path=backups.PathOf(backup.Id) };
        const string RestoreRecoveryMessage="The save restore could not finish. Close the game and retry recovery before playing.";
        internal void FinishRestore() {
            string stage=RestoreStage, legacyMarker=stage+".verified";
            if(RestorePending) {
                string busy=host.IdleProblem();
                if(busy!=null) throw new InvalidOperationException(busy);
            }
            if(File.Exists(RestoreJournalPath)) {
                var journal=Atomic.TryRead<SaveRestoreJournal>(RestoreJournalPath);
                var record=InstallRecord.Load(root);
                if(journal==null || journal.InstallId!=record.InstallId ||
                    !Guid.TryParseExact(journal.Aside,"N",out _)) throw new InvalidOperationException(RestoreRecoveryMessage);
                CompleteRestore(record,journal);
                return;
            }
            // Finish saves-only restores left by older launchers.
            if(File.Exists(legacyMarker) && Directory.Exists(stage) && !Directory.Exists(host.SaveRoot)) {
                Safety.NoLinks(stage); Safety.NoLinks(host.SaveRoot);
                Directory.Move(stage,host.SaveRoot);
            }
            if(Directory.Exists(stage)) {
                if(File.Exists(RecordPath)) DeleteRestoreTree(ClientConfig(InstallRecord.Load(root))+".solostone-restore");
                DeleteRestoreTree(stage);
            }
            Atomic.Delete(legacyMarker);
        }
        void DeleteRestoreTree(string path) {
            if(Directory.Exists(path) && IsMountPoint(path))
                throw new InvalidOperationException("SoloStone cannot clean up a mounted restore staging folder. Nothing was changed.");
            FsOps.DeleteTree(path);
        }
        string RestoreAside(SaveRestoreJournal journal) => Path.Combine(new Backups(root).Folder,"replaced-"+journal.Aside);
        static string RestoreOldConfig(string config,SaveRestoreJournal journal) => config+".solostone-restore-old-"+journal.Aside;
        void CompleteRestore(InstallRecord record,SaveRestoreJournal journal) {
            if(journal.Files==null) throw new InvalidOperationException(RestoreRecoveryMessage);
            bool withConfig=journal.RestoreConfig!=false;
            string aside=RestoreAside(journal), config=ClientConfig(record), oldConfig=RestoreOldConfig(config,journal);
            ReplaceRestoreTree(host.SaveRoot,RestoreStage,Path.Combine(aside,"saves"),journal.HadSaves,"restore:aside","restore:placed");
            VerifyRestoredTree(host.SaveRoot,journal.Files,"saves/");
            if(withConfig) {
                ReplaceRestoreTree(config,config+".solostone-restore",oldConfig,journal.HadConfig,"restore:config-aside","restore:config-placed");
                VerifyRestoredTree(config,journal.Files,"config/");
                DeleteRestoreTree(oldConfig);
            }
            Point("restore:cleanup");
            Atomic.Delete(RestoreJournalPath);
        }
        void ReplaceRestoreTree(string live,string stage,string aside,bool hadLive,string moved,string placed) {
            Safety.NoLinks(live); Safety.NoLinks(stage); Safety.NoLinks(aside);
            if(!Directory.Exists(stage)) {
                if(!Directory.Exists(live)) throw new InvalidOperationException(RestoreRecoveryMessage);
                return; // Live contents are verified before the journal is cleared.
            }
            if(hadLive && !Directory.Exists(aside)) {
                if(!Directory.Exists(live)) throw new InvalidOperationException(RestoreRecoveryMessage);
                Directory.Move(live,aside);
            }
            Point(moved);
            // An unexpected live directory must never cause the verified stage or the preserved tree to be discarded.
            if(Directory.Exists(live)) throw new InvalidOperationException(RestoreRecoveryMessage);
            Directory.Move(stage,live);
            Point(placed);
        }
        static void VerifyRestoredTree(string live,Dictionary<string,string> files,string prefix) {
            var expected=files.Where(row=>row.Key.StartsWith(prefix,StringComparison.Ordinal))
                .ToDictionary(row=>row.Key.Substring(prefix.Length),row=>row.Value,StringComparer.Ordinal);
            if(!Directory.Exists(live)) throw new InvalidOperationException(RestoreRecoveryMessage);
            var actual=Safety.Tree(live).ToDictionary(file=>file.Substring(live.Length+1).Replace(Path.DirectorySeparatorChar,'/'),
                Hashes.FileHash,StringComparer.Ordinal);
            if(!Hashes.SameSet(expected,actual)) throw new InvalidOperationException(RestoreRecoveryMessage);
        }
        void CopyVerified(string backup,BackupManifest manifest,string prefix,string target) {
            foreach(var row in manifest.Files.Where(r=>r.Key.StartsWith(prefix+"/",StringComparison.Ordinal))) {
                Point("restore:file");
                string destination=Safety.Child(target,row.Key.Substring(prefix.Length+1));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                string hash=FsOps.CopyHashed(Safety.Child(backup,row.Key),destination,CancellationToken.None);
                if(!Safety.Same(hash,row.Value) || !Safety.Same(Hashes.FileHash(destination),row.Value)) throw new InvalidOperationException("The backup failed its hash check. Nothing was changed.");
            }
        }
        public RestoreResult RestoreBackup(string id=null) => Restore(id,false);
        internal RestoreResult RestoreRollbackBackup(string id) => Restore(id,true);
        // Every guard that must hold before any staging, shared by internal and file restores. A refusal here
        // leaves the live saves, the settings and the backups folder exactly as they were.
        void PreflightRestore(InstallRecord record,SaveRestoreJournal journal,out string aside,out string oldConfig,out string configStage) {
            bool withConfig=journal.RestoreConfig!=false;
            string saveRoot=host.SaveRoot, config=ClientConfig(record);
            aside=RestoreAside(journal); oldConfig=RestoreOldConfig(config,journal); configStage=config+".solostone-restore";
            Safety.NoLinks(saveRoot); Safety.NoLinks(RestoreStage); Safety.NoLinks(config); Safety.NoLinks(configStage); Safety.NoLinks(oldConfig);
            Safety.NoLinks(new Backups(root).Folder);
            if(Directory.Exists(oldConfig) || File.Exists(oldConfig))
                throw new InvalidOperationException("A temporary settings path already exists. Nothing was changed.");
            if(File.Exists(saveRoot))
                throw new InvalidOperationException("SoloStone cannot restore because a file exists at the saves folder path. Nothing was changed.");
            if(File.Exists(config))
                throw new InvalidOperationException("SoloStone cannot restore because a file exists at the settings folder path. Nothing was changed.");
            if(journal.HadSaves && IsMountPoint(saveRoot))
                throw new InvalidOperationException("SoloStone cannot restore over a mounted saves folder. Nothing was changed.");
            if(withConfig && journal.HadConfig && IsMountPoint(config))
                throw new InvalidOperationException("SoloStone cannot restore over a mounted settings folder. Nothing was changed.");
            Directory.CreateDirectory(new Backups(root).Folder);
            if(journal.HadSaves && !SameVolume(saveRoot,aside)) throw new InvalidOperationException("Backups and saves must be on the same drive to restore. Nothing was changed.");
            Directory.CreateDirectory(RestoreStage);
            if(withConfig) { DeleteRestoreTree(configStage); Directory.CreateDirectory(configStage); }
        }
        // Publishes the journal only after the stage holds the whole restore and the current settings are preserved.
        void CommitRestore(InstallRecord record,SaveRestoreJournal journal,string aside,string oldConfig,string configStage) {
            bool withConfig=journal.RestoreConfig!=false;
            // Verify both staged trees ordinally before publishing the journal or touching live files: on a
            // case-insensitive filesystem, cross-platform zips with differing folder cases (config/Foo/a + config/foo/b)
            // merge on disk and would otherwise fail VerifyRestoredTree only after live files moved.
            try {
                VerifyRestoredTree(RestoreStage,journal.Files,"saves/");
                if(withConfig) VerifyRestoredTree(configStage,journal.Files,"config/");
            } catch(InvalidOperationException) {
                throw new InvalidOperationException("The staged backup does not match its manifest on this filesystem. Nothing was changed.");
            }
            Point("restore:staged");
            // The client may live on a different drive. Preserve its settings before publishing the journal.
            Directory.CreateDirectory(aside);
            if(withConfig && journal.HadConfig) {
                string config=ClientConfig(record), keepConfig=Path.Combine(aside,"config");
                string prefix=config+Path.DirectorySeparatorChar;
                foreach(string file in Safety.Tree(config)) {
                    Point("restore:preserve-config");
                    string target=Safety.Child(keepConfig,file.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/'));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    string hash=FsOps.CopyHashed(file,target,CancellationToken.None);
                    if(!Safety.Same(Hashes.FileHash(target),hash)) throw new InvalidOperationException("Your settings could not be set aside. Nothing was changed.");
                }
            }
            if(JsonBytes.ToBytes(journal).Length>MaxJournalBytes)
                throw new InvalidOperationException("The restore journal is larger than SoloStone allows. Nothing was changed.");
            Atomic.Save(RestoreJournalPath,journal);
            Point("restore:verified");
            CompleteRestore(record,journal);
        }
        // Stage both trees and preserve the current settings before committing either tree.
        RestoreResult Restore(string id,bool rollback) {
            FinishRestore();
            string busy=host.IdleProblem();
            if(busy!=null) throw new InvalidOperationException(busy);
            var scan=Saves.Scan(host.SaveRoot);
            if(scan.Pending!=null) throw new InvalidOperationException(scan.Pending); // An unreadable save is exactly what a restore may fix.
            var backups=new Backups(root);
            var manifest=id==null?backups.ListVerified().FirstOrDefault(b=>HasReadableSaves(backups,b)):backups.Verified(id);
            if(manifest==null) throw new InvalidOperationException("There is no verified backup to restore.");
            int? schemaCeiling=null;
            if(rollback) {
                var previous=PreviousRelease();
                if(id==null || previous==null || !RollbackCompatible(backups,manifest,previous.FromSaveSchema))
                    throw new InvalidOperationException("That backup is no longer available for rollback.");
                schemaCeiling=previous.FromSaveSchema;
            }
            else if(!manifest.HasSavePayload)
                // An explicit restore needs saves up front; a backup whose manifest holds none refuses even when an
                // unlisted file has been dropped into its folder (only manifest files are staged and committed).
                throw new InvalidOperationException("That backup contains no saves. Nothing was changed.");
            id=manifest.Id;
            var record=InstallRecord.Load(root);
            var journal=new SaveRestoreJournal { InstallId=record.InstallId, Aside=Guid.NewGuid().ToString("N"),
                HadSaves=Directory.Exists(host.SaveRoot), HadConfig=Directory.Exists(ClientConfig(record)), Files=manifest.Files };
            string aside, oldConfig, configStage;
            PreflightRestore(record,journal,out aside,out oldConfig,out configStage);
            CopyVerified(backups.PathOf(id),manifest,"saves",RestoreStage);
            // The staged tree holds exactly the manifest's files, so validating here (not the backup folder) means an
            // unlisted file can never make an empty or partial manifest pass. Rollback ceilings at the previous
            // release's schema; an intentional empty backup carries no payload and stays valid.
            if(manifest.HasSavePayload || manifest.HasAnySaveEntries)
                ValidateSaveTree(RestoreStage,Saves.Scan(RestoreStage),
                    "That backup does not hold readable saves. Nothing was changed.",schemaCeiling);
            CopyVerified(backups.PathOf(id),manifest,"config",configStage);
            CommitRestore(record,journal,aside,oldConfig,configStage);
            return new RestoreResult { BackupId=id, MovedAsideTo=aside, Message="Your saves were restored from "+id+". The replaced saves are kept in "+aside+"." };
        }
        // ---- Portable Save-As / Open-File ----
        // The same backup a player can take anywhere: one .zip of their choosing, holding saves/, config/ and
        // backup.json, with no entry in the internal backups folder.
        public BackupResult BackupSavesToFile(InstallRecord record,string zipPath) {
            FinishRestore();
            string busy=host.IdleProblem();
            if(busy!=null) throw new InvalidOperationException(busy);
            var scan=Saves.Scan(host.SaveRoot);
            if(scan.Problem!=null) throw new InvalidOperationException(scan.Problem);
            string saveRoot=host.SaveRoot;
            if(!Directory.Exists(saveRoot) || !Safety.Tree(saveRoot).Any(file=>Saves.IsProfilePath(
                file.Substring(saveRoot.Length+1).Replace(Path.DirectorySeparatorChar,'/'))))
                throw new InvalidOperationException(Saves.NoSavePayload);
            // Before any byte of the zip is written: a damaged catalog, damaged slot options or an unsupported
            // schema must never overwrite a good backup at the chosen path.
            ValidateSaveTree(saveRoot,scan,Saves.NoSavePayload);
            if(string.IsNullOrWhiteSpace(zipPath))
                throw new InvalidOperationException("Choose a file name for the backup. Nothing was changed.");
            zipPath=Path.GetFullPath(zipPath);
            if(!string.Equals(Path.GetExtension(zipPath),".zip",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a .zip file name for the backup. Nothing was changed.");
            foreach(string place in new[]{saveRoot,ClientConfig(record),new Backups(root).Folder})
                if(Safety.Within(zipPath,place))
                    throw new InvalidOperationException("Choose a place outside your saves, settings and backups folders. Nothing was changed.");
            string parent=Path.GetDirectoryName(zipPath);
            if(!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            DateTime now=DateTime.UtcNow;
            string id=now.ToString("yyyyMMdd'T'HHmmssfff'Z'",System.Globalization.CultureInfo.InvariantCulture)+"-"+record.ReleaseVersion;
            var manifest=new BackupManifest { Schema=1, Id=id, From=record.ReleaseVersion, Utc=now.ToString("o"), SaveSchema=scan.MaxVersion, Files=new Dictionary<string,string>() };
            // The temp name carries a random suffix so the launcher only ever deletes a file it created itself
            // (CreateNew fails on a pre-existing name), and two backups to the same folder never race.
            string temp=zipPath+".solostone-tmp-"+Guid.NewGuid().ToString("N");
            bool created=false;
            try {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created=true;
                    using(var archive=new ZipArchive(stream,ZipArchiveMode.Create)) {
                    AddPortableTree(archive,saveRoot,"saves",manifest.Files);
                    AddPortableTree(archive,ClientConfig(record),"config",manifest.Files);
                    byte[] bytes=JsonBytes.ToBytes(manifest);
                    if(bytes.Length>MaxManifestBytes) throw new InvalidOperationException("The backup manifest is larger than SoloStone allows. Nothing was changed.");
                    var entry=archive.CreateEntry("backup.json");
                    using(var output=entry.Open()) output.Write(bytes,0,bytes.Length);
                    }
                }
                VerifyPortableZip(temp,manifest);
                Atomic.Publish(temp,zipPath);
            } catch { if(created) try { Atomic.DeleteWritable(temp); } catch(IOException) { } catch(UnauthorizedAccessException) { } throw; }
            return new BackupResult { BackupId=id, BackupDirectory=zipPath, Message="Your saves were backed up to "+zipPath+"." };
        }
        static void AddPortableTree(ZipArchive archive,string folder,string prefix,Dictionary<string,string> files) {
            if(!Directory.Exists(folder)) return;
            foreach(string file in Safety.Tree(folder)) {
                string name=prefix+"/"+file.Substring(folder.Length+1).Replace(Path.DirectorySeparatorChar,'/');
                files[name]=Hashes.FileHash(file);
                archive.CreateEntryFromFile(file,name,CompressionLevel.Optimal);
            }
        }
        // Reads the zip back whole before it is offered as done: entry count and real byte caps, then every hash.
        static void VerifyPortableZip(string zip,BackupManifest manifest) {
            using(var stream=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
                if(archive.Entries.Count>MaxEntries) throw new InvalidOperationException("The backup holds too many files.");
                long total=0;
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var entry in archive.Entries) {
                    CheckPortableEntry(entry);
                    if(!seen.Add(entry.FullName)) throw new InvalidOperationException("The backup lists a file twice.");
                    if(entry.FullName!="backup.json" && !entry.FullName.EndsWith("/",StringComparison.Ordinal))
                        Safety.Child(Path.Combine(Path.GetDirectoryName(zip)??".","verify"),entry.FullName.Substring(entry.FullName.IndexOf('/')+1));
                    using(var input=entry.Open()) {
                        var buffer=new byte[256*1024]; int read;
                        while((read=input.Read(buffer,0,buffer.Length))>0) { total+=read; if(total>MaxUnpacked) throw new InvalidOperationException("The backup is larger than SoloStone allows."); }
                    }
                }
                var expected=new HashSet<string>(manifest.Files.Keys,StringComparer.Ordinal); expected.Add("backup.json");
                if(!seen.SetEquals(expected)) throw new InvalidOperationException("The backup does not match its own manifest.");
                foreach(var row in manifest.Files) {
                    var entry=archive.GetEntry(row.Key);
                    using(var input=entry.Open()) using(var sha=System.Security.Cryptography.SHA256.Create()) {
                        string hash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
                        if(!Safety.Same(hash,row.Value)) throw new InvalidOperationException("The backup failed its hash check. Nothing was changed.");
                    }
                }
            }
        }
        // Restores from a portable .zip written by BackupSavesToFile (or another SoloStone launcher) or from a
        // bare profile .xml. Nothing live moves until the whole source has verified against its manifest.
        public RestoreResult RestoreSavesFromFile(string sourcePath) {
            FinishRestore();
            string busy=host.IdleProblem();
            if(busy!=null) throw new InvalidOperationException(busy);
            var scan=Saves.Scan(host.SaveRoot);
            if(scan.Pending!=null) throw new InvalidOperationException(scan.Pending);
            if(string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                throw new InvalidOperationException("Choose a SoloStone backup (.zip) or profile (.xml) file. Nothing was changed.");
            string extension=(Path.GetExtension(sourcePath)??"").ToLowerInvariant();
            var record=InstallRecord.Load(root);
            string config=ClientConfig(record);
            var journal=new SaveRestoreJournal { InstallId=record.InstallId, Aside=Guid.NewGuid().ToString("N"),
                HadSaves=Directory.Exists(host.SaveRoot) };
            if(extension==".zip") {
                journal.RestoreConfig=true; journal.HadConfig=Directory.Exists(config);
                journal.Files=ValidatePortableZip(sourcePath);
            } else if(extension==".xml") {
                journal.RestoreConfig=false;
                if(new FileInfo(sourcePath).Length>MaxUnpacked)
                    throw new InvalidOperationException("That profile is larger than SoloStone allows. Nothing was changed.");
            } else {
                throw new InvalidOperationException("Choose a SoloStone backup (.zip) or profile (.xml) file. Nothing was changed.");
            }
            string aside, oldConfig, configStage;
            PreflightRestore(record,journal,out aside,out oldConfig,out configStage);
            if(extension==".zip") ExtractPortableZip(sourcePath,journal.Files,RestoreStage,configStage);
            else {
                string stagedProfile=Path.Combine(RestoreStage,"profile.xml");
                File.Copy(sourcePath,stagedProfile,true);
                var staged=Saves.Scan(RestoreStage);
                if(staged.Problem!=null || staged.Count==0)
                    throw new InvalidOperationException("That file is not a readable SoloStone profile. Nothing was changed.");
                CheckPortableSaveCompatibility(staged);
                string siblingOptions=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sourcePath))??"", "profile-options.xml");
                bool hasOptions=File.Exists(siblingOptions);
                if(staged.HasSandboxData && !hasOptions)
                    throw new InvalidOperationException("This profile uses sandbox options and requires a complete SoloStone backup (.zip) or its sibling profile-options.xml. Nothing was changed.");
                if(hasOptions) {
                    if(new FileInfo(siblingOptions).Length>MaxManifestBytes)
                        throw new InvalidOperationException("The profile options file is larger than SoloStone allows. Nothing was changed.");
                    ValidatePortableProfileOptions(siblingOptions,staged);
                    // ProfileCatalog only reads profile-options.xml for catalogued slots (root profile.xml gets default
                    // options), so a paired profile+options restore stages a clean single-slot catalog.
                    string slotId=Guid.NewGuid().ToString("N");
                    string slotDir=Path.Combine(RestoreStage,"profiles",slotId);
                    Directory.CreateDirectory(slotDir);
                    string slotProfile=Path.Combine(slotDir,"profile.xml"), slotOptions=Path.Combine(slotDir,"profile-options.xml");
                    File.Move(stagedProfile,slotProfile);
                    File.Copy(siblingOptions,slotOptions,true);
                    string catalogPath=Path.Combine(RestoreStage,"profiles.xml");
                    string utc=DateTime.UtcNow.ToString("o",System.Globalization.CultureInfo.InvariantCulture);
                    File.WriteAllText(catalogPath,
                        "<?xml version=\"1.0\" encoding=\"utf-8\"?><ProfileCatalogData><Version>1</Version><SelectedId>"+slotId
                        +"</SelectedId><Slots><ProfileSlot><Id>"+slotId+"</Id><Name>Restored</Name><CreatedUtc>"+utc
                        +"</CreatedUtc></ProfileSlot></Slots></ProfileCatalogData>",new System.Text.UTF8Encoding(false));
                    journal.Files=new Dictionary<string,string> {
                        { "saves/profiles.xml",Hashes.FileHash(catalogPath) },
                        { "saves/profiles/"+slotId+"/profile.xml",Hashes.FileHash(slotProfile) },
                        { "saves/profiles/"+slotId+"/profile-options.xml",Hashes.FileHash(slotOptions) }
                    };
                }
                else {
                    journal.Files=new Dictionary<string,string> { { "saves/profile.xml",Hashes.FileHash(stagedProfile) } };
                }
            }
            CommitRestore(record,journal,aside,oldConfig,configStage);
            string name=Path.GetFileName(sourcePath);
            return new RestoreResult { BackupId=name, MovedAsideTo=aside,
                Message=(journal.RestoreConfig!=false?"Your saves and settings were restored from ":"Your saves were restored from ")
                    +name+". Replaced files are kept in "+aside+"." };
        }
        const int MaxProfileOptionsBytes=8192;
        static readonly HashSet<string> AllowedOptionElements=new HashSet<string>(StringComparer.Ordinal) {
            "Version","MetaId","AllCards","AllCosmetics","InfiniteGold","InfiniteDust","StartLegendOne","LegendRating","GrindTier","NpcDifficulty","AllDecks"
        };
        static void ValidatePortableProfileOptions(string path,SaveScan staged) {
            if(!File.Exists(path)) throw new InvalidOperationException("The profile options file is missing. Nothing was changed.");
            if(new FileInfo(path).Length>MaxProfileOptionsBytes)
                throw new InvalidOperationException("The profile options file is larger than SoloStone allows. Nothing was changed.");
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=MaxProfileOptionsBytes };
            var doc=new XmlDocument { XmlResolver=null };
            try { using(var reader=XmlReader.Create(path,settings)) doc.Load(reader); }
            catch(XmlException) { throw new InvalidOperationException("The profile options file is damaged. Nothing was changed."); }
            var root=doc.DocumentElement;
            if(root==null || root.Name!="ProfileOptions")
                throw new InvalidOperationException("The profile options file has an unknown format. Nothing was changed.");
            foreach(XmlAttribute attr in root.Attributes)
                if(attr.Prefix!="xmlns" && attr.Name!="xmlns")
                    throw new InvalidOperationException("The profile options file contains an unknown attribute. Nothing was changed.");
            var seenOptions=new HashSet<string>(StringComparer.Ordinal);
            foreach(XmlNode child in root.ChildNodes) {
                if(child.NodeType==XmlNodeType.Whitespace) continue;
                if(child.NodeType!=XmlNodeType.Element || !AllowedOptionElements.Contains(child.Name))
                    throw new InvalidOperationException("The profile options file contains an unknown setting ("+child.Name+"). Nothing was changed.");
                if(!seenOptions.Add(child.Name))
                    throw new InvalidOperationException("The profile options file lists "+child.Name+" twice. Nothing was changed.");
                if(child.Attributes!=null && child.Attributes.Count!=0)
                    throw new InvalidOperationException("The profile options file contains an unknown attribute. Nothing was changed.");
                if(child.SelectNodes("*").Count!=0)
                    throw new InvalidOperationException("The profile options file contains an invalid "+child.Name+" setting. Nothing was changed.");
            }
            int version;
            if(!int.TryParse(root.SelectSingleNode("Version")?.InnerText,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out version) || version!=1)
                throw new InvalidOperationException("The profile options file has an unsupported version. Nothing was changed.");
            if(root.SelectSingleNode("MetaId")?.InnerText!="violet-hold")
                throw new InvalidOperationException("The profile options file is for a different SoloStone meta. Nothing was changed.");
            var grind=root.SelectSingleNode("GrindTier");
            if(grind!=null && !Saves.KnownGrindTiers.Contains(grind.InnerText))
                throw new InvalidOperationException("The profile options file has an unsupported pace setting. Nothing was changed.");
            var diff=root.SelectSingleNode("NpcDifficulty");
            if(diff!=null && !Saves.SelectableNpcDifficulties.Contains(diff.InnerText))
                throw new InvalidOperationException("The profile options file has an unsupported NPC difficulty setting. Nothing was changed.");
            bool ReadFlag(string name) {
                var field=root.SelectSingleNode(name);
                if(field==null) return false;
                if(field.InnerText=="true") return true;
                if(field.InnerText=="false") return false;
                throw new InvalidOperationException("The profile options file has an invalid "+name+" setting. Nothing was changed.");
            }
            ReadFlag("AllCards"); bool allCosmetics=ReadFlag("AllCosmetics"); ReadFlag("InfiniteGold"); ReadFlag("InfiniteDust");
            bool allDecks=ReadFlag("AllDecks"), startLegendOne=ReadFlag("StartLegendOne");
            double legendRating=0;
            var ratingNode=root.SelectSingleNode("LegendRating");
            // A present-but-empty <LegendRating/> is damaged, not a zero: XmlSerializer would read 0 silently.
            if(ratingNode!=null && (string.IsNullOrWhiteSpace(ratingNode.InnerText)
                || !double.TryParse(ratingNode.InnerText,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out legendRating)
                || double.IsNaN(legendRating) || double.IsInfinity(legendRating)))
                throw new InvalidOperationException("The profile options file has an invalid LegendRating. Nothing was changed.");
            if(startLegendOne ? legendRating<=0 : legendRating!=0)
                throw new InvalidOperationException("The profile options file has an inconsistent LegendRating. Nothing was changed.");
            if(staged!=null && staged.HasAllDecksReceipts && !allDecks)
                throw new InvalidOperationException("This profile uses All Decks sandbox options, but its profile-options.xml does not enable AllDecks. Nothing was changed.");
            if(staged!=null && staged.HasSandboxPortraitGrants && !allCosmetics)
                throw new InvalidOperationException("This profile uses All Cosmetics sandbox options, but its profile-options.xml does not enable AllCosmetics. Nothing was changed.");
            if(staged!=null && staged.HasLegendOneCreation && (!startLegendOne || legendRating<=0))
                throw new InvalidOperationException("This profile uses Legend One sandbox options, but its profile-options.xml does not match. Nothing was changed.");
        }
        // The gates a restore would run, applied to any save tree before it is backed up, restored or offered.
        // A tree that fails here must never overwrite a good backup or become the live saves.
        void ValidateSaveTree(string saveRoot,SaveScan scan,string emptyMessage,int? maxSchema=null) {
            if(scan.Problem!=null || scan.Count==0) throw new InvalidOperationException(scan.Problem??emptyMessage);
            CheckPortableSaveCompatibility(scan,maxSchema);
            ValidateStagedPortableCatalog(saveRoot);
        }
        static bool ValidSlotId(string id) => id=="legacy" || (id!=null && id.Length==32 && id.All(c=>(c>='0' && c<='9') || (c>='a' && c<='f')));
        // A legacy root profile (a pure root profile.xml, or the catalogued "legacy" slot) always runs with the
        // default, non-sandbox ProfileOptions, so a profile holding sandbox receipts can never live there.
        static void RejectLegacySandboxProfile(string profilePath) {
            var rootScan=new SaveScan();
            Saves.ReadSingle(profilePath,rootScan);
            if(rootScan.Problem!=null) throw new InvalidOperationException("That backup does not hold readable saves. Nothing was changed.");
            if(rootScan.HasSandboxData)
                throw new InvalidOperationException("This profile uses sandbox options and cannot be restored as a legacy root profile. Nothing was changed.");
        }
        // profiles.xml must match what ProfileCatalog accepts (its 64 KiB cap, strict schema and MaximumSlots), because
        // a restored tree is read by the plugin's own catalog. Anything it would refuse must never be committed.
        const int MaxCatalogBytes=65536;
        const int MaximumSlots=20;
        static void ValidateStagedPortableCatalog(string stage) {
            string catalogPath=Path.Combine(stage,"profiles.xml"), profilesDir=Path.Combine(stage,"profiles");
            var liveSlots=new List<string>();
            if(Directory.Exists(profilesDir))
                foreach(string slot in Directory.GetDirectories(profilesDir).OrderBy(p=>p,StringComparer.Ordinal))
                    if(!Path.GetFileName(slot).StartsWith(".",StringComparison.Ordinal)) liveSlots.Add(Path.GetFileName(slot));
            bool hasRootProfile=File.Exists(Path.Combine(stage,"profile.xml"));
            if(!File.Exists(catalogPath)) {
                // If profiles.xml is absent beside .tmp or .bak recovery copies, the last catalog write did not finish;
                // refuse rather than treat the save tree as a plain legacy install.
                if(File.Exists(catalogPath+".tmp") || File.Exists(catalogPath+".bak"))
                    throw new InvalidOperationException("The save catalog write was interrupted (profiles.xml is missing beside recovery files). Open the game to recover it first. Nothing was changed.");
                // A root profile.xml beside uncatalogued slot folders (a mixed legacy install) is never valid: the
                // catalog is the only record of which slots belong to the save tree. A pure legacy root save needs none.
                if(liveSlots.Count>0)
                    throw new InvalidOperationException("That backup is missing its save catalog (profiles.xml). Nothing was changed.");
                // Legacy root profiles always run with default, non-sandbox ProfileOptions, so sandbox receipts can
                // never be satisfied there.
                if(hasRootProfile) RejectLegacySandboxProfile(Path.Combine(stage,"profile.xml"));
                return;
            }
            if(new FileInfo(catalogPath).Length>MaxCatalogBytes)
                throw new InvalidOperationException("That backup save catalog is larger than SoloStone allows. Nothing was changed.");
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=MaxCatalogBytes };
            var doc=new XmlDocument { XmlResolver=null };
            try { using(var reader=XmlReader.Create(catalogPath,settings)) doc.Load(reader); }
            catch(XmlException) { throw new InvalidOperationException("That backup save catalog is damaged. Nothing was changed."); }
            var root=doc.DocumentElement;
            if(root==null || root.Name!="ProfileCatalogData")
                throw new InvalidOperationException("That backup save catalog has an unknown format. Nothing was changed.");
            foreach(XmlAttribute attr in root.Attributes)
                if(attr.Name!="xmlns" && attr.Prefix!="xmlns")
                    throw new InvalidOperationException("That backup save catalog contains an unknown attribute. Nothing was changed.");
            void Leaf(XmlNode node) {
                if(node.SelectNodes("*").Count!=0)
                    throw new InvalidOperationException("That backup save catalog contains an invalid "+node.Name+". Nothing was changed.");
            }
            XmlNode versionNode=null, selectedNode=null, slotsNode=null;
            foreach(XmlNode child in root.ChildNodes) {
                if(child.NodeType==XmlNodeType.Whitespace) continue;
                if(child.NodeType!=XmlNodeType.Element)
                    throw new InvalidOperationException("That backup save catalog contains an unknown node. Nothing was changed.");
                if(child.Name=="Version" && versionNode==null) versionNode=child;
                else if(child.Name=="SelectedId" && selectedNode==null) selectedNode=child;
                else if(child.Name=="Slots" && slotsNode==null) slotsNode=child;
                else
                    throw new InvalidOperationException("That backup save catalog contains an unknown element ("+child.Name+"). Nothing was changed.");
                // Any attribute at all is refused, including xsi:nil on SelectedId: Mono's XmlSerializer reads a nil
                // string as "", which ProfileCatalog rejects — only an omitted SelectedId is a cleared selection.
                if(child.Attributes.Count!=0)
                    throw new InvalidOperationException("That backup save catalog contains an unknown attribute. Nothing was changed.");
            }
            if(versionNode==null || slotsNode==null)
                throw new InvalidOperationException("That backup save catalog is damaged. Nothing was changed.");
            Leaf(versionNode);
            int version;
            if(!int.TryParse(versionNode.InnerText,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out version) || version!=1)
                throw new InvalidOperationException("That backup save catalog has an unsupported version. Nothing was changed.");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // The count is checked before any slot file is read, so a bloated catalog is refused without touching disks.
            if(slotsNode.SelectNodes("ProfileSlot").Count==0 || slotsNode.SelectNodes("ProfileSlot").Count>MaximumSlots)
                throw new InvalidOperationException("That backup save catalog holds no usable list of save slots. Nothing was changed.");
            foreach(XmlNode slot in slotsNode.ChildNodes) {
                if(slot.NodeType==XmlNodeType.Whitespace) continue;
                if(slot.NodeType!=XmlNodeType.Element || slot.Name!="ProfileSlot" || slot.Attributes.Count!=0)
                    throw new InvalidOperationException("That backup save catalog contains an unknown slot entry. Nothing was changed.");
                string id=null,name=null,created=null;
                foreach(XmlNode field in slot.ChildNodes) {
                    if(field.NodeType==XmlNodeType.Whitespace) continue;
                    if(field.NodeType!=XmlNodeType.Element || field.Attributes.Count!=0)
                        throw new InvalidOperationException("That backup save catalog contains an invalid save slot. Nothing was changed.");
                    if(field.Name=="Id" && id==null) { Leaf(field); id=field.InnerText; }
                    else if(field.Name=="Name" && name==null) { Leaf(field); name=field.InnerText; }
                    else if(field.Name=="CreatedUtc" && created==null) { Leaf(field); created=field.InnerText; }
                    else
                        throw new InvalidOperationException("That backup save catalog contains an invalid save slot. Nothing was changed.");
                }
                if(id==null || name==null || created==null || !ValidSlotId(id) || !ids.Add(id)
                    // Exact ProfileCatalog.ValidateName parity: 1-32 plain characters, no surrounding whitespace.
                    || string.IsNullOrEmpty(name) || name!=name.Trim() || name.Length>32
                    || name.Any(c=>char.IsControl(c) || c=='<' || c=='>') || !names.Add(name)
                    || !DateTime.TryParse(created,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out _))
                    throw new InvalidOperationException("That backup save catalog contains an invalid save slot. Nothing was changed.");
                string slotProfile=id=="legacy"?Path.Combine(stage,"profile.xml"):Path.Combine(profilesDir,id,"profile.xml");
                if(!File.Exists(slotProfile))
                    throw new InvalidOperationException("That backup is missing a save referenced by its catalog. Nothing was changed.");
                if(id=="legacy") RejectLegacySandboxProfile(slotProfile);
                else {
                    var slotScan=new SaveScan();
                    Saves.ReadSingle(slotProfile,slotScan);
                    if(slotScan.Problem!=null) throw new InvalidOperationException("That backup does not hold readable saves. Nothing was changed.");
                    ValidatePortableProfileOptions(Path.Combine(profilesDir,id,"profile-options.xml"),slotScan);
                }
            }
            // A cleared selection is an omitted SelectedId (valid with slots, a deleted selected save); a present one
            // must name a slot. A present-but-empty or xsi:nil one deserializes as "", which ProfileCatalog refuses.
            if(selectedNode!=null) {
                Leaf(selectedNode);
                string selected=selectedNode.InnerText;
                if(string.IsNullOrEmpty(selected) || !ids.Contains(selected))
                    throw new InvalidOperationException("That backup save catalog selects an unknown save slot. Nothing was changed.");
            }
            // Every live slot on disk must be catalogued, including a mixed legacy root profile.xml.
            foreach(string live in liveSlots)
                if(!ids.Contains(live))
                    throw new InvalidOperationException("That backup contains a save slot missing from its save catalog (profiles.xml). Nothing was changed.");
            if(hasRootProfile && !ids.Contains("legacy"))
                throw new InvalidOperationException("That backup contains a root profile.xml missing from its save catalog (profiles.xml). Nothing was changed.");
        }
        void CheckPortableSaveCompatibility(SaveScan staged,int? maxSchema=null) {
            if(staged.MinVersion<MinSupportedSaveVersion)
                throw new InvalidOperationException("That save is from an older unsupported SoloStone version (schema "+staged.MinVersion+"). Nothing was changed.");
            int maxSupported=maxSchema??MaxSaveSchema??ReleaseInfo.TryRead(App)?.SaveSchema??0;
            if(maxSupported<=0)
                throw new InvalidOperationException("SoloStone could not verify which save version this installation supports. Nothing was changed.");
            if(staged.MaxVersion>maxSupported)
                throw new InvalidOperationException("That save is from a newer SoloStone version (schema "+staged.MaxVersion+") than this installation supports (schema "+maxSupported+"). Update SoloStone first. Nothing was changed.");
        }
        // Read-only pass over a portable backup: strict entry names, the caps, and the manifest with its hashes.
        static Dictionary<string,string> ValidatePortableZip(string zip) {
            try {
                using(var stream=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
                    if(archive.Entries.Count>MaxEntries) throw new InvalidOperationException("That backup holds too many files. Nothing was changed.");
                    long total=0;
                    var seen=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var entry in archive.Entries) {
                        CheckPortableEntry(entry);
                        if(!entry.FullName.EndsWith("/",StringComparison.Ordinal) && !seen.Add(entry.FullName))
                            throw new InvalidOperationException("That backup lists a file twice. Nothing was changed.");
                        total+=entry.Length; if(total>MaxUnpacked) throw new InvalidOperationException("That backup is larger than SoloStone allows. Nothing was changed.");
                    }
                    var manifestEntry=archive.GetEntry("backup.json");
                    if(manifestEntry==null) throw new InvalidOperationException("That backup is missing its backup.json. Nothing was changed.");
                    BackupManifest manifest;
                    using(var input=manifestEntry.Open()) using(var bytes=new MemoryStream()) {
                        var buffer=new byte[16*1024]; int read; long mTotal=0;
                        while((read=input.Read(buffer,0,buffer.Length))>0) {
                            mTotal+=read; if(mTotal>MaxManifestBytes) throw new InvalidOperationException("That backup manifest is larger than SoloStone allows. Nothing was changed.");
                            bytes.Write(buffer,0,read);
                        }
                        manifest=JsonBytes.Parse<BackupManifest>(bytes.ToArray());
                    }
                    if(manifest==null || manifest.Schema!=1 || manifest.Files==null || !manifest.HasSavePayload)
                        throw new InvalidOperationException("That backup is missing or damaged. Nothing was changed.");
                    foreach(string key in manifest.Files.Keys) {
                        var parts=key.Split('/');
                        if(key.Contains("\\") || key.Split('/').Any(p=>p==".." || p.Length==0) || parts.Length<2
                            || !(Safety.Same(parts[0],"saves") || Safety.Same(parts[0],"config")))
                            throw new InvalidOperationException("That backup holds an unsafe file path ("+key+"). Nothing was changed.");
                    }
                    return manifest.Files;
                }
            }
            catch(InvalidDataException) { throw new InvalidOperationException("That backup is not a readable zip. Nothing was changed."); }
        }
        static void CheckPortableEntry(ZipArchiveEntry entry) {
            string name=entry.FullName;
            int unixMode=(entry.ExternalAttributes>>16)&0xF000;
            if(unixMode==0xA000 || (entry.ExternalAttributes&0x400)!=0) throw new InvalidOperationException("That backup holds a link, which SoloStone refuses. Nothing was changed.");
            if(name.StartsWith("/",StringComparison.Ordinal) || name.StartsWith("\\",StringComparison.Ordinal)
                || name.Split('/','\\').Any(p=>p==".."))
                throw new InvalidOperationException("That backup holds an unsafe file path ("+name+"). Nothing was changed.");
            if(name!="backup.json" && !name.StartsWith("saves/",StringComparison.Ordinal) && !name.StartsWith("config/",StringComparison.Ordinal))
                throw new InvalidOperationException("That backup holds files SoloStone does not recognise ("+name+"). Nothing was changed.");
        }
        // Second pass, after the guards: unpack and verify every file hash against the manifest read earlier.
        void ExtractPortableZip(string zip,Dictionary<string,string> files,string stage,string configStage) {
            using(var stream=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
                var extracted=new HashSet<string>(StringComparer.Ordinal);
                long total=0;
                foreach(var entry in archive.Entries) {
                    string name=entry.FullName;
                    if(name.EndsWith("/",StringComparison.Ordinal)) continue;
                    string target=name=="backup.json"?null
                        :Safety.Child(name.StartsWith("saves/",StringComparison.Ordinal)?stage:configStage,name.Substring(name.IndexOf('/')+1));
                    if(target==null) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using(var input=entry.Open()) using(var sha=System.Security.Cryptography.SHA256.Create())
                    using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        var buffer=new byte[256*1024]; int read;
                        while((read=input.Read(buffer,0,buffer.Length))>0) {
                            total+=read; if(total>MaxUnpacked) throw new InvalidOperationException("That backup is larger than SoloStone allows. Nothing was changed.");
                            sha.TransformBlock(buffer,0,read,null,0); output.Write(buffer,0,read);
                        }
                        sha.TransformFinalBlock(buffer,0,0);
                        string hash=BitConverter.ToString(sha.Hash).Replace("-","");
                        if(!files.TryGetValue(name,out string expected) || !Safety.Same(hash,expected))
                            throw new InvalidOperationException("The backup failed its hash check. Nothing was changed.");
                    }
                    extracted.Add(name);
                }
                var expectedKeys=new HashSet<string>(files.Keys,StringComparer.Ordinal);
                if(!expectedKeys.SetEquals(extracted)) throw new InvalidOperationException("The backup failed its hash check. Nothing was changed.");
            }
            var staged=Saves.Scan(stage);
            ValidateSaveTree(stage,staged,"That backup does not hold readable saves. Nothing was changed.");
        }
    }
}
