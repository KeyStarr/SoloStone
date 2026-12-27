using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SoloStone;

static partial class Program
{
    static void SteamDeckTests(string temp) {
        string root = Path.Combine(temp, "deck-suite");
        Directory.CreateDirectory(root);
        Check(FsOps.DriveFor(Path.Combine(root, "nonexistent", "child")).AvailableFreeSpace > 0, "FsOps.DriveFor resolves non-existent child path to its real mount");
        ProtonRuntimeTests(root);
        ProtonPrefixTests(root);
        PendingSaveAndUpdateInPlaceTests(root);
        SteamDeckPackageTests(root);
        SteamDeckSshPureTests(root);
        SteamDeckModelTests(temp);
    }

    static void ProtonRuntimeTests(string temp) {
        string home = Path.Combine(temp, "home");
        string steam = Path.Combine(home, ".local", "share", "Steam");
        string lib2 = Path.Combine(temp, "sd-card");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common", "SteamLinuxRuntime_sniper"));
        Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common", "Proton - Experimental"));
        Directory.CreateDirectory(Path.Combine(lib2, "steamapps", "common", "Proton 9.0"));
        Directory.CreateDirectory(Path.Combine(lib2, "steamapps", "common", "Proton 10.0"));
        File.WriteAllText(Path.Combine(steam, "steamapps", "common", "SteamLinuxRuntime_sniper", "_v2-entry-point"), "#!/bin/sh\n");
        File.WriteAllText(Path.Combine(steam, "steamapps", "common", "Proton - Experimental", "proton"), "#!/bin/sh\n");
        File.WriteAllText(Path.Combine(lib2, "steamapps", "common", "Proton 9.0", "proton"), "#!/bin/sh\n");
        File.WriteAllText(Path.Combine(lib2, "steamapps", "common", "Proton 10.0", "proton"), "#!/bin/sh\n");
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n  \"0\"\n  {\n    \"path\" \"" + steam + "\"\n  }\n  \"1\"\n  {\n    \"path\" \"" + lib2 + "\"\n  }\n}\n");

        Check(ProtonRuntime.FindSteamRoot(home) == steam, "finds default Steam root");
        string[] libs = ProtonRuntime.SteamLibraryRoots(steam);
        Check(libs.Length == 2 && libs[0] == steam && libs[1] == lib2, "parses libraryfolders.vdf");
        Check(ProtonRuntime.FindSniper(libs).Replace('\\', '/').EndsWith("SteamLinuxRuntime_sniper/_v2-entry-point", StringComparison.Ordinal), "finds sniper entry point");
        var picked = ProtonRuntime.FindProton(libs);
        Check(picked.Name == "Proton 10.0" && picked.Dir == Path.Combine(lib2, "steamapps", "common", "Proton 10.0"), "prefers Proton 10.0 across libraries");
        var bestFallback = ProtonRuntime.PickBestProton(new[] {
            ("Proton Hotfix", "/a"),
            ("Proton - Experimental", "/b"),
            ("Proton 8.0", "/c"),
            ("Proton 9.5", "/d"),
        });
        Check(bestFallback.Name == "Proton 9.5", "picks highest numeric Proton version when 10.0 is absent");
        var expFallback = ProtonRuntime.PickBestProton(new[] { ("Proton Hotfix", "/a"), ("Proton - Experimental", "/b") });
        Check(expFallback.Name == "Proton - Experimental", "falls back to Proton - Experimental");
        Refuses(() => ProtonRuntime.FindSniper(new[] { Path.Combine(temp, "empty-lib") }), "missing sniper refused");
        Refuses(() => ProtonRuntime.FindProton(new[] { Path.Combine(temp, "empty-lib") }), "missing proton refused");
        Refuses(() => ProtonRuntime.FindProton(libs, "Proton 99.0"), "missing explicit proton refused");

        Check(ProtonRuntime.DetectSteamOS(k => k == "SOLOSTONE_STEAM_DECK" ? "1" : null, ""), "detects SOLOSTONE_STEAM_DECK=1");
        Check(ProtonRuntime.DetectSteamOS(k => k == "SteamDeck" ? "1" : null, ""), "detects SteamDeck=1");
        Check(ProtonRuntime.DetectSteamOS(_ => null, "NAME=\"SteamOS\"\nID=steamos\n"), "detects ID=steamos in os-release");
        Check(!ProtonRuntime.DetectSteamOS(_ => null, "NAME=\"Ubuntu\"\nID=ubuntu\n"), "non-SteamOS returns false");
    }

    static void ProtonPrefixTests(string temp) {
        if (Path.DirectorySeparatorChar != '/') return;
        var spec = new ProtonSpec {
            SteamRoot = "/home/deck/.local/share/Steam",
            ProtonName = "Proton 10.0",
            ProtonDir = "/home/deck/.local/share/Steam/steamapps/common/Proton 10.0",
            SniperEntry = "/home/deck/.local/share/Steam/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point",
            CompatDataPath = "/home/deck/Games/SoloStone/compat",
            DeckMode = true,
        };
        var p = WinePrefix.ForProton(spec);
        Check(p.Path == "/home/deck/Games/SoloStone/compat/pfx", "proton prefix path is compat/pfx");
        Check(p.Server == spec.ProtonDir + "/files/bin/wineserver", "proton wineserver path");
        var env = p.Variables(game: true, dxvk: true);
        Check(env["STEAM_COMPAT_CLIENT_INSTALL_PATH"] == spec.SteamRoot && env["STEAM_COMPAT_DATA_PATH"] == spec.CompatDataPath, "proton compat env vars set");
        Check(env["SOLOSTONE_STEAM_DECK"] == "1", "deck mode sets SOLOSTONE_STEAM_DECK=1");
        Check(env["WINEDLLOVERRIDES"].Contains("winhttp=n,b") && !env["WINEDLLOVERRIDES"].Contains("d3d11"), "proton overrides winhttp without clobbering DXVK");
        string fakeBundle = Path.Combine(temp, "proton-dxvk-bundle");
        Directory.CreateDirectory(Path.Combine(fakeBundle, "dxvk"));
        foreach (string n in WinePrefix.DxvkFiles) File.WriteAllText(Path.Combine(fakeBundle, "dxvk", n), "dxvk");
        Check(!p.InstallDxvk(fakeBundle), "proton mode does not overwrite DXVK");
        try {
            Sandbox.ProtonCommand = new[] { "bwrap-test", "--unshare-net", "--" };
            var start = p.Start("/x/client", true, null, new[] { @"C:\client\Hearthstone.exe", "-launch" });
            Check(start.FileName == "bwrap-test"
                && start.ArgumentList.SequenceEqual(new[] { "--unshare-net", "--", spec.SniperEntry, "--verb=waitforexitandrun", "--", p.Wine, "waitforexitandrun", @"C:\client\Hearthstone.exe", "-launch" }),
                "proton launch runs bwrap -> sniper -> proton");
            var boot = p.CreateStart();
            Check(boot.ArgumentList.Contains("cmd.exe") && boot.ArgumentList.Contains("/c"), "proton prefix init runs cmd.exe /c exit 0");
        } finally { Sandbox.ProtonCommand = null; }
    }

    static void PendingSaveAndUpdateInPlaceTests(string temp) {
        string saves = Path.Combine(temp, "pending-saves");
        Directory.CreateDirectory(saves);
        Check(SteamDeckIntegration.PendingSaveProblem(saves) == null, "empty save dir is idle");
        string profile = Path.Combine(saves, "profile.xml");
        File.WriteAllText(profile, "<Profile><Gold>100</Gold></Profile>");
        Check(SteamDeckIntegration.PendingSaveProblem(saves) == null, "normal profile is idle");
        File.WriteAllText(profile, "<LocalProfileData><Version>23</Version><Pending/><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        Check(SteamDeckIntegration.PendingSaveProblem(saves)?.Contains("match") == true, "pending match blocks update");
        File.WriteAllText(profile, "<LocalProfileData><Version>23</Version><PackRevealPending>1</PackRevealPending><LastPack/></LocalProfileData>");
        Check(SteamDeckIntegration.PendingSaveProblem(saves)?.Contains("pack") == true || SteamDeckIntegration.PendingSaveProblem(saves)?.Contains("save") == true, "numeric pending pack reveal blocks update");
        File.WriteAllText(profile, "<LocalProfileData><Version>23</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        File.WriteAllText(profile + ".tmp", "partial");
        Check(SteamDeckIntegration.PendingSaveProblem(saves)?.Contains("write") == true, "save write marker blocks update");
        File.Delete(profile + ".tmp");
        File.Delete(profile);
        File.WriteAllText(profile + ".restore-tmp", "partial");
        Check(SteamDeckIntegration.PendingSaveProblem(saves)?.Contains("write") == true, "save sidecar blocks update even without profile.xml");
        File.Delete(profile + ".restore-tmp");

        SteamArtworkAndVdfTests(temp);

        if (Path.DirectorySeparatorChar != '/') return;
        string pfx = Path.Combine(temp, "update-pfx");
        string launcherDir = Path.Combine(temp, "launcher-live");
        string incoming = Path.Combine(temp, "incoming-bundle");
        Directory.CreateDirectory(Path.Combine(pfx, "drive_c", "users", "steamuser", "AppData", "Local"));
        Directory.CreateDirectory(launcherDir);
        File.WriteAllText(Path.Combine(launcherDir, "solostone"), "old-bin");
        var prefix = new WinePrefix(pfx, "/usr/bin/wine");
        Directory.CreateDirectory(prefix.Root);
        Directory.CreateDirectory(prefix.SaveRoot);
        WriteRel(prefix.SaveRoot, "profile.xml", ProfileXml(15));
        string client = Path.Combine(prefix.Root, "client");
        WriteRel(client, "Hearthstone.exe", "game-exe");
        WriteRel(client, "BepInEx/plugins/OldOnly.dll", "stale");
        var oldPayload = MakeDeckPayload(Path.Combine(temp, "old-payload-src"), "v1");
        CopyPayloadInto(Path.Combine(temp, "old-payload-src", "payload"), client);
        oldPayload.Files["BepInEx/plugins/OldOnly.dll"] = Hashes.FileHash(Path.Combine(client, "BepInEx", "plugins", "OldOnly.dll"));
        var record = new InstallRecord {
            Schema = InstallRecord.CurrentSchema,
            InstallId = Guid.NewGuid().ToString("N"),
            Root = prefix.Root,
            ClientPath = client,
            Source = Path.Combine(temp, "retail-src"),
            ClientVersion = "37.0.0",
            ReleaseVersion = "0.8.0",
            Files = new Dictionary<string, string> { ["Hearthstone.exe"] = Hashes.FileHash(Path.Combine(client, "Hearthstone.exe")) },
            Payload = oldPayload,
        };
        WriteRel(client, InstallRecord.Marker, record.InstallId);
        Json.Save(Path.Combine(prefix.Root, "install.json"), record);

        var newPayload = MakeDeckPayload(incoming, "v2");
        File.WriteAllText(Path.Combine(incoming, "solostone"), "new-bin");
        Func<string, Verdict> okCompat = _ => null;
        // Missing release.json is refused.
        Action idle = OperatingSystem.IsLinux() ? null : (() => { });
        var engine = new UpdateEngine(prefix.Root, new FakeHost { Root = prefix.Root, SaveRoot = prefix.SaveRoot });
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, record, engine, incoming, null, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace refuses missing release.json");
        // Downgrade is refused.
        Json.Save(Path.Combine(incoming, "release.json"), new ReleaseInfo { Schema = 1, Version = "0.7.0", SaveSchema = 23, SourceRevision = "rev-old" });
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, record, engine, incoming, null, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace refuses downgrade");

        Json.Save(Path.Combine(incoming, "release.json"), new ReleaseInfo { Schema = 1, Version = "0.9.0", SaveSchema = 23, SourceRevision = "rev2" });

        // Incompatible client verdict is refused before mutation.
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, record, engine, incoming, null, launcherDir, _ => { }, idle, _ => ClientPolicy.Blocked("Unsupported client")),
            "UpdateInPlace refuses incompatible client before mutating");

        // Unsafe old payload key in install.json is refused before mutation.
        var badRecord = InstallRecord.Load(prefix.Root);
        badRecord.Payload.Files["../escape.dll"] = "0000000000000000000000000000000000000000000000000000000000000000";
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, badRecord, engine, incoming, null, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace refuses unsafe old payload key");

        // Rollback restores client payload, launcher files, AND install.json if save import fails.
        File.WriteAllText(Path.Combine(launcherDir, "release.json"), "{\"schema\":1,\"version\":\"0.8.0\",\"saveSchema\":23,\"sourceRevision\":\"rev1\"}");
        File.WriteAllText(Path.Combine(launcherDir, "payload.json"), "old-payload-json");
        string badZip = Path.Combine(temp, "bad-saves.zip");
        File.WriteAllText(badZip, "not-a-zip");
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, InstallRecord.Load(prefix.Root), engine, incoming, badZip, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace fails on corrupt save zip");
        Check(File.ReadAllText(Path.Combine(client, "BepInEx", "plugins", PublicNames.PluginFile)) == "plugin-v1",
            "UpdateInPlace rolls back plugin on failed save import");
        Check(File.Exists(Path.Combine(client, "BepInEx", "plugins", "OldOnly.dll")),
            "UpdateInPlace restores obsolete mod file on rollback");
        Check(File.ReadAllText(Path.Combine(launcherDir, "solostone")) == "old-bin",
            "UpdateInPlace rolls back launcher binary on failed save import");
        Check(File.ReadAllText(Path.Combine(launcherDir, "payload.json")) == "old-payload-json",
            "UpdateInPlace rolls back launcher payload.json on failed save import");
        Check(File.ReadAllText(Path.Combine(launcherDir, "release.json")).Contains("0.8.0"),
            "UpdateInPlace rolls back launcher release.json on failed save import");
        Check(InstallRecord.Load(prefix.Root).ReleaseVersion == "0.8.0",
            "UpdateInPlace restores install.json on rollback");

        // Modified obsolete file is preserved (refuses deletion).
        string oldOnlyPath = Path.Combine(client, "BepInEx", "plugins", "OldOnly.dll");
        File.WriteAllText(oldOnlyPath, "player-modified");
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, InstallRecord.Load(prefix.Root), engine, incoming, null, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace refuses deleting player-modified obsolete mod file");
        File.WriteAllText(oldOnlyPath, "stale");

        // Modified existing payload file is preserved (refuses overwrite).
        string existingPluginPath = Path.Combine(client, "BepInEx", "plugins", PublicNames.PluginFile);
        File.WriteAllText(existingPluginPath, "player-modified-plugin");
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, InstallRecord.Load(prefix.Root), engine, incoming, null, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace refuses overwriting player-modified existing mod file");
        File.WriteAllText(existingPluginPath, "plugin-v1");

        int exit = LinuxProgram.UpdateInPlace(prefix, InstallRecord.Load(prefix.Root), engine, incoming, null, launcherDir, _ => { }, idle, okCompat);
        Check(exit == 0, "UpdateInPlace succeeds");
        Check(File.ReadAllText(Path.Combine(client, "Hearthstone.exe")) == "game-exe", "UpdateInPlace keeps Hearthstone.exe intact");
        Check(File.ReadAllText(Path.Combine(client, "BepInEx", "plugins", PublicNames.PluginFile)) == "plugin-v2", "UpdateInPlace updates plugin");
        Check(!File.Exists(Path.Combine(client, "BepInEx", "plugins", "OldOnly.dll")), "UpdateInPlace removes obsolete mod file");
        Check(File.ReadAllText(Path.Combine(launcherDir, "solostone")) == "new-bin", "UpdateInPlace updates launcher binary");
        Check(InstallRecord.Load(prefix.Root).ReleaseVersion == "0.9.0", "UpdateInPlace updates releaseVersion in install.json");
        Check(Directory.GetDirectories(Path.Combine(prefix.Root, "backups")).Length >= 1, "UpdateInPlace backs up saves first");

        // Corrupt incoming payload is refused.
        File.WriteAllText(Path.Combine(incoming, "payload", "client.config"), "tampered");
        Refuses(() => LinuxProgram.UpdateInPlace(prefix, InstallRecord.Load(prefix.Root), engine, incoming, null, launcherDir, _ => { }, idle, okCompat),
            "UpdateInPlace refuses tampered payload");
    }

    static byte[] BuildBinaryVdf(params (string AppName, string Exe, uint AppId)[] entries) {
        using (var ms = new MemoryStream()) {
            void WriteCString(string s) {
                byte[] b = Encoding.UTF8.GetBytes(s);
                ms.Write(b, 0, b.Length);
                ms.WriteByte(0);
            }
            ms.WriteByte(0x00); WriteCString("shortcuts");
            for (int i = 0; i < entries.Length; i++) {
                ms.WriteByte(0x00); WriteCString(i.ToString());
                ms.WriteByte(0x02); WriteCString("appid");
                byte[] id = BitConverter.GetBytes(entries[i].AppId);
                ms.Write(id, 0, 4);
                ms.WriteByte(0x01); WriteCString("AppName"); WriteCString(entries[i].AppName);
                ms.WriteByte(0x01); WriteCString("Exe"); WriteCString(entries[i].Exe);
                ms.WriteByte(0x08);
            }
            ms.WriteByte(0x08);
            ms.WriteByte(0x08);
            return ms.ToArray();
        }
    }

    static void SteamArtworkAndVdfTests(string temp) {
        uint crcId = SteamDeckIntegration.ComputeShortcutAppId("\"/home/deck/Games/SoloStone/launcher/solostone\"", "SoloStone");
        Check((crcId & 0x80000000u) != 0, "ComputeShortcutAppId sets high bit 0x80000000");

        string launcherPath = "/home/deck/Games/SoloStone/launcher/solostone";
        byte[] vdf = BuildBinaryVdf(
            ("Other Game", "\"/usr/bin/other\"", 0x81111111u),
            ("SoloStone", "\"" + launcherPath + "\"", 0x82222222u));
        var parsed = SteamDeckIntegration.ParseShortcutsVdf(vdf);
        Check(parsed.Count == 2 && parsed[1].AppName == "SoloStone" && parsed[1].AppId == 0x82222222u, "ParseShortcutsVdf parses binary VDF entries");
        Check(SteamDeckIntegration.ParseShortcutsVdf(new byte[] { 0x00, (byte)'s', 0x01 }).Count == 0, "ParseShortcutsVdf handles truncated VDF safely");

        // Setup synthetic Steam root with art sources.
        string artLauncher = Path.Combine(temp, "steam-art-launcher");
        WriteRel(artLauncher, "solostone.png", "icon-png");
        WriteRel(artLauncher, "steam-art/capsule.jpg", "cap-jpg");
        WriteRel(artLauncher, "steam-art/wide.jpg", "wide-jpg");
        WriteRel(artLauncher, "steam-art/hero.jpg", "hero-jpg");
        WriteRel(artLauncher, "steam-art/logo.png", "logo-png");

        // 1. With matching shortcuts.vdf -> installs under exact AppID and is idempotent.
        string steamWithVdf = Path.Combine(temp, "steam-vdf");
        string cfgDir = Path.Combine(steamWithVdf, "userdata", "123456", "config");
        Directory.CreateDirectory(cfgDir);
        File.WriteAllBytes(Path.Combine(cfgDir, "shortcuts.vdf"), vdf);
        int wrote = SteamDeckIntegration.InstallSteamArt(launcherPath, steamWithVdf, artLauncher);
        string grid = Path.Combine(cfgDir, "grid");
        uint expectedId = 0x82222222u;
        Check(wrote == 5
            && File.Exists(Path.Combine(grid, expectedId + "p.jpg"))
            && File.Exists(Path.Combine(grid, expectedId + ".jpg"))
            && File.Exists(Path.Combine(grid, expectedId + "_hero.jpg"))
            && File.Exists(Path.Combine(grid, expectedId + "_logo.png"))
            && File.Exists(Path.Combine(grid, expectedId + "_icon.png")),
            "InstallSteamArt writes all 5 branded art files under exact shortcuts.vdf AppID");
        Check(!File.Exists(Path.Combine(grid, 0x81111111u + "p.jpg")), "InstallSteamArt skips unrelated Steam shortcuts");
        Check(SteamDeckIntegration.InstallSteamArt(launcherPath, steamWithVdf, artLauncher) == 0, "InstallSteamArt is idempotent");

        // Player-customized artwork is preserved (never overwritten by SoloStone).
        string capDst = Path.Combine(grid, expectedId + "p.jpg");
        File.WriteAllText(capDst, "custom-player-art");
        Check(SteamDeckIntegration.InstallSteamArt(launcherPath, steamWithVdf, artLauncher) == 0
            && File.ReadAllText(capDst) == "custom-player-art",
            "InstallSteamArt preserves player-customized artwork");

        // Deeply nested / incomplete VDF is rejected safely.
        byte[] deepVdf = new byte[40];
        for (int i = 0; i < 20; i++) { deepVdf[i * 2] = 0x00; deepVdf[i * 2 + 1] = 0x00; }
        Check(SteamDeckIntegration.ParseShortcutsVdf(deepVdf).Count == 0, "ParseShortcutsVdf enforces depth cap");
        byte[] incomplete = new byte[vdf.Length - 1];
        Array.Copy(vdf, incomplete, incomplete.Length);
        Check(SteamDeckIntegration.ParseShortcutsVdf(incomplete).Count == 0, "ParseShortcutsVdf rejects incomplete map");

        // 2. Without matching shortcuts.vdf -> fallback installs under deterministic CRC32 AppIDs.
        string steamFallback = Path.Combine(temp, "steam-fallback");
        Directory.CreateDirectory(Path.Combine(steamFallback, "userdata", "654321", "config"));
        int fbWrote = SteamDeckIntegration.InstallSteamArt(launcherPath, steamFallback, artLauncher);
        string fbGrid = Path.Combine(steamFallback, "userdata", "654321", "config", "grid");
        Check(fbWrote >= 5 && File.Exists(Path.Combine(fbGrid, crcId + "p.jpg")),
            "InstallSteamArt falls back to deterministic CRC32 AppID when shortcuts.vdf has no match yet");
    }

    static Payload MakeDeckPayload(string dir, string tag) {
        Directory.CreateDirectory(dir);
        string payloadDir = Path.Combine(dir, "payload");
        var files = new Dictionary<string, string>();
        void Add(string rel, string content) {
            WriteRel(payloadDir, rel.Replace('/', Path.DirectorySeparatorChar), content);
            files[rel] = Hashes.FileHash(Path.Combine(payloadDir, rel.Replace('/', Path.DirectorySeparatorChar)));
        }
        Add("winhttp.dll", "doorstop-" + tag);
        Add("doorstop_config.ini", "cfg-" + tag);
        Add("client.config", "clientcfg-" + tag);
        Add("BepInEx/core/BepInEx.dll", "bep-" + tag);
        Add("BepInEx/core/BepInEx.Preloader.dll", "pre-" + tag);
        Add("BepInEx/core/0Harmony.dll", "harm-" + tag);
        Add("BepInEx/unstripped_corlib/mscorlib.dll", "mscorlib-" + tag);
        Add(PublicNames.PluginPayloadPath, "plugin-" + tag);
        Add("BepInEx/plugins/SabberStoneCore.dll", "engine-" + tag);
        var payload = new Payload {
            Schema = 1,
            BepInExVersion = "5.4.23.5",
            DoorstopVersion = "4.5.0",
            SourceRevision = "rev-" + tag,
            EngineSha256 = files["BepInEx/plugins/SabberStoneCore.dll"],
            PluginSha256 = files[PublicNames.PluginPayloadPath],
            Files = files,
        };
        Json.Save(Path.Combine(dir, "payload.json"), payload);
        return payload;
    }

    static void CopyPayloadInto(string payloadDir, string clientDir) {
        foreach (string file in Directory.GetFiles(payloadDir, "*", SearchOption.AllDirectories)) {
            string rel = file.Substring(payloadDir.Length + 1);
            string dst = Path.Combine(clientDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(file, dst, true);
        }
    }

    static void SteamDeckPackageTests(string temp) {
        string app = Path.Combine(temp, "pkg-app");
        var payload = MakeDeckPayload(app, "pkg1");
        WriteRel(app, "deck/solostone", "elf-binary");
        WriteRel(app, "deck/solostone.png", "png-icon");
        WriteRel(app, "deck/steam-art/capsule.jpg", "cap-bytes");
        WriteRel(app, "deck/steam-art/wide.jpg", "wide-bytes");
        WriteRel(app, "deck/steam-art/hero.jpg", "hero-bytes");
        WriteRel(app, "deck/steam-art/logo.png", "logo-bytes");
        WriteRel(app, "NOTICE.txt", "notice");
        Json.Save(Path.Combine(app, "release.json"), new ReleaseInfo { Schema = 1, Version = "0.9.0", SaveSchema = 23, SourceRevision = "rev1" });
        Json.Save(Path.Combine(app, "deck", "deck-manifest.json"), new DeckManifest {
            Schema = 1,
            SolostoneSha256 = Hashes.FileHash(Path.Combine(app, "deck", "solostone")),
            IconSha256 = Hashes.FileHash(Path.Combine(app, "deck", "solostone.png")),
            SteamArt = new Dictionary<string, string> {
                ["capsule.jpg"] = Hashes.FileHash(Path.Combine(app, "deck", "steam-art", "capsule.jpg")),
                ["wide.jpg"] = Hashes.FileHash(Path.Combine(app, "deck", "steam-art", "wide.jpg")),
                ["hero.jpg"] = Hashes.FileHash(Path.Combine(app, "deck", "steam-art", "hero.jpg")),
                ["logo.png"] = Hashes.FileHash(Path.Combine(app, "deck", "steam-art", "logo.png")),
            },
        });
        var bundle = SteamDeckBundle.Load(app);
        Check(bundle.ReleaseVersion == "0.9.0" && bundle.SolostoneSha256.Length == 64 && bundle.SteamArtDir != null, "SteamDeckBundle verifies manifest, steam-art, and payload");

        // Tampered steam-art file is refused by SteamDeckBundle.Load.
        string capFile = Path.Combine(app, "deck", "steam-art", "capsule.jpg");
        File.WriteAllText(capFile, "tampered");
        Refuses(() => SteamDeckBundle.Load(app), "tampered steam-art file refused");
        File.WriteAllText(capFile, "cap-bytes");

        string client = Path.Combine(temp, "pkg-client");
        string hsExe = Path.Combine(client, "Hearthstone.exe");
        WriteRel(client, "Hearthstone.exe", "hs-bytes");
        WriteRel(client, "Data/cards.bin", "cards-bytes");
        var identityFiles = new Dictionary<string, string>();
        foreach (string idRel in ClientIdentity.Paths) {
            WriteRel(client, idRel.Replace('/', Path.DirectorySeparatorChar), "hdr-" + ClientIdentity.NewName + "-ftr");
            identityFiles[idRel] = Hashes.FileHash(Path.Combine(client, idRel.Replace('/', Path.DirectorySeparatorChar)));
        }
        WriteRel(client, "BepInEx/plugins/SoloStone.Plugin.dll", "mod-excluded");
        WriteRel(client, "winhttp.dll", "mod-excluded");
        WriteRel(client, "reports/Unity.log", "runtime-excluded");
        WriteRel(client, InstallRecord.Marker, "id-excluded");

        var expectedClean = new[] { "Data/cards.bin", "Hearthstone.exe" }.Concat(ClientIdentity.Paths).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        var record = new InstallRecord {
            Schema = InstallRecord.CurrentSchema,
            InstallId = "abc",
            Root = Path.Combine(temp, "pkg-root"),
            ClientPath = client,
            Source = Path.Combine(temp, "pkg-source"),
            ClientVersion = "37.0.0",
            ReleaseVersion = "0.9.0",
            Files = new Dictionary<string, string> {
                ["Hearthstone.exe"] = Hashes.FileHash(hsExe),
                ["Data/cards.bin"] = Hashes.FileHash(Path.Combine(client, "Data", "cards.bin")),
            },
            IdentityFiles = identityFiles,
            Payload = payload,
        };
        var clean = SteamDeckPackage.EnumerateCleanClientFiles(client, payload.Files.Keys);
        Check(clean.Select(c => c.Relative).SequenceEqual(expectedClean), "clean client enumeration excludes mod and runtime files");

        string saves = Path.Combine(temp, "pkg-saves");
        Directory.CreateDirectory(saves);
        string exportTarget = Path.Combine(temp, "usb-root");
        Directory.CreateDirectory(exportTarget);

        // Unsafe target inside client is refused.
        var badPlan = SteamDeckPackage.Plan(client, record, bundle, saves, Array.Empty<string>(), SteamDeckDeployMode.FullInstall, false);
        Check(!badPlan.Ready, "export refuses destination overlapping client");

        var fullPlan = SteamDeckPackage.Plan(exportTarget, record, bundle, saves, Array.Empty<string>(), SteamDeckDeployMode.FullInstall, true);
        Check(fullPlan.Ready && fullPlan.ClientFileCount == expectedClean.Length, "full export plan ready");
        var res = SteamDeckPackage.Export(fullPlan, record, bundle, zip => File.WriteAllText(zip, "zip-data"));
        Check(res.ClientFilesCopied == expectedClean.Length && res.SavesIncluded, "full export copies client and saves");
        foreach (string idRel in ClientIdentity.Paths) {
            string exportedId = File.ReadAllText(Path.Combine(res.PackageDir, "client", idRel.Replace('/', Path.DirectorySeparatorChar)));
            Check(exportedId.Contains(ClientIdentity.OldName) && !exportedId.Contains(ClientIdentity.NewName),
                "exported identity file restores original name for Deck setup: " + idRel);
        }
        Check(File.Exists(Path.Combine(res.PackageDir, "client", "Hearthstone.exe")) && !Directory.Exists(Path.Combine(res.PackageDir, "client", "BepInEx")), "exported client excludes BepInEx");
        Check(File.Exists(Path.Combine(res.PackageDir, "bundle", "solostone")) && File.Exists(Path.Combine(res.PackageDir, "bundle", "steam-art", "capsule.jpg")) && File.Exists(Path.Combine(res.PackageDir, "saves", "solostone-saves.zip")), "exported bundle, steam-art, and saves present");
        string script = File.ReadAllText(Path.Combine(res.PackageDir, SteamDeckPackage.InstallScriptName));
        string desktop = File.ReadAllText(Path.Combine(res.PackageDir, SteamDeckPackage.DesktopFileName));
        Check(!script.Contains('\r') && !desktop.Contains('\r'), "install script and desktop entry use LF line endings");
        Check(script.Contains("setup --steam-deck") && script.Contains("update --from"), "install script handles both setup and update");
        var pkgManifest = Json.Read<SteamDeckPackageManifest>(Path.Combine(res.PackageDir, "package.json"));
        Check(pkgManifest.HasClient && pkgManifest.HasSaves && pkgManifest.Mode == "full"
            && Safety.Same(pkgManifest.SavesZipSha256, Hashes.FileHash(Path.Combine(res.PackageDir, "saves", "solostone-saves.zip"))),
            "package.json records hashes and flags");

        // Update-only omits client/.
        string updateTarget = Path.Combine(temp, "usb-update");
        Directory.CreateDirectory(updateTarget);
        var updatePlan = SteamDeckPackage.Plan(updateTarget, record, bundle, saves, Array.Empty<string>(), SteamDeckDeployMode.UpdateOnly, false);
        var updateRes = SteamDeckPackage.Export(updatePlan, record, bundle, null);
        Check(!Directory.Exists(Path.Combine(updateRes.PackageDir, "client")) && updateRes.Manifest.Mode == "update" && !updateRes.Manifest.HasClient, "update-only export omits client folder");

        // Cooperative cancel.
        string cancelTarget = Path.Combine(temp, "usb-cancel");
        Directory.CreateDirectory(cancelTarget);
        var cancelPlan = SteamDeckPackage.Plan(cancelTarget, record, bundle, saves, Array.Empty<string>(), SteamDeckDeployMode.FullInstall, false);
        var cts = new CancellationTokenSource(); cts.Cancel();
        Throws<OperationCanceledException>(() => SteamDeckPackage.Export(cancelPlan, record, bundle, null, null, cts.Token), "export respects cancellation");

        // Layout B: standalone deck/ bundle with manifest + payload.json directly beside solostone.
        string standaloneDir = Path.Combine(temp, "layout-b-deck");
        MakeDeckPayload(standaloneDir, "lb");
        WriteRel(standaloneDir, "solostone", "elf-lb");
        WriteRel(standaloneDir, "deck-manifest.json", System.Text.Encoding.UTF8.GetString(JsonBytes.ToBytes(new DeckManifest {
            Schema = 1,
            SolostoneSha256 = Hashes.FileHash(Path.Combine(standaloneDir, "solostone")),
        })));
        var bundleB = SteamDeckBundle.Load(standaloneDir);
        Check(bundleB.AppFolder == standaloneDir && bundleB.PayloadDir == Path.Combine(standaloneDir, "payload"), "Layout B loads standalone deck folder");

        // Layout B nested inside <dir>/deck/.
        string nestedParent = Path.Combine(temp, "layout-b-nested");
        string nestedDeck = Path.Combine(nestedParent, "deck");
        MakeDeckPayload(nestedDeck, "lbn");
        WriteRel(nestedDeck, "solostone", "elf-lbn");
        WriteRel(nestedDeck, "deck-manifest.json", System.Text.Encoding.UTF8.GetString(JsonBytes.ToBytes(new DeckManifest {
            Schema = 1,
            SolostoneSha256 = Hashes.FileHash(Path.Combine(nestedDeck, "solostone")),
        })));
        var bundleBNested = SteamDeckBundle.Load(nestedParent);
        Check(bundleBNested.AppFolder == nestedDeck, "Layout B loads nested deck/ folder");

        // Layout C: Linux launcher dir (solostone + payload.json + payload/, no deck-manifest.json).
        string linuxDir = Path.Combine(temp, "layout-c-linux");
        MakeDeckPayload(linuxDir, "lc");
        WriteRel(linuxDir, "solostone", "elf-lc");
        var bundleC = SteamDeckBundle.Load(linuxDir);
        Check(bundleC.AppFolder == linuxDir && bundleC.SolostonePath == Path.Combine(linuxDir, "solostone"), "Layout C loads Linux launcher folder without manifest");

        // ValidateWindowsClientFolder accepts unpatched/patched Windows client and rejects macOS Hearthstone.app.
        string macClient = Path.Combine(temp, "mac-hs");
        WriteRel(macClient, "Hearthstone.app/Contents/MacOS/Hearthstone", "macho");
        Check(SteamDeckPackage.ValidateWindowsClientFolder(macClient)?.Contains("Hearthstone.app") == true, "rejects macOS Hearthstone.app folder");
        Check(SteamDeckPackage.ValidateWindowsClientFolder(Path.Combine(macClient, "Hearthstone.app"))?.Contains("Hearthstone.app") == true, "rejects direct Hearthstone.app path");

        string winExt = Path.Combine(temp, "win-ext-unpatched");
        WriteRel(winExt, "Hearthstone.exe", "pe-exe");
        foreach (string idRel in ClientIdentity.WindowsPaths)
            WriteRel(winExt, idRel.Replace('/', Path.DirectorySeparatorChar), "hdr-" + ClientIdentity.OldName + "-ftr");
        Check(SteamDeckPackage.ValidateWindowsClientFolder(winExt) == null, "accepts unpatched Windows Hearthstone folder");
        Check(SteamDeckPackage.ValidateWindowsClientFolder(client) == null, "accepts patched Windows Hearthstone folder");

        // Export with record == null and external unpatched Windows client.
        string extTarget = Path.Combine(temp, "usb-ext");
        Directory.CreateDirectory(extTarget);
        var extPlan = SteamDeckPackage.Plan(extTarget, null, bundleB, null, Array.Empty<string>(), SteamDeckDeployMode.FullInstall, false, externalWindowsClient: winExt);
        Check(extPlan.Ready && extPlan.SourceIsExternal, "external Windows client plan ready without local InstallRecord");
        var extRes = SteamDeckPackage.Export(extPlan, null, bundleB, null);
        Check(extRes.ClientFilesCopied == 1 + ClientIdentity.WindowsPaths.Length && File.Exists(Path.Combine(extRes.PackageDir, "client", "Hearthstone.exe")),
            "external Windows client export succeeds without local InstallRecord");

        // Export with record == null and already-patched external Windows client restores original identity.
        string extPatchedTarget = Path.Combine(temp, "usb-ext-patched");
        Directory.CreateDirectory(extPatchedTarget);
        var extPatchedPlan = SteamDeckPackage.Plan(extPatchedTarget, null, bundleB, null, Array.Empty<string>(), SteamDeckDeployMode.FullInstall, false, externalWindowsClient: client);
        var extPatchedRes = SteamDeckPackage.Export(extPatchedPlan, null, bundleB, null);
        foreach (string idRel in ClientIdentity.WindowsPaths) {
            string text = File.ReadAllText(Path.Combine(extPatchedRes.PackageDir, "client", idRel.Replace('/', Path.DirectorySeparatorChar)));
            Check(text.Contains(ClientIdentity.OldName) && !text.Contains(ClientIdentity.NewName),
                "external patched Windows client restores original name: " + idRel);
        }

        // Linux CLI export-deck (direct helper call with Layout C bundle and no local install).
        string cliOut = Path.Combine(temp, "linux-cli-export");
        Directory.CreateDirectory(cliOut);
        int cliExit = LinuxProgram.ExportDeck(linuxDir, null, null, cliOut, new LinuxProgram.DeckCliOptions { UpdateOnly = true }, _ => null, _ => { });
        Check(cliExit == 0 && File.Exists(Path.Combine(cliOut, SteamDeckPackage.PackageFolderName, "package.json")), "Linux CLI ExportDeck --update-only works without local install");
        string cliExtOut = Path.Combine(temp, "linux-cli-export-ext");
        Directory.CreateDirectory(cliExtOut);
        int cliExtExit = LinuxProgram.ExportDeck(linuxDir, null, winExt, cliExtOut, new LinuxProgram.DeckCliOptions { FullInstall = true }, _ => null, _ => { });
        Check(cliExtExit == 0 && File.Exists(Path.Combine(cliExtOut, SteamDeckPackage.PackageFolderName, "client", "Hearthstone.exe")), "Linux CLI ExportDeck --full --source works with Windows client");
    }

    static void SteamDeckSshPureTests(string temp) {
        string root = Path.Combine(temp, "ssh-state");
        var known = new SteamDeckKnownHosts();
        Check(!known.IsTrusted("steamdeck.local", 22, "SHA256:AAA", out string prev) && prev == null, "unknown host is not trusted");
        known.Trust("steamdeck.local", 22, "SHA256:AAA");
        known.Save(root);
        var reloaded = SteamDeckKnownHosts.Load(root);
        Check(reloaded.IsTrusted("STEAMDECK.LOCAL", 22, "SHA256:AAA", out prev) && prev == null, "matching host key trusted case-insensitively");
        Check(!reloaded.IsTrusted("steamdeck.local", 22, "SHA256:BBB", out prev) && prev == "SHA256:AAA", "changed host key reports previous fingerprint");

        // NormalizeFolderPath preserves roots; ValidateRelativePath rejects unsafe paths.
        if (Path.DirectorySeparatorChar == '/')
            Check(SteamDeckPackage.NormalizeFolderPath("/") == "/", "NormalizeFolderPath preserves Unix root");
        Refuses(() => SteamDeckPackage.ValidateRelativePath("../evil"), "ValidateRelativePath rejects .. traversal");
        Refuses(() => SteamDeckPackage.ValidateRelativePath("a/./b"), "ValidateRelativePath rejects . segment");
        Refuses(() => SteamDeckPackage.ValidateRelativePath("a\\b"), "ValidateRelativePath rejects backslash");
        Refuses(() => SteamDeckPackage.ValidateRelativePath("/abs"), "ValidateRelativePath rejects leading slash");
        Refuses(() => SteamDeckPackage.ValidateRelativePath("C:evil"), "ValidateRelativePath rejects colon");

        // IsIncompleteExport rejects completed exports even if marker exists alongside package.json,
        // and RemoveIncompleteExport deletes only recorded files while preserving unrelated user files.
        string incDir = Path.Combine(temp, "incomplete-export-test");
        Directory.CreateDirectory(incDir);
        Json.Save(Path.Combine(incDir, SteamDeckPackage.ExportMarkerName), new SteamDeckExportMarker { Schema = 1, Tool = "SoloStone", State = "in-progress", ExportId = "abc123" });
        File.WriteAllText(Path.Combine(incDir, SteamDeckPackage.ExportFilesListName), "bundle/solostone\n");
        WriteRel(incDir, "bundle/solostone", "partial-bin");
        WriteRel(incDir, "keep-me.txt", "user-note");
        Check(SteamDeckPackage.IsIncompleteExport(incDir), "recognizes valid in-progress export marker");
        File.WriteAllText(Path.Combine(incDir, "package.json"), "{}");
        Check(!SteamDeckPackage.IsIncompleteExport(incDir), "refuses deleting folder containing completed package.json");
        File.Delete(Path.Combine(incDir, "package.json"));
        SteamDeckPackage.RemoveIncompleteExport(incDir);
        Check(!File.Exists(Path.Combine(incDir, "bundle", "solostone")) && File.Exists(Path.Combine(incDir, "keep-me.txt")),
            "RemoveIncompleteExport deletes only recorded export files and preserves unrelated user files");

        var knownBadRoot = Path.Combine(temp, "known-hosts-bad");
        Directory.CreateDirectory(knownBadRoot);
        File.WriteAllText(SteamDeckKnownHosts.PathFor(knownBadRoot), "{bad json");
        Refuses(() => SteamDeckKnownHosts.Load(knownBadRoot), "SteamDeckKnownHosts.Load fails closed on malformed JSON");
        File.WriteAllText(SteamDeckKnownHosts.PathFor(knownBadRoot), "{\"schema\":99,\"hosts\":{}}");
        Refuses(() => SteamDeckKnownHosts.Load(knownBadRoot), "SteamDeckKnownHosts.Load fails closed on wrong schema");
        File.WriteAllText(SteamDeckKnownHosts.PathFor(knownBadRoot), "{\"schema\":1,\"hosts\":{\"steamdeck.local:22\":\"\"}}");
        Refuses(() => SteamDeckKnownHosts.Load(knownBadRoot), "SteamDeckKnownHosts.Load fails closed on empty fingerprint");
        Check(SteamDeckSshClient.HostKeyVerifyCommandFor("ssh-ed25519").Contains("ed25519"), "verify command matches ed25519");
        Check(SteamDeckSshClient.HostKeyVerifyCommandFor("ecdsa-sha2-nistp256").Contains("ecdsa"), "verify command matches ecdsa");
        Check(SteamDeckSshClient.HostKeyVerifyCommandFor("ssh-rsa").Contains("rsa"), "verify command matches rsa");

        var parsed = SteamDeckSshClient.ParseRemoteFileSizes("./Hearthstone.exe\t100\nData/a.bin\t250\nbadline\n");
        Check(parsed.Count == 2 && parsed["Hearthstone.exe"] == 100 && parsed["Data/a.bin"] == 250, "parses remote file size listing");
        var local = new[] {
            ("Hearthstone.exe", "/l/Hearthstone.exe", 100L),
            ("Data/a.bin", "/l/Data/a.bin", 300L),
            ("Data/b.bin", "/l/Data/b.bin", 50L),
        };
        var diff = SteamDeckSshClient.DiffFiles(local, parsed);
        Check(diff.Select(d => d.Relative).SequenceEqual(new[] { "Data/a.bin", "Data/b.bin" }), "resumable diff skips matching size files");

        var remoteHashOut =
            new string('A', 64) + "  /home/deck/Games/SoloStone/.incoming-client/Hearthstone.exe\n" +
            new string('B', 64) + "  /home/deck/Games/SoloStone/.incoming-client/Data/a.bin\n" +
            new string('C', 64) + "  /home/deck/Games/SoloStone/.incoming-client/stale.bin\n";
        var remoteHashes = SteamDeckSshClient.ParseRemoteFileHashes(remoteHashOut, "/home/deck/Games/SoloStone/.incoming-client");
        var remoteSizes2 = new Dictionary<string, long> {
            ["Hearthstone.exe"] = 100L,
            ["Data/a.bin"] = 300L,
            ["stale.bin"] = 12L,
        };
        var hashDiff = SteamDeckSshClient.DiffFilesByHash(local, remoteSizes2, remoteHashes, p => p.EndsWith("Hearthstone.exe") ? new string('a', 64) : new string('D', 64));
        Check(hashDiff.ToUpload.Select(d => d.Relative).SequenceEqual(new[] { "Data/a.bin", "Data/b.bin" }), "DiffFilesByHash re-uploads same-size changed file and missing file");
        Check(hashDiff.Stale.SequenceEqual(new[] { "stale.bin" }), "DiffFilesByHash identifies stale remote files");
        Check(hashDiff.VerifiedBytes == 100L, "DiffFilesByHash tracks verified staging bytes");

        Check(SteamDeckSshClient.ShellQuote("a'b") == "'a'\"'\"'b'", "shell quotes single quotes safely");
        Check(SteamDeckSshClient.FriendlyError(new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused), "steamdeck.local").Contains("sshd"), "connection refused explains how to enable sshd");
    }

    sealed class FakeSteamDeckOps : ISteamDeckOps
    {
        public bool RequiresExternalClient { get; set; }
        public bool CanExportSaves { get; set; } = true;
        public string BundleProblem { get; set; }
        public SteamDeckSettings Settings = new SteamDeckSettings();
        public SteamDeckRemoteStatus Remote = new SteamDeckRemoteStatus { Reachable = true, Installed = true, ReleaseVersion = "0.8.0", ClientVersion = "37.0.0", ProtonFound = true, ProtonName = "Proton 10.0", SniperFound = true, BwrapFound = true, FreeBytes = 20L * 1024 * 1024 * 1024 };
        public SteamDeckDeployMode? LastRequestedMode;
        public SteamDeckDeployMode LastAppliedMode;
        public string LastExternalClient;
        public bool ShortcutAdded = true;
        public bool PlanThrows;
        public bool ExportThrows;
        public string CheckBundle() => BundleProblem;
        public SteamDeckSettings LoadSettings() => Settings;
        public void SaveSettings(SteamDeckSettings settings) => Settings = settings;
        public string LocalClientVersion() => RequiresExternalClient ? "" : "37.0.0";
        public SteamDeckExportPlan PlanExport(string folder, SteamDeckDeployMode mode, bool includeSaves, string externalWindowsClient = null) {
            if (PlanThrows) throw new IOException("disk disappeared");
            LastExternalClient = externalWindowsClient;
            return new SteamDeckExportPlan { TargetFolder = folder, PackageDir = folder + "/SoloStone-SteamDeck", Mode = mode, IncludeSaves = includeSaves, RequiredBytes = 1024, FreeBytes = 4096 };
        }
        public SteamDeckExportResult Export(SteamDeckExportPlan plan, Action<SteamDeckProgress> progress, CancellationToken cancel) {
            if (ExportThrows) throw new IOException("export failed");
            return new SteamDeckExportResult { PackageDir = plan.PackageDir, Manifest = new SteamDeckPackageManifest { Mode = plan.Mode == SteamDeckDeployMode.FullInstall ? "full" : "update" } };
        }
        public SteamDeckRemoteStatus ProbeSsh(SteamDeckConnection conn, Func<HostKeyChallenge, bool> confirmHostKey, CancellationToken cancel) => Remote;
        public SteamDeckDeployResult DeploySsh(SteamDeckConnection conn, SteamDeckDeployMode? requestedMode, bool includeSaves, Func<HostKeyChallenge, bool> confirmHostKey, Action<SteamDeckProgress> progress, CancellationToken cancel, string externalWindowsClient = null, Action onCommitStart = null, Func<string, bool> confirmClientWarning = null) {
            LastRequestedMode = requestedMode;
            LastAppliedMode = requestedMode ?? (Remote.Installed ? SteamDeckDeployMode.UpdateOnly : SteamDeckDeployMode.FullInstall);
            LastExternalClient = externalWindowsClient;
            progress(new SteamDeckProgress { Message = "done", DoneBytes = 10, TotalBytes = 10 });
            onCommitStart?.Invoke();
            return new SteamDeckDeployResult { AppliedMode = LastAppliedMode, ShortcutAdded = ShortcutAdded, SavesImported = includeSaves };
        }
    }

    static void SteamDeckModelTests(string temp) {
        var ops = new FakeSteamDeckOps();
        var model = new SteamDeckModel();
        var runner = new SteamDeckRunner(model, ops, a => a());
        runner.Initialize();
        Check(model.BundleReady && !model.CanProbe && !model.CanDeploySsh, "requires password and initial check before deploy");
        Check(model.PrimarySshActionLabel == "Check Steam Deck", "initial primary action is Check Steam Deck");
        model.Password = "secret";
        Check(model.CanProbe && !model.CanDeploySsh, "CanProbe turns true with password, CanDeploySsh waits for check");
        runner.ProbeSsh(_ => true, CancellationToken.None);
        Check(model.HasCheckedDeck && model.RemoteStatus.Installed && model.EffectiveSshMode == SteamDeckDeployMode.UpdateOnly && model.CanDeploySsh, "matching installed client selects UpdateOnly automatically");
        Check(string.IsNullOrEmpty(model.SuccessText) && model.RemoteSummaryText.Contains("keeping your Deck client and saves"), "probe leaves SuccessText empty and summarizes keeping saves");
        model.SshIncludeSaves = true;
        Check(string.IsNullOrEmpty(model.SuccessText) && model.RemoteSummaryText.Contains("REPLACE your Deck saves") && !model.RemoteSummaryText.Contains("keeping your Deck client and saves"), "toggling saves after probe dynamically replaces summary without stale green text");
        model.SshIncludeSaves = false;
        model.SshModeChoice = SteamDeckModeChoice.FullInstall;
        Check(!model.CanDeploySsh && model.ActiveErrorText.Contains("already installed") && model.ActiveErrorText.Contains("keep your client and saves"), "switching to FullInstall on installed Deck surfaces ActiveErrorText dynamically");
        model.SshIncludeSaves = true;
        Check(model.ActiveErrorText.Contains("backed up before replacing") && !model.ActiveErrorText.Contains("keep your client and saves"), "FullInstall blocking text updates save wording when Replace Deck saves is checked");
        model.SshIncludeSaves = false;
        model.SshModeChoice = SteamDeckModeChoice.Auto;
        Check(model.CanDeploySsh && string.IsNullOrEmpty(model.ActiveErrorText), "switching back to Auto clears ActiveErrorText dynamically");
        Check(model.PrimarySshActionLabel.Contains("Update Steam Deck"), "primary action becomes Update after check");
        runner.DeploySsh(_ => true, CancellationToken.None);
        Check(ops.LastRequestedMode == null && ops.LastAppliedMode == SteamDeckDeployMode.UpdateOnly && model.SuccessText.Contains("updated") && !model.Busy, "SSH deploy passes Auto (null) and runs UpdateOnly");

        ops.Remote = new SteamDeckRemoteStatus { Reachable = true, Installed = false, ProtonFound = true, SniperFound = true, BwrapFound = true };
        runner.ProbeSsh(_ => true, CancellationToken.None);
        Check(model.EffectiveSshMode == SteamDeckDeployMode.FullInstall && model.PrimarySshActionLabel.Contains("Install on Steam Deck"), "fresh Deck selects FullInstall automatically");

        // Explicit FullInstall resets to Auto after success so ActiveErrorText never shows "already installed" beside success.
        model.SshModeChoice = SteamDeckModeChoice.FullInstall;
        ops.ShortcutAdded = true;
        runner.DeploySsh(_ => true, CancellationToken.None);
        Check(model.SshModeChoice == SteamDeckModeChoice.Auto && string.IsNullOrEmpty(model.ActiveErrorText) && model.SuccessText.Contains("complete"),
            "successful explicit FullInstall resets mode to Auto with no conflicting ActiveErrorText");

        ops.Remote = new SteamDeckRemoteStatus { Reachable = true, Installed = false, ProtonFound = true, SniperFound = true, BwrapFound = true };
        runner.ProbeSsh(_ => true, CancellationToken.None);
        ops.ShortcutAdded = false;
        runner.DeploySsh(_ => true, CancellationToken.None);
        Check(model.LastShortcutMissing && model.WarningText.Contains("shortcut still needed"), "missing shortcut surfaces warning");
        ops.ShortcutAdded = true;

        ops.Remote.Running = true;
        runner.ProbeSsh(_ => true, CancellationToken.None);
        Check(!model.CanDeploySsh && !string.IsNullOrEmpty(model.ActiveErrorText) && string.IsNullOrEmpty(model.SuccessText), "running Deck blocks deploy with error text (not green success)");

        // Signed manifest cache in record.Root (distinct from Linux configDir) hard-blocks known-bad client instead of warning.
        string manifestTemp = Path.Combine(temp, "deck-manifest-" + Guid.NewGuid().ToString("N"));
        try {
            string configDir = Path.Combine(manifestTemp, "config");
            string installRoot = Path.Combine(manifestTemp, "install-root");
            string fakeClient = Path.Combine(manifestTemp, "client");
            Directory.CreateDirectory(configDir);
            Directory.CreateDirectory(installRoot);
            FakeClient(fakeClient, "37.1.0");
            var clientFacts = ClientFacts.Read(fakeClient);
            var rootKey = new TestKey();
            var signingKey = new TestKey();
            var updateCfg = UpdateConfig.From(rootKey.Public, signingKey.Public, "owner/repo", 1);
            var knownBadStore = new ManifestStore(installRoot, updateCfg);
            string kbJson = ManifestJson(2, knownBad: "{\"files\":{" + string.Join(",", clientFacts.Files.Select(r => "\"" + r.Key + "\":\"" + r.Value + "\"")) + "}}");
            knownBadStore.Accept(Utf8(kbJson), SignManifest(signingKey, kbJson, 2), null);
            var tested = new TestedClient { Version = "37.0.0" };
            var withoutCache = SteamDeckSshClient.EvaluateLocalClient(configDir, null, fakeClient, tested, updateCfg);
            Check(withoutCache.Kind == VerdictKind.Warning, "without manifest cache, untested minor version returns Warning");
            var recWithRoot = new InstallRecord { Root = installRoot };
            var evalVerdict = SteamDeckSshClient.EvaluateLocalClient(configDir, recWithRoot, fakeClient, tested, updateCfg);
            Check(evalVerdict.Kind == VerdictKind.Block, "EvaluateLocalClient reads signed manifest cache from record.Root and hard-blocks known-bad client");
            bool kbBlocked = false;
            try { SteamDeckSshClient.ResolveClientVerdict(evalVerdict, _ => true, out _); }
            catch (InvalidOperationException) { kbBlocked = true; }
            Check(kbBlocked, "cached known-bad client from record.Root cannot be bypassed by warning confirmation");
        } finally {
            try { Directory.Delete(manifestTemp, true); } catch { }
        }

        // ResolveClientVerdict tests: Allow, Warning accepted/declined/null, Block never bypassed.
        var allowVerdict = new Verdict { KindName = "Allow", Message = "ok" };
        Check(SteamDeckSshClient.ResolveClientVerdict(allowVerdict, _ => false, out bool accAllow) && !accAllow, "Allow verdict proceeds without --accept-warning");
        var warnVerdict = new Verdict { KindName = "Warning", Message = "untested minor" };
        Check(SteamDeckSshClient.ResolveClientVerdict(warnVerdict, _ => true, out bool accWarn) && accWarn, "Warning verdict proceeds with --accept-warning when confirmed");
        foreach (Func<string, bool> cb in new Func<string, bool>[] { null, _ => false }) {
            bool threw = false;
            try { SteamDeckSshClient.ResolveClientVerdict(warnVerdict, cb, out _); }
            catch (InvalidOperationException ex) { threw = ex.Message.Contains("Confirm the warning"); }
            Check(threw, "Warning verdict blocks when unconfirmed or callback missing");
        }
        var blockVerdict = new Verdict { KindName = "Block", Message = "unsupported major" };
        bool blockThrew = false;
        try { SteamDeckSshClient.ResolveClientVerdict(blockVerdict, _ => true, out _); }
        catch (InvalidOperationException ex) { blockThrew = ex.Message.Contains("unsupported major"); }
        Check(blockThrew, "Block verdict is never bypassed even when callback returns true");

        string fullScript = SteamDeckPackage.BuildInstallScript();
        Check(fullScript.Contains("check-client --source \"$CLIENT\" --json")
            && fullScript.Contains("Continue with this Hearthstone version anyway?")
            && fullScript.Contains("ACCEPT_ARGS=(--accept-warning)")
            && fullScript.Contains("\"${ACCEPT_ARGS[@]}\"")
            && fullScript.Contains("[ \"$CHECK_VERDICT\" != \"Allow\" ]"),
            "install-on-deck.sh checks client compatibility, prompts on Warning, blocks non-Allow, and passes --accept-warning conditionally");

        model.Transport = SteamDeckTransport.Export;
        model.ExportFolder = "/usb";
        runner.PlanExport();
        Check(model.CanExport, "planned export enables Export button");
        runner.Export(CancellationToken.None);
        Check(model.SuccessText.Contains("SoloStone-SteamDeck") && !model.Busy && model.ExportPlan == null, "export completes cleanly and invalidates plan");

        // Export error recovery never leaves Busy=true even if replanning throws.
        runner.PlanExport();
        ops.ExportThrows = true;
        ops.PlanThrows = true;
        runner.Export(CancellationToken.None);
        Check(!model.Busy && !string.IsNullOrEmpty(model.ErrorText) && model.ExportPlan == null,
            "export recovers cleanly when replan throws");
        ops.ExportThrows = false;
        ops.PlanThrows = false;

        // External-client RequiresExternalClient = true
        var extOps = new FakeSteamDeckOps { RequiresExternalClient = true, CanExportSaves = false };
        var extModel = new SteamDeckModel();
        var extRunner = new SteamDeckRunner(extModel, extOps, a => a());
        extModel.SshIncludeSaves = true;
        extModel.ExportIncludeSaves = true;
        extRunner.Initialize();
        extModel.Password = "secret";
        Check(extModel.RequiresExternalClient && extModel.ExportMode == SteamDeckDeployMode.UpdateOnly && !extModel.SshIncludeSaves && !extModel.ExportIncludeSaves,
            "RequiresExternalClient defaults export to UpdateOnly and clears saves when CanExportSaves is false");
        extOps.Remote = new SteamDeckRemoteStatus { Reachable = true, Installed = true, ClientVersion = "36.0.0", ProtonFound = true, SniperFound = true, BwrapFound = true };
        extRunner.ProbeSsh(_ => true, CancellationToken.None);
        Check(extModel.EffectiveSshMode == SteamDeckDeployMode.UpdateOnly && extModel.CanDeploySsh,
            "external-client Auto recommends UpdateOnly on installed Deck regardless of client version mismatch");
        extOps.Remote = new SteamDeckRemoteStatus { Reachable = true, Installed = false, ProtonFound = true, SniperFound = true, BwrapFound = true };
        extRunner.ProbeSsh(_ => true, CancellationToken.None);
        Check(extModel.EffectiveSshMode == SteamDeckDeployMode.FullInstall && !extModel.CanDeploySsh,
            "external-client FullInstall blocks deploy until ExternalClientFolder is chosen");
        extModel.ExternalClientFolder = "/Volumes/Win/Hearthstone";
        Check(extModel.CanDeploySsh, "external-client FullInstall enables deploy once ExternalClientFolder is set");
        extRunner.DeploySsh(_ => true, CancellationToken.None);
        Check(extOps.LastExternalClient == "/Volumes/Win/Hearthstone", "external-client DeploySsh forwards ExternalClientFolder");
        extModel.ExportMode = SteamDeckDeployMode.FullInstall;
        extModel.ExportFolder = "/usb";
        extModel.ExternalClientFolder = "";
        Check(!extModel.CanPlanExport, "external-client FullInstall export requires ExternalClientFolder");
        extModel.ExternalClientFolder = "/Volumes/Win/Hearthstone";
        extRunner.PlanExport();
        Check(extOps.LastExternalClient == "/Volumes/Win/Hearthstone" && extModel.CanExport, "external-client PlanExport forwards ExternalClientFolder");
    }
}
