using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoloStone;

static partial class Program
{
    static void KeepClientTests(string temp, string source, string bundle, TestedClient tested, string saves)
    {
        // 1. Keep-client uninstall strips SoloStone files, keeps Hearthstone + identity + marker, and reinstall reuses without recopying.
        string root = Path.Combine(temp, "keep-default-root");
        var first = Installer.Setup(SetupOf(source, root, bundle, tested, saves));
        string client = first.Client;
        File.WriteAllText(Path.Combine(client, "extra.log"), "runtime log");
        Directory.CreateDirectory(Path.Combine(client, "Logs"));
        File.WriteAllText(Path.Combine(client, "Logs", "game.log"), "log");
        File.WriteAllText(Path.Combine(client, "BepInEx", "LogOutput.log"), "bepinex log");
        File.SetAttributes(Path.Combine(client, "client.config"), FileAttributes.ReadOnly);
        Directory.CreateDirectory(Path.Combine(root, "state"));
        File.WriteAllText(Path.Combine(root, "state", "x"), "1");
        Directory.CreateDirectory(Path.Combine(root, "backups"));
        File.WriteAllText(Path.Combine(root, "backups", "save.zip"), "keep-me");

        Installer.Uninstall(root, new string[0], keepClient: true);

        Check(!File.Exists(Path.Combine(root, "install.json")), "keep-client uninstall removes install.json");
        Check(!Directory.Exists(Path.Combine(root, "state")), "keep-client uninstall removes state");
        Check(File.Exists(Path.Combine(root, "backups", "save.zip")), "keep-client uninstall keeps backups");
        Check(Directory.Exists(client), "keep-client uninstall leaves client folder intact");
        Check(File.Exists(Path.Combine(client, "Hearthstone.exe")), "kept copy preserves Hearthstone.exe");
        Check(KeptClient.HasMarker(client), "kept copy carries .solostone-kept.json marker");
        Check(!File.Exists(Path.Combine(client, InstallRecord.Marker)), "kept copy removes active .solostone-client marker");
        Check(!Directory.Exists(Path.Combine(client, "BepInEx")), "keep-client uninstall removes BepInEx");
        Check(!Directory.Exists(Path.Combine(client, "Logs")), "keep-client uninstall removes Logs");
        Check(!File.Exists(Path.Combine(client, "winhttp.dll")), "keep-client uninstall removes winhttp.dll");
        Check(!File.Exists(Path.Combine(client, "doorstop_config.ini")), "keep-client uninstall removes doorstop_config.ini");
        Check(!File.Exists(Path.Combine(client, "client.config")), "keep-client uninstall removes read-only client.config");
        Check(!File.Exists(Path.Combine(client, "extra.log")), "keep-client uninstall removes root log files");
        ClientIdentity.Verify(client, first.IdentityFiles); Check(true, "kept copy preserves SoloStone ClientIdentity patch");

        // Fresh Inno preflight succeeds even though root/client exists.
        Installer.Preflight(root, Path.Combine(root, "app"), new string[0], false);
        Check(true, "fresh setup preflight passes when kept client folder sits inside root");

        // CheckClient.RunKept accepts a kept copy whose ClientIdentity is already patched (unlike retail CheckClient.Run).
        var keptVerdict = CheckClient.RunKept(root, client, tested, new UpdateConfig(), new NoBindingManifest(), new string[0]);
        Check(keptVerdict.Kind == VerdictKind.Allow, "CheckClient.RunKept returns Allow on a patched kept copy; got " + keptVerdict.KindName + ": " + keptVerdict.Message);
        var retailCheckOnKept = CheckClient.Run(root, client, tested, new UpdateConfig(), new NoBindingManifest(), new string[0]);
        Check(retailCheckOnKept.Kind == VerdictKind.Block, "retail CheckClient.Run still rejects a patched copy as retail source");

        // Reinstall with a newer bundle payload: reuses kept copy with zero CopyClient steps.
        string bundle2 = Path.Combine(temp, "keep-bundle-v2");
        CopyFixture(bundle, bundle2);
        string plugin2 = Path.Combine(bundle2, "payload", "BepInEx", "plugins", "SoloStone.Plugin.dll");
        File.WriteAllText(plugin2, "fake SoloStone.Plugin.dll v2");
        var p2 = Json.Read<Payload>(Path.Combine(bundle2, "payload.json"));
        p2.PluginSha256 = Hashes.FileHash(plugin2);
        p2.Files["BepInEx/plugins/SoloStone.Plugin.dll"] = p2.PluginSha256;
        Json.Save(Path.Combine(bundle2, "payload.json"), p2);
        // Drop a read-only stray client.config while uninstalled to verify reuse cleans it cleanly.
        string strayCfg = Path.Combine(client, "client.config");
        File.WriteAllText(strayCfg, "tracker wrote this while uninstalled");
        File.SetAttributes(strayCfg, FileAttributes.ReadOnly);

        bool sawCopyStep = false;
        var reuseOpts = SetupOf(source, root, bundle2, tested, saves);
        reuseOpts.Progress = p => { if (p.Step == SetupStep.CopyClient) sawCopyStep = true; };
        var second = Installer.Setup(reuseOpts);

        Check(!sawCopyStep, "reinstall onto kept copy never runs CopyClient");
        Check(second.InstallId != first.InstallId, "reinstall onto kept copy assigns a fresh InstallId");
        Check(Safety.Same(second.Client, client), "reinstall keeps the exact client folder");
        Check(Safety.Same(second.Source, source), "reinstall keeps the retail source path");
        Check(!KeptClient.HasMarker(client), "reinstall removes .solostone-kept.json after commit");
        Check(InstallRecord.OwnsCopy(client, second.InstallId), "reinstall writes the new .solostone-client marker");
        Check(File.ReadAllText(Path.Combine(client, "BepInEx", "plugins", "SoloStone.Plugin.dll")) == "fake SoloStone.Plugin.dll v2",
            "reinstall installs the new bundle's payload");
        second.Payload.Verify(client);
        Hashes.Verify(client, second.Files);
        ClientIdentity.Verify(client, second.IdentityFiles);
        Check(true, "reinstalled kept copy passes payload, file hash, and identity verification");

        // 2. Custom copy folder (not named SoloStone) + SuggestedFolder + reinstall with Source == null (retail uninstalled) + extra exe firewall coverage.
        string customRoot = Path.Combine(temp, "keep-custom-root");
        string customClient = Path.Combine(temp, "my-hs-copy");
        var customFirst = Installer.Setup(SetupOf(source, customRoot, bundle, tested, saves, customClient));
        Installer.Uninstall(customRoot, new string[0], keepClient: true);

        Check(TargetCheck.SuggestedFolder(customClient) == customClient, "SuggestedFolder does not append SoloStone to a kept copy folder");
        var gather = TargetCheck.Gather(customClient, customRoot, source, new string[0], saves);
        Check(gather.KeptCopyFound && gather.KeptCopyProblem == null && gather.RequiredBytes == TargetCheck.Headroom,
            "TargetCheck.Gather recognizes a valid kept copy and needs only headroom space");
        Check(TargetCheck.Problem(gather) == null, "TargetCheck.Problem allows reusing a valid kept copy");
        var gatherSelf = TargetCheck.Gather(customClient, customRoot, customClient, new string[0], saves);
        Check(TargetCheck.Problem(gatherSelf) == null, "TargetCheck allows reusing a kept copy when chosen as source too");

        // Add an extra .exe while uninstalled; reuse must record it so Windows Firewall blocks it.
        // Also drop an .exe inside BepInEx/ — it must NOT be recorded in record.Files since CleanSoloStoneFiles deletes BepInEx/.
        WriteRel(customClient, "tools/helper.exe", "extra exe");
        WriteRel(customClient, "BepInEx/stray-tool.exe", "stray exe in excluded folder");
        var noSourceOpts = SetupOf(null, customRoot, bundle, tested, saves, customClient);
        var customSecond = Installer.Setup(noSourceOpts);
        Check(Safety.Same(customSecond.Source, source), "reinstall with null source preserves kept copy's recorded source");
        Check(customSecond.Files.ContainsKey("tools/helper.exe"), "reinstall hashes extra .exe inside kept copy for firewall blocking");
        Check(!customSecond.Files.ContainsKey("BepInEx/stray-tool.exe"), "reinstall ignores .exe under excluded BepInEx/ folder");
        Hashes.Verify(customClient, customSecond.Files); Check(true, "Hashes.Verify passes after CleanSoloStoneFiles removed excluded .exe");
        Check(FirewallPlan.Programs(customSecond).Any(p => p.EndsWith("helper.exe", StringComparison.OrdinalIgnoreCase)),
            "FirewallPlan includes extra .exe recorded from kept copy");
        Installer.Uninstall(customRoot, new string[0]);
        Check(!Directory.Exists(customClient), "normal uninstall after reuse deletes the client folder");

        // 3. Security & tampering refusals.
        string secRoot = Path.Combine(temp, "keep-sec-root");
        var secFirst = Installer.Setup(SetupOf(source, secRoot, bundle, tested, saves));
        string secClient = secFirst.Client;
        Installer.Uninstall(secRoot, new string[0], keepClient: true);

        // 3a. Registered retail folder overlap still refuses even if .solostone-kept.json exists.
        RejectsBecause(() => Installer.Setup(new SetupOptions {
            Source = source, Root = secRoot, ClientPath = secClient, Bundle = bundle, SaveRoot = saves,
            Registered = new[] { secClient }, Check = Policy(tested)
        }), "registered game folder", "kept copy inside registered retail folder is refused");

        // 3b. Tampered pinned file refused.
        string exePath = Path.Combine(secClient, "Hearthstone.exe");
        byte[] origExe = File.ReadAllBytes(exePath);
        File.WriteAllText(exePath, "tampered exe");
        var tamperedGather = TargetCheck.Gather(secClient, secRoot, source, new string[0], saves);
        Check(tamperedGather.KeptCopyFound && tamperedGather.KeptCopyProblem != null && TargetCheck.Problem(tamperedGather) != null,
            "TargetCheck refuses a tampered kept copy");
        RejectsBecause(() => Installer.Setup(SetupOf(source, secRoot, bundle, tested, saves)), "File check failed", "setup refuses tampered kept copy");
        File.WriteAllBytes(exePath, origExe);

        // 3c. Tampered ClientIdentity (reverted to retail name) refused.
        string ggmPath = Path.Combine(secClient, "Hearthstone_Data", "globalgamemanagers");
        byte[] origGgm = File.ReadAllBytes(ggmPath);
        File.WriteAllText(ggmPath, "prefix Blizzard Entertainment suffix");
        RejectsBecause(() => Installer.Setup(SetupOf(source, secRoot, bundle, tested, saves)), "settings files", "setup refuses kept copy with reverted ClientIdentity");
        File.WriteAllBytes(ggmPath, origGgm);

        // 3d. Symlink inside kept copy refused.
        string outside = Path.Combine(temp, "keep-link-outside");
        Directory.CreateDirectory(outside);
        string linkDir = Path.Combine(secClient, "linked-dir");
        LinkDirectory(linkDir, outside);
        RejectsBecause(() => Installer.Setup(SetupOf(source, secRoot, bundle, tested, saves)), "Linked", "setup refuses symlink inside kept copy");
        Directory.Delete(linkDir);

        // 3e. Incompatible major version (Block) refused.
        var blockSpec = new TestedClient { Schema = 1, Version = "38.0.0", Files = tested.Files };
        RejectsBecause(() => Installer.Setup(SetupOf(source, secRoot, bundle, blockSpec, saves)), "38.0.0", "setup refuses kept copy with blocked major version");

        // 3f. Untested minor version (Warning) requires AcceptedWarning.
        var warnSpec = new TestedClient { Schema = 1, Version = "37.1.0", Files = tested.Files };
        RejectsBecause(() => Installer.Setup(SetupOf(source, secRoot, bundle, warnSpec, saves, accept: false)), "Confirm the warning",
            "setup refuses kept copy warning until accepted");
        var warnedReuse = Installer.Setup(SetupOf(source, secRoot, bundle, warnSpec, saves, accept: true));
        Check(warnedReuse.ClientVersion == "37.0.0", "setup allows kept copy warning when accepted");

        // 3g. Ordinary non-empty folder without .solostone-kept.json is still refused.
        string nonEmpty = Path.Combine(temp, "ordinary-non-empty");
        Directory.CreateDirectory(nonEmpty);
        File.WriteAllText(Path.Combine(nonEmpty, "notes.txt"), "user file");
        RejectsBecause(() => Installer.Setup(SetupOf(source, Path.Combine(temp, "ordinary-root"), bundle, tested, saves, nonEmpty)),
            "already contains files", "ordinary non-empty folder is still refused");

        // 3h. PayloadRules forbids shipping .solostone-kept.json in payload or app.
        Check(PayloadRules.Problem(new[] { KeptClient.Marker }, null) != null, "PayloadRules rejects .solostone-kept.json in payload");
        Check(PayloadRules.AppProblem(new[] { KeptClient.Marker }) != null, "PayloadRules rejects .solostone-kept.json in app");

        // 3i. Unpatched retail folder with a forged .solostone-kept.json lacking identityFiles MUST be refused (no in-place adoption of retail).
        string unregRetail = Path.Combine(temp, "unregistered-retail-hs");
        var unregTested = FakeClient(unregRetail, "37.0.0");
        KeptClient.Save(unregRetail, new KeptClientRecord {
            Schema = KeptClientRecord.CurrentSchema, InstallId = Guid.NewGuid().ToString("N"), ClientPath = unregRetail,
            ClientVersion = "37.0.0", Files = new Dictionary<string, string>(unregTested.Files), IdentityFiles = null
        });
        RejectsBecause(() => Installer.Setup(SetupOf(source, Path.Combine(temp, "forged-root"), bundle, unregTested, saves, unregRetail)),
            "settings metadata", "forged .solostone-kept.json without identityFiles cannot adopt an unpatched retail folder");

        // 3i-2. Copied .solostone-kept.json whose clientPath does not match the folder is refused.
        string movedRoot = Path.Combine(temp, "keep-moved-root");
        var movedFirst = Installer.Setup(SetupOf(source, movedRoot, bundle, tested, saves));
        Installer.Uninstall(movedRoot, new string[0], keepClient: true);
        string copiedElsewhere = Path.Combine(temp, "keep-copied-elsewhere");
        CopyFixture(movedFirst.Client, copiedElsewhere);
        RejectsBecause(() => Installer.Setup(SetupOf(source, Path.Combine(temp, "keep-moved-target-root"), bundle, tested, saves, copiedElsewhere)),
            "does not belong to this folder", "copied .solostone-kept.json with mismatched clientPath is refused");

        // 3i-3. Active .solostone-client from ANOTHER installation blocks reuse, while same-InstallId (interrupted keep-client uninstall) is accepted.
        File.WriteAllText(Path.Combine(movedFirst.Client, InstallRecord.Marker), Guid.NewGuid().ToString("N"));
        RejectsBecause(() => Installer.Setup(SetupOf(source, movedRoot, bundle, tested, saves)),
            "another installation", "conflicting active .solostone-client from another install blocks reuse");
        File.WriteAllText(Path.Combine(movedFirst.Client, InstallRecord.Marker), movedFirst.InstallId);
        var resumedFromInterruptedKeep = Installer.Setup(SetupOf(source, movedRoot, bundle, tested, saves));
        Check(resumedFromInterruptedKeep.InstallId != movedFirst.InstallId && !KeptClient.HasMarker(movedFirst.Client),
            "interrupted keep-client uninstall leaving original InstallId marker is safely adopted on reuse");

        // 3i-4. PrecheckKeepClient refuses BEFORE destructive work (damaged pinned file, missing identityFiles, tampered payload).
        string preRoot = Path.Combine(temp, "keep-precheck-root");
        var preFirst = Installer.Setup(SetupOf(source, preRoot, bundle, tested, saves));
        Directory.CreateDirectory(Path.Combine(preRoot, "state"));
        File.WriteAllText(Path.Combine(preRoot, "state", "keep-intact"), "yes");
        string preExe = Path.Combine(preFirst.Client, "Hearthstone.exe");
        byte[] preExeBytes = File.ReadAllBytes(preExe);
        File.WriteAllText(preExe, "damaged before keep uninstall");
        RejectsBecause(() => Installer.Uninstall(preRoot, new string[0], keepClient: true),
            "File check failed", "keep-client uninstall refuses damaged pinned file before deleting anything");
        Check(File.Exists(Path.Combine(preRoot, "install.json")) && File.Exists(Path.Combine(preRoot, "state", "keep-intact")),
            "refused keep-client uninstall preserved install.json and state untouched");
        File.WriteAllBytes(preExe, preExeBytes);
        // Smuggled client file in record.Payload.Files must be refused before deleting Hearthstone.exe or globalgamemanagers.
        var tamperedRec = InstallRecord.Load(preRoot);
        tamperedRec.Payload.Files["Hearthstone_Data/globalgamemanagers"] = preFirst.IdentityFiles["Hearthstone_Data/globalgamemanagers"];
        Json.Save(Path.Combine(preRoot, "install.json"), tamperedRec);
        RejectsBecause(() => Installer.Uninstall(preRoot, new string[0], keepClient: true),
            "client file", "keep-client uninstall refuses record with globalgamemanagers smuggled into payload");
        Check(File.Exists(Path.Combine(preFirst.Client, "Hearthstone_Data", "globalgamemanagers")) && File.Exists(Path.Combine(preRoot, "state", "keep-intact")),
            "smuggled payload refusal left globalgamemanagers and state untouched");
        Json.Save(Path.Combine(preRoot, "install.json"), preFirst);
        tamperedRec = InstallRecord.Load(preRoot);
        tamperedRec.Payload.Files["Hearthstone.exe"] = preFirst.Files["Hearthstone.exe"];
        Json.Save(Path.Combine(preRoot, "install.json"), tamperedRec);
        RejectsBecause(() => Installer.Uninstall(preRoot, new string[0], keepClient: true),
            "program", "keep-client uninstall refuses record with Hearthstone.exe smuggled into payload");
        Check(File.Exists(preExe) && File.Exists(Path.Combine(preRoot, "state", "keep-intact")),
            "smuggled exe payload refusal left Hearthstone.exe and state untouched");
        // Unsafe traversal path in record.Payload.Files must be rejected in PrecheckKeepClient before any deletion.
        Json.Save(Path.Combine(preRoot, "install.json"), preFirst);
        tamperedRec = InstallRecord.Load(preRoot);
        tamperedRec.Payload.Files["../bad.dll"] = new string('b', 64);
        Json.Save(Path.Combine(preRoot, "install.json"), tamperedRec);
        RejectsBecause(() => Installer.Uninstall(preRoot, new string[0], keepClient: true),
            "unsafe relative path", "PrecheckKeepClient rejects traversal path in payload before deleting state or files");
        Check(File.Exists(Path.Combine(preRoot, "state", "keep-intact")) && File.Exists(Path.Combine(preFirst.Client, "winhttp.dll")),
            "traversal payload refusal left state and loader completely untouched");
        Json.Save(Path.Combine(preRoot, "install.json"), preFirst);

        // 3i-5. Legacy unins000.exe intent persistence & clearing.
        Installer.SaveKeepClientIntent(preRoot, preFirst.InstallId);
        Check(Installer.HasKeepClientIntent(preRoot, preFirst.InstallId), "keep-client intent matches active InstallId");
        Check(!Installer.HasKeepClientIntent(preRoot, Guid.NewGuid().ToString("N")), "keep-client intent rejects foreign InstallId");
        Installer.ClearKeepClientIntent(preRoot);
        Check(!Installer.HasKeepClientIntent(preRoot, preFirst.InstallId), "ClearKeepClientIntent removes persisted intent");

        // 3i-6. 70+ recorded executables survive keep-client uninstall and reuse (no 64-entry cap).
        string manyRoot = Path.Combine(temp, "keep-many-exe-root");
        var manyFirst = Installer.Setup(SetupOf(source, manyRoot, bundle, tested, saves));
        for (int n = 0; n < 70; n++) {
            string rel = "tools/sub" + n + ".exe";
            WriteRel(manyFirst.Client, rel, "exe-" + n);
            manyFirst.Files[rel] = Hashes.FileHash(Path.Combine(manyFirst.Client, "tools", "sub" + n + ".exe"));
        }
        Json.Save(Path.Combine(manyRoot, "install.json"), manyFirst);
        Installer.Uninstall(manyRoot, new string[0], keepClient: true);
        var manySecond = Installer.Setup(SetupOf(source, manyRoot, bundle, tested, saves));
        Check(manySecond.Files.Count >= 74, "70+ executables survive keep-client uninstall and reuse; got " + manySecond.Files.Count);

        // 3i-7. Conflicting unowned staging folder beside kept copy is refused before writing pending metadata.
        Installer.Uninstall(manyRoot, new string[0], keepClient: true);
        Directory.CreateDirectory(InstallRecord.StageOf(manyFirst.Client));
        RejectsBecause(() => Installer.Setup(SetupOf(source, manyRoot, bundle, tested, saves)),
            "does not own", "unowned staging folder beside kept copy blocks reuse before writing pending record");
        Check(!File.Exists(Path.Combine(manyRoot, "install.pending.json")), "staging conflict refusal wrote no pending record");
        Directory.Delete(InstallRecord.StageOf(manyFirst.Client));

        // 3i-8. Predictable .tmp scratch file beside .solostone-kept.json is never truncated by KeptClient.Save (unique CreateNew temp).
        string decoyTmp = KeptClient.MarkerPath(manyFirst.Client) + ".tmp";
        File.WriteAllText(decoyTmp, "must-not-truncate");
        var manyKeptRec = KeptClient.Read(manyFirst.Client);
        KeptClient.Save(manyFirst.Client, manyKeptRec);
        Check(File.ReadAllText(decoyTmp) == "must-not-truncate", "KeptClient.Save uses unique temp file and never truncates predictable .tmp");
        File.Delete(decoyTmp);

        // 3i-9. Wine RecordPaths round-trip (Linux keep-client uninstall -> source-free setup reuse).
        string wineRoot = Path.Combine(temp, "keep-wine-root");
        var oldTo = RecordPaths.ToDisk; var oldFrom = RecordPaths.FromDisk;
        try {
            RecordPaths.ToDisk = p => p.StartsWith("/", StringComparison.Ordinal) ? "Z:" + p.Replace('/', '\\') : p;
            RecordPaths.FromDisk = p => p.StartsWith("Z:", StringComparison.OrdinalIgnoreCase) ? p.Substring(2).Replace('\\', '/') : p;
            var wFirst = Installer.Setup(SetupOf(source, wineRoot, bundle, tested, saves));
            Installer.Uninstall(wineRoot, new string[0], keepClient: true);
            var wSecond = Installer.Setup(SetupOf(null, wineRoot, bundle, tested, saves));
            Check(Safety.Same(wSecond.Client, wFirst.Client) && Safety.Same(wSecond.Source, source),
                "Wine RecordPaths keep-client uninstall -> source-free setup reuse preserves client and source");
        } finally {
            RecordPaths.ToDisk = oldTo; RecordPaths.FromDisk = oldFrom;
        }

        // 3j. Kept copy chosen as Step 2 Source cannot be copied to a different empty target, and choosing KeptA as source + KeptB as target preserves KeptB's retail source.
        string keepARoot = Path.Combine(temp, "keep-a-root"), keepAClient = Path.Combine(temp, "keep-a-copy");
        string keepBRoot = Path.Combine(temp, "keep-b-root"), keepBClient = Path.Combine(temp, "keep-b-copy");
        Installer.Setup(SetupOf(source, keepARoot, bundle, tested, saves, keepAClient));
        Installer.Uninstall(keepARoot, new string[0], keepClient: true);
        Installer.Setup(SetupOf(source, keepBRoot, bundle, tested, saves, keepBClient));
        Installer.Uninstall(keepBRoot, new string[0], keepClient: true);
        string emptyOther = Path.Combine(temp, "empty-other-target");
        var badCopyFromKept = TargetCheck.Gather(emptyOther, keepARoot, keepAClient, new string[0], saves);
        Check(TargetCheck.Problem(badCopyFromKept) != null && TargetCheck.Problem(badCopyFromKept).Contains("reused in place"),
            "TargetCheck rejects copying a kept copy from step 2 into a different empty folder");
        var reusedBFromA = Installer.Setup(SetupOf(keepAClient, keepBRoot, bundle, tested, saves, keepBClient));
        Check(Safety.Same(reusedBFromA.Source, source), "reusing KeptB with KeptA as step 2 source preserves KeptB's original retail source");

        // 4. Crash recovery and RemovePartial during kept-copy reuse.
        string crashRoot = Path.Combine(temp, "keep-crash-root");
        var crashFirst = Installer.Setup(SetupOf(source, crashRoot, bundle, tested, saves));
        string crashClient = crashFirst.Client;
        Installer.Uninstall(crashRoot, new string[0], keepClient: true);

        // 4a. Crash after install.pending.json written, BEFORE .solostone-client written -> Recover completes cleanly.
        var keptRec = KeptClient.Read(crashClient);
        var pendingRec = new InstallRecord {
            Schema = InstallRecord.CurrentSchema, InstallId = Guid.NewGuid().ToString("N"), Root = crashRoot,
            Source = source, ClientPath = crashClient, ClientVersion = keptRec.ClientVersion,
            Files = new Dictionary<string, string>(keptRec.Files), IdentityFiles = new Dictionary<string, string>(keptRec.IdentityFiles),
            Payload = Installer.ReadBundlePayload(bundle)
        };
        Json.Save(Path.Combine(crashRoot, "install.pending.json"), pendingRec);
        var recovered1 = Installer.Recover(crashRoot, bundle, new string[0], saves, _ => { });
        Check(File.Exists(Path.Combine(crashRoot, "install.json")) && !KeptClient.HasMarker(crashClient) && InstallRecord.OwnsCopy(crashClient, recovered1.InstallId),
            "Recover finishes kept-copy reuse interrupted before .solostone-client was written");

        // 4b. Crash after .solostone-client written and mid-payload install -> Recover finishes cleanly.
        Installer.Uninstall(crashRoot, new string[0], keepClient: true);
        keptRec = KeptClient.Read(crashClient);
        pendingRec.InstallId = Guid.NewGuid().ToString("N");
        Json.Save(Path.Combine(crashRoot, "install.pending.json"), pendingRec);
        File.WriteAllText(Path.Combine(crashClient, InstallRecord.Marker), pendingRec.InstallId);
        File.WriteAllText(Path.Combine(crashClient, "winhttp.dll"), "half-written");
        var recovered2 = Installer.Recover(crashRoot, bundle, new string[0], saves, _ => { });
        Check(File.Exists(Path.Combine(crashRoot, "install.json")) && !KeptClient.HasMarker(crashClient),
            "Recover finishes kept-copy reuse interrupted mid-payload install");
        recovered2.Payload.Verify(crashClient);

        // 4c. RemovePartial on interrupted kept-copy reuse NEVER deletes the kept Hearthstone copy, clears install.pending.json.tmp, and enforces registered-folder checks.
        Installer.Uninstall(crashRoot, new string[0], keepClient: true);
        keptRec = KeptClient.Read(crashClient);
        pendingRec.InstallId = Guid.NewGuid().ToString("N");
        Json.Save(Path.Combine(crashRoot, "install.pending.json"), pendingRec);
        File.WriteAllText(Path.Combine(crashRoot, "install.pending.json.tmp"), "leftover scratch");
        File.WriteAllText(Path.Combine(crashClient, InstallRecord.Marker), pendingRec.InstallId);
        File.WriteAllText(Path.Combine(crashClient, "winhttp.dll"), "half-written");
        // Registered client folder blocks RemovePartial and preserves files untouched.
        RejectsBecause(() => Installer.RemovePartial(crashRoot, new[] { crashClient }),
            "registered game folder", "RemovePartial refuses to clean a kept copy that overlaps a registered game folder");
        Check(File.Exists(Path.Combine(crashRoot, "install.pending.json")) && File.Exists(Path.Combine(crashClient, "winhttp.dll")),
            "registered-folder refusal in RemovePartial leaves pending record and files untouched");
        // UninstallAppOnly also preserves install.pending.json when RemovePartial refuses a registered client.
        string crashApp = Path.Combine(crashRoot, "app");
        CopyFixture(bundle, crashApp); WriteRel(crashApp, "SoloStone.exe", "launcher");
        RejectsBecause(() => Installer.UninstallAppOnly(crashRoot, new[] { crashClient }),
            "registered game folder", "UninstallAppOnly does not swallow registered-client refusal");
        Check(File.Exists(Path.Combine(crashRoot, "install.pending.json")), "UninstallAppOnly preserves pending record when client cleanup fails");
        // Symlinked .solostone-kept.json must NOT be swallowed by RemovePartial (pending record must be preserved).
        string keptMarkerPath = KeptClient.MarkerPath(crashClient);
        string keptBackup = keptMarkerPath + ".bak";
        File.Move(keptMarkerPath, keptBackup);
        if (LinkFile(keptMarkerPath, keptBackup, "symlinked kept marker blocks RemovePartial")) {
            RejectsBecause(() => Installer.RemovePartial(crashRoot, new string[0]),
                "Linked", "RemovePartial refuses symlinked .solostone-kept.json instead of dropping pending record");
            Check(File.Exists(Path.Combine(crashRoot, "install.pending.json")), "symlinked kept marker refusal preserved install.pending.json");
            File.Delete(keptMarkerPath);
        }
        File.Move(keptBackup, keptMarkerPath);
        Installer.RemovePartial(crashRoot, new string[0]);
        Check(!File.Exists(Path.Combine(crashRoot, "install.pending.json")), "RemovePartial clears install.pending.json");
        Check(!File.Exists(Path.Combine(crashRoot, "install.pending.json.tmp")), "RemovePartial clears install.pending.json.tmp for standard installs");
        Check(!File.Exists(Path.Combine(crashClient, InstallRecord.Marker)), "RemovePartial clears uncommitted .solostone-client");
        Check(!File.Exists(Path.Combine(crashClient, "winhttp.dll")), "RemovePartial strips partial loader files");
        Check(File.Exists(Path.Combine(crashClient, "Hearthstone.exe")) && KeptClient.HasMarker(crashClient),
            "RemovePartial preserves the kept Hearthstone copy and .solostone-kept.json");
        FsOps.DeleteTree(crashApp);

        // 4d. Crash after install.json committed and BEFORE .solostone-kept.json deleted -> committed Recover cleans up leftover .solostone-kept.json.
        Installer.Setup(SetupOf(source, crashRoot, bundle, tested, saves));
        KeptClient.Save(crashClient, keptRec);
        Installer.Recover(crashRoot, bundle, new string[0], saves, _ => { });
        Check(File.Exists(Path.Combine(crashRoot, "install.json")) && !KeptClient.HasMarker(crashClient),
            "committed Recover cleans up a leftover .solostone-kept.json after install.json was published");

        // 5. CLI Options, Texts, WizardModel, LauncherForm, and Inno Setup checks.
        var oKeep = Options.Parse(new[] { "uninstall", "--keep-client", "--root", crashRoot });
        Check(oKeep.Command == "uninstall" && oKeep.KeepClient && !oKeep.DeleteSaves, "Options.Parse parses uninstall --keep-client");
        var oKeepAndSaves = Options.Parse(new[] { "uninstall", "--keep-client", "--delete-saves", "--root", crashRoot });
        Check(oKeepAndSaves.KeepClient && oKeepAndSaves.DeleteSaves, "Options.Parse allows combining --keep-client and --delete-saves");
        var oNoKeep = Options.Parse(new[] { "uninstall", "--no-keep-client", "--root", crashRoot });
        Check(oNoKeep.NoKeepClient && !oNoKeep.KeepClient, "Options.Parse parses uninstall --no-keep-client");
        Refuses(() => Options.Parse(new[] { "uninstall", "--keep-client", "--no-keep-client", "--root", crashRoot }), "cannot combine --keep-client and --no-keep-client");
        Refuses(() => Options.Parse(new[] { "setup", "--keep-client", "--root", crashRoot }), "--keep-client refused on setup");
        Refuses(() => Options.Parse(new[] { "uninstall", "--sandbox", "--keep-client" }), "--keep-client refused on preview sandbox");
        Refuses(() => Options.Parse(new[] { "uninstall", "--sandbox", "--no-keep-client" }), "--no-keep-client refused on preview sandbox");

        Check(Texts.UninstallKeepClientAskFor(@"D:\HS").Contains(@"D:\HS") && Texts.UninstallKeepClientAskFor(@"D:\HS").Contains("reuse"),
            "UninstallKeepClientAskFor explains reuse and names client path");
        Check(Texts.ReviewBody(@"C:\HS", @"D:\Copy", true, reusingKeptCopy: true).Contains("Verify and reuse the kept Hearthstone copy")
            && !Texts.ReviewBody(@"C:\HS", @"D:\Copy", true, reusingKeptCopy: true).Contains("Copy and check Hearthstone"),
            "ReviewBody adapts wording when reusing a kept copy");
        Check(Texts.KeptCopySpaceLine("37.0.0", TargetCheck.Headroom, 10L * 1024 * 1024 * 1024, "37.2.0").Contains("37.2.0"),
            "KeptCopySpaceLine notes when selected Hearthstone version differs from kept copy");

        var wm = new WizardModel(@"C:\SoloStone\client", true);
        wm.Next(); // Folder
        int g1 = wm.BeginSourceCheck(@"C:\HS");
        wm.FinishSourceCheck(g1, new Verdict { KindName = "Allow", TestedVersion = "37.2.0", FoundVersion = "37.2.0", Reasons = new string[0], Message = "OK" });
        wm.Next(); // CopyTo
        int g2 = wm.BeginTargetCheck(@"C:\SoloStone\client");
        wm.FinishTargetCheck(g2, new TargetResult {
            Target = @"C:\SoloStone\client", Required = TargetCheck.Headroom, Free = 10L * 1024 * 1024 * 1024,
            ReusingKeptCopy = true, KeptClientVersion = "37.1.0",
            KeptVerdict = new Verdict { KindName = "Warning", TestedVersion = "37.2.0", FoundVersion = "37.1.0", Reasons = new[] { "Different minor" }, Message = "Different minor" }
        });
        Check(wm.ReusingKeptCopy && wm.NeedsKeptWarning && !wm.CanNext, "WizardModel blocks Next until kept-copy warning is confirmed");
        Check(wm.Rows[2].Text.Contains("Verify the kept Hearthstone copy"), "WizardModel updates step 5 row text for kept copy");
        Check(wm.Snapshot().ReusingKeptCopy, "WizardSnapshot reports ReusingKeptCopy");
        wm.AcceptKeptWarning(true);
        Check(wm.CanNext && wm.Args().AcceptedWarning, "confirming kept-copy warning enables Next and propagates AcceptedWarning");

        // Step 2 Warning accepted for a different source folder must NOT suppress Step 3 kept-copy Warning.
        var wmDiff = new WizardModel(@"C:\SoloStone\client", true);
        wmDiff.Next();
        int gd1 = wmDiff.BeginSourceCheck(@"C:\Retail37_4");
        wmDiff.FinishSourceCheck(gd1, new Verdict { KindName = "Warning", TestedVersion = "37.2.0", FoundVersion = "37.4.0", Reasons = new[] { "Different minor" }, Message = "Retail 37.4 warning" });
        wmDiff.AcceptWarning(true);
        wmDiff.Next();
        int gd2 = wmDiff.BeginTargetCheck(@"C:\SoloStone\client");
        wmDiff.FinishTargetCheck(gd2, new TargetResult {
            Target = @"C:\SoloStone\client", Required = TargetCheck.Headroom, Free = 10L * 1024 * 1024 * 1024,
            ReusingKeptCopy = true, SameAsSource = false, KeptClientVersion = "37.1.0",
            KeptVerdict = new Verdict { KindName = "Warning", TestedVersion = "37.2.0", FoundVersion = "37.1.0", Reasons = new[] { "Different minor" }, Message = "Kept 37.1 warning" }
        });
        Check(wmDiff.NeedsKeptWarning && !wmDiff.CanNext && !wmDiff.Args().AcceptedWarning,
            "Step 2 warning acceptance for another folder does not auto-accept Step 3 kept-copy warning");
        // When Step 3 target IS the same kept copy as Step 2 source, Step 2 acceptance suffices without double-prompting.
        int gd3 = wmDiff.BeginTargetCheck(@"C:\Retail37_4");
        wmDiff.FinishTargetCheck(gd3, new TargetResult {
            Target = @"C:\Retail37_4", Required = TargetCheck.Headroom, Free = 10L * 1024 * 1024 * 1024,
            ReusingKeptCopy = true, SameAsSource = true, KeptClientVersion = "37.4.0",
            KeptVerdict = new Verdict { KindName = "Warning", TestedVersion = "37.2.0", FoundVersion = "37.4.0", Reasons = new[] { "Different minor" }, Message = "Same kept warning" }
        });
        Check(!wmDiff.NeedsKeptWarning && wmDiff.CanNext && wmDiff.Args().AcceptedWarning,
            "SameAsSource kept copy reuses Step 2 warning acceptance without double-prompting");

        string iss = Source("SoloStone.iss");
        Check(iss.Contains("KEEPCLIENT") && iss.Contains("--keep-client") && iss.Contains("--no-keep-client") && iss.Contains("ConfirmUninstall") && iss.Contains("UninstallKeepBox") && iss.Contains("Your saves will be permanently deleted.")
            && iss.Contains("UninstallBody: TLabel;")
            && iss.IndexOf("UninstallBody.AutoSize := False;", StringComparison.Ordinal) > 0
            && iss.IndexOf("UninstallBody.AutoSize := False;", StringComparison.Ordinal) < iss.IndexOf("UninstallBody.WordWrap := True;", StringComparison.Ordinal),
            "SoloStone.iss supports interactive keep-client checkbox, /KEEPCLIENT=1, --no-keep-client, accurate /DELETESAVES=1 wording, and non-clipped TLabel multi-line body");
        string progSrc = Source("Program.cs"), winOpsSrc = Source("Gui/WindowsOps.cs");
        int preKeep = progSrc.IndexOf("Installer.PrecheckKeepClient(", StringComparison.Ordinal);
        int fwDel = progSrc.IndexOf("if(WindowsHost.HasRules(record)) WindowsHost.Firewall(record,false);", StringComparison.Ordinal);
        Check(preKeep > 0 && preKeep < fwDel && progSrc.Contains("Installer.SaveKeepClientIntent(") && progSrc.Contains("Installer.HasKeepClientIntent("),
            "Program.cs prechecks keep-client before firewall removal and persists keep intent for legacy unins000.exe");
        Check(winOpsSrc.Contains("Installer.ClearKeepClientIntent(root)"), "WindowsLauncherOps.Launch clears any stale keep-client intent on GUI launch");
        string launcherSrc = Source("Gui/LauncherForm.cs"), guiHostSrc = Source("Gui/GuiHost.cs");
        Check(launcherSrc.Contains("uninstall.keep-client") && launcherSrc.Contains("KeepClientChosen") && launcherSrc.Contains("Texts.UninstallKeepClientAskFor("),
            "LauncherForm wires keep-client checkbox and dynamic confirmation text");
        Check(guiHostSrc.Contains("form.KeepClientChosen"), "GuiHost forwards KeepClientChosen to StartUninstaller");
    }
}
