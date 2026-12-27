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

    [DataContract] public sealed class SteamDeckExportMarker
    {
        [DataMember(Name="schema")] public int Schema=1;
        [DataMember(Name="tool")] public string Tool="SoloStone";
        [DataMember(Name="state")] public string State="in-progress";
        [DataMember(Name="exportId")] public string ExportId;
    }

    public sealed class SteamDeckBundle
    {
        public string AppFolder;
        public string SolostonePath;
        public string IconPath;
        public string SteamArtDir;
        public string FontsDir;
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

        // Supports these launcher bundle layouts:
        //   A (Windows app/):     <app>/deck/solostone + <app>/deck/deck-manifest.json + <app>/payload.json + <app>/payload/
        //   B (standalone):       <dir>/solostone + <dir>/deck-manifest.json + <dir>/payload.json + <dir>/payload/ (or inside <dir>/deck/)
        //   C (Linux launcher):   <dir>/solostone directly beside <dir>/payload.json + <dir>/payload/ (no deck-manifest.json required)
        public static SteamDeckBundle Load(string appFolder) {
            if(string.IsNullOrWhiteSpace(appFolder) || !Directory.Exists(appFolder))
                throw new InvalidOperationException("SoloStone Steam Deck bundle files are missing.");
            string app=SteamDeckPackage.NormalizeFolderPath(appFolder);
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
            if(Directory.Exists(steamArtDir)) Safety.NoLinks(steamArtDir);
            string fontsDir=Path.Combine(payloadRoot,"fonts");
            if(!Directory.Exists(fontsDir)) fontsDir=Path.Combine(Path.GetDirectoryName(solostone),"fonts");
            if(Directory.Exists(fontsDir)) Safety.NoLinks(fontsDir);
            if(File.Exists(manifestPath)) {
                Safety.NoLinks(manifestPath);
                var manifest=Json.Read<DeckManifest>(manifestPath);
                if(manifest.Schema!=1 || string.IsNullOrEmpty(manifest.SolostoneSha256))
                    throw new InvalidOperationException("deck-manifest.json is invalid or unreadable.");
                if(!Safety.Same(actualBin,manifest.SolostoneSha256))
                    throw new InvalidOperationException("The bundled Steam Deck launcher (solostone) failed its integrity check.");
                if(File.Exists(icon)) {
                    Safety.NoLinks(icon);
                    if(!string.IsNullOrEmpty(manifest.IconSha256) && !Safety.Same(Hashes.FileHash(icon),manifest.IconSha256))
                        throw new InvalidOperationException("The bundled Steam Deck icon (solostone.png) failed its integrity check.");
                }
                if(manifest.SteamArt!=null) {
                    foreach(var kv in manifest.SteamArt) {
                        SteamDeckPackage.ValidateRelativePath(kv.Key);
                        string artPath=Safety.Child(steamArtDir,kv.Key);
                        if(!File.Exists(artPath))
                            throw new InvalidOperationException("The bundled Steam Deck artwork ("+kv.Key+") is missing.");
                        if(!Safety.Same(Hashes.FileHash(artPath),kv.Value))
                            throw new InvalidOperationException("The bundled Steam Deck artwork ("+kv.Key+") failed its integrity check.");
                    }
                }
            }
            var payload=Json.Read<Payload>(payloadJson);
            // Steam Deck always runs Windows Hearthstone under Proton.
            payload.VerifyWindows(payloadDir);
            var release=ReleaseInfo.TryRead(payloadRoot);
            return new SteamDeckBundle {
                AppFolder=payloadRoot,
                SolostonePath=solostone,
                IconPath=File.Exists(icon)?icon:null,
                SteamArtDir=Directory.Exists(steamArtDir)?steamArtDir:null,
                FontsDir=Directory.Exists(fontsDir)?fontsDir:null,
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
                foreach(string file in Safety.Tree(SteamArtDir)) total+=new FileInfo(file).Length;
            }
            if(FontsDir!=null && Directory.Exists(FontsDir)) {
                foreach(string file in Safety.Tree(FontsDir)) total+=new FileInfo(file).Length;
            }
            if(ReleaseJsonPath!=null && File.Exists(ReleaseJsonPath)) total+=new FileInfo(ReleaseJsonPath).Length;
            foreach(string file in Safety.Tree(PayloadDir)) total+=new FileInfo(file).Length;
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
        public const string ExportMarkerName=".solostone-export-in-progress";
        public const string ExportFilesListName=".solostone-export-files.txt";
        public const long Fat32MaxFileBytes=4294967295L; // 4 GiB - 1
        public const long ExportHeadroomBytes=256L*1024*1024;
        public const long DeckMinExtraBytes=1024L*1024*1024;

        // Preserves filesystem roots (e.g. "E:\" on Windows and "/" on Unix) so drive roots do not turn drive-relative.
        public static string NormalizeFolderPath(string path) {
            string full=Path.GetFullPath(path);
            string root=Path.GetPathRoot(full);
            if(!string.IsNullOrEmpty(root) && string.Equals(full,root,StringComparison.OrdinalIgnoreCase))
                return root;
            string trimmed=full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            if(!string.IsNullOrEmpty(root) && trimmed.Length<root.Length) return root;
            return trimmed;
        }

        // Validates a forward-slash relative path against absolute paths, drive letters, backslashes, and traversal segments.
        public static void ValidateRelativePath(string relative) {
            if(string.IsNullOrEmpty(relative) || relative.IndexOf(':')>=0 || relative.IndexOf('\\')>=0
                || relative.StartsWith("/",StringComparison.Ordinal) || Path.IsPathRooted(relative))
                throw new InvalidOperationException("Package contains an unsafe relative path: "+relative);
            foreach(string part in relative.Split('/')) {
                if(part.Length==0 || part=="." || part=="..")
                    throw new InvalidOperationException("Package contains an unsafe relative path: "+relative);
            }
        }

        // Normalizes a raw filesystem relative path before validating. On Unix, literal backslashes are rejected rather than converted.
        public static string NormalizeRelativePath(string rawRelative) {
            if(string.IsNullOrEmpty(rawRelative))
                throw new InvalidOperationException("Package contains an empty relative path.");
            string rel=Path.DirectorySeparatorChar=='\\' ? rawRelative.Replace('\\','/') : rawRelative;
            ValidateRelativePath(rel);
            return rel;
        }

        public static bool IsIncompleteExport(string packageDir) {
            if(string.IsNullOrWhiteSpace(packageDir) || !Directory.Exists(packageDir)) return false;
            try {
                Safety.NoLinks(packageDir);
                string marker=Safety.Child(packageDir,ExportMarkerName);
                string listPath=Safety.Child(packageDir,ExportFilesListName);
                if(!File.Exists(marker) || !File.Exists(listPath)) return false;
                var info=Json.Read<SteamDeckExportMarker>(marker);
                if(info==null || info.Schema!=1 || !string.Equals(info.Tool,"SoloStone",StringComparison.Ordinal)
                    || !string.Equals(info.State,"in-progress",StringComparison.Ordinal) || string.IsNullOrWhiteSpace(info.ExportId))
                    return false;
                // Refuse cleanup if a completed package manifest already sits in this folder.
                if(File.Exists(Safety.Child(packageDir,"package.json"))) return false;
                // Reject linked entries anywhere inside the candidate directory.
                foreach(string _ in Safety.Tree(packageDir)) { }
                return true;
            } catch { return false; }
        }

        // Removes ONLY the files recorded in ExportFilesListName plus the marker and list itself,
        // and prunes empty directories. Any unrelated files added by the user are preserved untouched.
        public static void RemoveIncompleteExport(string packageDir) {
            if(!IsIncompleteExport(packageDir))
                throw new InvalidOperationException("That folder is not a verified incomplete SoloStone export.");
            string pkg=NormalizeFolderPath(packageDir);
            string listPath=Safety.Child(pkg,ExportFilesListName);
            string markerPath=Safety.Child(pkg,ExportMarkerName);
            string[] recorded=File.ReadAllLines(listPath,new UTF8Encoding(false));
            foreach(string raw in recorded) {
                string rel=raw.Trim();
                if(rel.Length==0) continue;
                ValidateRelativePath(rel);
                string target=Safety.Child(pkg,rel);
                if(File.Exists(target)) Atomic.DeleteWritable(target);
            }
            if(File.Exists(listPath)) Atomic.DeleteWritable(listPath);
            if(File.Exists(markerPath)) Atomic.DeleteWritable(markerPath);
            // Delete only empty subdirectories bottom-up, and pkg itself only if completely empty.
            foreach(string dir in Directory.GetDirectories(pkg,"*",SearchOption.AllDirectories).OrderByDescending(d=>d.Length)) {
                Safety.NoLinks(dir);
                if(Directory.GetFileSystemEntries(dir).Length==0) Directory.Delete(dir,false);
            }
            if(Directory.GetFileSystemEntries(pkg).Length==0) Directory.Delete(pkg,false);
        }

        static readonly HashSet<string> ExcludedTopDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "bepinex", "reports", "logs"
        };
        static readonly HashSet<string> ExcludedTopFiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "winhttp.dll", "doorstop_config.ini", "client.config", InstallRecord.Marker
        };

        // Validates a Windows Hearthstone folder (used with a custom --source folder on Linux).
        public static string ValidateWindowsClientFolder(string folder) {
            if(string.IsNullOrWhiteSpace(folder))
                return "Choose a Windows Hearthstone folder (containing Hearthstone.exe).";
            string full=NormalizeFolderPath(folder);
            if(Directory.Exists(Path.Combine(full,"Hearthstone.app")) || string.Equals(Path.GetFileName(full),"Hearthstone.app",StringComparison.OrdinalIgnoreCase))
                return "Steam Deck runs the Windows version of Hearthstone (Hearthstone.exe) under Proton, not the macOS Hearthstone.app bundle. Choose a Windows Hearthstone folder, or select Update Only to update an existing Deck install.";
            if(!Directory.Exists(full))
                return "Windows Hearthstone folder not found: "+full;
            if(!File.Exists(Path.Combine(full,"Hearthstone.exe")))
                return "That folder does not contain Hearthstone.exe. Choose the Windows Hearthstone folder (not a macOS .app bundle).";
            try { Safety.NoLinks(full); }
            catch(InvalidOperationException e) { return e.Message; }
            foreach(string rel in ClientIdentity.WindowsPaths) {
                string file=Safety.Child(full,rel);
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
            string full=NormalizeFolderPath(clientDir);
            string prefix=full.EndsWith(Path.DirectorySeparatorChar.ToString(),StringComparison.Ordinal)?full:full+Path.DirectorySeparatorChar;
            var payloadSet=new HashSet<string>(payloadKeys??Enumerable.Empty<string>(),StringComparer.OrdinalIgnoreCase);
            var files=new List<(string Relative, string FullPath, long Length)>();
            foreach(string path in Safety.Tree(full)) {
                string rawRel=path.Substring(prefix.Length);
                string rel=NormalizeRelativePath(rawRel);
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
            string full=NormalizeFolderPath(chosenFolder);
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
                        sourceClient=NormalizeFolderPath(externalWindowsClient);
                    } else if(record!=null && !string.IsNullOrEmpty(record.Client)) {
                        sourceClient=record.Client;
                    } else {
                        plan.Problem="Choose a Windows Hearthstone folder (containing Hearthstone.exe) for a Full Install, or select Update Only.";
                        return plan;
                    }
                }
                plan.SourceClientDir=sourceClient;
                plan.SourceIsExternal=isExternal;

                string full=NormalizeFolderPath(targetFolder);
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
                    plan.Problem=IsIncompleteExport(packageDir)
                        ? "An incomplete SoloStone export was found in "+packageDir+". Remove that incomplete export or pick a different folder."
                        : "The folder "+packageDir+" already contains files. Move it away or pick an empty folder.";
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
                    foreach(string f in Safety.Tree(saveRoot))
                        required+=new FileInfo(f).Length;
                }
                plan.RequiredBytes=required;

                try {
                    var drive=FsOps.DriveFor(full);
                    plan.FreeBytes=drive.AvailableFreeSpace;
                    plan.DriveFormat=drive.DriveFormat;
                } catch(Exception e) when(e is IOException || e is ArgumentException || e is UnauthorizedAccessException) {
                    plan.Problem="Could not read available space for that destination.";
                    return plan;
                }
                if(string.Equals(plan.DriveFormat,"FAT32",StringComparison.OrdinalIgnoreCase) && largestFile>Fat32MaxFileBytes) {
                    plan.Problem="That drive uses FAT32, which cannot store files larger than 4 GB. Use a different exFAT drive, Wi-Fi, or LocalSend instead. (Warning: formatting a drive erases everything on it — back up your files first.)";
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
            Safety.NoLinks(pkg);
            if(File.Exists(pkg))
                throw new InvalidOperationException("A file named "+PackageFolderName+" already exists there.");
            if(Directory.Exists(pkg) && Directory.GetFileSystemEntries(pkg).Length!=0)
                throw new InvalidOperationException(IsIncompleteExport(pkg)
                    ? "An incomplete SoloStone export was found in "+pkg+". Remove that incomplete export or pick a different folder."
                    : "The folder "+pkg+" already contains files. Move it away or pick an empty folder.");
            Directory.CreateDirectory(pkg);
            string marker=Safety.Child(pkg,ExportMarkerName);
            string filesListPath=Safety.Child(pkg,ExportFilesListName);
            using(var fs=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                byte[] stamp=JsonBytes.ToBytes(new SteamDeckExportMarker { Schema=1, Tool="SoloStone", State="in-progress", ExportId=Guid.NewGuid().ToString("N") });
                fs.Write(stamp,0,stamp.Length);
            }
            using(var listWriter=new StreamWriter(new FileStream(filesListPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false)) { NewLine="\n", AutoFlush=true }) {
                void Track(string relPath) {
                    ValidateRelativePath(relPath);
                    listWriter.WriteLine(relPath);
                }
                string bundleOut=Safety.Child(pkg,"bundle");
                Directory.CreateDirectory(bundleOut);

                var clientFiles=plan.Mode==SteamDeckDeployMode.FullInstall
                    ? EnumerateCleanClientFiles(plan.SourceClientDir,plan.SourceIsExternal?null:record?.Payload?.Files?.Keys)
                    : new (string Relative, string FullPath, long Length)[0];
                long totalBytes=bundle.BundleBytes()+clientFiles.Sum(f=>f.Length);
                long doneBytes=0;

                void Report(string msg) => progress?.Invoke(new SteamDeckProgress { Message=msg, DoneBytes=doneBytes, TotalBytes=totalBytes });

                Report("Copying Steam Deck launcher and mod files…");
                CopyWithProgress(bundle.SolostonePath,Safety.Child(bundleOut,"solostone"),ref doneBytes,totalBytes,Report,"Copying Steam Deck launcher…",cancel,()=>Track("bundle/solostone"));
                if(bundle.IconPath!=null)
                    CopyWithProgress(bundle.IconPath,Safety.Child(bundleOut,"solostone.png"),ref doneBytes,totalBytes,Report,"Copying icon…",cancel,()=>Track("bundle/solostone.png"));
                if(bundle.SteamArtDir!=null && Directory.Exists(bundle.SteamArtDir)) {
                    string artOut=Safety.Child(bundleOut,"steam-art");
                    string artPrefix=NormalizeFolderPath(bundle.SteamArtDir)+Path.DirectorySeparatorChar;
                    foreach(string file in Safety.Tree(bundle.SteamArtDir)) {
                        cancel.ThrowIfCancellationRequested();
                        string rel=NormalizeRelativePath(file.Substring(artPrefix.Length));
                        string tracked="bundle/steam-art/"+rel;
                        CopyWithProgress(file,Safety.Child(artOut,rel),ref doneBytes,totalBytes,Report,"Copying Steam Deck artwork…",cancel,()=>Track(tracked));
                    }
                }
                if(bundle.FontsDir!=null && Directory.Exists(bundle.FontsDir)) {
                    string fontsOut=Safety.Child(bundleOut,"fonts");
                    string fontsPrefix=NormalizeFolderPath(bundle.FontsDir)+Path.DirectorySeparatorChar;
                    foreach(string file in Safety.Tree(bundle.FontsDir)) {
                        cancel.ThrowIfCancellationRequested();
                        string rel=NormalizeRelativePath(file.Substring(fontsPrefix.Length));
                        string tracked="bundle/fonts/"+rel;
                        CopyWithProgress(file,Safety.Child(fontsOut,rel),ref doneBytes,totalBytes,Report,"Copying UI font…",cancel,()=>Track(tracked));
                    }
                }
                CopyWithProgress(bundle.PayloadJsonPath,Safety.Child(bundleOut,"payload.json"),ref doneBytes,totalBytes,Report,"Copying mod manifest…",cancel,()=>Track("bundle/payload.json"));
                if(bundle.ReleaseJsonPath!=null)
                    CopyWithProgress(bundle.ReleaseJsonPath,Safety.Child(bundleOut,"release.json"),ref doneBytes,totalBytes,Report,"Copying release info…",cancel,()=>Track("bundle/release.json"));
                string legalBase=bundle.LegalFolder??bundle.AppFolder;
                foreach(string legal in new[]{"NOTICE.txt","NOTICE","LICENSE","LICENSE-ADDITIONAL-PERMISSION.md","SOURCE.txt"}) {
                    string src=Safety.Child(legalBase,legal);
                    if(File.Exists(src)) { Safety.NoLinks(src); CopyExclusive(src,Safety.Child(bundleOut,legal),()=>Track("bundle/"+legal)); }
                }
                string licDir=Path.Combine(legalBase,"LICENSES");
                if(Directory.Exists(licDir)) {
                    string licOut=Safety.Child(bundleOut,"LICENSES");
                    string licPrefix=NormalizeFolderPath(licDir)+Path.DirectorySeparatorChar;
                    foreach(string file in Safety.Tree(licDir)) {
                        cancel.ThrowIfCancellationRequested();
                        string rel=NormalizeRelativePath(file.Substring(licPrefix.Length));
                        string tracked="bundle/LICENSES/"+rel;
                        CopyExclusive(file,Safety.Child(licOut,rel),()=>Track(tracked));
                    }
                }
                string payloadOut=Safety.Child(bundleOut,"payload");
                string payloadPrefix=NormalizeFolderPath(bundle.PayloadDir)+Path.DirectorySeparatorChar;
                foreach(string file in Safety.Tree(bundle.PayloadDir)) {
                    cancel.ThrowIfCancellationRequested();
                    string rel=NormalizeRelativePath(file.Substring(payloadPrefix.Length));
                    string tracked="bundle/payload/"+rel;
                    CopyWithProgress(file,Safety.Child(payloadOut,rel),ref doneBytes,totalBytes,Report,"Copying mod files…",cancel,()=>Track(tracked));
                }

                if(plan.Mode==SteamDeckDeployMode.FullInstall) {
                    string clientOut=Safety.Child(pkg,"client");
                    int index=0;
                    foreach(var f in clientFiles) {
                        cancel.ThrowIfCancellationRequested();
                        index++;
                        ValidateRelativePath(f.Relative);
                        string dst=Safety.Child(clientOut,f.Relative);
                        string msg="Copying game file "+index+" of "+clientFiles.Length+": "+f.Relative;
                        if(IsIdentityFile(f.Relative)) {
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            byte[] unpatched=RestoreOriginalIdentity(f.Relative,File.ReadAllBytes(f.FullPath));
                            using(var outStream=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                                Track("client/"+f.Relative);
                                outStream.Write(unpatched,0,unpatched.Length);
                            }
                            doneBytes+=unpatched.Length;
                            Report(msg);
                        } else {
                            string tracked="client/"+f.Relative;
                            CopyWithProgress(f.FullPath,dst,ref doneBytes,totalBytes,Report,msg,cancel,()=>Track(tracked));
                        }
                    }
                }

                string savesSha=null;
                if(plan.IncludeSaves && exportSavesZip!=null) {
                    cancel.ThrowIfCancellationRequested();
                    Report("Exporting saves…");
                    string savesDir=Safety.Child(pkg,"saves");
                    Directory.CreateDirectory(savesDir);
                    string savesZip=Safety.Child(savesDir,"solostone-saves.zip");
                    exportSavesZip(savesZip);
                    Track("saves/solostone-saves.zip");
                    Safety.NoLinks(savesZip);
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
                    PayloadJsonSha256=Hashes.FileHash(Safety.Child(bundleOut,"payload.json")),
                    SavesZipSha256=savesSha,
                };
                Json.Save(Safety.Child(pkg,"package.json"),manifest);
                Track("package.json");
                // LF line endings are required for bash and KDE .desktop execution on SteamOS.
                WriteUtf8Lf(Safety.Child(pkg,InstallScriptName),BuildInstallScript());
                Track(InstallScriptName);
                WriteUtf8Lf(Safety.Child(pkg,DesktopFileName),BuildDesktopEntry());
                Track(DesktopFileName);
                WriteUtf8Lf(Safety.Child(pkg,ReadmeFileName),BuildReadme(manifest));
                Track(ReadmeFileName);
                listWriter.Flush();
                Report("Steam Deck package ready: "+pkg);
                var result=new SteamDeckExportResult {
                    PackageDir=pkg,
                    Manifest=manifest,
                    ClientFilesCopied=clientFiles.Length,
                    SavesIncluded=savesSha!=null,
                };
                listWriter.Dispose();
                if(File.Exists(filesListPath)) File.Delete(filesListPath);
                if(File.Exists(marker)) File.Delete(marker);
                return result;
            }
        }

        public static string BuildInstallScript() => string.Join("\n", new[] {
            "#!/bin/bash",
            "set -euo pipefail",
            "pause_and_exit() {",
            "  local code=\"${1:-1}\"",
            "  echo \"\"",
            "  read -r -p \"Press Enter to close...\" _ || true",
            "  exit \"$code\"",
            "}",
            "on_err() {",
            "  local code=$?",
            "  echo \"\" >&2",
            "  echo \"ERROR: Setup did not finish (step exited with code $code). Nothing else was run.\" >&2",
            "  pause_and_exit \"$code\"",
            "}",
            "trap on_err ERR",
            "HERE=\"$(cd \"$(dirname \"$0\")\" && pwd)\"",
            "LAUNCHER_DIR=\"$HOME/Games/SoloStone/launcher\"",
            "BUNDLE=\"$HERE/bundle\"",
            "MANIFEST=\"$HERE/package.json\"",
            "SAVES=\"$HERE/saves/solostone-saves.zip\"",
            "CLIENT=\"$HERE/client\"",
            "echo \"=== SoloStone Steam Deck Installer ===\"",
            "echo \"\"",
            "if [ ! -f \"$MANIFEST\" ] || [ ! -f \"$BUNDLE/solostone\" ] || [ ! -f \"$BUNDLE/payload.json\" ]; then",
            "  echo \"ERROR: This SoloStone package is incomplete (missing package.json, bundle/solostone, or bundle/payload.json).\" >&2",
            "  pause_and_exit 1",
            "fi",
            "if ! command -v python3 >/dev/null 2>&1; then",
            "  echo \"ERROR: python3 is required to verify this package before installing.\" >&2",
            "  pause_and_exit 1",
            "fi",
            "PKG_INFO=\"$(python3 - \"$HERE\" <<'PY'",
            "import hashlib, json, os, sys",
            "here = sys.argv[1]",
            "def sha256(path):",
            "    h = hashlib.sha256()",
            "    with open(path, 'rb') as f:",
            "        for chunk in iter(lambda: f.read(1024 * 1024), b''):",
            "            h.update(chunk)",
            "    return h.hexdigest().upper()",
            "with open(os.path.join(here, 'package.json'), 'r', encoding='utf-8') as f:",
            "    m = json.load(f)",
            "if m.get('schema') != 1:",
            "    raise SystemExit('ERROR: Unsupported package.json schema.')",
            "mode = m.get('mode')",
            "has_client = bool(m.get('hasClient'))",
            "has_saves = bool(m.get('hasSaves'))",
            "if mode not in ('full', 'update') or has_client != (mode == 'full'):",
            "    raise SystemExit('ERROR: package.json mode and hasClient flags do not match.')",
            "bin_path = os.path.join(here, 'bundle', 'solostone')",
            "pay_path = os.path.join(here, 'bundle', 'payload.json')",
            "sav_path = os.path.join(here, 'saves', 'solostone-saves.zip')",
            "for p in (bin_path, pay_path):",
            "    if os.path.islink(p) or not os.path.isfile(p):",
            "        raise SystemExit('ERROR: Missing or linked bundle file: ' + p)",
            "if sha256(bin_path) != str(m.get('solostoneSha256', '')).upper():",
            "    raise SystemExit('ERROR: bundle/solostone failed integrity verification.')",
            "if sha256(pay_path) != str(m.get('payloadJsonSha256', '')).upper():",
            "    raise SystemExit('ERROR: bundle/payload.json failed integrity verification.')",
            "if has_saves:",
            "    if os.path.islink(sav_path) or not os.path.isfile(sav_path):",
            "        raise SystemExit('ERROR: Expected saves/solostone-saves.zip is missing or linked.')",
            "    if sha256(sav_path) != str(m.get('savesZipSha256', '')).upper():",
            "        raise SystemExit('ERROR: saves/solostone-saves.zip failed integrity verification.')",
            "elif os.path.exists(sav_path):",
            "    raise SystemExit('ERROR: Found an unexpected saves/solostone-saves.zip even though hasSaves is false.')",
            "client_dir = os.path.join(here, 'client')",
            "if has_client and (os.path.islink(client_dir) or not os.path.isdir(client_dir)):",
            "    raise SystemExit('ERROR: Full Install package is missing its client/ folder.')",
            "print(f'{mode}|{1 if has_saves else 0}')",
            "PY",
            ")\"",
            "MODE=\"${PKG_INFO%%|*}\" ",
            "HAS_SAVES=\"${PKG_INFO##*|}\" ",
            "MODE=\"${MODE// /}\"",
            "HAS_SAVES=\"${HAS_SAVES// /}\"",
            "DECK_BASE=\"$HOME/Games/SoloStone\"",
            "for d in \"$DECK_BASE\" \"$LAUNCHER_DIR\"; do",
            "  if [ -L \"$d\" ]; then",
            "    echo \"ERROR: Linked destination directory is not allowed: $d\" >&2",
            "    pause_and_exit 1",
            "  fi",
            "done",
            "mkdir -p \"$DECK_BASE\"",
            "STAGE_BUNDLE=\"$(mktemp -d \"$DECK_BASE/.incoming-usb.XXXXXX\")\"",
            "OUT_LOG=\"$(mktemp \"$DECK_BASE/.install-log.XXXXXX\")\"",
            "cleanup_stage() { rm -rf \"$STAGE_BUNDLE\" \"$OUT_LOG\"; }",
            "trap cleanup_stage EXIT",
            "# Stage off the USB/SD mount first so read-only or noexec media works.",
            "cp -r \"$BUNDLE/.\" \"$STAGE_BUNDLE/\"",
            "chmod 755 \"$STAGE_BUNDLE/solostone\"",
            "PROBE_JSON=\"$(\"$STAGE_BUNDLE/solostone\" deck-probe --json)\"",
            "IS_INSTALLED=\"$(python3 -c 'import json,sys; print(\"1\" if json.loads(sys.argv[1]).get(\"installed\") else \"0\")' \"$PROBE_JSON\")\"",
            "SAVES_ARGS=()",
            "if [ \"$HAS_SAVES\" = \"1\" ]; then",
            "  echo \"Note: This package will REPLACE your Deck saves and settings with the included backup (your current Deck saves are backed up first).\"",
            "  echo \"\"",
            "  SAVES_ARGS=(--saves \"$SAVES\")",
            "fi",
            "if [ \"$IS_INSTALLED\" = \"1\" ]; then",
            "  if [ \"$MODE\" = \"full\" ]; then",
            "    echo \"ERROR: SoloStone is already installed on this Steam Deck.\" >&2",
            "    echo \"This Full Install package will not overwrite your existing game client.\" >&2",
            "    echo \"To update SoloStone while keeping your client and saves, export an Update Only package.\" >&2",
            "    echo \"To replace the game client completely, run: $LAUNCHER_DIR/solostone uninstall\" >&2",
            "    pause_and_exit 1",
            "  fi",
            "  if [ ! -x \"$LAUNCHER_DIR/solostone\" ]; then",
            "    mkdir -p \"$LAUNCHER_DIR\"",
            "    cp -r \"$STAGE_BUNDLE/.\" \"$LAUNCHER_DIR/\"",
            "    chmod 755 \"$LAUNCHER_DIR/solostone\"",
            "  fi",
            "  echo \"Updating SoloStone in place (keeping your Hearthstone client)...\"",
            "  \"$LAUNCHER_DIR/solostone\" update --from \"$STAGE_BUNDLE\" \"${SAVES_ARGS[@]}\" 2>&1 | tee \"$OUT_LOG\"",
            "else",
            "  if [ \"$MODE\" != \"full\" ] || [ ! -d \"$CLIENT\" ]; then",
            "    echo \"ERROR: No existing SoloStone install was found and this package is update-only (no client/ folder).\" >&2",
            "    echo \"Export a Full Install package first (with a Windows Hearthstone folder).\" >&2",
            "    pause_and_exit 1",
            "  fi",
            "  mkdir -p \"$LAUNCHER_DIR\"",
            "  cp -r \"$STAGE_BUNDLE/.\" \"$LAUNCHER_DIR/\"",
            "  chmod 755 \"$LAUNCHER_DIR/solostone\"",
            "  CHECK_JSON=\"$(\"$LAUNCHER_DIR/solostone\" check-client --source \"$CLIENT\" --json || true)\"",
            "  CHECK_VERDICT=\"$(python3 -c 'import json,sys; print(json.loads(sys.argv[1]).get(\"verdict\",\"Block\"))' \"$CHECK_JSON\" 2>/dev/null || echo \"Block\")\"",
            "  CHECK_MSG=\"$(python3 -c 'import json,sys; print(json.loads(sys.argv[1]).get(\"message\",\"Client check failed.\"))' \"$CHECK_JSON\" 2>/dev/null || echo \"Client check failed.\")\"",
            "  ACCEPT_ARGS=()",
            "  if [ \"$CHECK_VERDICT\" = \"Warning\" ]; then",
            "    echo \"WARNING: $CHECK_MSG\"",
            "    echo \"\"",
            "    read -r -p \"Continue with this Hearthstone version anyway? [y/N]: \" ACCEPT_ANS || ACCEPT_ANS=\"\"",
            "    case \"$ACCEPT_ANS\" in",
            "      y|Y|yes|YES|Yes) ACCEPT_ARGS=(--accept-warning) ;;",
            "      *) echo \"Setup cancelled.\"; pause_and_exit 1 ;;",
            "    esac",
            "  elif [ \"$CHECK_VERDICT\" != \"Allow\" ]; then",
            "    echo \"ERROR: $CHECK_MSG\" >&2",
            "    pause_and_exit 1",
            "  fi",
            "  echo \"Installing SoloStone for Steam Deck (Proton)...\"",
            "  \"$LAUNCHER_DIR/solostone\" setup --steam-deck --source \"$CLIENT\" \"${ACCEPT_ARGS[@]}\" \"${SAVES_ARGS[@]}\" 2>&1 | tee \"$OUT_LOG\"",
            "fi",
            "echo \"\"",
            "if grep -q \"SOLOSTONE_SHORTCUT_MISSING\" \"$OUT_LOG\"; then",
            "  echo \"Installed, but adding the Steam shortcut automatically did not succeed.\"",
            "  echo \"In Desktop Mode: open Steam -> Games -> Add a Non-Steam Game -> Browse,\"",
            "  echo \"and choose: $LAUNCHER_DIR/solostone\"",
            "else",
            "  echo \"Done! Return to Gaming Mode, open SoloStone under Non-Steam Games,\"",
            "  echo \"tap the Controller icon -> Current Layout -> Templates -> Mouse Only.\"",
            "  echo \"(Right trackpad moves the mouse, R2 clicks, L2 right-clicks. Leave Steam compatibility settings unchanged.)\"",
            "fi",
            "pause_and_exit 0",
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
                manifest.HasSaves?"Includes saves: installing REPLACES Deck saves and settings (current Deck saves are backed up first).":"Does not include saves.",
                "",
                "How to install on your Steam Deck:",
                "1. Move this entire "+PackageFolderName+" folder to your Steam Deck:",
                "   - USB drive / microSD card: plug it into your Deck in Desktop Mode (uses ~14 GB total).",
                "   - LocalSend: send this folder to your Deck in Desktop Mode (saves to Downloads; needs ~27 GB free during first install).",
                "2. Open the "+PackageFolderName+" folder in Dolphin (file manager) and double-click:",
                "   \"Install SoloStone on Steam Deck.desktop\"",
                "   - If KDE asks whether to run it, click \"Execute\" or \"Allow Executing\".",
                "   - If it opens as a text file instead, right-click empty space in the folder -> Open Terminal Here, and run:",
                "     bash install-on-deck.sh",
                "3. Return to Gaming Mode and configure the controller once:",
                "   - Open SoloStone under Library -> Non-Steam Games.",
                "   - Tap the Controller icon -> Current Layout -> Templates -> \"Mouse Only\".",
                "   - Right trackpad moves the mouse, R2 clicks, L2 right-clicks.",
                "   - Leave Steam's Compatibility / Force Proton setting unchanged.",
                "",
                "Tip: To update later, connect your Deck to the same Wi-Fi and use SoloStone's launcher",
                "for 1-click Wi-Fi updates, or export an Update Only package.",
                ""
            };
            return string.Join("\n",lines);
        }

        static void WriteUtf8Lf(string path, string content) {
            Safety.NoLinks(path);
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(tmp,content.Replace("\r\n","\n"),new UTF8Encoding(false));
            if(File.Exists(path)) File.Delete(path);
            File.Move(tmp,path);
        }

        static void CopyExclusive(string source, string destination, Action onCreated=null) {
            Safety.NoLinks(source);
            Safety.NoLinks(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                onCreated?.Invoke();
                input.CopyTo(output);
            }
        }

        static void CopyTree(string source, string destination, CancellationToken cancel) {
            Safety.NoLinks(source);
            Safety.NoLinks(destination);
            Directory.CreateDirectory(destination);
            string prefix=NormalizeFolderPath(source)+Path.DirectorySeparatorChar;
            foreach(string file in Safety.Tree(source)) {
                cancel.ThrowIfCancellationRequested();
                string rel=NormalizeRelativePath(file.Substring(prefix.Length));
                string dst=Safety.Child(destination,rel);
                CopyExclusive(file,dst);
            }
        }

        static void CopyWithProgress(string source, string destination, ref long doneBytes, long totalBytes, Action<string> report, string message, CancellationToken cancel, Action onCreated=null) {
            Safety.NoLinks(source);
            Safety.NoLinks(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var buffer=new byte[1024*1024];
            long lastReport=0;
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                onCreated?.Invoke();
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
