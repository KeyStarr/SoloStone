using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using SoloStone;

static class Program
{
    static int checks;
    static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
    static void Refuses(Action action) { try { action(); } catch (InvalidOperationException) { checks++; return; } throw new Exception("Expected refusal"); }
    sealed class Crash : Exception { }
    static void Put(string root, string relative, string text) {
        string path = Path.Combine(root, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text);
    }
    static InstallRecord Fixture(string root, string version = "old") {
        Directory.CreateDirectory(root);
        var r = new InstallRecord { Schema = 2, Root = root, Source = Path.Combine(Path.GetDirectoryName(root), "source"),
            ClientPath = Path.Combine(root, "client"), InstallId = Guid.NewGuid().ToString("N"), ClientVersion = version,
            ReleaseVersion = "0.6.0", Files = new Dictionary<string,string>(), IdentityFiles = new Dictionary<string,string>() };
        Fill(r, r.Client, version);
        Atomic.Save(Path.Combine(root, "install.json"), r);
        return r;
    }
    static void Fill(InstallRecord r, string folder, string version) {
        Put(folder, InstallRecord.Marker, r.InstallId);
        foreach (string file in ClientFacts.MacPinnedFiles) Put(folder, file, version);
        r.Files = ClientFacts.MacPinnedFiles.ToDictionary(f => f, f => Hashes.FileHash(Path.Combine(folder, f)));
        var files = new Dictionary<string,string>();
        foreach (string file in new[] { "libdoorstop.dylib", "client.config", "BepInEx/core/BepInEx.dll", "BepInEx/core/BepInEx.Preloader.dll",
            "BepInEx/unstripped_corlib/mscorlib.dll", "BepInEx/core/0Harmony.dll", PublicNames.PluginPayloadPath, "BepInEx/plugins/SabberStoneCore.dll" }) {
            Put(folder, file, "payload"); files[file] = Hashes.FileHash(Path.Combine(folder, file));
        }
        r.Payload = new Payload { Schema = 1, DoorstopVersion = "4.6.0", SourceRevision = "fixture", Files = files,
            EngineSha256 = files["BepInEx/plugins/SabberStoneCore.dll"], PluginSha256 = files[PublicNames.PluginPayloadPath] };
        foreach (string file in ClientIdentity.MacPaths) Put(folder, file, ClientIdentity.NewName);
        r.IdentityFiles = ClientIdentity.MacPaths.ToDictionary(f => f, f => Hashes.FileHash(Path.Combine(folder, f)));
    }
    static ClientBackupRecord Backup(InstallRecord r) => new ClientBackupRecord {
        Schema = 1, InstallId = r.InstallId, BackupPath = r.Backup, Files = r.Files, IdentityFiles = r.IdentityFiles,
        Payload = r.Payload, ClientVersion = r.ClientVersion, ReleaseVersion = r.ReleaseVersion };
    static void CrashMatrix(string temp) {
        foreach (string kind in new[] { "setup", "upgrade", "rollback" })
        foreach (string step in new[] { "ready", "previous-moved", "incoming-moved", "record", "cleanup" }) {
            if (kind == "setup" && step == "previous-moved") continue;
            string root = Path.Combine(temp, kind + "-" + step);
            var r = Fixture(root);
            var backup = Backup(r);
            if (kind == "setup") { Directory.Delete(r.Client, true); File.Delete(Path.Combine(root, "install.json")); }
            if (kind == "rollback") { Fill(r, r.Backup, "restored"); Atomic.Save(ClientUpgrade.BackupRecordPath(root), backup); }
            var tx = MacTransaction.Begin(r, kind, kind == "setup" ? null : backup);
            if (kind != "rollback") Fill(r, r.Stage, "new");
            r.ClientVersion = "new";
            MacTransaction.Checkpoint = at => { if (at == step) throw new Crash(); };
            bool crashed = false;
            try { tx.Commit(r); } catch (Crash) { crashed = true; }
            finally { MacTransaction.Checkpoint = null; }
            Check(crashed, "crash reached " + kind + " " + step);
            Check(File.Exists(MacTransaction.Journal(root)), "journal survives interruption");
            new MacLauncherBackend(root).Recover();
            var loaded = InstallRecord.Load(root);
            Check(loaded.ClientVersion == "new", "metadata and copy committed together");
            Hashes.Verify(loaded.Client, loaded.Files);
            Check(!File.Exists(MacTransaction.Journal(root)), "journal removed after commit");
            Check(MacInstaller.Recover(root) == null, "recovery idempotent");
        }
    }
    static void EarlyCrashes(string temp) {
        foreach (string kind in new[] { "setup", "upgrade", "rollback" })
        foreach (string step in new[] { "pending", "journal" }) {
            var r = Fixture(Path.Combine(temp, "early-" + kind + "-" + step));
            var backup = Backup(r);
            if (kind == "setup") { Directory.Delete(r.Client, true); File.Delete(Path.Combine(r.Root, "install.json")); }
            if (kind == "rollback") Fill(r, r.Backup, "backup");
            MacTransaction.Checkpoint = at => { if (at == step) throw new Crash(); };
            try { MacTransaction.Begin(r, kind, kind == "setup" ? null : backup); throw new Exception("Expected early crash"); }
            catch (Crash) { }
            finally { MacTransaction.Checkpoint = null; }
            MacInstaller.Recover(r.Root);
            Check(!File.Exists(MacTransaction.Journal(r.Root)) && !File.Exists(Path.Combine(r.Root, MacTransaction.Pending)), "early metadata recovered");
            Check(Directory.Exists(r.Client) == (kind != "setup"), "early failure preserves original copy");
            if (kind == "rollback") Check(Directory.Exists(r.Backup), "unstarted rollback preserves backup");
        }
    }
    static void OwnershipAndLease(string temp) {
        var r = Fixture(Path.Combine(temp, "ownership"));
        Check(Safety.ClientPathProblem(Path.Combine(r.Root, "state", "mac-transaction.json"), r.Root, null, null) != null, "transaction metadata cannot overlap a chosen client folder");
        Put(r.Stage, "unrelated", "keep");
        Refuses(() => MacTransaction.Begin(r, "upgrade", Backup(r)));
        Check(File.Exists(Path.Combine(r.Stage, "unrelated")), "unrelated staging preserved");
        Directory.Delete(r.Stage, true);
        var tx = MacTransaction.Begin(r, "upgrade", Backup(r));
        Put(r.Stage, "partial", "copy");
        var backend = new MacLauncherBackend(r.Root, Path.Combine(temp, "bundle"));
        using (backend.AcquireLease()) {
            Check(backend.LoadStatus().Error != null, "status reports busy");
            Refuses(() => backend.Recover());
            Check(File.Exists(Path.Combine(r.Stage, "partial")), "busy status preserves active stage");
        }
        MacInstaller.Recover(r.Root);
        Check(!Directory.Exists(r.Stage) && Directory.Exists(r.Client), "aborted update removes owned staging only");
        tx = MacTransaction.Begin(r, "upgrade", Backup(r));
        File.WriteAllText(Path.Combine(r.Stage, InstallRecord.Marker), "foreign");
        Refuses(() => MacInstaller.Recover(r.Root));
        Check(File.Exists(MacTransaction.Journal(r.Root)), "ownership failure retains journal");
        File.WriteAllText(Path.Combine(r.Stage, InstallRecord.Marker), r.InstallId);
        MacInstaller.Recover(r.Root);
        var bad = Backup(r); bad.BackupPath = Path.Combine(temp, "unrelated-backup");
        Fill(r, bad.BackupPath, "keep");
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), bad);
        Refuses(() => MacInstaller.DeleteClientBackup(r.Root));
        Check(Directory.Exists(bad.BackupPath), "backup path must match record even with matching marker");
    }
    static void LegacyRecovery(string temp) {
        var r = Fixture(Path.Combine(temp, "legacy"));
        var backup = Backup(r);
        string pending = Path.Combine(r.Root, "state", "client-backup.pending.json");
        Atomic.Save(pending, backup);
        Directory.Move(r.Client, r.Backup);
        MacInstaller.Recover(r.Root);
        Check(InstallRecord.Load(r.Root).InstallId == r.InstallId && !File.Exists(pending), "legacy missing-copy recovery reads metadata without marker");
        Atomic.Save(pending, backup);
        Put(r.Client, ClientFacts.MacPinnedFiles[0], "mismatched");
        Refuses(() => MacInstaller.Recover(r.Root));
        Check(File.Exists(pending), "legacy recovery retains pointer on inconsistent copy");
    }
    static void LayoutAndRetry(string temp) {
        var builder = new PersistedAssemblyBuilder(new AssemblyName("Assembly-CSharp"), typeof(object).Assembly);
        var type = builder.DefineDynamicModule("client").DefineType("Network", TypeAttributes.Public);
        type.DefineField("CosmeticVersion", typeof(string), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal).SetConstant("37.2");
        var il = type.DefineMethod("get_BranchName", MethodAttributes.Public | MethodAttributes.Static, typeof(string), Type.EmptyTypes).GetILGenerator();
        il.Emit(OpCodes.Ldstr, "37.2.0"); il.Emit(OpCodes.Ret); type.CreateType();
        string dll = Path.Combine(temp, "layout", ClientVersion.MacAssemblyPath);
        Directory.CreateDirectory(Path.GetDirectoryName(dll)); builder.Save(dll);
        Check(ClientVersion.Read(Path.Combine(temp, "layout")) == "37.2.0", "macOS assembly layout reads version");
        var tested = TestedClient.Compiled();
        Check(tested.Files.Keys.All(ClientFacts.MacPinnedFiles.Contains), "macOS manifest matches macOS layout");
        var facts = new ClientFacts { Version = tested.Version, Files = tested.Files };
        var busy = ClientPolicy.Decide(facts, tested, null, null, BindingResult.Passed, MacHost.IdleFailures(_ => true));
        var ready = ClientPolicy.Decide(facts, tested, null, null, BindingResult.Passed, MacHost.IdleFailures(_ => false));
        Check(busy.RetryRunning && busy.Kind == VerdictKind.Block && ready.Kind == VerdictKind.Allow, "process exit changes blocked to ready");
        Check(MacInstaller.EvaluateStagingSpace(100, 20, 30).Kind == UpgradeSpaceKind.Insufficient, "staging cannot credit active client");
        Check(MacInstaller.EvaluateStagingSpace(100, 70, 30).Kind == UpgradeSpaceKind.WithRollback, "verified backup reclamation permits staging");
        string bound = Path.Combine(temp, "save-bound.txt"), saves = Path.Combine(temp, "saves");
        Put(temp, "save-bound.txt", "schema=1\nrunId=successor\nslotId=legacy\nprofilePath=" + Path.Combine(saves, "profile.xml"));
        Check(MacInstaller.SaveBound(bound, "successor", "legacy", saves), "successor save confirmation");
        Check(!MacInstaller.SaveBound(bound, "old-run", "legacy", saves), "stale confirmation refused");
        Check(!MacInstaller.SaveBound(bound, "successor", "another-slot", saves), "wrong save refused");
        string run = Guid.NewGuid().ToString("D"), token = Guid.NewGuid().ToString("N");
        Put(saves, "profile-switch.xml", "<ProfileSwitchRequest><Version>1</Version><RunId>" + run
            + "</RunId><Token>" + token + "</Token><TargetId>legacy</TargetId></ProfileSwitchRequest>");
        Check(MacInstaller.ReadSaveSwitch(0, saves, run, DateTime.UtcNow, out _) == null, "normal exit does not switch saves");
        Check(MacInstaller.ReadSaveSwitch(46, saves, run, DateTime.UtcNow, out string slot) == token && slot == "legacy", "exit 46 reads shared save-root request");
        Check(File.Exists(Path.Combine(saves, "profile-switch.xml")), "request preserved for successor");
        Refuses(() => MacInstaller.ReadSaveSwitch(46, saves, Guid.NewGuid().ToString("D"), DateTime.UtcNow, out _));
    }
    static void RollbackIntegrity(string temp) {
        var r = Fixture(Path.Combine(temp, "integrity"));
        string exe = ClientFacts.MacPinnedFiles[0];
        Check(MacInstaller.InstalledFacts(r).Files[exe] == r.Files[exe], "legacy record keeps actual hash");
        Fill(r, r.Backup, "previous");
        var backup = Backup(r);
        backup.MacSourceExecutableSha256 = new string('a', 64);
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), backup);
        foreach (var file in new[] { exe, ClientIdentity.MacPaths[0], PublicNames.PluginPayloadPath }) {
            string path = Path.Combine(r.Backup, file);
            byte[] original = File.ReadAllBytes(path);
            File.WriteAllText(path, "corrupt");
            Refuses(() => MacInstaller.RollbackClient(r.Root, null));
            Check(!File.Exists(MacTransaction.Journal(r.Root)) && !File.Exists(Path.Combine(r.Root, MacTransaction.Pending)),
                "bad backup refused before transaction");
            Check(File.ReadAllText(Path.Combine(r.Client, exe)) == "old", "active copy preserved");
            File.WriteAllBytes(path, original);
        }
        var restored = MacInstaller.RollbackClient(r.Root, null).Record;
        var facts = MacInstaller.InstalledFacts(restored);
        Check(facts.Files[exe] == backup.MacSourceExecutableSha256, "rollback preserves original executable hash");
        int backups = 0;
        var warning = new Verdict { KindName = "Warning", Reasons = new[] { "untested" } };
        string Admit(bool accepted) => LaunchGate.Admit(r.Root, warning, facts, restored.ReleaseVersion, accepted, () => backups++);
        Refuses(() => Admit(false));
        Check(backups == 0 && Admit(true) == "warning" && Admit(true) == "warning" && backups == 1, "one backup on acceptance");
        Put(restored.Client, exe, "modified");
        Check(MacInstaller.InstalledFacts(restored).Files[exe] == Hashes.FileHash(Path.Combine(restored.Client, exe)),
            "changed executable keeps observed hash");
    }
    static void BusyClient(string temp) {
        var r = Fixture(Path.Combine(temp, "busy"));
        MacTransaction.Begin(r, "upgrade", Backup(r));
        var backend = new MacLauncherBackend(r.Root) { IdleFailures = () => new[] { ClientPolicy.GameRunning } };
        var status = backend.LoadStatus();
        Check(status.Record != null && status.Verdict.RetryRunning, "busy status can retry");
        Refuses(() => backend.Recover());
        Refuses(() => backend.RollbackClient());
        Refuses(() => backend.UpgradeClient(r.Source, true, true, null, default));
        Refuses(() => backend.Uninstall(false));
        Check(Directory.Exists(r.Stage) && Directory.Exists(r.Client), "busy operations leave pending and active copies untouched");
    }
    static void ToolChecks(string temp) {
        const string denial = "nc: connectx to 127.0.0.1 port 1 (tcp) failed: Operation not permitted";
        Check(MacHost.NetworkDenied(1, denial) && !MacHost.NetworkDenied(0, denial), "require failed network connection");
        foreach (string error in new[] { "", "sandbox-exec: syntax error", "sandbox-exec: /usr/bin/nc: Permission denied",
            "nc: connectx to 127.0.0.1 port 1 (tcp) failed: Connection refused" })
            Check(!MacHost.NetworkDenied(1, error), "unrelated tool failure refused");
        if (!OperatingSystem.IsMacOS()) return;
        var result = MacHost.RunTool("/bin/sh", new[] { "-c", "head -c 1048576 /dev/zero >&2; echo done" });
        Check(result.ExitCode == 0 && result.StdErr.Length == 1048576 && result.StdOut.Trim() == "done", "both pipes drained");
        string profile = MacHost.WriteOfflineProfile(temp);
        MacHost.VerifySandboxBlocksNetwork(profile);
        File.WriteAllText(profile, "invalid profile");
        Refuses(() => MacHost.VerifySandboxBlocksNetwork(profile));
    }
    static void NativeCopy(string temp) {
        if (!OperatingSystem.IsMacOS()) { Console.WriteLine("Native APFS copy check runs on macOS only."); return; }
        var r = Fixture(Path.Combine(temp, "native-copy"));
        string source = Path.Combine(temp, "native-source");
        Put(source, "nested/file", "copied");
        MacTransaction.Begin(r, "upgrade", Backup(r));
        MacHost.CloneOrCopyDirectory(source, r.Stage);
        Check(File.ReadAllText(Path.Combine(r.Stage, "nested", "file")) == "copied", "native copy keeps source contents at staging root");
        Check(InstallRecord.OwnsCopy(r.Stage, r.InstallId), "native copy preserves ownership marker");
        MacInstaller.Recover(r.Root);
    }
    static int Main() {
        string temp = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "solostone-mac-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try { LayoutAndRetry(temp); CrashMatrix(temp); EarlyCrashes(temp); OwnershipAndLease(temp); LegacyRecovery(temp); RollbackIntegrity(temp); BusyClient(temp); ToolChecks(temp); NativeCopy(temp); Console.WriteLine("PASS " + checks + " macOS launcher checks"); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { MacTransaction.Checkpoint = null; Directory.Delete(temp, true); }
    }
}
