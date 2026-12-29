using System.Reflection;
using System.Xml.Serialization;

internal static class BackupChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static string Reject(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidOperationException || error is IOException || error is ArgumentException)
        { return error.Message; }
        throw new Exception("Expected restore refusal");
    }
    static string ProfilePath(string root, string name)
    {
        string directory = Path.Combine(root, "backup-" + name);
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "profile.xml");
    }
    static string DirectoryFor(string path) => Path.Combine(Path.GetDirectoryName(path), "backups");
    static LocalProfileData Read(string path) => LocalProfile.ReadFile(path);
    static void Write(string path, LocalProfileData data)
    {
        using var stream = File.Create(path);
        new XmlSerializer(typeof(LocalProfileData)).Serialize(stream, data);
    }
    static void Seed(string path)
    {
        using (var profile = new LocalProfile(path)) profile.CreateDraft("Seed", "HERO_08");
        var saved = Read(path);
        saved.GoldBalance = 1000;
        saved.UnopenedPacks = new List<LocalPackCount> { new LocalPackCount { PackType = FairPackRules.Legacy, Count = 5 } };
        saved.PackSeed = 17;
        Write(path, saved);
    }
    static void Exact(string path, LocalProfileBackups.Entry entry, byte[] expected)
    {
        Check(File.ReadAllBytes(Path.Combine(DirectoryFor(path), entry.Id + ".xml")).SequenceEqual(expected), "Backup bytes changed");
        Check(entry.Sha256 == LocalProfileBackups.Hash(expected) && entry.Bytes == expected.LongLength, "Backup hash/size mismatch");
    }
    static void Committed(string path, string reason)
    {
        var entry = LocalProfileBackups.List(path)[0];
        Check(entry.Reason == reason && entry.ProfileVersion == LocalProfile.SaveVersion, "Missing " + reason + " backup");
        Exact(path, entry, File.ReadAllBytes(path));
    }
    static void Restart(string path)
    {
        byte[] saved = File.ReadAllBytes(path);
        var before = Read(path);
        using (var profile = new LocalProfile(path))
            Check(profile.Gold == before.GoldBalance && profile.History.Count == before.Matches.Count
                && profile.UnopenedPacks == before.UnopenedPacks.Sum(pack => pack.Count) && profile.PackSequence == before.PackSequence,
                "Restart changed saved progress");
        Check(File.ReadAllBytes(path).SequenceEqual(saved), "Restart rewrote current profile");
        foreach (var entry in LocalProfileBackups.List(path))
            Exact(path, entry, File.ReadAllBytes(Path.Combine(DirectoryFor(path), entry.Id + ".xml")));
    }
    static Dictionary<string, byte[]> Files(string directory) => Directory.GetFiles(directory)
        .ToDictionary(Path.GetFileName, File.ReadAllBytes);
    static void Unchanged(string directory, Dictionary<string, byte[]> files)
    {
        foreach (var pair in files)
            Check(File.ReadAllBytes(Path.Combine(directory, pair.Key)).SequenceEqual(pair.Value), "Previous backup modified");
    }
    static void NoStaging(string path) => Check(Directory.GetDirectories(DirectoryFor(path), "restore-staging-*").Length == 0,
        "Restore staging directory leaked");

    internal static void Run(string root)
    {
        DateTime clock = new DateTime(2026, 10, 24, 12, 0, 0, DateTimeKind.Utc);
        LocalProfileBackups.UtcNow = () => clock = clock.AddSeconds(1);
        int passed = 0;
        void Test(string name, Action action)
        {
            action(); passed++;
            Console.WriteLine("PASS backups: " + name);
        }
        try
        {
            Test("current startup, missing save, dedupe, validation and snapshot suppression", () => Startup(root));
            Test("partial commit replacement preserves new bytes and unchanged in-memory data", () => CommitReplaceFault(root));
            Test("partial restore replacement preserves new bytes and original failure", () => RestoreReplaceFault(root));
            Test("settlement, abandon, purchase, both pack paths, no deck/ack backups, restarts", () => Transactions(root));
            Test("background match backup holds the saved bytes, reports failure and drains", () => Background(root));
            foreach (string stage in new[] { "data-written", "data-renamed", "manifest-written" })
                Test("automatic crash at " + stage + " preserves commit/backups and cleans on retry", () => Fault(root, stage));
            Test("clock jumps and same timestamps follow sequence for rotation, dedupe and latest", () => Sequence(root));
            Test("unverifiable manifest sequences stay reserved after repair and rotation", () => UnverifiedSequence(root));
            Test("equal sequences order by descending ordinal ID for latest and rotation", () => SequenceTies(root));
            Test("daily retention uses UTC date and highest sequence despite clock jumps", () => DailySequence(root));
            Test("pre-restores never dedupe and protected oldest target survives rotation", () => Protected(root));
            Test("rotation exact union of newest ten, seven UTC days and three pre-restores", () => Rotation(root));
            Test("restore round-trip preserves B and reopens A", () => RoundTrip(root));
            foreach (string pending in new[] { "match", "pack", "reward" })
                Test("restore refuses pending " + pending, () => Pending(root, pending));
            Test("restore refuses live lease", () => Locked(root));
            Test("tampered, invalid XML/schema, unsupported version and unsafe IDs rejected", () => Invalid(root));
            Test("strict manifest fields, missing pairs and reparse files rejected", () => Manifests(root));
            foreach (string stage in new[] { "data-written", "data-renamed", "manifest-written" })
                Test("mandatory pre-restore failure at " + stage + " leaves live bytes", () => Mandatory(root, stage));
            Test("corrupt or absent live profile restores current bytes", () => CorruptAndMissing(root));
            Test("delete failures log and do not block writes; unverifiable pairs stay untouched", () => CleanupFailures(root));
            Test("transiently unreadable pairs stay untouched and uncounted", () => Unreadable(root));
            Test("restore temp fault consumes request and leaves live save loadable", () => RestoreFault(root, false));
            Test("post-swap hash failure reports replaced profile and pre-restore ID", () => RestoreFault(root, true));
            Test("requests consume before restore and refuse stale hash, mtime or failed consumption", () => StaleRequests(root));
            Test("request explicit/latest success, refusal consumption, IO failure and no throws", () => Requests(root));
            Test("corrupted pre-restore backup fails closed and leaves live profile untouched", () => RestoreCorruptPreRestore(root));
            Test("a save, a restore and the save list outlast another program holding the file for a moment", () => HeldForAMoment(root));
            Test("a file that stays held fails the save, keeps the old one and lets the next save through", () => HeldForGood(root));
            Test("dispose timeout keeps profile registered, finalizes once, backs up and releases lease", () => DisposeTimeoutDrain(root));
            Test("quit drain waits through purchase backup enqueue before releasing", () => BackupEnqueueRace(root));
            Test("synchronous purchase holds lease through concurrent Dispose and rejects post-dispose commits", () => SyncDisposeReservation(root));
            Test("non-purchase commit keeps lock held through backup enqueue on concurrent Dispose", () => NonPurchaseBackupEnqueueRace(root));
            Test("worker started after Dispose self-finalizes, backs up and releases lease without polling", () => DelayedWorkerRegistration(root));
            Test("stale snapshot and concurrent CommitChange cannot overwrite an async purchase", () => StaleSnapshotInterleaving(root));
            Test("startup backup runs off main thread when BackgroundAutomatic is enabled", () => BackgroundStartupBackup(root));
            Test("deferred quit gate retries exit code 46, blocks on drain errors and expires cleanly", DeferredQuitGateTests);
            Console.WriteLine("PASS backups total: " + passed + " checks");
        }
        finally
        {
            LocalProfileBackups.FaultHook = null;
            LocalProfile.CommitFaultHook = null;
            SaveFile.SwapHook = null;
            LocalProfile.BeforePurchaseBackupHook = null;
            LocalProfile.BeforeCommitBackupHook = null;
            LocalProfile.BeforeStartPurchaseWorkerHook = null;
            LocalProfile.BeforeCommitReserveHook = null;
            LocalProfileBackups.Log = null;
            LocalProfileBackups.BackgroundMatchBackups = false;
            LocalProfileBackups.BackgroundAutomatic = false;
            LocalProfile.CommitDrainWaitMilliseconds = 15000;
            LocalProfileBackups.UtcNow = () => DateTime.UtcNow;
        }
    }

    static void Background(string root)
    {
        string path = ProfilePath(root, "background"); Seed(path);
        var profile = new LocalProfile(path);
        // The hook blocks the worker inside the backup write, so what the main thread does meanwhile is deterministic.
        var entered = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        bool disposed = false;
        try
        {
            LocalProfileBackups.BackgroundMatchBackups = true;
            LocalProfileBackups.FaultHook = stage => { if (stage == "data-written") { entered.Set(); release.Wait(10000); } };
            int count = LocalProfileBackups.List(path).Count;
            var match = profile.Begin("mage", "warrior", 1);
            profile.Settle(match.Id, "Won", 12, false);
            Check(entered.Wait(10000), "Settle did not route the match backup to the worker");
            Check(LocalProfileBackups.List(path).Count == count, "Settle waited for the match backup");
            byte[] settled = File.ReadAllBytes(path);
            profile.AcknowledgeRewardPresentation(match.Id);
            byte[] acknowledged = File.ReadAllBytes(path);
            Check(!acknowledged.SequenceEqual(settled), "Acknowledgement did not change the profile");
            LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion);
            release.Set();
            Check(LocalProfileBackups.WaitForBackground(), "Queued backups did not drain");
            var entries = LocalProfileBackups.List(path);
            Check(entries.Count == count + 2 && entries[0].Sha256 == LocalProfileBackups.Hash(acknowledged)
                && entries[1].Sha256 == LocalProfileBackups.Hash(settled), "Backups lost their enqueue-time bytes or their order");
            Exact(path, entries[1], settled);

            // The synchronous caller times out while the worker still holds the write gate.
            entered.Reset(); release.Reset();
            profile.CreateDraft("Third", "HERO_08");
            byte[] third = File.ReadAllBytes(path);
            int beforeStall = LocalProfileBackups.List(path).Count;
            LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion);
            Check(entered.Wait(10000), "Worker did not start");
            profile.CreateDraft("Fourth", "HERO_08");
            byte[] fourth = File.ReadAllBytes(path);
            var synchronous = Task.Run(() => LocalProfileBackups.Automatic(path, "pack", LocalProfile.SaveVersion, waitMilliseconds: 50));
            Check(synchronous.Wait(2000), "Synchronous backup stayed blocked after its wait expired");
            Check(LocalProfileBackups.List(path).Count == beforeStall, "Synchronous backup overtook the stalled match backup");
            profile.CreateDraft("Fifth", "HERO_08");
            byte[] fifth = File.ReadAllBytes(path);
            LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion);
            release.Set();
            Check(LocalProfileBackups.WaitForBackground(), "Backups did not drain after storage recovered");
            entries = LocalProfileBackups.List(path);
            Check(entries[0].Reason == "match" && entries[0].Sha256 == LocalProfileBackups.Hash(fifth)
                && entries[1].Reason == "pack" && entries[1].Sha256 == LocalProfileBackups.Hash(fourth)
                && entries[2].Reason == "match" && entries[2].Sha256 == LocalProfileBackups.Hash(third),
                "A timed-out synchronous snapshot kept its bytes and FIFO position between match backups");

            // Dispose keeps the profile lock until the queued backup is done.
            entered.Reset(); release.Reset();
            profile.CreateDraft("Sixth", "HERO_08");
            LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion);
            Check(entered.Wait(10000), "Worker did not start");
            var closing = Task.Run(profile.Dispose);
            Check(!closing.Wait(300), "Dispose did not wait for the backup");
            release.Set();
            Check(closing.Wait(10000), "Dispose never finished");
            disposed = true;
        }
        finally
        {
            release.Set();
            if (!disposed) profile.Dispose();
            LocalProfileBackups.FaultHook = null;
            LocalProfileBackups.BackgroundMatchBackups = false;
        }

        // A failed background backup is reported and leaves no partial backup; the next success clears the error.
        using (var again = new LocalProfile(path)) again.CreateDraft("Sixth", "HERO_08");
        int before = LocalProfileBackups.List(path).Count;
        var messages = new List<string>();
        LocalProfileBackups.Log = messages.Add;
        try
        {
            LocalProfileBackups.FaultHook = stage => { if (stage == "data-written") throw new IOException("injected"); };
            LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion);
            LocalProfileBackups.WaitForBackground();
            Check(messages.Any(message => message.Contains("Automatic backup failed")) && LocalProfileBackups.LastError != null
                && LocalProfileBackups.List(path).Count == before, "Background backup failure was not reported without a partial backup");
            LocalProfileBackups.FaultHook = null;
            LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion);
            LocalProfileBackups.WaitForBackground();
            Check(LocalProfileBackups.LastError == null && LocalProfileBackups.List(path).Count == before + 1,
                "A later successful background backup left the stale error");

            SaveHold.Engage();
            try
            {
                try { LocalProfileBackups.AutomaticInBackground(path, "match", LocalProfile.SaveVersion); throw new Exception("not held"); }
                catch (InvalidOperationException error) when (error.Message.Contains("on hold")) { }
            }
            finally { SaveHold.Release(); }
        }
        finally
        {
            LocalProfileBackups.FaultHook = null;
            LocalProfileBackups.Log = null;
            LocalProfileBackups.BackgroundMatchBackups = false;
            LocalProfileBackups.BackgroundAutomatic = false;
        }

        // BackgroundAutomatic routes pack backups off the calling thread using pre-serialized commit bytes in FIFO order.
        string autoPath = ProfilePath(root, "background-auto"); Seed(autoPath);
        var autoEntered = new ManualResetEventSlim();
        var autoRelease = new ManualResetEventSlim();
        try
        {
            using (var auto = new LocalProfile(autoPath))
            {
                LocalProfileBackups.BackgroundAutomatic = true;
                LocalProfileBackups.FaultHook = stage => { if (stage == "data-written") { autoEntered.Set(); autoRelease.Wait(10000); } };
                int initialCount = LocalProfileBackups.List(autoPath).Count;
                auto.OpenPack(FairPackRules.Legacy);
                Check(autoEntered.Wait(10000), "OpenPack did not route its backup to the worker under BackgroundAutomatic");
                Check(LocalProfileBackups.List(autoPath).Count == initialCount, "OpenPack waited for its backup");
                byte[] afterPack = File.ReadAllBytes(autoPath);
                autoRelease.Set();
                Check(LocalProfileBackups.WaitForBackground(), "BackgroundAutomatic backup did not drain");
                var latest = LocalProfileBackups.List(autoPath)[0];
                Check(latest.Reason == "pack" && latest.Sha256 == LocalProfileBackups.Hash(afterPack),
                    "BackgroundAutomatic pack backup lost pre-serialized commit bytes");
            }
        }
        finally
        {
            autoRelease.Set();
            LocalProfileBackups.FaultHook = null;
            LocalProfileBackups.BackgroundAutomatic = false;
        }

        // Corrupted newly published pair (at manifest-written) must not count toward retention or evict a valid backup.
        string corruptPath = ProfilePath(root, "corrupt-published"); Seed(corruptPath);
        var ids = new List<string>();
        for (int i = 0; i < 10; i++)
        {
            var d = Read(corruptPath); d.GoldBalance++; Write(corruptPath, d);
            ids.Add(LocalProfileBackups.Create(corruptPath, File.ReadAllBytes(corruptPath), "match", LocalProfile.SaveVersion));
        }
        string oldestValid = ids[0];
        var nextData = Read(corruptPath); nextData.GoldBalance++; Write(corruptPath, nextData);
        try
        {
            LocalProfileBackups.FaultHook = stage => {
                if (stage == "data-renamed")
                {
                    foreach (string xml in Directory.GetFiles(DirectoryFor(corruptPath), "*.xml"))
                        if (!ids.Contains(Path.GetFileNameWithoutExtension(xml))) File.WriteAllText(xml, "corrupt");
                }
            };
            bool threw = false;
            try { LocalProfileBackups.Create(corruptPath, File.ReadAllBytes(corruptPath), "match", LocalProfile.SaveVersion); }
            catch (InvalidOperationException) { threw = true; }
            Check(threw, "Corrupted newly published backup did not fail verification");
        }
        finally { LocalProfileBackups.FaultHook = null; }
        Check(LocalProfileBackups.List(corruptPath).Any(entry => entry.Id == oldestValid),
            "Corrupted newly published backup evicted an existing valid backup");
    }

    static void RestoreCorruptPreRestore(string root)
    {
        string path = ProfilePath(root, "restore-corrupt-pre-restore"); Seed(path);
        byte[] backupA = File.ReadAllBytes(path);
        string idA = LocalProfileBackups.Create(path, backupA, "match", LocalProfile.SaveVersion);
        var changed = Read(path); changed.GoldBalance += 250; Write(path, changed);
        byte[] liveBefore = File.ReadAllBytes(path);
        try
        {
            LocalProfileBackups.FaultHook = stage =>
            {
                if (stage != "data-renamed") return;
                foreach (string xml in Directory.GetFiles(DirectoryFor(path), "*.xml"))
                    if (Path.GetFileNameWithoutExtension(xml) != idA) File.WriteAllText(xml, "corrupt");
            };
            bool threw = false;
            try { LocalProfileBackups.Restore(path, idA); }
            catch (Exception error) when (error is InvalidOperationException || error is IOException) { threw = true; }
            Check(threw, "Restore succeeded despite corrupted pre-restore backup");
        }
        finally { LocalProfileBackups.FaultHook = null; }
        Check(File.ReadAllBytes(path).SequenceEqual(liveBefore), "Corrupted pre-restore backup modified live profile bytes");
    }

    // Holds the file the way an antivirus scan does and lets go before the third try. Only Windows refuses to replace a held
    // file, so elsewhere the hook refuses the first two tries itself.
    static void WhileHeld(string path, Action save)
    {
        using var scan = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        int last = -1;
        SaveFile.SwapHook = attempt =>
        {
            last = attempt;
            if (attempt == 2) scan.Dispose();
            else if (attempt < 2 && !OperatingSystem.IsWindows()) throw new IOException("held");
        };
        try { save(); }
        finally { SaveFile.SwapHook = null; }
        Check(last == 2, "Save did not finish on the first try after the file was free: " + last);
    }

    static void HeldForAMoment(string root)
    {
        string path = ProfilePath(root, "held-moment"); Seed(path);
        string id = LocalProfileBackups.Create(path, File.ReadAllBytes(path), "startup", LocalProfile.SaveVersion);
        using (var profile = new LocalProfile(path))
            WhileHeld(path, () => profile.CreateDraft("Held", "HERO_08"));
        Check(Read(path).CustomDecks.Any(deck => deck.Name == "Held"), "Deck created while the save was held is not on disk");

        WhileHeld(path, () => LocalProfileBackups.Restore(path, id));
        Check(Read(path).CustomDecks.All(deck => deck.Name != "Held"), "Restore while the save was held did not bring the backup back");

        string catalogRoot = Path.Combine(root, "backup-held-catalog"); Directory.CreateDirectory(catalogRoot);
        string legacy = Path.Combine(catalogRoot, "profile.xml");
        var first = ProfileCatalog.Create(legacy, "First", new ProfileOptions());
        var second = ProfileCatalog.Create(legacy, "Second", new ProfileOptions());
        string other = ProfileCatalog.SelectedId(legacy) == first.Id ? second.Id : first.Id;
        WhileHeld(Path.Combine(catalogRoot, "profiles.xml"), () => ProfileCatalog.CommitSelection(legacy, other));
        Check(ProfileCatalog.SelectedId(legacy) == other, "Selection made while the save list was held was lost");
    }

    static void HeldForGood(string root)
    {
        string path = ProfilePath(root, "held-good"); Seed(path);
        using var profile = new LocalProfile(path);
        byte[] before = File.ReadAllBytes(path);
        SaveFile.SwapHook = _ => throw new IOException("still held");
        try { Check(Reject(() => profile.CreateDraft("Refused", "HERO_08")) == "still held", "Held save lost its own error"); }
        finally { SaveFile.SwapHook = null; }
        Check(File.ReadAllBytes(path).SequenceEqual(before) && !File.Exists(path + ".tmp"), "Refused save changed the profile or left its temporary file");
        profile.CreateDraft("Next", "HERO_08");
        Check(Read(path).CustomDecks.Any(deck => deck.Name == "Next"), "Save after a refused one did not reach the disk");
    }

    static void DisposeTimeoutDrain(string root)
    {
        string path = ProfilePath(root, "dispose-timeout-drain"); Seed(path);
        var entered = new System.Threading.ManualResetEventSlim(false);
        var release = new System.Threading.ManualResetEventSlim(false);
        int previousDrain = LocalProfile.CommitDrainWaitMilliseconds;
        bool previousBg = LocalProfileBackups.BackgroundAutomatic;
        LocalProfile.CommitDrainWaitMilliseconds = 50;
        LocalProfileBackups.BackgroundAutomatic = true;
        try
        {
            var profile = new LocalProfile(path);
            int goldBefore = profile.Gold;
            var prepared = profile.PreparePurchase("pack-standard", 1, 100, "dispose-timeout-buy");
            LocalProfile.CommitFaultHook = phase =>
            {
                if (phase != "replace") return;
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            };
            var commitTask = profile.BeginPreparedPurchaseCommit(prepared);
            Check(entered.Wait(TimeSpan.FromSeconds(5)), "Async commit worker never reached replace hook");
            profile.Dispose();
            Check(LocalProfile.HasAnyPendingCommit, "Dispose timeout unregistered profile while commit was active");
            bool locked = false;
            try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
            catch (IOException) { locked = true; }
            Check(locked, "Dispose timeout released lock lease while commit was active");
            release.Set();
            Check(commitTask.Wait(TimeSpan.FromSeconds(10)), "Blocked async commit worker did not finish");
            Check(LocalProfile.WaitForAllPendingCommits(10000), "Pending commit did not drain after unblocking");
            Check(LocalProfileBackups.WaitForBackground(), "Purchase backup did not drain after Dispose continuation");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (LocalProfile.HasAnyPendingCommit && DateTime.UtcNow < deadline) System.Threading.Thread.Sleep(10);
            Check(!LocalProfile.HasAnyPendingCommit, "Profile remained registered after commit and backup completed");
            deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) break; }
                catch (IOException) { System.Threading.Thread.Sleep(10); }
            }
            Check(LocalProfileBackups.List(path).Any(entry => entry.Reason == "purchase"),
                "Dispose timeout continuation did not enqueue purchase backup");
            using (var reopened = new LocalProfile(path))
                Check(reopened.Gold == goldBefore - 100 && reopened.Purchases.Count == 1,
                    "Dispose timeout continuation did not finalize purchase once");
        }
        finally
        {
            release.Set();
            LocalProfile.CommitFaultHook = null;
            LocalProfile.CommitDrainWaitMilliseconds = previousDrain;
            LocalProfileBackups.BackgroundAutomatic = previousBg;
        }
    }

    static void BackupEnqueueRace(string root)
    {
        string path = ProfilePath(root, "backup-enqueue-race"); Seed(path);
        var entered = new System.Threading.ManualResetEventSlim(false);
        var release = new System.Threading.ManualResetEventSlim(false);
        var backupEntered = new System.Threading.ManualResetEventSlim(false);
        var backupRelease = new System.Threading.ManualResetEventSlim(false);
        bool previousBg = LocalProfileBackups.BackgroundAutomatic;
        int previousDrain = LocalProfile.CommitDrainWaitMilliseconds;
        LocalProfileBackups.BackgroundAutomatic = true;
        LocalProfile.CommitDrainWaitMilliseconds = 50;
        try
        {
            var profile = new LocalProfile(path);
            var prepared = profile.PreparePurchase("pack-standard", 1, 100, "enqueue-race-buy");
            var commitTask = profile.BeginPreparedPurchaseCommit(prepared);
            Check(commitTask.Wait(10000), "Commit worker did not complete before enqueue race test");
            LocalProfile.BeforePurchaseBackupHook = () =>
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            };
            LocalProfileBackups.FaultHook = stage =>
            {
                if (stage != "data-written") return;
                backupEntered.Set();
                backupRelease.Wait(TimeSpan.FromSeconds(10));
            };
            var finalizer = System.Threading.Tasks.Task.Run(() => profile.CompletePreparedPurchase(prepared, commitTask.Result));
            Check(entered.Wait(TimeSpan.FromSeconds(5)), "Finalizer never reached BeforePurchaseBackupHook");
            // Concurrent timed-out Dispose must lose the prepared.Finalized race without unregistering or releasing the lease.
            profile.Dispose();
            System.Threading.Thread.Sleep(50);
            Check(LocalProfile.HasAnyPendingCommit, "HasAnyPendingCommit dropped before purchase backup enqueue");
            Check(!LocalProfile.WaitForAllPendingCommits(50), "Quit drain allowed exit before purchase backup was enqueued");
            bool locked = false;
            try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
            catch (IOException) { locked = true; }
            Check(locked, "Dispose timeout continuation released lock lease before winning finalizer enqueued backup");
            release.Set();
            Check(finalizer.Wait(10000), "Finalizer did not finish after releasing backup hook");
            Check(LocalProfile.WaitForAllPendingCommits(10000), "Quit drain did not complete after backup enqueue");
            Check(backupEntered.Wait(TimeSpan.FromSeconds(5)), "Background backup worker never reached data-written");
            bool lockedDuringBackup = false;
            try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
            catch (IOException) { lockedDuringBackup = true; }
            Check(lockedDuringBackup, "Lock lease released while background backup write was still active");
            backupRelease.Set();
            Check(LocalProfileBackups.WaitForBackground(), "Enqueued purchase backup did not drain");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (LocalProfile.HasAnyPendingCommit && DateTime.UtcNow < deadline) System.Threading.Thread.Sleep(10);
            Check(!LocalProfile.HasAnyPendingCommit, "Profile remained registered after backup enqueue race completed");
            deadline = DateTime.UtcNow.AddSeconds(5);
            bool unlocked = false;
            while (DateTime.UtcNow < deadline)
            {
                try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { unlocked = true; break; } }
                catch (IOException) { System.Threading.Thread.Sleep(10); }
            }
            Check(unlocked, "Profile lock lease was not released after backup enqueue race completed");
            Check(LocalProfileBackups.List(path).Any(entry => entry.Reason == "purchase"), "Purchase backup missing after enqueue race test");
        }
        finally
        {
            release.Set();
            backupRelease.Set();
            LocalProfileBackups.FaultHook = null;
            LocalProfile.BeforePurchaseBackupHook = null;
            LocalProfile.CommitDrainWaitMilliseconds = previousDrain;
            LocalProfileBackups.BackgroundAutomatic = previousBg;
        }
    }

    static void SyncDisposeReservation(string root)
    {
        string path = ProfilePath(root, "sync-dispose-reservation"); Seed(path);
        var entered = new System.Threading.ManualResetEventSlim(false);
        var release = new System.Threading.ManualResetEventSlim(false);
        int previousDrain = LocalProfile.CommitDrainWaitMilliseconds;
        LocalProfile.CommitDrainWaitMilliseconds = 50;
        try
        {
            var profile = new LocalProfile(path);
            LocalProfile.CommitFaultHook = phase =>
            {
                if (phase != "replace") return;
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            };
            var syncPurchase = System.Threading.Tasks.Task.Run(() => profile.Purchase("pack-standard", 1, 100, "sync-dispose-buy"));
            Check(entered.Wait(TimeSpan.FromSeconds(5)), "Synchronous purchase never reached replace hook");
            profile.Dispose();
            System.Threading.Thread.Sleep(50);
            Check(LocalProfile.HasAnyPendingCommit, "Dispose dropped reservation while synchronous purchase was active");
            bool locked = false;
            try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
            catch (IOException) { locked = true; }
            Check(locked, "Dispose released lock lease while synchronous purchase was writing");
            bool rejectedPrepare = false, rejectedCommit = false;
            try { profile.PreparePurchase("pack-standard", 1, 100, "after-dispose-buy"); }
            catch (ObjectDisposedException) { rejectedPrepare = true; }
            try { profile.CommitChange(next => true); }
            catch (ObjectDisposedException) { rejectedCommit = true; }
            Check(rejectedPrepare && rejectedCommit, "New commit reservations were allowed after Dispose started");
            release.Set();
            Check(syncPurchase.Wait(10000), "Blocked synchronous purchase did not finish");
            Check(LocalProfile.WaitForAllPendingCommits(10000), "Sync purchase reservation did not drain");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (LocalProfile.HasAnyPendingCommit && DateTime.UtcNow < deadline) System.Threading.Thread.Sleep(10);
            Check(!LocalProfile.HasAnyPendingCommit, "Profile remained registered after sync purchase completed");
            deadline = DateTime.UtcNow.AddSeconds(5);
            bool unlocked = false;
            while (DateTime.UtcNow < deadline)
            {
                try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { unlocked = true; break; } }
                catch (IOException) { System.Threading.Thread.Sleep(10); }
            }
            Check(unlocked, "Lock lease was not released after sync purchase completed");
        }
        finally
        {
            release.Set();
            LocalProfile.CommitFaultHook = null;
            LocalProfile.CommitDrainWaitMilliseconds = previousDrain;
        }
    }

    static void NonPurchaseBackupEnqueueRace(string root)
    {
        string path = ProfilePath(root, "non-purchase-enqueue-race"); Seed(path);
        var entered = new System.Threading.ManualResetEventSlim(false);
        var release = new System.Threading.ManualResetEventSlim(false);
        bool previousBg = LocalProfileBackups.BackgroundAutomatic;
        int previousDrain = LocalProfile.CommitDrainWaitMilliseconds;
        LocalProfileBackups.BackgroundAutomatic = true;
        LocalProfile.CommitDrainWaitMilliseconds = 50;
        try
        {
            var profile = new LocalProfile(path);
            var pending = profile.Begin("mage", "warrior", 1);
            LocalProfile.BeforeCommitBackupHook = reason =>
            {
                if (reason != "match") return;
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            };
            var settleTask = System.Threading.Tasks.Task.Run(() => profile.Settle(pending.Id, "Won", 12, false));
            Check(entered.Wait(TimeSpan.FromSeconds(5)), "Match settle never reached BeforeCommitBackupHook");
            profile.Dispose();
            System.Threading.Thread.Sleep(50);
            Check(LocalProfile.HasAnyPendingCommit, "HasAnyPendingCommit dropped before match backup enqueue");
            Check(!LocalProfile.WaitForAllPendingCommits(50), "Quit drain allowed exit before match backup was enqueued");
            bool locked = false;
            try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
            catch (IOException) { locked = true; }
            Check(locked, "Lock lease released before match backup was enqueued");
            release.Set();
            Check(settleTask.Wait(10000), "Match settle did not finish after releasing hook");
            Check(LocalProfile.WaitForAllPendingCommits(10000), "Quit drain did not complete after match backup enqueue");
            Check(LocalProfileBackups.WaitForBackground(), "Enqueued match backup did not drain");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            bool unlocked = false;
            while (DateTime.UtcNow < deadline)
            {
                try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { unlocked = true; break; } }
                catch (IOException) { System.Threading.Thread.Sleep(10); }
            }
            Check(unlocked, "Lock lease not released after match backup completed");
            Check(LocalProfileBackups.List(path).Any(entry => entry.Reason == "match"), "Match backup missing after enqueue race test");
        }
        finally
        {
            release.Set();
            LocalProfile.BeforeCommitBackupHook = null;
            LocalProfile.CommitDrainWaitMilliseconds = previousDrain;
            LocalProfileBackups.BackgroundAutomatic = previousBg;
        }
    }

    static void DelayedWorkerRegistration(string root)
    {
        string path = ProfilePath(root, "delayed-worker-registration"); Seed(path);
        bool previousBg = LocalProfileBackups.BackgroundAutomatic;
        int previousDrain = LocalProfile.CommitDrainWaitMilliseconds;
        LocalProfileBackups.BackgroundAutomatic = true;
        LocalProfile.CommitDrainWaitMilliseconds = 50;
        try
        {
            var profile = new LocalProfile(path);
            int goldBefore = profile.Gold;
            var prepared = profile.PreparePurchase("pack-standard", 1, 100, "delayed-worker-buy");
            profile.Dispose();
            Check(LocalProfile.HasAnyPendingCommit, "Dispose dropped prepared reservation before worker started");
            // Intentionally do NOT call WaitForPendingCommit or Poll after starting the worker.
            profile.BeginPreparedPurchaseCommit(prepared);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            bool unlocked = false;
            while (DateTime.UtcNow < deadline)
            {
                if (!LocalProfile.IsRegisteredOpen(profile))
                {
                    try { using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { unlocked = true; break; } }
                    catch (IOException) { }
                }
                System.Threading.Thread.Sleep(10);
            }
            Check(!LocalProfile.IsRegisteredOpen(profile), "Delayed post-dispose worker stayed registered in OpenProfiles");
            Check(unlocked, "Delayed post-dispose worker did not self-finalize and release lock lease");
            Check(LocalProfileBackups.List(path).Any(entry => entry.Reason == "purchase"),
                "Delayed post-dispose worker did not enqueue and write purchase backup");
            using (var reopened = new LocalProfile(path))
                Check(reopened.Gold == goldBefore - 100 && reopened.Purchases.Count == 1,
                    "Delayed post-dispose worker did not persist purchase once");
        }
        finally
        {
            LocalProfile.CommitDrainWaitMilliseconds = previousDrain;
            LocalProfileBackups.BackgroundAutomatic = previousBg;
        }
    }

    static void StaleSnapshotInterleaving(string root)
    {
        string path = ProfilePath(root, "stale-snapshot-interleaving"); Seed(path);
        var entered = new System.Threading.ManualResetEventSlim(false);
        var release = new System.Threading.ManualResetEventSlim(false);
        try
        {
            int goldBefore, packsBefore, purchasesBefore;
            using (var profile = new LocalProfile(path))
            {
                goldBefore = profile.Gold; packsBefore = profile.UnopenedPacks; purchasesBefore = profile.Purchases.Count;
                // (a) Snapshot taken before purchase commits is rejected once the purchase advances data.
                LocalProfile.BeforeCommitReserveHook = () =>
                {
                    entered.Set();
                    release.Wait(TimeSpan.FromSeconds(10));
                };
                string nextDifficulty = NpcDifficultyIds.All.First(id => id != profile.NpcDifficulty && NpcDifficultyIds.IsSelectable(id));
                var staleWriter = System.Threading.Tasks.Task.Run(() =>
                {
                    try { profile.SetNpcDifficulty(nextDifficulty); return false; }
                    catch (InvalidOperationException) { return true; }
                });
                Check(entered.Wait(TimeSpan.FromSeconds(5)), "Stale writer never paused before ReserveCommit");
                var receipt = profile.Purchase("pack-standard", 1, 100, "interleave-buy");
                release.Set();
                Check(staleWriter.Wait(10000) && staleWriter.Result, "Stale snapshot commit was not rejected after purchase committed");
                Check(profile.Gold == goldBefore - 100 && profile.UnopenedPacks == packsBefore + 1 && profile.Purchases.Any(p => p.Sequence == receipt.Sequence),
                    "Stale snapshot overwrote purchase receipt, gold, or pack inventory");
                Check(!profile.HasSourceLedgerReference, "Synchronous commit retained SourceLedger reference chain");

                // (b) CommitChange called while async purchase is in flight is rejected before invoking change callback.
                var prepared = profile.PreparePurchase("pack-standard", 1, 100, "interleave-buy-2");
                var commitTask = profile.BeginPreparedPurchaseCommit(prepared);
                bool callbackRan = false, rejected = false;
                try { profile.CommitChange(next => { callbackRan = true; return true; }); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected && !callbackRan, "CommitChange ran callback while async purchase reservation was active");
                Check(commitTask.Wait(10000), "Async purchase worker did not complete");
                profile.CompletePreparedPurchase(prepared, commitTask.Result);
                Check(!profile.HasSourceLedgerReference, "Asynchronous commit retained SourceLedger reference chain");
            }
            using (var reopened = new LocalProfile(path))
                Check(reopened.Gold == goldBefore - 200 && reopened.UnopenedPacks == packsBefore + 2 && reopened.Purchases.Count == purchasesBefore + 2,
                    "Reopened profile lost interleaved purchase state");
        }
        finally
        {
            release.Set();
            LocalProfile.BeforeCommitReserveHook = null;
        }
    }

    static void BackgroundStartupBackup(string root)
    {
        string path = ProfilePath(root, "bg-startup-backup"); Seed(path);
        var saved = Read(path);
        saved.CoreScheduleVersion = 0;
        Write(path, saved);
        byte[] preGrantBytes = File.ReadAllBytes(path);
        var entered = new System.Threading.ManualResetEventSlim(false);
        var release = new System.Threading.ManualResetEventSlim(false);
        bool previousBg = LocalProfileBackups.BackgroundAutomatic;
        LocalProfileBackups.BackgroundAutomatic = true;
        LocalProfileBackups.FaultHook = stage =>
        {
            if (stage != "data-written") return;
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var profile = new LocalProfile(path);
            sw.Stop();
            Check(entered.Wait(TimeSpan.FromSeconds(5)), "Startup backup did not run on background worker");
            Check(sw.ElapsedMilliseconds < 2000 && !release.IsSet,
                "Startup constructor blocked waiting for background backup (" + sw.ElapsedMilliseconds + " ms)");
            release.Set();
            profile.Dispose();
            Check(LocalProfileBackups.WaitForBackground(), "Startup background backup did not drain");
            var entry = LocalProfileBackups.List(path).Single(e => e.Reason == "startup");
            Exact(path, entry, preGrantBytes);
        }
        finally
        {
            release.Set();
            LocalProfileBackups.FaultHook = null;
            LocalProfileBackups.BackgroundAutomatic = previousBg;
        }
    }

    static void DeferredQuitGateTests()
    {
        var gate = new DeferredQuitGate();
        var quits = new List<int>();
        string failure = null;
        gate.Request(46, 10.0, 5.0, reason => failure = reason, quits.Add);
        Check(quits.Count == 1 && quits[0] == 46, "Request did not dispatch initial quit(46)");
        bool allowed = gate.EvaluateWantsToQuit(10.1, 5.0, () => true, () => { }, () => false, _ => { });
        Check(!allowed, "Busy backup allowed exit");
        gate.Tick(10.2, () => true, quits.Add);
        Check(quits.Count == 1, "Tick retried quit while still busy");
        gate.Tick(10.3, () => false, quits.Add);
        Check(quits.Count == 2 && quits[1] == 46, "Tick did not retry quit with original exit code 46");
        allowed = gate.EvaluateWantsToQuit(10.4, 5.0, () => true, () => { }, () => true, _ => { });
        Check(allowed && failure == null, "Idle drain did not allow exit");

        // Drain exception must block exit and back off 1 second before retrying.
        gate.Request(46, 20.0, 5.0, reason => failure = reason, quits.Add);
        quits.Clear();
        allowed = gate.EvaluateWantsToQuit(20.0, 5.0, () => throw new IOException("commit boom"), () => { }, () => true, _ => { });
        Check(!allowed, "Commit drain exception allowed exit");
        gate.Tick(20.5, () => false, quits.Add);
        Check(quits.Count == 0, "Tick ignored backoff after commit drain exception");
        gate.Tick(21.1, () => false, quits.Add);
        Check(quits.Count == 1 && quits[0] == 46, "Tick did not retry after commit drain exception backoff");
        allowed = gate.EvaluateWantsToQuit(21.2, 5.0, () => true, () => { }, () => throw new IOException("backup boom"), _ => { });
        Check(!allowed, "Backup drain exception allowed exit");

        // Deadline expiry while busy calls failure callback once and stops retrying.
        gate = new DeferredQuitGate();
        int failures = 0;
        gate.Request(46, 30.0, 2.0, reason => { failures++; failure = reason; }, quits.Add);
        quits.Clear();
        gate.EvaluateWantsToQuit(30.0, 2.0, () => false, () => { }, () => true, _ => { });
        gate.Tick(32.0, () => true, quits.Add);
        gate.Tick(33.0, () => false, quits.Add);
        Check(failures == 1 && failure != null && quits.Count == 0, "Expired deferred quit did not invoke failure callback once and stop");

        // Runtime exit codes 44 and 45 must survive deferred shutdown retries unchanged.
        foreach (int code in new[] { 44, 45 })
        {
            quits.Clear();
            gate.Request(code, 40.0, 5.0, null, quits.Add);
            Check(!gate.EvaluateWantsToQuit(40.1, 5.0, () => false, () => { }, () => true, _ => { }), "Busy commit allowed exit " + code);
            gate.Tick(40.2, () => false, quits.Add);
            Check(quits.Count == 2 && quits[0] == code && quits[1] == code, "Deferred retry lost exit code " + code);
            Check(gate.EvaluateWantsToQuit(40.3, 5.0, () => true, () => { }, () => true, _ => { }), "Idle drain did not allow exit " + code);
        }

        // Repeated Request calls for the same active exit code must not reset the deadline or re-dispatch quit.
        quits.Clear();
        failures = 0;
        gate.Request(44, 50.0, 2.0, _ => failures++, quits.Add);
        Check(!gate.EvaluateWantsToQuit(50.0, 2.0, () => true, () => { }, () => false, _ => { }), "Blocked backup allowed exit 44");
        gate.Request(44, 51.0, 2.0, _ => failures++, quits.Add);
        Check(quits.Count == 1, "Repeated Request(44) re-dispatched quit while already active");
        gate.Tick(52.0, () => true, quits.Add);
        Check(failures == 1, "Repeated Request(44) reset the original deferred-quit deadline");

        // Fatal exit without failure callback (44/45) stays active past deadline and retries once idle.
        gate = new DeferredQuitGate();
        quits.Clear();
        gate.Request(44, 60.0, 2.0, null, quits.Add);
        Check(!gate.EvaluateWantsToQuit(60.0, 2.0, () => true, () => { }, () => false, _ => { }), "Busy backup allowed fatal exit 44");
        gate.Tick(65.0, () => true, quits.Add);
        Check(quits.Count == 1, "Fatal exit 44 retried while backup was still busy");
        gate.Tick(66.1, () => false, quits.Add);
        Check(quits.Count == 2 && quits[1] == 44, "Fatal exit 44 was abandoned after deadline instead of retrying when idle");
    }

    static void CommitReplaceFault(string root)
    {
        string path = ProfilePath(root, "commit-replace-fault"); Seed(path);
        using (var profile = new LocalProfile(path))
        {
            int drafts = profile.CustomDecks.Count;
            byte[] next = null;
            var fault = new IOException("partial commit replace");
            LocalProfile.CommitFaultHook = at =>
            {
                if (at != "replace") return;
                next = File.ReadAllBytes(path + ".tmp");
                File.Delete(path);
                throw fault;
            };
            try
            {
                try { profile.CreateDraft("Recovered", "HERO_08"); throw new Exception("Commit did not throw"); }
                catch (IOException error) { Check(ReferenceEquals(error, fault), "Commit lost original failure"); }
            }
            finally { LocalProfile.CommitFaultHook = null; }
            Check(next != null && File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(next), "Partial commit lost new bytes");
            Check(profile.CustomDecks.Count == drafts && Read(path).CustomDecks.Any(deck => deck.Name == "Recovered"),
                "Failed commit changed in-memory data or did not preserve next profile");
            Check(profile.HasCommitDiverged, "Synchronous partial commit recovery did not mark profile diverged");
            bool blocked = false;
            try { profile.CreateDraft("Stale", "HERO_08"); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked && File.ReadAllBytes(path).SequenceEqual(next),
                "Diverged profile allowed a subsequent commit to overwrite recovered bytes");
        }
        Restart(path);
        Check(!File.Exists(path + ".tmp"), "Commit temp leaked after recovery");
    }

    static void RestoreReplaceFault(string root)
    {
        string path = ProfilePath(root, "restore-replace-fault"); Seed(path);
        byte[] next = File.ReadAllBytes(path);
        string id = LocalProfileBackups.Create(path, next, "startup", 9);
        using (var profile = new LocalProfile(path)) profile.CreateDraft("Later", "HERO_08");
        var fault = new IOException("partial restore replace");
        LocalProfileBackups.FaultHook = at =>
        {
            if (at != "replace") return;
            File.Delete(path);
            throw fault;
        };
        try
        {
            try { LocalProfileBackups.Restore(path, id); throw new Exception("Restore did not throw"); }
            catch (InvalidOperationException error)
            { Check(error.Message.StartsWith("ERROR:") && ReferenceEquals(error.InnerException, fault), "Restore lost original failure"); }
        }
        finally { LocalProfileBackups.FaultHook = null; }
        Check(File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(next), "Partial restore lost new bytes");
        Restart(path);
        Check(!File.Exists(path + ".restore.tmp"), "Restore temp leaked after recovery");
    }

    static void UnverifiedSequence(string root)
    {
        string path = ProfilePath(root, "unverified-sequence"); Seed(path);
        string id = LocalProfileBackups.Create(path, File.ReadAllBytes(path), "startup", 9);
        string file = Path.Combine(DirectoryFor(path), id + ".xml"), manifest = Path.ChangeExtension(file, ".manifest");
        byte[] original = File.ReadAllBytes(file);
        long reserved = LocalProfileBackups.List(path)[0].Seq + 100;
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("seq=" + LocalProfileBackups.List(path)[0].Seq + "\n", "seq=" + reserved + "\n"));
        File.WriteAllText(file, "tampered");
        var changed = Read(path); changed.GoldBalance++; Write(path, changed);
        byte[] latest = File.ReadAllBytes(path);
        string next = LocalProfileBackups.Create(path, latest, "match", 9);
        Check(LocalProfileBackups.List(path).First().Seq == reserved + 1, "Unverifiable highest sequence reused");
        File.WriteAllBytes(file, original);
        Check(LocalProfileBackups.List(path).Take(2).Select(entry => entry.Id).SequenceEqual(new[] { next, id }), "Repair changed latest ordering");
        File.WriteAllBytes(path, original);
        LocalProfileBackups.Restore(path, "latest");
        Check(File.ReadAllBytes(path).SequenceEqual(latest), "Latest selected repaired older pair");
        for (int i = 0; i < 8; i++) LocalProfileBackups.Create(path, new[] { (byte)i }, "match", 9);
        Check(LocalProfileBackups.List(path).Any(entry => entry.Id == next) && !LocalProfileBackups.List(path).Any(entry => entry.Id == id),
            "Rotation retained repaired older pair ahead of newer backup");
    }

    static void SequenceTies(string root)
    {
        string path = ProfilePath(root, "sequence-ties"); Seed(path);
        byte[] before = File.ReadAllBytes(path);
        var ids = new List<string>();
        for (int i = 0; i < 12; i++)
        {
            var data = Read(path); data.GoldBalance++; Write(path, data);
            string id = LocalProfileBackups.Create(path, File.ReadAllBytes(path), "match", 9);
            var entry = LocalProfileBackups.List(path).Single(e => e.Id == id);
            string manifest = Path.Combine(DirectoryFor(path), id + ".manifest");
            File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("seq=" + entry.Seq + "\n", "seq=100\n"));
            ids.Add(id);
        }
        string[] expected = ids.OrderByDescending(id => id, StringComparer.Ordinal).Take(10).ToArray();
        Check(LocalProfileBackups.List(path).Select(entry => entry.Id).SequenceEqual(expected), "Sequence ties used filesystem order");
        byte[] latest = File.ReadAllBytes(Path.Combine(DirectoryFor(path), expected[0] + ".xml"));
        File.WriteAllBytes(path, before);
        LocalProfileBackups.Restore(path, "latest");
        Check(File.ReadAllBytes(path).SequenceEqual(latest), "Latest ignored descending ordinal ID tie-break");
    }

    static void Startup(string root)
    {
        string path = ProfilePath(root, "startup-current");
        using (var profile = new LocalProfile(path)) { }
        Check(!Directory.Exists(DirectoryFor(path)), "Missing profile created a backup");
        Seed(path);
        var saved = Read(path);
        saved.CoreScheduleVersion = 0;
        Write(path, saved);
        byte[] original = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path)) { }
        var entry = LocalProfileBackups.List(path).Single();
        Check(entry.ProfileVersion == LocalProfile.SaveVersion && entry.Reason == "startup", "Current startup metadata");
        Exact(path, entry, original);
        Check(Read(path).CoreScheduleVersion != 0, "Grant fixture did not trigger a write");
        using (var profile = new LocalProfile(path)) { }
        int count = LocalProfileBackups.List(path).Count;
        Restart(path); Restart(path);
        Check(LocalProfileBackups.List(path).Count == count, "Unchanged startup did not dedupe");
        string validation = ProfilePath(root, "validate");
        File.Copy(path, validation);
        LocalProfile.ValidateFile(validation);
        Check(Read(validation).Version == LocalProfile.SaveVersion && !Directory.Exists(DirectoryFor(validation)), "Validation changed current bytes or took backups");
        string snapshot = ProfilePath(root, "snapshot");
        File.Copy(path, snapshot);
        var ctor = typeof(LocalProfile).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null,
            new[] { typeof(string), typeof(bool) }, null);
        using (var profile = (LocalProfile)ctor.Invoke(new object[] { snapshot, true })) { }
        Check(!Directory.Exists(DirectoryFor(snapshot)), "Snapshot took a backup");
    }

    static void Transactions(string root)
    {
        string path = ProfilePath(root, "transactions"); Seed(path);
        using (var profile = new LocalProfile(path))
        {
            int count = LocalProfileBackups.List(path).Count;
            var match = profile.Begin("mage", "warrior", 1);
            Check(LocalProfileBackups.List(path).Count == count, "Begin backed up");
            profile.Settle(match.Id, "Won", 12, false);
            Committed(path, "match");
            count = LocalProfileBackups.List(path).Count;
            profile.Settle(match.Id, "Won", 12, false);
            profile.AcknowledgeRewardPresentation(match.Id);
            profile.AcknowledgeRewardPresentation(match.Id);
            var draft = profile.CreateDraft("No backup", "HERO_08");
            profile.SaveDraft(draft.Id, "Edited", "HERO_08", Array.Empty<string>(), 1);
            Check(LocalProfileBackups.List(path).Count == count, "Replay/deck/ack backed up");
        }
        Restart(path);
        using (var profile = new LocalProfile(path)) { profile.Begin("mage", "warrior", 2); }
        using (var profile = new LocalProfile(path))
        {
            profile.RecoverInterrupted(); Committed(path, "abandon");
            int count = LocalProfileBackups.List(path).Count;
            profile.RecoverInterrupted();
            Check(LocalProfileBackups.List(path).Count == count, "No-op recovery backed up");
        }
        Restart(path);
        using (var profile = new LocalProfile(path)) { profile.BuyPack(); Committed(path, "purchase"); }
        Restart(path);
        using (var profile = new LocalProfile(path)) { profile.OpenPack(); Committed(path, "pack"); }
        Restart(path);
        using (var profile = new LocalProfile(path))
        {
            profile.BeginNativePack(); Committed(path, "pack");
            int count = LocalProfileBackups.List(path).Count;
            profile.BeginNativePack();
            Check(LocalProfileBackups.List(path).Count == count, "Native pack retry backed up");
        }
        Restart(path);
        using (var profile = new LocalProfile(path))
        {
            int count = LocalProfileBackups.List(path).Count;
            profile.CompleteNativePackReveal(profile.PackSequence, profile.LastPack.Cards.Select(card => card.Key));
            Check(LocalProfileBackups.List(path).Count == count, "Native reveal acknowledgement backed up");
        }
        Restart(path);
    }

    static void Fault(string root, string stage)
    {
        string path = ProfilePath(root, "fault-" + stage); Seed(path);
        var logs = new List<string>();
        LocalProfileBackups.Log = logs.Add;
        Dictionary<string, byte[]> before;
        int count;
        byte[] committed;
        using (var profile = new LocalProfile(path))
        {
            count = LocalProfileBackups.List(path).Count;
            before = Files(DirectoryFor(path));
            var match = profile.Begin("mage", "warrior", 1);
            LocalProfileBackups.FaultHook = at => { if (at == stage) throw new IOException("simulated " + stage); };
            try { profile.Settle(match.Id, "Won", 12, false); }
            finally { LocalProfileBackups.FaultHook = null; }
            committed = File.ReadAllBytes(path);
            Check(profile.History.Count == 1 && Read(path).Matches.Count == 1 && Read(path).Pending == null,
                "Backup failure interrupted settlement");
            Check(LocalProfileBackups.LastError?.Message == "simulated " + stage, "Backup failure diagnostic missing");
            Check(LocalProfileBackups.List(path).Count == count, "Crash published a valid half-backup");
        }
        Check(logs.Any(message => message.Contains("simulated " + stage)), "Automatic failure not logged");
        LocalProfileBackups.Log = null;
        Unchanged(DirectoryFor(path), before);
        string orphan = Path.Combine(DirectoryFor(path), "20990101T000000000Z-startup-0123abcd.xml");
        File.WriteAllText(orphan, "orphan");
        File.WriteAllText(orphan + ".tmp", "<truncated");
        // Reopening is the retry: startup must load the durable save before backing it up.
        using (var reopened = new LocalProfile(path))
            Check(reopened.History.Count == 1, "Crash left an unloadable live save");
        Check(LocalProfileBackups.LastError == null && File.ReadAllBytes(path).SequenceEqual(committed), "Retry changed live bytes");
        Unchanged(DirectoryFor(path), before);
        Committed(path, "startup");
        Check(Directory.GetFiles(DirectoryFor(path), "*.tmp").Length == 0, "Stale temporary leaked");
        Check(Directory.GetFiles(DirectoryFor(path), "*.xml").Length == LocalProfileBackups.List(path).Count, "Orphan data leaked");
        Restart(path);
    }

    static void Sequence(string root)
    {
        string path = ProfilePath(root, "sequence"); Seed(path);
        var clock = LocalProfileBackups.UtcNow;
        var ids = new List<string>();
        var date = new DateTime(2026, 10, 24, 0, 0, 0, DateTimeKind.Utc);
        try
        {
            for (int i = 0; i < 24; i++)
            {
                // Backwards, forwards, then identical timestamps, all on one UTC day.
                DateTime now = date.AddHours(i < 12 ? (i % 2 == 0 ? 20 - i : i) : 12);
                LocalProfileBackups.UtcNow = () => now;
                var data = Read(path); data.GoldBalance = 1000 + i; Write(path, data);
                ids.Add(LocalProfileBackups.Create(path, File.ReadAllBytes(path), "match", 9));
            }
            Check(LocalProfileBackups.List(path).Select(e => e.Seq).SequenceEqual(Enumerable.Range(15, 10).Reverse().Select(i => (long)i))
                && LocalProfileBackups.List(path).Select(e => e.Id).SequenceEqual(ids.Skip(14).Reverse()),
                "Clock jumps or equal timestamps changed newest-ten order");
            Check(LocalProfileBackups.Create(path, File.ReadAllBytes(path), "startup", 9) == ids[23], "Dedupe ignored sequence");
            string request = Path.Combine(Path.GetDirectoryName(path), "restore-request.txt");
            File.WriteAllText(request, "latest");
            LocalProfileBackups.ProcessRestoreRequest(path);
            Check(Read(path).GoldBalance == 1022, "Latest ignored sequence");
        }
        finally { LocalProfileBackups.UtcNow = clock; }
    }

    static void DailySequence(string root)
    {
        string path = ProfilePath(root, "daily-sequence");
        var clock = LocalProfileBackups.UtcNow;
        var days = new List<string>();
        var date = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        try
        {
            for (int i = 0; i < 8; i++)
            {
                LocalProfileBackups.UtcNow = () => date.AddDays(i).AddHours(20);
                days.Add(LocalProfileBackups.Create(path, new[] { (byte)i }, "match", 9));
            }
            LocalProfileBackups.UtcNow = () => date.AddDays(7).AddHours(1);
            string daily = LocalProfileBackups.Create(path, new byte[] { 8 }, "match", 9);
            var recent = new List<string>();
            for (int i = 9; i < 21; i++)
            {
                LocalProfileBackups.UtcNow = () => date.AddMinutes(i);
                recent.Add(LocalProfileBackups.Create(path, new[] { (byte)i }, "match", 9));
            }
            var expected = days.Skip(1).Take(6).Concat(new[] { daily }).Concat(recent.Skip(2)).ToHashSet();
            Check(expected.SetEquals(LocalProfileBackups.List(path).Select(e => e.Id)), "Daily retention used timestamp order or wrong UTC dates");
        }
        finally { LocalProfileBackups.UtcNow = clock; }
    }

    static void Protected(string root)
    {
        string path = ProfilePath(root, "protected"); Seed(path);
        byte[] original = File.ReadAllBytes(path);
        string target = LocalProfileBackups.Create(path, original, "startup", 9);
        for (int i = 1; i < 10; i++)
        {
            var data = Read(path); data.GoldBalance += 1; Write(path, data);
            LocalProfileBackups.Create(path, File.ReadAllBytes(path), "match", 9);
        }
        LocalProfileBackups.Restore(path, target);
        Check(File.ReadAllBytes(path).SequenceEqual(original) && LocalProfileBackups.List(path).Any(e => e.Id == target),
            "Pre-restore rotated away its restore target");
        byte[] live = File.ReadAllBytes(path);
        LocalProfileBackups.Create(path, live, "match", 9);
        string first = LocalProfileBackups.Create(path, live, "pre-restore", 9);
        string second = LocalProfileBackups.Create(path, live, "pre-restore", 9);
        Check(first != second && LocalProfileBackups.List(path).First().Reason == "pre-restore", "Pre-restore deduped");
        for (int i = 0; i < 15; i++) LocalProfileBackups.Create(path, new[] { (byte)i }, "match", 9);
        Check(LocalProfileBackups.List(path).Any(e => e.Id == first) && LocalProfileBackups.List(path).Any(e => e.Id == second),
            "Newest pre-restores did not survive later automatic backups");
    }

    static void Rotation(string root)
    {
        string path = ProfilePath(root, "rotation");
        var clock = LocalProfileBackups.UtcNow;
        var all = new List<(string Id, DateTime Time, string Reason)>();
        DateTime date = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        Directory.CreateDirectory(DirectoryFor(path));
        string invalid = Path.Combine(DirectoryFor(path), "20200101T000000000Z-startup-0123abcd");
        File.WriteAllText(invalid + ".xml", "invalid pair");
        File.WriteAllText(invalid + ".manifest", "format=2");
        try
        {
            // More than seven days, then a dense recent day; old pre-restores survive beyond daily retention.
            for (int i = 0; i < 45; i++)
            {
                DateTime now = i < 15 ? date.AddDays(i) : date.AddDays(15).AddMinutes(i);
                string reason = i < 5 ? "pre-restore" : "match";
                LocalProfileBackups.UtcNow = () => now;
                string id = LocalProfileBackups.Create(path, new[] { (byte)i }, reason, 9);
                all.Add((id, now, reason));
            }
            var newest = all.OrderByDescending(item => item.Time).ToArray();
            var expected = newest.Take(10).Select(item => item.Id)
                .Concat(newest.GroupBy(item => item.Time.Date).Take(7).Select(group => group.First().Id))
                .Concat(newest.Where(item => item.Reason == "pre-restore").Take(3).Select(item => item.Id)).ToHashSet();
            var actual = LocalProfileBackups.List(path);
            Check(expected.SetEquals(actual.Select(item => item.Id)) && actual.Count == expected.Count, "Rotation keep union incorrect");
            Check(Directory.GetFiles(DirectoryFor(path), "*.xml").Length == expected.Count + 1
                && Directory.GetFiles(DirectoryFor(path), "*.manifest").Length == expected.Count + 1, "Rotation left unwanted pairs");
            Check(actual.Any(entry => entry.Id == all.Last().Id), "Rotation deleted just-written backup");
            Check(File.ReadAllText(invalid + ".xml") == "invalid pair" && File.ReadAllText(invalid + ".manifest") == "format=2", "Rotation deleted invalid pair");
            string orphan = Path.Combine(DirectoryFor(path), "20990101T000000000Z-startup-0123abcd.xml");
            File.WriteAllText(orphan, "orphan");
            File.WriteAllText(orphan + ".tmp", "stale");
            LocalProfileBackups.Create(path, new byte[] { 44 }, "startup", 9);
            Check(!File.Exists(orphan) && !File.Exists(orphan + ".tmp") && LocalProfileBackups.List(path).Count == actual.Count,
                "Dedupe skipped stale cleanup or wrote extra copy");
        }
        finally { LocalProfileBackups.UtcNow = clock; }
    }

    static void RoundTrip(string root)
    {
        string path = ProfilePath(root, "roundtrip"); Seed(path);
        byte[] a = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path))
        {
            var match = profile.Begin("mage", "warrior", 1);
            profile.Settle(match.Id, "Won", 12, false);
            profile.AcknowledgeRewardPresentation(match.Id);
        }
        var target = LocalProfileBackups.List(path).Single(entry => entry.Sha256 == LocalProfileBackups.Hash(a));
        byte[] b = File.ReadAllBytes(path);
        string summary = LocalProfileBackups.Restore(path, target.Id);
        Check(summary.Contains(target.Id) && summary.Contains("pre-restore"), "Restore summary missing IDs");
        Check(File.ReadAllBytes(path).SequenceEqual(a), "Restore did not preserve original bytes");
        Exact(path, LocalProfileBackups.List(path).First(entry => entry.Reason == "pre-restore"), b);
        using (var profile = new LocalProfile(path)) Check(profile.Gold == 1000 && profile.History.Count == 0, "Restore did not recover A");
        Check(!File.Exists(path + ".restore.tmp"), "Restore temporary leaked"); NoStaging(path);
    }

    static void Pending(string root, string kind)
    {
        string path = ProfilePath(root, "pending-" + kind); Seed(path);
        string target;
        using (var profile = new LocalProfile(path))
        {
            target = LocalProfileBackups.List(path).Single().Id;
            if (kind == "pack") profile.BeginNativePack();
            else
            {
                var match = profile.Begin("mage", "warrior", 1);
                if (kind == "reward") profile.Settle(match.Id, "Won", 12, false);
            }
        }
        byte[] before = File.ReadAllBytes(path);
        Check(Reject(() => LocalProfileBackups.Restore(path, target)).ToLowerInvariant().Contains("pending"), "Pending refusal not clear");
        Check(File.ReadAllBytes(path).SequenceEqual(before) && !LocalProfileBackups.List(path).Any(entry => entry.Reason == "pre-restore"),
            "Pending refusal changed save or made pre-restore backup");
    }

    static void Locked(string root)
    {
        string path = ProfilePath(root, "locked"); Seed(path);
        using var profile = new LocalProfile(path);
        byte[] before = File.ReadAllBytes(path);
        Check(Reject(() => LocalProfileBackups.Restore(path, LocalProfileBackups.List(path).Single().Id)).Contains("Close the game"),
            "Lock refusal not clear");
        Check(File.ReadAllBytes(path).SequenceEqual(before), "Lock refusal changed save");
    }

    static void Invalid(string root)
    {
        string path = ProfilePath(root, "invalid"); Seed(path);
        byte[] live = File.ReadAllBytes(path);
        string id = LocalProfileBackups.Create(path, live, "startup", 9);
        string data = Path.Combine(DirectoryFor(path), id + ".xml");
        File.AppendAllText(data, "tamper");
        Reject(() => LocalProfileBackups.Restore(path, id));
        Check(!LocalProfileBackups.List(path).Any(), "Corrupt backup listed as valid");
        File.WriteAllBytes(data, live);
        foreach (string bad in new[] { "../profile", id + "\n", id.Replace("202610", "202613"), "", null })
            Reject(() => LocalProfileBackups.Restore(path, bad));
        foreach (string bad in new[] { "<broken", "<!DOCTYPE x [<!ENTITY evil 'x'>]><LocalProfileData/>",
            System.Text.Encoding.UTF8.GetString(live).Replace("<GoldBalance>1000</GoldBalance>", "<GoldBalance>-1</GoldBalance>"),
            System.Text.Encoding.UTF8.GetString(live).Replace("<Version>" + LocalProfile.SaveVersion + "</Version>", "<Version>999</Version>") })
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(bad);
            string invalid = LocalProfileBackups.Create(path, bytes, "match", 9);
            Check(LocalProfileBackups.List(path).Any(entry => entry.Id == invalid), "Loader test requires integrity-valid backup");
            Reject(() => LocalProfileBackups.Restore(path, invalid));
            Check(File.ReadAllBytes(path).SequenceEqual(live), "Invalid backup changed live save");
            NoStaging(path);
        }
        Check(!LocalProfileBackups.List(path).Any(entry => entry.Reason == "pre-restore"), "Validation refusal backed up live");
    }

    static void Manifests(string root)
    {
        string path = ProfilePath(root, "manifests"); Seed(path);
        byte[] live = File.ReadAllBytes(path);
        string id = LocalProfileBackups.Create(path, live, "startup", 9);
        string manifest = Path.Combine(DirectoryFor(path), id + ".manifest"), file = Path.Combine(DirectoryFor(path), id + ".xml");
        string original = File.ReadAllText(manifest);
        foreach (string bad in new[] { original + "format=1\n", original.Replace("format=1", "format=2"),
            original.Replace("reason=startup", "reason=pack"), original.Replace("profile_version=9", "profile_version=-1"),
            original.Replace("seq=1", "seq=0"), original.Replace("seq=1", "seq=9223372036854775808"),
            original.Replace("bytes=" + live.Length, "bytes=1"), original.Replace("sha256=", "sha256=FF"),
            original.Replace("created_utc=2026", "created_utc=2025"), original.Replace("id=" + id, "id=../profile"),
            original + "extra=value\n", "", new string('x', 4097) })
        {
            File.WriteAllText(manifest, bad);
            Check(LocalProfileBackups.List(path).Count == 0, "Malformed manifest listed as valid");
            Reject(() => LocalProfileBackups.Restore(path, id));
            Check(File.ReadAllBytes(path).SequenceEqual(live), "Malformed manifest changed save");
        }
        File.WriteAllText(manifest, original);
        File.Delete(file);
        Check(LocalProfileBackups.List(path).Count == 0, "Missing data listed as valid");
        Reject(() => LocalProfileBackups.Restore(path, id));
        File.WriteAllBytes(file, live);
        File.Delete(manifest);
        Check(LocalProfileBackups.List(path).Count == 0, "Orphan data listed as valid");
        Reject(() => LocalProfileBackups.Restore(path, id));
        File.WriteAllText(manifest, original);
        if (!OperatingSystem.IsWindows())
        {
            string sentinel = Path.Combine(Path.GetDirectoryName(path), "sentinel.xml");
            File.WriteAllBytes(sentinel, live);
            File.Delete(file); File.CreateSymbolicLink(file, sentinel);
            Check(LocalProfileBackups.List(path).Count == 0, "Reparse data listed as valid");
            Reject(() => LocalProfileBackups.Restore(path, id));
            Check(File.ReadAllBytes(sentinel).SequenceEqual(live), "Reparse target changed");
            File.Delete(file); File.WriteAllBytes(file, live);
            File.Delete(manifest); File.CreateSymbolicLink(manifest, sentinel);
            Reject(() => LocalProfileBackups.Restore(path, id));
            File.Delete(manifest);
        }
    }

    static void Mandatory(string root, string stage)
    {
        string path = ProfilePath(root, "mandatory-" + stage); Seed(path);
        string id;
        using (var profile = new LocalProfile(path))
        {
            id = LocalProfileBackups.List(path).Single().Id;
            profile.CreateDraft("B", "HERO_08");
        }
        byte[] before = File.ReadAllBytes(path);
        LocalProfileBackups.FaultHook = at => { if (at == stage) throw new IOException("mandatory failure"); };
        try { Reject(() => LocalProfileBackups.Restore(path, id)); }
        finally { LocalProfileBackups.FaultHook = null; }
        Check(File.ReadAllBytes(path).SequenceEqual(before), "Mandatory backup failure changed live save"); NoStaging(path);
        Restart(path);
    }

    static void CorruptAndMissing(string root)
    {
        string path = ProfilePath(root, "corrupt"); Seed(path);
        byte[] good = File.ReadAllBytes(path);
        string id = LocalProfileBackups.Create(path, good, "startup", 9);
        byte[] corrupt = System.Text.Encoding.UTF8.GetBytes("<broken save");
        File.WriteAllBytes(path, corrupt);
        LocalProfileBackups.Restore(path, id);
        Check(File.ReadAllBytes(path).SequenceEqual(good), "Corrupt live restore failed");
        Exact(path, LocalProfileBackups.List(path).Single(entry => entry.Reason == "pre-restore"), corrupt);
        Restart(path);
        File.Delete(path);
        LocalProfileBackups.Restore(path, id);
        Check(File.ReadAllBytes(path).SequenceEqual(good), "Missing live restore failed");
        using (var profile = new LocalProfile(path)) Check(profile.History.Count == 0, "Restored current profile cannot load");
        NoStaging(path);
    }

    static void CleanupFailures(string root)
    {
        string path = ProfilePath(root, "cleanup"); Seed(path);
        string corrupt = LocalProfileBackups.Create(path, new byte[] { 100 }, "startup", 9);
        string corruptFile = Path.Combine(DirectoryFor(path), corrupt + ".xml");
        File.WriteAllText(corruptFile, "tampered");
        var prior = Files(DirectoryFor(path));
        string retained = LocalProfileBackups.Create(path, new byte[] { 99 }, "purchase", 9);
        string retainedFile = Path.Combine(DirectoryFor(path), retained + ".xml");
        string blocked = Path.Combine(DirectoryFor(path), "leftover.xml.tmp");
        string removable = Path.Combine(DirectoryFor(path), "removable.xml.tmp");
        File.WriteAllText(blocked, "<truncated"); File.WriteAllText(removable, "<truncated");
        string staging = Path.Combine(DirectoryFor(path), "restore-staging-leftover");
        Directory.CreateDirectory(staging); File.WriteAllText(Path.Combine(staging, "profile.xml"), "<truncated");
        var logs = new List<string>(); LocalProfileBackups.Log = logs.Add;
        LocalProfileBackups.FaultHook = at => { if (at == "delete:" + blocked || at == "delete:" + retainedFile) throw new IOException("undeletable leftover"); };
        try
        {
            for (int i = 0; i < 15; i++) LocalProfileBackups.Create(path, new[] { (byte)i }, "match", 9);
            Check(LocalProfileBackups.List(path).Count == 11 && File.Exists(blocked)
                && LocalProfileBackups.List(path).Any(e => e.Id == retained), "Delete failure blocked backup or lost retained pair");
            Check(logs.Any(message => message.Contains(retainedFile)), "Rotation delete failure not logged");
            Check(logs.Any(message => message.Contains(blocked) && message.Contains("undeletable leftover")), "Delete failure not logged");
            Check(!File.Exists(removable) && !Directory.Exists(staging), "One failed delete blocked other cleanup");
            Unchanged(DirectoryFor(path), prior);
        }
        finally { LocalProfileBackups.FaultHook = null; LocalProfileBackups.Log = null; }
        LocalProfileBackups.Create(path, new byte[] { 16 }, "match", 9);
        Check(!File.Exists(blocked) && !File.Exists(retainedFile) && LocalProfileBackups.List(path).Count == 10, "Cleanup did not retry leftover");
    }

    static void Unreadable(string root)
    {
        string path = ProfilePath(root, "unreadable");
        string id = LocalProfileBackups.Create(path, new byte[] { 100 }, "startup", 9);
        var before = Files(DirectoryFor(path));
        using (var locked = new FileStream(Path.Combine(DirectoryFor(path), id + ".manifest"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            for (int i = 0; i < 15; i++) LocalProfileBackups.Create(path, new[] { (byte)i }, "match", 9);
            Check(LocalProfileBackups.List(path).Count == 10 && !LocalProfileBackups.List(path).Any(e => e.Id == id), "Unreadable pair counted as verified");
        }
        Unchanged(DirectoryFor(path), before);
        Check(LocalProfileBackups.List(path).Any(e => e.Id == id), "Rotation deleted transiently unreadable pair");
    }

    static void RestoreFault(string root, bool afterSwap)
    {
        string path = ProfilePath(root, "restore-fault-" + afterSwap); Seed(path);
        byte[] targetBytes = File.ReadAllBytes(path);
        string id = LocalProfileBackups.Create(path, targetBytes, "startup", 9);
        using (var profile = new LocalProfile(path)) profile.CreateDraft("Later", "HERO_08");
        byte[] before = File.ReadAllBytes(path);
        string request = Path.Combine(Path.GetDirectoryName(path), "restore-request.txt");
        File.WriteAllText(request, id);
        var logs = new List<string>(); LocalProfileBackups.Log = logs.Add;
        bool reached = false;
        LocalProfileBackups.FaultHook = at =>
        {
            if (at != (afterSwap ? "restore-replaced" : "restore-temp-written")) return;
            reached = true;
            Check(!File.Exists(request), "Restore request was not consumed before restore");
            if (afterSwap) File.WriteAllBytes(path, before); // Valid changed bytes trigger post-swap hash verification failure.
            else throw new IOException("restore temp fault");
        };
        try { LocalProfileBackups.ProcessRestoreRequest(path); }
        finally { LocalProfileBackups.FaultHook = null; LocalProfileBackups.Log = null; }
        string outcome = File.ReadAllText(Path.Combine(Path.GetDirectoryName(path), "restore-result.txt"));
        var pre = LocalProfileBackups.List(path).First(e => e.Reason == "pre-restore");
        Exact(path, pre, before);
        Check(reached && File.ReadAllBytes(path).SequenceEqual(before), "Restore fault changed pre-swap bytes or stage was missed");
        Check(outcome.StartsWith(afterSwap ? "ERROR:" : "REFUSED:"), "Restore fault misreported outcome");
        if (afterSwap) Check(outcome.Contains("WAS replaced") && outcome.Contains(pre.Id), "Post-swap error lost recovery ID");
        Check(logs.Any(message => message.StartsWith(afterSwap ? "ERROR:" : "REFUSED:")), "Restore outcome not logged");
        Check(LocalProfileBackups.LastError != null, "Restore failure diagnostic missing");
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(!File.Exists(request) && File.ReadAllText(Path.Combine(Path.GetDirectoryName(path), "restore-result.txt")) == outcome
            && File.ReadAllBytes(path).SequenceEqual(before), "Next launch replayed consumed restore request");
        Restart(path); NoStaging(path);
        Check(!File.Exists(path + ".restore.tmp"), "Restore temporary leaked after fault");
    }

    static void StaleRequests(string root)
    {
        string path = ProfilePath(root, "stale"); Seed(path);
        string id = LocalProfileBackups.Create(path, File.ReadAllBytes(path), "startup", 9);
        using (var profile = new LocalProfile(path)) profile.CreateDraft("Later", "HERO_08");
        byte[] before = File.ReadAllBytes(path);
        string request = Path.Combine(Path.GetDirectoryName(path), "restore-request.txt"),
            result = Path.Combine(Path.GetDirectoryName(path), "restore-result.txt");
        void Refused(string expected)
        {
            LocalProfileBackups.ProcessRestoreRequest(path);
            Check(File.ReadAllText(result).StartsWith("REFUSED:") && File.ReadAllText(result).Contains(expected), "Stale refusal missing: " + expected);
            Check(File.ReadAllBytes(path).SequenceEqual(before), "Stale request changed live bytes");
        }
        File.WriteAllText(request, id + "\nexpected_sha256=" + new string('0', 64));
        Refused("SHA-256"); Check(!File.Exists(request), "Stale hash request not consumed");
        File.WriteAllText(request, id);
        File.SetLastWriteTimeUtc(request, File.GetLastWriteTimeUtc(path).AddSeconds(-5));
        Refused("changed after"); Check(!File.Exists(request), "Stale mtime request not consumed");
        File.WriteAllText(request, id);
        LocalProfileBackups.FaultHook = at => { if (at == "delete:" + request) throw new IOException("consume blocked"); };
        try { Refused("could not consume request"); }
        finally { LocalProfileBackups.FaultHook = null; }
        Check(File.Exists(request) && !LocalProfileBackups.List(path).Any(e => e.Reason == "pre-restore"), "Unconsumed request restored profile");
        File.Delete(path);
        File.WriteAllText(request, id + "\nexpected_sha256=" + LocalProfileBackups.Hash(before));
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(!File.Exists(path) && !File.Exists(request) && File.ReadAllText(result).StartsWith("REFUSED:"), "Expected hash allowed missing live save");
        File.WriteAllBytes(path, before);
        File.WriteAllText(request, "\n" + id + "\n\nexpected_sha256=" + LocalProfileBackups.Hash(before).ToUpperInvariant() + "\n");
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(request).AddSeconds(5));
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(File.ReadAllText(result).StartsWith("OK ") && !File.Exists(request)
            && LocalProfileBackups.Hash(File.ReadAllBytes(path)) == LocalProfileBackups.List(path).Single(e => e.Id == id).Sha256,
            "Matching expected hash refused despite clock skew");
    }

    static void Sidecars(string root)
    {
        string path = ProfilePath(root, "sidecars"); Seed(path);
        byte[] before = File.ReadAllBytes(path);
        var data = Read(path); data.Version = 8; Write(path, data);
        byte[] legacy = File.ReadAllBytes(path); File.WriteAllBytes(path, before);
        string id = LocalProfileBackups.Create(path, legacy, "startup", 8);
        string sidecar = path + ".v8.bak";
        foreach (string blocked in new[] { sidecar, sidecar + ".tmp" })
        {
            Directory.CreateDirectory(blocked);
            string refusal = Reject(() => LocalProfileBackups.Restore(path, id));
            Check(refusal.StartsWith("REFUSED:") && File.ReadAllBytes(path).SequenceEqual(before) && Directory.Exists(blocked),
                "Migration sidecar directory changed live files or was accepted");
            Check(!LocalProfileBackups.List(path).Any(e => e.Reason == "pre-restore"), "Sidecar directory refusal took pre-restore backup");
            Directory.Delete(blocked);
        }
        File.WriteAllText(sidecar, "different legacy bytes");
        string error = Reject(() => LocalProfileBackups.Restore(path, id));
        Check(error.StartsWith("REFUSED:") && error.Contains("Existing V8 backup"), "Legacy conflict not detected in staging");
        Check(File.ReadAllBytes(path).SequenceEqual(before) && File.ReadAllText(sidecar) == "different legacy bytes", "Legacy conflict changed live files");
        Check(!LocalProfileBackups.List(path).Any(e => e.Reason == "pre-restore"), "Legacy refusal took pre-restore backup");
        if (!OperatingSystem.IsWindows())
        {
            File.Delete(sidecar);
            foreach (string blocked in new[] { sidecar, sidecar + ".tmp" })
            {
                File.CreateSymbolicLink(blocked, path);
                Check(Reject(() => LocalProfileBackups.Restore(path, id)).Contains("Reparse"), "Migration sidecar symlink accepted");
                Check(File.ReadAllBytes(path).SequenceEqual(before), "Sidecar symlink refusal changed live file");
                File.Delete(blocked);
            }
        }
        File.WriteAllBytes(sidecar, legacy);
        LocalProfileBackups.Restore(path, id);
        Check(File.ReadAllBytes(path).SequenceEqual(legacy), "Matching legacy sidecar did not restore original bytes");
        using (var profile = new LocalProfile(path)) Check(Read(path).Version == 12, "Matching legacy sidecar did not reopen/migrate");
        Check(File.ReadAllBytes(sidecar).SequenceEqual(legacy), "Matching legacy backup changed"); NoStaging(path);
    }

    static void Requests(string root)
    {
        string path = ProfilePath(root, "requests"); Seed(path);
        string directory = Path.GetDirectoryName(path), request = Path.Combine(directory, "restore-request.txt"),
            result = Path.Combine(directory, "restore-result.txt");
        byte[] a = File.ReadAllBytes(path);
        string id = LocalProfileBackups.Create(path, a, "startup", 9);
        using (var profile = new LocalProfile(path)) profile.CreateDraft("B", "HERO_08");
        byte[] b = File.ReadAllBytes(path);
        LocalProfileBackups.Create(path, b, "match", 9);
        File.WriteAllText(request, "\nlatest\n");
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(File.ReadAllBytes(path).SequenceEqual(a) && !File.Exists(request) && File.ReadAllText(result).StartsWith("OK "), "Latest request failed");
        File.WriteAllBytes(path, b);
        File.WriteAllText(request, id + "\n");
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(File.ReadAllBytes(path).SequenceEqual(a) && !File.Exists(request) && File.ReadAllText(result).StartsWith("OK "), "Explicit request failed");
        foreach (string bad in new[] { "../bad", "", "no such backup" })
        {
            File.WriteAllText(request, bad);
            LocalProfileBackups.ProcessRestoreRequest(path);
            Check(!File.Exists(request) && File.ReadAllText(result).StartsWith("REFUSED: ") && File.ReadAllBytes(path).SequenceEqual(a),
                "Refused request not consumed safely");
        }
        using (var profile = new LocalProfile(path))
        {
            File.WriteAllText(request, id);
            LocalProfileBackups.ProcessRestoreRequest(path);
            Check(!File.Exists(request) && File.ReadAllText(result).Contains("Close the game"), "Locked request did not refuse");
        }
        using (var profile = new LocalProfile(path)) profile.Begin("mage", "warrior", 1);
        byte[] pending = File.ReadAllBytes(path);
        File.WriteAllText(request, id);
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(!File.Exists(request) && File.ReadAllText(result).Contains("pending") && File.ReadAllBytes(path).SequenceEqual(pending),
            "Pending request changed save");
        File.Delete(result); Directory.CreateDirectory(result);
        File.WriteAllText(request, "bad");
        LocalProfileBackups.ProcessRestoreRequest(path);
        Check(!File.Exists(request) && LocalProfileBackups.LastError != null, "Result IO failure threw or retried request");
        Directory.Delete(result);
        LocalProfileBackups.ProcessRestoreRequest(path);
        string unchanged = ProfilePath(root, "request-no-different"); Seed(unchanged);
        LocalProfileBackups.Create(unchanged, File.ReadAllBytes(unchanged), "startup", 9);
        string unchangedRequest = Path.Combine(Path.GetDirectoryName(unchanged), "restore-request.txt");
        File.WriteAllText(unchangedRequest, "latest");
        LocalProfileBackups.ProcessRestoreRequest(unchanged);
        Check(!File.Exists(unchangedRequest) && File.ReadAllText(Path.Combine(Path.GetDirectoryName(unchanged), "restore-result.txt"))
            .Contains("No different valid backup"), "Latest request without a different backup did not refuse");
        LocalProfileBackups.ProcessRestoreRequest(null);
    }
}
