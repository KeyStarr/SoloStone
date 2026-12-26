using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One item of a Duels end-of-run chest: Gold, Dust or Pack (the only kinds SoloStone's profile can hold).</summary>
    public sealed class RewardItem
    {
        public string Kind;
        public int Amount;
        public string Detail;      // Pack: the pack type granted (set on delivery)
    }

    /// <summary>
    /// 0.29: one end-of-run reward transaction (id DUELS-&lt;run id&gt;-CHEST). Status:
    ///   Pending     recorded, not delivered yet (retried until delivered or 3 attempts failed);
    ///   Committing  delivery started: if the game closes now, the next start compares the profile with the balances recorded
    ///               before delivery and marks it Claimed (it landed) or Pending again (it did not) - never both;
    ///   Claimed     delivered through the SoloStone profile and saved; Verified says whether the balances matched afterwards;
    ///   Failed      3 delivery attempts failed (Error says why; nothing was granted);
    ///   Ignored     never granted (DebugReason: a Debug Mode change, a test run);
    ///   NeedsReview the profile after a restart matched neither "before" nor "after": nothing is retried automatically.
    /// </summary>
    public sealed class RewardTransaction
    {
        public string Id, RunId, Hero, HeroClass, EndKind, Status, Error, Verified, Profile, DebugReason;
        public int Wins, Losses, Attempts;
        public List<RewardItem> Items = new List<RewardItem>();
        public string CreatedUtc, LastAttemptUtc, ClaimedUtc;
        public long GoldBefore, DustBefore, GoldAfter, DustAfter;
        public int PacksBefore, PacksAfter;

        public int Total(string kind) { return Items.Where(i => i.Kind == kind).Sum(i => i.Amount); }
        public string Describe()
        {
            return string.Join(", ", Items.Select(i => i.Amount + " " + i.Kind + (string.IsNullOrEmpty(i.Detail) ? "" : " (" + i.Detail + ")")).ToArray());
        }
    }

    /// <summary>0.29: what happened to one progression event (class XP, card mastery, match settlement) and why.</summary>
    public sealed class ProgressEvent
    {
        public string Utc, Kind, RunId, MatchId, CardId, Detail, Reason;
        public bool Applied;
    }

    /// <summary>0.29: Duels card mastery points per SoloStone profile (SoloStone's own mastery only counts personal-deck wins).</summary>
    public sealed class MasteryPoints
    {
        public string Profile, CardId;
        public int Points, Wins;
    }

    public sealed class DuelsLedgerFile
    {
        public int SchemaVersion = 1;
        /// <summary>When this ledger was created (Duels 0.29): only runs that end after it get a chest transaction.</summary>
        public string SinceUtc;
        public List<RewardTransaction> Transactions = new List<RewardTransaction>();
        public List<ProgressEvent> Events = new List<ProgressEvent>();
        public List<MasteryPoints> Mastery = new List<MasteryPoints>();
        public List<string> CreditedMatches = new List<string>();     // profile|match id: one mastery credit per match
    }

    /// <summary>The player's SoloStone profile as the reward ledger sees it (the plugin implements it; tests use a sandbox).</summary>
    public interface IRewardSink
    {
        /// <summary>Identifies the profile file (a transaction is only ever delivered to the profile it started on).</summary>
        string ProfileKey { get; }
        /// <summary>Current balances; false (with why) when no profile can be read.</summary>
        bool Read(out long gold, out long dust, out int packs, out string why);
        /// <summary>Delivers every item in ONE profile commit (all or nothing); fills Item.Detail. null = saved, else the error.</summary>
        string Grant(RewardTransaction tx);
    }

    /// <summary>
    /// 0.29: Duels' reward and progression ledger (runs\duels-rewards.json, written atomically like the run save). It records
    /// every end-of-run chest as a transaction before anything is shown or granted, delivers it exactly once through
    /// IRewardSink, and keeps the Duels card mastery points and the progression event log the Debug tab shows.
    /// </summary>
    public sealed class DuelsRewardLedger
    {
        public const int MaxAttempts = 3, MaxEvents = 300;
        public readonly string FilePath;
        public DuelsLedgerFile Data = new DuelsLedgerFile();
        public string LoadError;

        public DuelsRewardLedger(string folder)
        {
            Directory.CreateDirectory(folder);
            FilePath = Path.Combine(folder, "duels-rewards.json");
            Load();
        }

        public static string TransactionId(string runId) { return "DUELS-" + runId + "-CHEST"; }

        public void Load()
        {
            LoadError = null;
            foreach (var path in new[] { FilePath, FilePath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    Data = MiniJson.ToObject<DuelsLedgerFile>(MiniJson.Parse(File.ReadAllText(path, Encoding.UTF8))) ?? new DuelsLedgerFile();
                    if (Data.Transactions == null) Data.Transactions = new List<RewardTransaction>();
                    if (Data.Events == null) Data.Events = new List<ProgressEvent>();
                    if (Data.Mastery == null) Data.Mastery = new List<MasteryPoints>();
                    if (Data.CreditedMatches == null) Data.CreditedMatches = new List<string>();
                    return;
                }
                catch (Exception e)
                {
                    LoadError = Path.GetFileName(path) + ": " + e.Message;
                    try { File.Move(path, path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss")); } catch { }
                }
            }
            Data = new DuelsLedgerFile();
        }

        public void Save()
        {
            string json = MiniJson.Write(MiniJson.ToTree(Data), true);
            string tmp = FilePath + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false).GetBytes(json);
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak");
            else File.Move(tmp, FilePath);
        }

        public RewardTransaction Find(string runId)
        {
            string id = TransactionId(runId);
            return Data.Transactions.FirstOrDefault(t => t.Id == id);
        }

        /// <summary>Records the end-of-run chest of a finished run (idempotent: a second call returns the same transaction).
        /// The contents are the existing chest table (SimulatedRewards); a Debug-tainted run is recorded as Ignored.</summary>
        public RewardTransaction Record(RunState run, int maxWins, string heroClass)
        {
            if (run == null || string.IsNullOrEmpty(run.RunId) || !run.IsOver) return null;
            var existing = Find(run.RunId);
            if (existing != null) return existing;
            var tx = new RewardTransaction
            {
                Id = TransactionId(run.RunId), RunId = run.RunId, Hero = run.HeroName, HeroClass = heroClass, EndKind = run.EndKindOrDerived(maxWins),
                Wins = run.Wins, Losses = run.Losses, CreatedUtc = RunState.Now(), Status = "Pending"
            };
            foreach (var r in SimulatedRewards.For(run, maxWins)) tx.Items.Add(new RewardItem { Kind = r.Kind, Amount = r.Amount });
            if (!string.IsNullOrEmpty(run.DebugTainted)) { tx.Status = "Ignored"; tx.DebugReason = run.DebugTainted; }
            Data.Transactions.Add(tx);
            AddEvent("RunReward", run.RunId, null, null, tx.Describe(), tx.Status == "Pending", tx.Status == "Ignored" ? "not granted: " + tx.DebugReason : "recorded as pending");
            Save();
            return tx;
        }

        /// <summary>Delivers every Pending transaction and resolves interrupted ones. Returns the transactions it changed.</summary>
        public List<RewardTransaction> Process(IRewardSink sink)
        {
            var changed = new List<RewardTransaction>();
            if (sink == null) return changed;
            foreach (var tx in Data.Transactions.Where(t => t.Status == "Pending" || t.Status == "Committing").ToList())
            {
                if (tx.Profile != null && tx.Profile != sink.ProfileKey) continue;   // waits for the profile it started on
                long gold, dust; int packs; string why;
                if (!sink.Read(out gold, out dust, out packs, out why)) { tx.Error = "profile unavailable: " + why; continue; }
                if (tx.Status == "Committing")
                {
                    bool landed = gold == tx.GoldBefore + tx.Total("Gold") && dust == tx.DustBefore + tx.Total("Dust") && packs == tx.PacksBefore + tx.Total("Pack");
                    bool untouched = gold == tx.GoldBefore && dust == tx.DustBefore && packs == tx.PacksBefore;
                    if (landed) { Claim(tx, gold, dust, packs, "VERIFIED after a restart (the delivery had been saved)"); }
                    else if (untouched) { tx.Status = "Pending"; tx.Error = "delivery interrupted before it was saved; retrying"; }
                    else { tx.Status = "NeedsReview"; tx.Error = "after a restart the profile matched neither the balances before nor after delivery (gold " + gold + ", dust " + dust + ", packs " + packs + ")"; }
                    changed.Add(tx);
                    Save();
                    if (tx.Status != "Pending") continue;
                }
                tx.Profile = sink.ProfileKey;
                tx.GoldBefore = gold; tx.DustBefore = dust; tx.PacksBefore = packs;
                tx.Attempts++;
                tx.LastAttemptUtc = RunState.Now();
                tx.Status = "Committing";
                Save();                                   // the "before" balances are on disk before the profile changes
                string error;
                try { error = sink.Grant(tx); }
                catch (Exception e) { error = e.GetBaseException().Message; }
                if (error != null)
                {
                    tx.Error = error;
                    tx.Status = tx.Attempts >= MaxAttempts ? "Failed" : "Pending";
                    AddEvent("RunReward", tx.RunId, null, null, tx.Describe(), false, "delivery failed (" + tx.Attempts + "/" + MaxAttempts + "): " + error);
                }
                else
                {
                    long g2, d2; int p2; string w2;
                    if (sink.Read(out g2, out d2, out p2, out w2))
                        Claim(tx, g2, d2, p2, g2 == gold + tx.Total("Gold") && d2 == dust + tx.Total("Dust") && p2 == packs + tx.Total("Pack") ? "VERIFIED" : "MISMATCH (saved, balances differ)");
                    else Claim(tx, gold, dust, packs, "saved; balances could not be re-read: " + w2);
                }
                changed.Add(tx);
                Save();
            }
            return changed;
        }

        private void Claim(RewardTransaction tx, long gold, long dust, int packs, string verified)
        {
            tx.Status = "Claimed"; tx.Error = null; tx.Verified = verified; tx.ClaimedUtc = RunState.Now();
            tx.GoldAfter = gold; tx.DustAfter = dust; tx.PacksAfter = packs;
            AddEvent("RunReward", tx.RunId, null, null, tx.Describe(), true, "claimed: " + verified);
        }

        // ---- card mastery points ---------------------------------------------------------------------------------------

        /// <summary>Adds one eligible win to each distinct card (once per profile and match). False when this match was already
        /// credited (a replayed or duplicate event).</summary>
        public bool CreditMastery(string profile, string matchId, IEnumerable<string> cardIds, int pointsPerWin, string runId)
        {
            string key = profile + "|" + matchId;
            if (Data.CreditedMatches.Contains(key)) { AddEvent("Mastery", runId, matchId, null, "", false, "duplicate event: match already credited"); return false; }
            Data.CreditedMatches.Add(key);
            int n = 0;
            foreach (var id in cardIds.Distinct(StringComparer.Ordinal))
            {
                var row = Data.Mastery.FirstOrDefault(m => m.Profile == profile && m.CardId == id);
                if (row == null) { row = new MasteryPoints { Profile = profile, CardId = id }; Data.Mastery.Add(row); }
                row.Points += pointsPerWin; row.Wins++; n++;
            }
            AddEvent("Mastery", runId, matchId, null, n + " cards +" + pointsPerWin + " points", true, "eligible win");
            Save();
            return true;
        }

        public MasteryPoints Points(string profile, string cardId)
        {
            return Data.Mastery.FirstOrDefault(m => m.Profile == profile && m.CardId == cardId) ?? new MasteryPoints { Profile = profile, CardId = cardId };
        }

        public void AddEvent(string kind, string runId, string matchId, string cardId, string detail, bool applied, string reason)
        {
            Data.Events.Add(new ProgressEvent { Utc = RunState.Now(), Kind = kind, RunId = runId, MatchId = matchId, CardId = cardId, Detail = detail, Applied = applied, Reason = reason });
            while (Data.Events.Count > MaxEvents) Data.Events.RemoveAt(0);
        }
    }
}
