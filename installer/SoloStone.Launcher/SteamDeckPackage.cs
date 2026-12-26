using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;

namespace SoloStone
{
    public enum SteamDeckDeployMode { FullInstall, UpdateOnly }

    [DataContract] public sealed class DeckManifest
    {
        [DataMember(Name="schema")] public int Schema;
        [DataMember(Name="solostoneSha256")] public string SolostoneSha256;
        [DataMember(Name="iconSha256")] public string IconSha256;
        [DataMember(Name="steamArt", EmitDefaultValue=false)] public Dictionary<string,string> SteamArt;
    }

    [DataContract] public sealed class SteamDeckPackageManifest
    {
        [DataMember(Name="schema")] public int Schema=1;
        [DataMember(Name="mode")] public string Mode;
        [DataMember(Name="releaseVersion")] public string ReleaseVersion;
        [DataMember(Name="clientVersion")] public string ClientVersion;
        [DataMember(Name="hasClient")] public bool HasClient;
        [DataMember(Name="hasSaves")] public bool HasSaves;
        [DataMember(Name="solostoneSha256")] public string SolostoneSha256;
        [DataMember(Name="payloadJsonSha256")] public string PayloadJsonSha256;
        [DataMember(Name="savesZipSha256", EmitDefaultValue=false)] public string SavesZipSha256;
    }

    public sealed class SteamDeckBundle
    {
        public string AppFolder;
        public string SolostonePath;
        public string IconPath;
        public string SteamArtDir;
        public string PayloadJsonPath;
        public string PayloadDir;
        public string ReleaseJsonPath;
        public string LegalFolder;
        public string ReleaseVersion;
        public string SolostoneSha256;

        public static string CheckProblem(string appFolder) {
            try { Load(appFolder); return null; }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return e.Message; }
        }

        // Supports all three launcher bundle layouts:
        //   A (Windows app/):     <app>/deck/solostone + <app>/deck/deck-manifest.json + <app>/payload.json + <app>/payload/
        //   B (macOS/standalone): <dir>/solostone + <dir>/deck-manifest.json + <dir>/payload.json + <dir>/payload/ (or inside <dir>/deck/)
        //   C (Linux launcher):   <dir>/solostone directly beside <dir>/payload.json + <dir>/payload/ (no deck-manifest.json required)
        public static SteamDeckBundle Load(string appFolder) {
            if(string.IsNullOrWhiteSpace(appFolder) || !Directory.Exists(appFolder))
                throw new InvalidOperationException("SoloStone Steam Deck bundle files are missing.");
            string app=Path.GetFullPath(appFolder).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            string deckSub=Path.Combine(app,"deck");
            string solostone, icon, manifestPath, payloadRoot;
            bool requireManifest;

            if(File.Exists(Path.Combine(app,"solostone")) && File.Exists(Path.Combine(app,"payload.json"))) {
                payloadRoot=app;
                solostone=Path.Combine(app,"solostone");
                icon=Path.Combine(app,"solostone.png");
                manifestPath=Path.Combine(app,"deck-manifest.json");
                requireManifest=File.Exists(manifestPath); // Layout B when manifest present, Layout C on Linux when absent.
            } else if(File.Exists(Path.Combine(deckSub,"solostone")) && File.Exists(Path.Combine(deckSub,"payload.json"))) {
                payloadRoot=deckSub;
                solostone=Path.Combine(deckSub,"solostone");
                icon=Path.Combine(deckSub,"solostone.png");
                manifestPath=Path.Combine(deckSub,"deck-manifest.json");
                requireManifest=true; // Layout B nested inside deck/
            } else {
                payloadRoot=app;
                solostone=Path.Combine(deckSub,"solostone");
                icon=Path.Combine(deckSub,"solostone.png");
                manifestPath=Path.Combine(deckSub,"deck-manifest.json");
                requireManifest=true; // Layout A (Windows app/)
            }

            string payloadJson=Path.Combine(payloadRoot,"payload.json");
            string payloadDir=Path.Combine(payloadRoot,"payload");
            string releaseJson=Path.Combine(payloadRoot,"release.json");
            if(!File.Exists(solostone) || (requireManifest && !File.Exists(manifestPath)))
                throw new InvalidOperationException("This SoloStone build does not include the Steam Deck launcher binary (deck/solostone). Download the latest full release.");
            if(!File.Exists(payloadJson) || !Directory.Exists(payloadDir))
                throw new InvalidOperationException("This SoloStone installation is missing its Windows/Proton mod payload files for Steam Deck.");
            Safety.NoLinks(solostone);
            string actualBin=Hashes.FileHash(solostone);
            string steamArtDir=Path.Combine(Path.GetDirectoryName(solostone),"steam-art");
            if(File.Exists(manifestPath)) {
                Safety.NoLinks(manifestPath);
                var manifest=Json.Read<DeckManifest>(manifestPath);
                if(manifest.Schema!=1 || string.IsNullOrEmpty(manifest.SolostoneSha256))
                    throw new InvalidOperationException("deck-manifest.json is invalid or unreadable.");
                if(!Safety.Same(actualBin,manifest.SolostoneSha256))
                    throw new InvalidOperationException("The bundled Steam Deck launcher (solostone) failed its integrity check.");
                if(File.Exists(icon) && !string.IsNullOrEmpty(manifest.IconSha256) && !Safety.Same(Hashes.FileHash(icon),manifest.IconSha256))
                    throw new InvalidOperationException("The bundled Steam Deck icon (solostone.png) failed its integrity check.");
                if(manifest.SteamArt!=null) {
                    foreach(var kv in manifest.SteamArt) {
                        string artPath=Path.Combine(steamArtDir,kv.Key.Replace('/',Path.DirectorySeparatorChar));
                        if(!File.Exists(artPath))
                            throw new InvalidOperationException("The bundled Steam Deck artwork ("+kv.Key+") is missing.");
                        Safety.NoLinks(artPath);
                        if(!Safety.Same(Hashes.FileHash(artPath),kv.Value))
                            throw new InvalidOperationException("The bundled Steam Deck artwork ("+kv.Key+") failed its integrity check.");
                    }
                }
            }
            var payload=Json.Read<Payload>(payloadJson);
            // Steam Deck always runs Windows Hearthstone under Proton, even when exported from macOS.
            payload.VerifyWindows(payloadDir);
            var release=ReleaseInfo.TryRead(payloadRoot);
            return new SteamDeckBundle {
                AppFolder=payloadRoot,
                SolostonePath=solostone,
                IconPath=File.Exists(icon)?icon:null,
                SteamArtDir=Directory.Exists(steamArtDir)?steamArtDir:null,
                PayloadJsonPath=payloadJson,
                PayloadDir=payloadDir,
                ReleaseJsonPath=File.Exists(releaseJson)?releaseJson:null,
                LegalFolder=Directory.Exists(Path.Combine(payloadRoot,"LICENSES"))?payloadRoot:app,
                ReleaseVersion=release?.Version,
                SolostoneSha256=actualBin,
            };
        }

        public long BundleBytes() {
            long total=new FileInfo(SolostonePath).Length+new FileInfo(PayloadJsonPath).Length;
            if(IconPath!=null && File.Exists(IconPath)) total+=new FileInfo(IconPath).Length;
            if(SteamArtDir!=null && Directory.Exists(SteamArtDir)) {
                foreach(string file in Directory.GetFiles(SteamArtDir,"*",SearchOption.AllDirectories)) total+=new FileInfo(file).Length;
            }
            if(ReleaseJsonPath!=null && File.Exists(ReleaseJsonPath)) total+=new FileInfo(ReleaseJsonPath).Length;
            foreach(string file in Directory.GetFiles(PayloadDir,"*",SearchOption.AllDirectories)) total+=new FileInfo(file).Length;
            return total;
        }
    }

    public sealed class SteamDeckExportPlan
    {
        public string TargetFolder;
        public string PackageDir;
        public string SourceClientDir;
        public bool SourceIsExternal;
        public SteamDeckDeployMode Mode;
        public bool IncludeSaves;
        public long RequiredBytes;
        public long FreeBytes;
        public string DriveFormat;
        public int ClientFileCount;
        public string Problem;
        public bool Ready => Problem==null;
    }

    public sealed class SteamDeckExportResult
    {
        public string PackageDir;
        public SteamDeckPackageManifest Manifest;
        public int ClientFilesCopied;
        public bool SavesIncluded;
    }

    public sealed class SteamDeckProgress
    {
        public string Message;
        public long DoneBytes;
        public long TotalBytes;
        public int Percent => TotalBytes>0 ? (int)Math.Max(0,Math.Min(100,DoneBytes*100L/TotalBytes)) : -1;
    }

    // Pure package builder for USB flash drive / microSD card / LocalSend export. Zero network access.
    public static class SteamDeckPackage
    {
        public const string PackageFolderName="SoloStone-SteamDeck";
        public const string InstallScriptName="install-on-deck.sh";
        public const string DesktopFileName="Install SoloStone on Steam Deck.desktop";
        public const string ReadmeFileName="README-STEAMDECK.txt";
        public const long Fat32MaxFileBytes=4294967295L; // 4 GiB - 1
        public const long ExportHeadroomBytes=256L*1024*1024;
        public const long DeckMinExtraBytes=512L*1024*1024;

        static readonly HashSet<string> ExcludedTopDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "bepinex", "reports", "logs"
        };
        static readonly HashSet<string> ExcludedTopFiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "winhttp.dll", "doorstop_config.ini", "client.config", InstallRecord.Marker
        };

        // Validates a Windows Hearthstone folder (used when deploying from macOS or from a custom --source folder on Linux).
        public static string ValidateWindowsClientFolder(string folder) {
            if(string.IsNullOrWhiteSpace(folder))
                return "Choose a Windows Hearthstone folder (containing Hearthstone.exe).";
            string full=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            if(Directory.Exists(Path.Combine(full,"Hearthstone.app")) || string.Equals(Path.GetFileName(full),"Hearthstone.app",StringComparison.OrdinalIgnoreCase))
                return "Steam Deck runs the Windows version of Hearthstone (Hearthstone.exe) under Proton, not the macOS Hearthstone.app bundle. Choose a Windows Hearthstone folder, or select Update Only to update an existing Deck install.";
            if(!Directory.Exists(full))
                return "Windows Hearthstone folder not found: "+full;
            if(!File.Exists(Path.Combine(full,"Hearthstone.exe")))
                return "That folder does not contain Hearthstone.exe. Choose the Windows Hearthstone folder (not a macOS .app bundle).";
            try { Safety.NoLinks(full); }
            catch(InvalidOperationException e) { return e.Message; }
            foreach(string rel in ClientIdentity.WindowsPaths) {
                string file=Path.Combine(full,rel.Replace('/',Path.DirectorySeparatorChar));
                if(!File.Exists(file))
                    return "That Windows Hearthstone folder is missing "+rel+".";
                try {
                    byte[] data=File.ReadAllBytes(file);
                    int oldCount=ClientIdentity.Matches(data,ClientIdentity.OldName).Count;
                    int newCount=ClientIdentity.Matches(data,ClientIdentity.NewName).Count;
                    if(!((oldCount==1 && newCount==0) || (newCount==1 && oldCount==0)))
                        return "Unexpected client identity data in "+rel+".";
                } catch(Exception e) when(e is IOException || e is UnauthorizedAccessException) {
                    return "Could not read "+rel+": "+e.Message;
                }
            }
            return null;
        }

        // Enumerates the clean Hearthstone client files from a copy, omitting mod/loader/runtime files.
        public static (string Relative, string FullPath, long Length)[] EnumerateCleanClientFiles(string clientDir, IEnumerable<string> payloadKeys=null) {
            string full=Path.GetFullPath(clientDir).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            var payloadSet=new HashSet<string>(payloadKeys??Enumerable.Empty<string>(),StringComparer.OrdinalIgnoreCase);
            var files=new List<(string Relative, string FullPath, long Length)>();
            foreach(string path in Safety.Tree(full)) {
                string rel=path.Substring(full.Length+1).Replace('\\','/');
                string first=rel.IndexOf('/')>=0?rel.Substring(0,rel.IndexOf('/')):rel;
                if(rel.IndexOf('/')>=0 && ExcludedTopDirs.Contains(first)) continue;
                if(rel.IndexOf('/')<0 && ExcludedTopFiles.Contains(first)) continue;
                if(payloadSet.Contains(rel)) continue;
                if(rel.EndsWith(".solostone-tmp",StringComparison.OrdinalIgnoreCase)) continue;
                files.Add((rel,path,new FileInfo(path).Length));
            }
            files.Sort((a,b)=>string.CompareOrdinal(a.Relative,b.Relative));
            return files.ToArray();
        }

        public static string ResolvePackageDir(string chosenFolder) {
            string full=Path.GetFullPath(chosenFolder).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            string leaf=Path.GetFileName(full);
            if(string.Equals(leaf,PackageFolderName,StringComparison.OrdinalIgnoreCase)) return full;
            return Path.Combine(full,PackageFolderName);
        }

        // Steam Deck always runs Windows Hearthstone under Proton, so identity checks always target WindowsPaths.
        public static bool IsIdentityFile(string relativePath)
            => ClientIdentity.WindowsPaths.Any(p=>string.Equals(p,relativePath,StringComparison.OrdinalIgnoreCase));

        // Reverses ClientIdentity.Patch in memory so the Deck's Installer.Setup sees an unpatched source client.
        // ClientIdentity.NewName and ClientIdentity.OldName are identical length, so file sizes never change.
        public static byte[] RestoreOriginalIdentity(string relativePath, byte[] data) {
            int oldCount=ClientIdentity.Matches(data,ClientIdentity.OldName).Count;
            int newCount=ClientIdentity.Matches(data,ClientIdentity.NewName).Count;
            if(oldCount==1 && newCount==0) return data; // External unpatched Windows client.
            if(newCount!=1 || oldCount!=0)
                throw new InvalidOperationException("Cannot restore original client identity for "+relativePath+".");
            var restored=(byte[])data.Clone();
            byte[] oldBytes=Encoding.ASCII.GetBytes(ClientIdentity.OldName);
            Array.Copy(oldBytes,0,restored,ClientIdentity.Matches(data,ClientIdentity.NewName)[0],oldBytes.Length);
            return restored;
        }

        public static SteamDeckExportPlan Plan(
            string targetFolder,
            InstallRecord record,
            SteamDeckBundle bundle,
            string saveRoot,
            IEnumerable<string> registered,
            SteamDeckDeployMode mode,
            bool includeSaves,
            Func<string,string> resolve=null,
            string externalWindowsClient=null) {
            var plan=new SteamDeckExportPlan { Mode=mode, IncludeSaves=includeSaves };
            if(string.IsNullOrWhiteSpace(targetFolder)) { plan.Problem="Choose a destination folder (or USB drive / SD card)."; return plan; }
            try {
                string sourceClient=null;
                bool isExternal=!string.IsNullOrWhiteSpace(externalWindowsClient);
                if(mode==SteamDeckDeployMode.FullInstall) {
                    if(isExternal) {
                        string err=ValidateWindowsClientFolder(externalWindowsClient);
                        if(err!=null) { plan.Problem=err; return plan; }
                        sourceClient=Path.GetFullPath(externalWindowsClient).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                    } else if(record!=null && !string.IsNullOrEmpty(record.Client)) {
                        sourceClient=record.Client;
                    } else {
                        plan.Problem="Choose a Windows Hearthstone folder (containing Hearthstone.exe) for a Full Install, or select Update Only.";
                        return plan;
                    }
                }
                plan.SourceClientDir=sourceClient;
                plan.SourceIsExternal=isExternal;

                string full=Path.GetFullPath(targetFolder).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                string packageDir=ResolvePackageDir(full);
                plan.TargetFolder=full;
                plan.PackageDir=packageDir;
                Safety.NoLinks(full);
                Safety.NoLinks(packageDir);
                resolve=resolve??PhysicalPaths.Resolve;
                string resolvedPkg=resolve(packageDir);
                var protectedList=new List<string>();
                if(record!=null) {
                    if(!string.IsNullOrEmpty(record.Root)) protectedList.Add(record.Root);
                    if(!string.IsNullOrEmpty(record.Client)) protectedList.Add(record.Client);
                    if(!string.IsNullOrEmpty(record.Source)) protectedList.Add(record.Source);
                }
                if(!string.IsNullOrEmpty(saveRoot)) protectedList.Add(saveRoot);
                if(!string.IsNullOrEmpty(sourceClient)) protectedList.Add(sourceClient);
                foreach(string protectedPath in protectedList) {
                    string resolvedOther=resolve(Safety.Canonical(protectedPath));
                    if(Safety.Within(resolvedPkg,resolvedOther) || Safety.Within(resolvedOther,resolvedPkg)) {
                        plan.Problem="Choose a folder outside your SoloStone installation, Hearthstone folder, and saves.";
                        return plan;
                    }
                }
                foreach(string retail in registered??Enumerable.Empty<string>()) {
                    if(string.IsNullOrWhiteSpace(retail)) continue;
                    string resolvedRetail=resolve(Safety.Canonical(retail));
                    if(Safety.Within(resolvedPkg,resolvedRetail) || Safety.Within(resolvedRetail,resolvedPkg)) {
                        plan.Problem="Choose a folder separate from your installed Hearthstone folder.";
                        return plan;
                    }
                }
                if(File.Exists(packageDir)) { plan.Problem="A file named "+PackageFolderName+" already exists there."; return plan; }
                if(Directory.Exists(packageDir) && Directory.GetFileSystemEntries(packageDir).Length!=0) {
                    plan.Problem="The folder "+packageDir+" already contains files. Move it away or pick an empty folder.";
                    return plan;
                }

                long required=bundle.BundleBytes()+ExportHeadroomBytes;
                long largestFile=0;
                if(mode==SteamDeckDeployMode.FullInstall) {
                    var clientFiles=EnumerateCleanClientFiles(sourceClient,isExternal?null:record?.Payload?.Files?.Keys);
                    plan.ClientFileCount=clientFiles.Length;
                    foreach(var f in clientFiles) {
                        required+=f.Length;
                        if(f.Length>largestFile) largestFile=f.Length;
                    }
                }
                if(includeSaves && !string.IsNullOrEmpty(saveRoot) && Directory.Exists(saveRoot)) {
                    foreach(string f in Directory.GetFiles(saveRoot,"*",SearchOption.AllDirectories))
                        required+=new FileInfo(f).Length;
                }
                plan.RequiredBytes=required;

                try {
                    var rootPath=Path.GetPathRoot(full);
                    if(!string.IsNullOrEmpty(rootPath)) {
                        var drive=new DriveInfo(rootPath);
                        plan.FreeBytes=drive.AvailableFreeSpace;
                        plan.DriveFormat=drive.DriveFormat;
                    }
                } catch(Exception e) when(e is IOException || e is ArgumentException || e is UnauthorizedAccessException) {
                    plan.Problem="Could not read available space for that destination.";
                    return plan;
                }
                if(string.Equals(plan.DriveFormat,"FAT32",StringComparison.OrdinalIgnoreCase) && largestFile>Fat32MaxFileBytes) {
                    plan.Problem="That drive uses FAT32, which cannot store files larger than 4 GB. Reformat it as exFAT, or use Wi-Fi/LAN (SSH) or LocalSend instead.";
                    return plan;
                }
                if(plan.FreeBytes>0 && plan.FreeBytes<plan.RequiredBytes) {
                    plan.Problem="Not enough free space: about "+ClientUpgrade.Gb(plan.RequiredBytes)+" needed, "+ClientUpgrade.Gb(plan.FreeBytes)+" available.";
                    return plan;
                }
            } catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is ArgumentException) {
                plan.Problem=e.Message;
            }
            return plan;
        }

        public static SteamDeckExportResult Export(
            SteamDeckExportPlan plan,
            InstallRecord record,
            SteamDeckBundle bundle,
            Action<string> exportSavesZip,
            Action<SteamDeckProgress> progress=null,
            CancellationToken cancel=default(CancellationToken)) {
            if(plan==null || !plan.Ready) throw new InvalidOperationException(plan?.Problem??"Export plan is not ready.");
            // Verify the source client before putting it on removable media.
            if(plan.Mode==SteamDeckDeployMode.FullInstall) {
                progress?.Invoke(new SteamDeckProgress { Message="Verifying Windows Hearthstone folder…" });
                if(plan.SourceIsExternal) {
                    string err=ValidateWindowsClientFolder(plan.SourceClientDir);
                    if(err!=null) throw new InvalidOperationException(err);
                } else {
                    Hashes.Verify(record.Client,record.Files);
                    ClientIdentity.Verify(record.Client,record.IdentityFiles);
                }
            }
            string pkg=plan.PackageDir;
            Directory.CreateDirectory(pkg);
            string bundleOut=Path.Combine(pkg,"bundle");
            Directory.CreateDirectory(bundleOut);

            var clientFiles=plan.Mode==SteamDeckDeployMode.FullInstall
                ? EnumerateCleanClientFiles(plan.SourceClientDir,plan.SourceIsExternal?null:record?.Payload?.Files?.Keys)
                : new (string Relative, string FullPath, long Length)[0];
            long totalBytes=bundle.BundleBytes()+clientFiles.Sum(f=>f.Length);
            long doneBytes=0;

            void Report(string msg) => progress?.Invoke(new SteamDeckProgress { Message=msg, DoneBytes=doneBytes, TotalBytes=totalBytes });

            Report("Copying Steam Deck launcher and mod files…");
            CopyWithProgress(bundle.SolostonePath,Path.Combine(bundleOut,"solostone"),ref doneBytes,totalBytes,Report,"Copying Steam Deck launcher…",cancel);
            if(bundle.IconPath!=null) CopyWithProgress(bundle.IconPath,Path.Combine(bundleOut,"solostone.png"),ref doneBytes,totalBytes,Report,"Copying icon…",cancel);
            if(bundle.SteamArtDir!=null && Directory.Exists(bundle.SteamArtDir)) {
                string artOut=Path.Combine(bundleOut,"steam-art");
                foreach(string file in Directory.GetFiles(bundle.SteamArtDir,"*",SearchOption.AllDirectories)) {
                    cancel.ThrowIfCancellationRequested();
                    string rel=file.Substring(bundle.SteamArtDir.Length+1);
                    CopyWithProgress(file,Path.Combine(artOut,rel),ref doneBytes,totalBytes,Report,"Copying Steam Deck artwork…",cancel);
                }
            }
            CopyWithProgress(bundle.PayloadJsonPath,Path.Combine(bundleOut,"payload.json"),ref doneBytes,totalBytes,Report,"Copying mod manifest…",cancel);
            if(bundle.ReleaseJsonPath!=null) CopyWithProgress(bundle.ReleaseJsonPath,Path.Combine(bundleOut,"release.json"),ref doneBytes,totalBytes,Report,"Copying release info…",cancel);
            string legalBase=bundle.LegalFolder??bundle.AppFolder;
            foreach(string legal in new[]{"NOTICE.txt","NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt"}) {
                string src=Path.Combine(legalBase,legal);
                if(File.Exists(src)) File.Copy(src,Path.Combine(bundleOut,legal),true);
            }
            string licDir=Path.Combine(legalBase,"LICENSES");
            if(Directory.Exists(licDir)) CopyTree(licDir,Path.Combine(bundleOut,"LICENSES"),cancel);
            string payloadOut=Path.Combine(bundleOut,"payload");
            foreach(string file in Directory.GetFiles(bundle.PayloadDir,"*",SearchOption.AllDirectories)) {
                cancel.ThrowIfCancellationRequested();
                string rel=file.Substring(bundle.PayloadDir.Length+1);
                CopyWithProgress(file,Path.Combine(payloadOut,rel),ref doneBytes,totalBytes,Report,"Copying mod files…",cancel);
            }

            if(plan.Mode==SteamDeckDeployMode.FullInstall) {
                string clientOut=Path.Combine(pkg,"client");
                int index=0;
                foreach(var f in clientFiles) {
                    cancel.ThrowIfCancellationRequested();
                    index++;
                    string dst=Path.Combine(clientOut,f.Relative.Replace('/',Path.DirectorySeparatorChar));
                    string msg="Copying game file "+index+" of "+clientFiles.Length+": "+f.Relative;
                    if(IsIdentityFile(f.Relative)) {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        byte[] unpatched=RestoreOriginalIdentity(f.Relative,File.ReadAllBytes(f.FullPath));
                        File.WriteAllBytes(dst,unpatched);
                        doneBytes+=unpatched.Length;
                        Report(msg);
                    } else {
                        CopyWithProgress(f.FullPath,dst,ref doneBytes,totalBytes,Report,msg,cancel);
                    }
                }
            }

            string savesSha=null;
            if(plan.IncludeSaves && exportSavesZip!=null) {
                cancel.ThrowIfCancellationRequested();
                Report("Exporting saves…");
                string savesDir=Path.Combine(pkg,"saves");
                Directory.CreateDirectory(savesDir);
                string savesZip=Path.Combine(savesDir,"solostone-saves.zip");
                exportSavesZip(savesZip);
                savesSha=Hashes.FileHash(savesZip);
            }

            var manifest=new SteamDeckPackageManifest {
                Schema=1,
                Mode=plan.Mode==SteamDeckDeployMode.FullInstall?"full":"update",
                ReleaseVersion=bundle.ReleaseVersion??record?.ReleaseVersion,
                ClientVersion=plan.SourceIsExternal?null:record?.ClientVersion,
                HasClient=plan.Mode==SteamDeckDeployMode.FullInstall,
                HasSaves=savesSha!=null,
                SolostoneSha256=bundle.SolostoneSha256,
                PayloadJsonSha256=Hashes.FileHash(Path.Combine(bundleOut,"payload.json")),
                SavesZipSha256=savesSha,
            };
            Json.Save(Path.Combine(pkg,"package.json"),manifest);
            // LF line endings are required for bash and KDE .desktop execution on SteamOS.
            WriteUtf8Lf(Path.Combine(pkg,InstallScriptName),BuildInstallScript());
            WriteUtf8Lf(Path.Combine(pkg,DesktopFileName),BuildDesktopEntry());
            WriteUtf8Lf(Path.Combine(pkg,ReadmeFileName),BuildReadme(manifest));
            Report("Steam Deck package ready: "+pkg);
            return new SteamDeckExportResult {
                PackageDir=pkg,
                Manifest=manifest,
                ClientFilesCopied=clientFiles.Length,
                SavesIncluded=savesSha!=null,
            };
        }

        public static string BuildInstallScript() => string.Join("\n", new[] {
            "#!/bin/bash",
            "set -euo pipefail",
            "HERE=\"$(cd \"$(dirname \"$0\")\" && pwd)\"",
            "LAUNCHER_DIR=\"$HOME/Games/SoloStone/launcher\"",
            "BUNDLE=\"$HERE/bundle\"",
            "SAVES=\"$HERE/saves/solostone-saves.zip\"",
            "CLIENT=\"$HERE/client\"",
            "CONFIG=\"${XDG_CONFIG_HOME:-$HOME/.config}/solostone/linux.json\"",
            "echo \"=== SoloStone Steam Deck Installer ===\"",
            "echo \"\"",
            "if [ ! -f \"$BUNDLE/solostone\" ]; then",
            "  echo \"ERROR: Missing bundle/solostone next to this script.\" >&2",
            "  read -r -p \"Press Enter to close...\" _",
            "  exit 1",
            "fi",
            "SAVES_ARGS=()",
            "if [ -f \"$SAVES\" ]; then",
            "  SAVES_ARGS=(--saves \"$SAVES\")",
            "fi",
            "if [ -f \"$CONFIG\" ] && [ -x \"$LAUNCHER_DIR/solostone\" ]; then",
            "  echo \"Existing SoloStone installation detected — updating in place (your client and saves are kept)...\"",
            "  \"$LAUNCHER_DIR/solostone\" update --from \"$BUNDLE\" \"${SAVES_ARGS[@]}\"",
            "else",
            "  if [ ! -d \"$CLIENT\" ]; then",
            "    echo \"ERROR: No existing SoloStone install was found and this package is update-only (no client/ folder).\" >&2",
            "    echo \"Export a Full Install package first (with a Windows Hearthstone folder).\" >&2",
            "    read -r -p \"Press Enter to close...\" _",
            "    exit 1",
            "  fi",
            "  mkdir -p \"$LAUNCHER_DIR\"",
            "  cp -a \"$BUNDLE/.\" \"$LAUNCHER_DIR/\"",
            "  chmod 755 \"$LAUNCHER_DIR/solostone\"",
            "  echo \"Installing SoloStone for Steam Deck (Proton)...\"",
            "  \"$LAUNCHER_DIR/solostone\" setup --steam-deck --source \"$CLIENT\" \"${SAVES_ARGS[@]}\"",
            "fi",
            "echo \"\"",
            "echo \"Done! Switch back to Gaming Mode, open SoloStone under Non-Steam Games,\"",
            "echo \"and set its Controller Layout to Valve's \\\"Mouse Only\\\" template.\"",
            "echo \"\"",
            "read -r -p \"Press Enter to close...\" _",
            ""
        });

        public static string BuildDesktopEntry() => string.Join("\n", new[] {
            "[Desktop Entry]",
            "Type=Application",
            "Name=Install SoloStone on Steam Deck",
            "Comment=Install or update SoloStone on this Steam Deck",
            "Exec=sh -c 'd=$(dirname \"$1\"); exec konsole -e bash \"$d/install-on-deck.sh\"' _ %k",
            "Icon=utilities-terminal",
            "Terminal=false",
            ""
        });

        public static string BuildReadme(SteamDeckPackageManifest manifest) {
            var lines=new List<string> {
                "SoloStone for Steam Deck ("+(manifest.HasClient?"Full Install":"Update Only")+")",
                "SoloStone version: "+(manifest.ReleaseVersion??"unknown"),
                "Hearthstone client version: "+(manifest.ClientVersion??"Windows"),
                manifest.HasSaves?"Includes your saves (backed up before import).":"Does not include saves.",
                "",
                "How to install on your Steam Deck:",
                "1. Move this entire "+PackageFolderName+" folder to your Steam Deck:",
                "   - USB drive / microSD card: plug it into your Deck in Desktop Mode.",
                "   - LocalSend: send this folder to your Deck in Desktop Mode (saves to Downloads).",
                "2. Open the "+PackageFolderName+" folder in Dolphin (file manager) and double-click:",
                "   \"Install SoloStone on Steam Deck.desktop\"",
                "   (If it asks, allow running it. Or right-click inside the folder -> Open Terminal Here, and run:",
                "    bash install-on-deck.sh)",
                "3. Return to Gaming Mode, open SoloStone under Non-Steam Games,",
                "   and set its Controller Layout to Valve's \"Mouse Only\" template.",
                "",
                "Tip: To update later, plug the Deck into the same Wi-Fi and use SSH in the SoloStone launcher",
                "for 1-click updates, or export an Update Only package.",
                ""
            };
            return string.Join("\n",lines);
        }

        static void WriteUtf8Lf(string path, string content) => File.WriteAllText(path,content.Replace("\r\n","\n"),new UTF8Encoding(false));

        static void CopyTree(string source, string destination, CancellationToken cancel) {
            Directory.CreateDirectory(destination);
            foreach(string dir in Directory.GetDirectories(source,"*",SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(destination,dir.Substring(source.Length+1)));
            foreach(string file in Directory.GetFiles(source,"*",SearchOption.AllDirectories)) {
                cancel.ThrowIfCancellationRequested();
                string rel=file.Substring(source.Length+1);
                string dst=Path.Combine(destination,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(file,dst,true);
            }
        }

        static void CopyWithProgress(string source, string destination, ref long doneBytes, long totalBytes, Action<string> report, string message, CancellationToken cancel) {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var buffer=new byte[1024*1024];
            long lastReport=0;
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(destination,FileMode.Create,FileAccess.Write,FileShare.None)) {
                int read;
                while((read=input.Read(buffer,0,buffer.Length))>0) {
                    cancel.ThrowIfCancellationRequested();
                    output.Write(buffer,0,read);
                    doneBytes+=read;
                    if(doneBytes-lastReport>=4*1024*1024) { lastReport=doneBytes; report(message); }
                }
            }
            report(message);
        }
    }
}
