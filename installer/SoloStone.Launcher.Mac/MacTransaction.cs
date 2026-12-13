using System;
using System.IO;
using System.Runtime.Serialization;

namespace SoloStone
{
    // Written before copying or renaming. Pending metadata is validated without requiring a live copy.
    [DataContract]
    public sealed class MacTransaction
    {
        [DataMember] public string Kind;
        [DataMember] public string Incoming;
        [DataMember] public string Previous;
        [DataMember] public bool Ready;
        [DataMember] public ClientBackupRecord Backup;
#if MAC_TRANSACTION_TESTS
        internal static Action<string> Checkpoint;
#endif
        static void At(string step) {
#if MAC_TRANSACTION_TESTS
            Checkpoint?.Invoke(step);
#endif
        }
        internal const string Pending = "state/mac-install.pending.json";
        internal static string Journal(string root) => Path.Combine(root, "state", "mac-transaction.json");

        internal static void RequireAbsent(string path)
        {
            Safety.NoLinks(path);
            if (Directory.Exists(path) || File.Exists(path))
                throw new InvalidOperationException("A transaction path already exists; no files were removed: " + path);
        }

        internal static void RequireOwned(string path, string id)
        {
            Safety.NoLinks(path);
            if (!InstallRecord.OwnsCopy(path, id))
                throw new InvalidOperationException("Copy ownership could not be verified; no files were removed: " + path);
        }

        internal static void DeleteOwned(string path, string id)
        {
            Safety.NoLinks(path);
            if (!Directory.Exists(path)) { if (File.Exists(path)) RequireAbsent(path); return; }
            RequireOwned(path, id);
            ClientUpgrade.DeleteOwnedCopy(path, id);
        }

        internal static void ValidateBackup(InstallRecord record, ClientBackupRecord backup)
        {
            if (backup == null || backup.Schema != ClientBackupRecord.CurrentSchema || backup.Files == null || backup.Files.Count == 0
                || backup.Payload == null || backup.InstallId != record.InstallId || string.IsNullOrEmpty(backup.BackupPath))
                throw new InvalidOperationException("Invalid client backup record.");
            // Accept the timestamped sibling names used by the first macOS launcher, too.
            string name = Path.GetFileName(backup.BackupPath);
            bool legacy = name.StartsWith("client-backup-", StringComparison.Ordinal)
                && DateTime.TryParseExact(name.Substring(14), "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _);
            if (!Safety.Same(backup.BackupPath, record.Backup)
                && !(legacy && Safety.Same(Path.GetDirectoryName(backup.BackupPath), Path.GetDirectoryName(record.Client))))
                throw new InvalidOperationException("Client backup path does not match this installation.");
            Safety.NoLinks(backup.BackupPath);
            if (Directory.Exists(backup.BackupPath)) RequireOwned(backup.BackupPath, record.InstallId);
        }

        internal static MacTransaction Begin(InstallRecord record, string kind, ClientBackupRecord backup = null)
        {
            string root = record.Root;
            RequireAbsent(Journal(root));
            RequireAbsent(Path.Combine(root, Pending));
            var tx = new MacTransaction { Kind = kind,
                Incoming = kind == "rollback" ? backup.BackupPath : record.Stage,
                Previous = kind == "setup" ? null : kind == "upgrade" ? record.Backup : record.Client + ".solostone-replacing",
                Backup = backup };
            if (kind == "rollback") ValidateBackup(record, backup);
            else RequireAbsent(tx.Incoming);
            if (tx.Previous != null) RequireAbsent(tx.Previous);
            Atomic.Save(Path.Combine(root, Pending), record);
            At("pending");
            Atomic.Save(Journal(root), tx);
            At("journal");
            if (kind != "rollback") {
                Directory.CreateDirectory(tx.Incoming);
                File.WriteAllText(Path.Combine(tx.Incoming, InstallRecord.Marker), record.InstallId + "\n");
            }
            return tx;
        }

        internal void Commit(InstallRecord record)
        {
            Atomic.Save(Path.Combine(record.Root, Pending), record);
            Ready = true;
            Atomic.Save(Journal(record.Root), this);
            At("ready");
            Recover(record.Root);
        }

        static string RecoverLegacy(string root)
        {
            string pending = Path.Combine(root, "state", "client-backup.pending.json");
            Safety.NoLinks(pending);
            if (!File.Exists(Path.Combine(root, "install.json"))) return null;
            var record = InstallRecord.ReadRecord(root, "install.json");
            string trash = record.Client + ".solostone-replacing";
            Safety.NoLinks(trash);
            if (!File.Exists(pending) && !Directory.Exists(trash)) return null;
            ClientBackupRecord backup = null;
            if (File.Exists(pending)) {
                backup = Json.Read<ClientBackupRecord>(pending);
                ValidateBackup(record, backup);
            }
            if (!Directory.Exists(record.Client)) {
                string previous = Directory.Exists(trash) ? trash : backup?.BackupPath;
                if (previous == null || !Directory.Exists(previous))
                    throw new InvalidOperationException("The interrupted update's previous copy is missing. Recovery metadata was preserved.");
                RequireOwned(previous, record.InstallId);
                Hashes.Verify(previous, record.Files);
                Directory.Move(previous, record.Client);
            }
            // Never discard the old recovery pointer while client and metadata still disagree.
            RequireOwned(record.Client, record.InstallId);
            Hashes.Verify(record.Client, record.Files);
            ClientIdentity.Verify(record.Client, record.IdentityFiles);
            record.Payload.Verify(record.Client);
            Atomic.Save(Path.Combine(root, "install.json"), record);
            if (Directory.Exists(trash)) DeleteOwned(trash, record.InstallId);
            if (File.Exists(pending)) File.Delete(pending);
            return "Restored the previous client copy after an interrupted update.";
        }

        internal static string Recover(string root)
        {
            string journal = Journal(root), pending = Path.Combine(root, Pending);
            Safety.NoLinks(journal);
            if (!File.Exists(journal)) {
                // A crash between publishing metadata and the journal cannot have created a copy.
                if (File.Exists(pending)) { InstallRecord.ReadRecord(root, Pending); File.Delete(pending); }
                return RecoverLegacy(root);
            }
            var record = InstallRecord.ReadRecord(root, Pending);
            var tx = Json.Read<MacTransaction>(journal);
            if (tx.Kind != "setup" && tx.Kind != "upgrade" && tx.Kind != "rollback")
                throw new InvalidOperationException("Invalid macOS transaction kind.");
            string expectedPrevious = tx.Kind == "setup" ? null : tx.Kind == "upgrade" ? record.Backup : record.Client + ".solostone-replacing";
            if (tx.Kind != "setup") ValidateBackup(record, tx.Backup);
            if (tx.Incoming != (tx.Kind == "rollback" ? tx.Backup.BackupPath : record.Stage) || tx.Previous != expectedPrevious)
                throw new InvalidOperationException("Invalid macOS transaction paths.");
            Safety.NoLinks(record.Client);
            Safety.NoLinks(tx.Incoming);
            if (tx.Previous != null) Safety.NoLinks(tx.Previous);
            if (!tx.Ready) {
                if (tx.Kind != "rollback") DeleteOwned(tx.Incoming, record.InstallId);
            } else {
                if (Directory.Exists(tx.Incoming)) {
                    RequireOwned(tx.Incoming, record.InstallId);
                    Hashes.Verify(tx.Incoming, record.Files);
                    ClientIdentity.Verify(tx.Incoming, record.IdentityFiles);
                    record.Payload.Verify(tx.Incoming);
                    if (Directory.Exists(record.Client)) {
                        if (tx.Kind == "setup") Directory.Delete(record.Client); // only an empty selected target
                        else {
                            RequireOwned(record.Client, record.InstallId);
                            RequireAbsent(tx.Previous);
                            Directory.Move(record.Client, tx.Previous);
                            At("previous-moved");
                        }
                    }
                    Directory.Move(tx.Incoming, record.Client);
                    At("incoming-moved");
                }
                RequireOwned(record.Client, record.InstallId);
                Hashes.Verify(record.Client, record.Files);
                ClientIdentity.Verify(record.Client, record.IdentityFiles);
                record.Payload.Verify(record.Client);
                Atomic.Save(Path.Combine(root, "install.json"), record);
                At("record");
                if (tx.Kind == "upgrade") {
                    ValidateBackup(record, tx.Backup);
                    Atomic.Save(ClientUpgrade.BackupRecordPath(root), tx.Backup);
                } else if (tx.Kind == "rollback") {
                    File.Delete(ClientUpgrade.BackupRecordPath(root));
                    DeleteOwned(tx.Previous, record.InstallId);
                }
            }
            // Journal is the commit boundary; leave it intact on every failure above.
            At("cleanup");
            File.Delete(journal);
            File.Delete(pending);
            return tx.Ready ? "Completed an interrupted client transaction." : "Removed an owned incomplete client copy.";
        }
    }
}
