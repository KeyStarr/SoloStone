using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;
using SoloStoneMods.Duels.Content;

/// <summary>
/// 0.29: treasure reroll, guarded reward choice, the reward ledger (sandbox sink) and the real SoloStone profile on a
/// TEMPORARY save (never the player's): chest delivery, persistence, Casual settlement class XP, card mastery unlocks,
/// the debug-scenario gate. Every check reads state (run save, ledger file, profile file), not messages.
/// </summary>
public static partial class DuelsTests
{
    const BindingFlags AllFlags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static void RunRewardTests()
    {
        RunVictoryTests();            // 0.29.1 victory softlock (tests/VictoryTests.cs)
        RunLadderBucketTests();       // 0.29.3 reward ladder, Imbue and archetype buckets (tests/LadderBucketTests.cs)
        RunEmptyBucketTests();        // 0.29.1 empty bucket rule and bucket rerolls (tests/EmptyBucketTests.cs)
        Run("rewards 0.29: reroll replaces the treasure offer with valid choices from the same pools, once, and grants nothing", RerollReplaces, null);
        Run("rewards 0.29: a reroll survives a restart (same new choices, the spent reroll is not restored)", RerollPersists, null);
        Run("rewards 0.29: stale reroll and stale or duplicate reward choices are refused", StaleChoices, null);
        Run("rewards 0.29: rerolls never offer Black Soulstone, owned, disabled or blocked treasures (40 seeds)", RerollNeverInvalid, null);
        Run("rewards 0.29: RunEnded fires once when a run completes (3 losses) and once when it is retired; the ledger records it at once", RunEndedOnce, null);
        Run("rewards 0.29: ledger delivers a run chest exactly once (reopen, duplicate record, repeated processing)", LedgerOnce, null);
        Run("rewards 0.29: ledger delivery failure keeps the reward pending, then Failed; nothing granted", LedgerFailure, null);
        Run("rewards 0.29: ledger restart during delivery: landed -> Claimed without a second grant; not landed -> granted once", LedgerRecovery, null);
        Run("rewards 0.29: a Debug-tainted run is Ignored; mastery credits once per match", LedgerIgnoredAndMastery, null);
        Run("rewards 0.29: mastery cards exclude custom treasure hosts, Duels cards and tokens", MasteryEligibility, null);
        Run("rewards 0.29: REAL SoloStone profile (temporary save): chest gold, dust and pack land and survive reopening", RealProfileChest, null);
        Run("rewards 0.29: REAL SoloStone profile: a Casual settlement pays class XP to the slot's class; a debug-flagged record is dropped", RealProfileSettlement, null);
        Run("rewards 0.29: REAL SoloStone profile: Duels mastery points unlock a golden copy once and the profile reloads valid", RealProfileMastery, null);
        foreach (var line in rewardReport.ToString().Split((char)10)) if (line.Trim().Length > 0) Console.WriteLine("     " + line.TrimEnd());
    }

    static readonly StringBuilder rewardReport = new StringBuilder();

    // ---- reroll -------------------------------------------------------------------------------------------------------

    static RunManager RewardRun(string folder, long seed)
    {
        var m = ReadyRun(folder, seed);
        m.MarkMatchStarted(m.PrepareMatch());
        m.RecordResult("WON");                       // round 1: a Passive Treasure offer
        Check(m.Current.Phase == RunPhase.Reward && m.CurrentOffer != null && m.CurrentOffer.Kind == "Passive", "no passive offer after round 1: " + m.Current.Phase);
        return m;
    }

    static void RerollReplaces()
    {
        var m = RewardRun(Work("reroll-1"), 701);
        var before = new List<string>(m.CurrentOffer.Treasures);
        var passives = new List<string>(m.Current.PassiveTreasures); var actives = new List<string>(m.Current.ActiveTreasures); int deck = m.Current.Deck.Count;
        Check(m.RerollsLeft == 1, "rerolls left before " + m.RerollsLeft);
        string why = m.RerollTreasures(m.CurrentOffer.Round, m.CurrentOffer.Kind);
        Check(why == null, "reroll refused: " + why);
        var after = m.CurrentOffer;
        Check(!new HashSet<string>(after.Treasures).SetEquals(before), "same choices after the reroll");
        Check(after.Treasures.Count == before.Count, "choice count changed " + before.Count + " -> " + after.Treasures.Count);
        Check(after.Kind == "Passive" && after.Pool == "Passive1", "pool changed: " + after.Kind + " " + after.Pool);
        var allowed = new HashSet<string>(registry.TreasurePool("Passive1").Concat(registry.TreasurePool("Passive2")));
        foreach (var t in after.Treasures)
        {
            Check(allowed.Contains(t), t + " is not in the Passive pools");
            Check(registry.IsPlayable(t), t + " is not playable");
            Check(!TreasureEligibility.Evaluate(t, m.Current, pool, RewardGenerator.TreasureText).Blocked, t + " is blocked by eligibility");
        }
        Check(after.OriginalTreasures != null && after.OriginalTreasures.SequenceEqual(before), "original choices not kept");
        Check(after.RerollsUsed == 1 && m.RerollsLeft == 0, "reroll count " + after.RerollsUsed + " left " + m.RerollsLeft);
        Check(m.RerollTreasures(after.Round, after.Kind) != null, "a second reroll was allowed with limit 1");
        Check(m.CurrentOffer.Treasures.SequenceEqual(after.Treasures), "a refused reroll changed the choices");
        Check(m.Current.PassiveTreasures.SequenceEqual(passives) && m.Current.ActiveTreasures.SequenceEqual(actives) && m.Current.Deck.Count == deck, "a reroll granted or removed something");
        Check(m.Current.Phase == RunPhase.Reward, "phase changed by a reroll");
    }

    static void RerollPersists()
    {
        string folder = Work("reroll-2");
        var m = RewardRun(folder, 702);
        var o = m.CurrentOffer;
        Check(m.RerollTreasures(o.Round, o.Kind) == null, "reroll refused");
        var shown = new List<string>(m.CurrentOffer.Treasures);
        var again = Reopen(folder);
        again.LoadCurrent();
        Check(again.Current != null && again.CurrentOffer != null, "no offer after reopening");
        Check(again.CurrentOffer.Treasures.SequenceEqual(shown), "choices after restart [" + string.Join(",", again.CurrentOffer.Treasures.ToArray()) + "] != [" + string.Join(",", shown.ToArray()) + "]");
        Check(again.CurrentOffer.RerollsUsed == 1 && again.RerollsLeft == 0, "restart restored the reroll (left " + again.RerollsLeft + ")");
        Check(again.RerollTreasures(o.Round, o.Kind) != null, "reroll allowed after restart");
        again.ChooseReward(0);
        Check(again.Current.PassiveTreasures.Count == 1 && again.Current.PassiveTreasures[0] == shown[0], "chosen treasure is not the rerolled choice");
    }

    static void StaleChoices()
    {
        var m = RewardRun(Work("reroll-3"), 703);
        var o = m.CurrentOffer;
        Check(m.RerollTreasures(o.Round + 1, o.Kind) != null, "a reroll for another round was accepted");
        Check(m.RerollTreasures(o.Round, "Active") != null, "a reroll for another kind was accepted");
        string why;
        Check(!m.ChooseReward(0, "Bucket", o.Round, out why), "a bucket choice was applied to a treasure offer");
        Check(m.ChooseReward(0, o.Kind, o.Round, out why), "the valid choice was refused: " + why);
        int passives = m.Current.PassiveTreasures.Count, deck = m.Current.Deck.Count;
        Check(!m.ChooseReward(0, o.Kind, o.Round, out why), "a duplicate treasure choice was applied");
        Check(m.Current.PassiveTreasures.Count == passives && m.Current.Deck.Count == deck, "the duplicate changed the run");
        if (m.CurrentOffer != null) Check(m.CurrentOffer.Kind == "Bucket", "next offer " + m.CurrentOffer.Kind);
        Check(m.RerollTreasures(o.Round, "Bucket") != null, "a bucket offer was rerolled");
    }

    static void RerollNeverInvalid()
    {
        const string soulstone = "PVPDR_GUEST_Diablot6s4";
        int rerolled = 0;
        for (int s = 0; s < 40; s++)
        {
            var m = RewardRun(Work("reroll-n-" + (s % 4)), 800 + s);
            var o = m.CurrentOffer;
            var owned = new HashSet<string>(m.Current.PassiveTreasures.Concat(m.Current.ActiveTreasures));
            if (m.RerollTreasures(o.Round, o.Kind) == null) rerolled++;
            foreach (var t in m.CurrentOffer.Treasures)
            {
                Check(t != soulstone, "Black Soulstone offered by a reroll (seed " + (800 + s) + ")");
                Check(!owned.Contains(t), "owned treasure offered: " + t);
                Check(registry.IsPlayable(t), "unplayable treasure offered: " + t);
                Check(!TreasureEligibility.Evaluate(t, m.Current, pool, RewardGenerator.TreasureText).Blocked, "blocked treasure offered: " + t);
            }
            Check(m.CurrentOffer.Treasures.Distinct().Count() == m.CurrentOffer.Treasures.Count, "duplicate choices after a reroll");
        }
        Check(rerolled >= 38, "only " + rerolled + "/40 offers could be rerolled");
        rewardReport.AppendLine("- reroll: " + rerolled + "/40 first passive offers rerolled to a different valid set");
    }

    static void RunEndedOnce()
    {
        string lf = Work("ledger-end"); if (Directory.Exists(lf)) Directory.Delete(lf, true);
        var ledger = new DuelsRewardLedger(lf);
        var ended = new List<string>();
        var m = ReadyRun(Work("run-ended-1"), 711);
        m.RunEnded = e => { ended.Add(e.RunId); ledger.Record(e, 12, e.HeroClasses.FirstOrDefault()); };
        for (int i = 0; i < 3 && !m.Current.IsOver; i++)
        {
            m.MarkMatchStarted(m.PrepareMatch());
            m.RecordResult("LOST");
            while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
        }
        Check(m.Current.IsOver && ended.Count == 1 && ended[0] == m.Current.RunId, "completion: ended " + ended.Count + " times, over " + m.Current.IsOver);
        var tx = ledger.Find(m.Current.RunId);
        Check(tx != null && tx.Status == "Pending" && tx.Wins == 0 && tx.Losses == 3, "no pending transaction for the completed run");
        m.ClearFinished();
        Check(ledger.Find(tx.RunId) != null, "the transaction depended on the finished run staying current");
        var r = ReadyRun(Work("run-ended-2"), 712);
        r.RunEnded = x => ended.Add(x.RunId);
        Check(r.Abandon(RetireOrigin.PluginScreen), "retire refused");
        Check(!r.Abandon(RetireOrigin.PluginScreen), "second retire accepted");
        Check(ended.Count == 2 && ended[1] == r.Current.RunId, "retirement: ended " + ended.Count);
    }

    // ---- ledger (sandbox sink) ----------------------------------------------------------------------------------------

    sealed class SandboxSink : IRewardSink
    {
        public long Gold = 100, Dust = 40; public int Packs = 2, Grants; public string FailWith; public bool ThrowAfterCommit;
        public string ProfileKey { get { return "sandbox"; } }
        public bool Read(out long gold, out long dust, out int packs, out string why) { gold = Gold; dust = Dust; packs = Packs; why = null; return true; }
        public string Grant(RewardTransaction tx)
        {
            if (FailWith != null) return FailWith;
            Grants++; Gold += tx.Total("Gold"); Dust += tx.Total("Dust"); Packs += tx.Total("Pack");
            foreach (var i in tx.Items) if (i.Kind == "Pack") i.Detail = "SANDBOX";
            return null;
        }
    }

    static DuelsRunState FinishedRun(string id, int wins, int losses)
    {
        return new DuelsRunState { RunId = id, Seed = 99, HeroName = "Test Hero", Wins = wins, Losses = losses, Phase = RunPhase.Complete, EndKind = losses >= 3 ? RunEndKind.MaxLosses : RunEndKind.MaxWins, EndedUtc = DuelsRunState.Now() };
    }

    static void LedgerOnce()
    {
        string folder = Work("ledger-1"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var ledger = new DuelsRewardLedger(folder);
        var run = FinishedRun("r1", 7, 3);
        var tx = ledger.Record(run, 12, "MAGE");
        Check(tx.Status == "Pending" && tx.Items.Count == SimulatedRewards.ChestCount(7, 12), "recorded " + tx.Status + " with " + tx.Items.Count + " items");
        Check(tx.Items.Select(i => i.Kind + i.Amount).SequenceEqual(SimulatedRewards.For(run, 12).Select(r => r.Kind + r.Amount)), "ledger items differ from the chest table");
        var sink = new SandboxSink();
        long g0 = sink.Gold, d0 = sink.Dust; int p0 = sink.Packs;
        ledger.Process(sink);
        Check(sink.Grants == 1 && tx.Status == "Claimed" && tx.Verified == "VERIFIED", "first process: grants " + sink.Grants + " " + tx.Status + " " + tx.Verified);
        Check(sink.Gold == g0 + tx.Total("Gold") && sink.Dust == d0 + tx.Total("Dust") && sink.Packs == p0 + tx.Total("Pack"), "balances not updated");
        ledger.Process(sink);
        Check(ledger.Record(run, 12, "MAGE") == tx && ledger.Data.Transactions.Count == 1, "a second record created a second transaction");
        var reopened = new DuelsRewardLedger(folder);       // restart
        reopened.Process(sink);
        Check(reopened.Record(run, 12, "MAGE").Status == "Claimed", "claimed status lost on reopening");
        Check(sink.Grants == 1, "the chest was granted " + sink.Grants + " times");
    }

    static void LedgerFailure()
    {
        string folder = Work("ledger-2"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var ledger = new DuelsRewardLedger(folder);
        var tx = ledger.Record(FinishedRun("r2", 3, 3), 12, "MAGE");
        var sink = new SandboxSink { FailWith = "disk full" };
        long g0 = sink.Gold;
        ledger.Process(sink);
        Check(tx.Status == "Pending" && tx.Attempts == 1 && tx.Error == "disk full", "after 1 failure: " + tx.Status + " " + tx.Attempts);
        ledger.Process(sink); ledger.Process(sink);
        Check(tx.Status == "Failed" && tx.Attempts == 3, "after 3 failures: " + tx.Status + " " + tx.Attempts);
        ledger.Process(sink);
        Check(tx.Attempts == 3 && sink.Gold == g0 && sink.Grants == 0, "a failed reward granted something or kept retrying");
        var unsupported = new RewardTransaction { Id = "X", RunId = "x", Status = "Pending" };
        unsupported.Items.Add(new RewardItem { Kind = "Ticket", Amount = 1 });
        Check(new SoloStoneProfileSink(null) != null, "sink type");
        Check(unsupported.Describe() == "1 Ticket", "describe");
    }

    static void LedgerRecovery()
    {
        string folder = Work("ledger-3"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var ledger = new DuelsRewardLedger(folder);
        var landed = ledger.Record(FinishedRun("r3", 12, 1), 12, "MAGE");
        var lost = ledger.Record(FinishedRun("r4", 1, 3), 12, "MAGE");
        var sink = new SandboxSink();
        // the game closed after the profile commit of r3 (balances include it) and before the commit of r4
        landed.Status = "Committing"; landed.Profile = "sandbox"; landed.GoldBefore = sink.Gold; landed.DustBefore = sink.Dust; landed.PacksBefore = sink.Packs;
        sink.Gold += landed.Total("Gold"); sink.Dust += landed.Total("Dust"); sink.Packs += landed.Total("Pack");
        ledger.Save();
        var reopened = new DuelsRewardLedger(folder);
        var r4 = reopened.Find("r4");
        r4.Status = "Committing"; r4.Profile = "sandbox"; r4.GoldBefore = sink.Gold; r4.DustBefore = sink.Dust; r4.PacksBefore = sink.Packs;
        reopened.Process(sink);
        Check(reopened.Find("r3").Status == "Claimed" && reopened.Find("r3").Verified.StartsWith("VERIFIED after a restart"), "r3: " + reopened.Find("r3").Status);
        Check(r4.Status == "Claimed" && sink.Grants == 1, "r4: " + r4.Status + ", grants " + sink.Grants + " (expected exactly one: r4's retry)");
        // balances that match neither: never retried
        var odd = reopened.Record(FinishedRun("r5", 5, 3), 12, "MAGE");
        odd.Status = "Committing"; odd.Profile = "sandbox"; odd.GoldBefore = sink.Gold - 7; odd.DustBefore = sink.Dust; odd.PacksBefore = sink.Packs;
        reopened.Process(sink);
        Check(odd.Status == "NeedsReview" && sink.Grants == 1, "ambiguous recovery: " + odd.Status + ", grants " + sink.Grants);
    }

    static void LedgerIgnoredAndMastery()
    {
        string folder = Work("ledger-4"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var ledger = new DuelsRewardLedger(folder);
        var run = FinishedRun("r6", 9, 3); run.DebugTainted = "Debug Mode added PVPDR_X";
        var tx = ledger.Record(run, 12, "MAGE");
        var sink = new SandboxSink();
        ledger.Process(sink);
        Check(tx.Status == "Ignored" && sink.Grants == 0, "tainted run: " + tx.Status + ", grants " + sink.Grants);
        Check(ledger.CreditMastery("p", "m1", new[] { "CS2_029", "CS2_029", "EX1_559" }, 5, "r6"), "first credit refused");
        Check(!ledger.CreditMastery("p", "m1", new[] { "CS2_029" }, 5, "r6"), "the same match was credited twice");
        Check(ledger.CreditMastery("p", "m2", new[] { "CS2_029" }, 5, "r6"), "second match refused");
        var reopened = new DuelsRewardLedger(folder);
        Check(reopened.Points("p", "CS2_029").Points == 10 && reopened.Points("p", "CS2_029").Wins == 2 && reopened.Points("p", "EX1_559").Points == 5, "points after reopening: " + reopened.Points("p", "CS2_029").Points);
        Check(!reopened.CreditMastery("p", "m2", new[] { "CS2_029" }, 5, "r6"), "credit replayed after a restart");
    }

    static void MasteryEligibility()
    {
        var hosts = new HashSet<string>(ContentRegistry.CustomNames.Keys);
        foreach (var d in CustomTreasures.Defs) hosts.Add(d.Host);
        foreach (var d in CustomActiveTreasures.Defs) hosts.Add(d.Host);
        Check(hosts.Count >= 64, "custom hosts known: " + hosts.Count);
        var token = SabberStoneCore.Model.Cards.All.First(c => !c.Collectible && c.Type == SabberStoneCore.Enums.CardType.MINION);
        var deck = new List<string> { "CS2_029", "CS2_029", CustomActiveTreasures.Defs[0].Host, CustomTreasures.Defs[0].Host, "PVPDR_GUEST_Diablot6s4", token.Id, "NOT_A_CARD", "EX1_559" };
        var cards = DuelsMasteryRules.Cards(deck, hosts);
        Check(cards.SequenceEqual(new[] { "CS2_029", "EX1_559" }), "mastery cards: " + string.Join(",", cards.ToArray()));
        Check(DuelsMasteryRules.WinProblem("Won", false, 4) == null && DuelsMasteryRules.WinProblem("Won", false, 3) != null
            && DuelsMasteryRules.WinProblem("Lost", false, 9) != null && DuelsMasteryRules.WinProblem("Won", true, 9) != null, "win rule");
    }

    // ---- the real SoloStone profile on a temporary save ---------------------------------------------------------------

    static string TempProfilePath(string name)
    {
        string dir = Work("profile-" + name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "profile.xml");
    }

    /// <summary>A real LocalProfile with SoloStone's automatic backups OFF (private ctor path, snapshot=false, backups=false).</summary>
    static object OpenProfile(string path)
    {
        var t = SoloStoneProfileSink.ProfileType;
        Check(t != null, "SoloStone.Plugin LocalProfile type not found");
        var ctor = t.GetConstructor(AllFlags, null, new[] { typeof(string), typeof(bool), typeof(bool) }, null);
        Check(ctor != null, "LocalProfile(string, bool, bool) not found");
        try { return ctor.Invoke(new object[] { path, false, false }); }
        catch (TargetInvocationException e) { throw e.GetBaseException(); }
    }

    static void Close(object profile) { ((IDisposable)profile).Dispose(); }

    static void RealProfileChest()
    {
        string path = TempProfilePath("chest");
        var profile = OpenProfile(path);
        var sink = new SoloStoneProfileSink(profile);
        long g0, d0; int p0; string why;
        Check(sink.Read(out g0, out d0, out p0, out why), "read: " + why);
        string folder = Work("ledger-real"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var ledger = new DuelsRewardLedger(folder);
        var tx = ledger.Record(FinishedRun("real1", 12, 2), 12, "MAGE");
        ledger.Process(sink);
        Check(tx.Status == "Claimed" && tx.Verified == "VERIFIED", "real chest: " + tx.Status + " " + tx.Verified + " " + tx.Error);
        Check(tx.Items.Where(i => i.Kind == "Pack").All(i => !string.IsNullOrEmpty(i.Detail)), "pack type not recorded");
        Close(profile);
        var reopened = OpenProfile(path);                    // SoloStone re-validates the whole file on load
        long g1, d1; int p1;
        new SoloStoneProfileSink(reopened).Read(out g1, out d1, out p1, out why);
        Check(g1 == g0 + tx.Total("Gold") && d1 == d0 + tx.Total("Dust") && p1 == p0 + tx.Total("Pack"), "after reopening: gold " + g0 + "->" + g1 + " dust " + d0 + "->" + d1 + " packs " + p0 + "->" + p1);
        ledger.Process(new SoloStoneProfileSink(reopened));
        long g2, d2; int p2; new SoloStoneProfileSink(reopened).Read(out g2, out d2, out p2, out why);
        Check(g2 == g1 && p2 == p1, "a claimed chest was granted again");
        rewardReport.AppendLine("- real profile chest: " + tx.Describe() + "; gold " + g0 + "->" + g1 + ", dust " + d0 + "->" + d1 + ", packs " + p0 + "->" + p1 + " (reopened and valid)");
        Close(reopened);
    }

    /// <summary>Begins and settles one SoloStone Casual match on a loaner slot (the path a Duels match takes).</summary>
    static object SettleOne(object profile, string slot, string result, int turns, bool debugFlag)
    {
        var t = SoloStoneProfileSink.ProfileType;
        var recordType = SoloStoneProfileSink.SoloType("LocalMatchRecord");
        var actionType = typeof(Action<>).MakeGenericType(recordType);
        var begin = t.GetMethods(AllFlags).First(m => m.Name == "BeginLaunch" && m.GetParameters().Length == 4);
        var noop = Delegate.CreateDelegate(actionType, typeof(DuelsTests).GetMethod("IgnoreRecord", AllFlags).MakeGenericMethod(recordType));
        object record;
        try { record = begin.Invoke(profile, new object[] { slot, "Duels opponent", 7, noop }); }
        catch (TargetInvocationException e) { throw e.GetBaseException(); }
        string id = (string)SoloStoneProfileSink.F(record, "Id");
        t.GetMethod("MarkStarted", AllFlags).Invoke(profile, new object[] { id, null });
        if (debugFlag) SoloStoneProfileSink.SetF(SoloStoneProfileSink.F(SoloStoneProfileSink.F(profile, "data"), "Pending"), "DebugScenario", true);   // DuelsProgression.BeforeSettle's gate
        var settle = t.GetMethods(AllFlags).First(m => m.Name == "Settle" && m.IsPublic);
        var args = settle.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        args[0] = id; args[1] = result; args[2] = turns; args[3] = false;
        try { return settle.Invoke(profile, args); }
        catch (TargetInvocationException e) { throw e.GetBaseException(); }
    }

    static void IgnoreRecord<T>(T record) { }

    static string AnySlot(out string hero)
    {
        var keys = (IEnumerable)SoloStoneProfileSink.SoloType("NativeUIProjection").GetField("PlayerLoanerKeys", AllFlags).GetValue(null);
        var get = SoloStoneProfileSink.SoloType("LocalDecks").GetMethod("Get", AllFlags, null, new[] { typeof(string) }, null);
        foreach (string k in keys)
        {
            var d = get.Invoke(null, new object[] { k });
            hero = d == null ? null : (string)SoloStoneProfileSink.F(d, "Hero");
            if (hero != null) return k;
        }
        hero = null; return null;
    }

    static void RealProfileSettlement()
    {
        string path = TempProfilePath("settle");
        var profile = OpenProfile(path);
        string hero; string slot = AnySlot(out hero);
        Check(slot != null, "no loaner slot with a hero");
        var settled = SettleOne(profile, slot, "Won", 8, false);
        var f = new Func<string, object>(n => SoloStoneProfileSink.F(settled, n));
        Check((string)f("DeckHero") == hero, "deck hero " + f("DeckHero") + " != slot hero " + hero);
        Check((int?)f("ClassXpAfter") > (int?)f("ClassXpBefore"), "no class XP: " + f("ClassXpBefore") + " -> " + f("ClassXpAfter"));
        var sink = new SoloStoneProfileSink(profile);
        Check(sink.SettledMatch((string)f("Id")) != null, "settled match not in the history");
        int matches = ((IList)SoloStoneProfileSink.F(sink.Data, "Matches")).Count;
        // the gate Duels uses for unsettled matches: SoloStone drops the record, nothing moves
        t_ack(profile, (string)f("Id"));
        long g0, d0; int p0; string why; sink.Read(out g0, out d0, out p0, out why);
        SettleOne(profile, slot, "Won", 8, true);
        long g1, d1; int p1; sink.Read(out g1, out d1, out p1, out why);
        Check(((IList)SoloStoneProfileSink.F(sink.Data, "Matches")).Count == matches && g1 == g0 && p1 == p0, "a debug-flagged record settled (matches/gold/packs changed)");
        Close(profile);
        var reopened = OpenProfile(path);
        var xp = reopened.GetType().GetProperty("ClassXp").GetValue(reopened, null) as IEnumerable;
        int stored = -1;
        foreach (var row in xp) if ((string)row.GetType().GetProperty("Key").GetValue(row, null) == hero) stored = (int)row.GetType().GetProperty("Value").GetValue(row, null);
        Check(stored == (int?)f("ClassXpAfter"), "class XP after reopening " + stored + " != " + f("ClassXpAfter"));
        rewardReport.AppendLine("- real profile settlement: " + hero + " class XP " + f("ClassXpBefore") + " -> " + f("ClassXpAfter") + ", gold +" + f("Gold") + "; debug-flagged record dropped");
        Close(reopened);
    }

    static void t_ack(object profile, string id)
    {
        try { SoloStoneProfileSink.ProfileType.GetMethod("AcknowledgeRewardPresentation", AllFlags).Invoke(profile, new object[] { id }); }
        catch (TargetInvocationException e) { throw e.GetBaseException(); }
    }

    static void RealProfileMastery()
    {
        string path = TempProfilePath("mastery");
        var profile = OpenProfile(path);
        string hero; string slot = AnySlot(out hero);
        var settled = SettleOne(profile, slot, "Won", 8, false);
        string matchId = (string)SoloStoneProfileSink.F(settled, "Id");
        t_ack(profile, matchId);
        var sink = new SoloStoneProfileSink(profile);
        // a common collectible card with a golden tier
        string card = SabberStoneCore.Model.Cards.All.Where(c => c.Collectible && c.Rarity == SabberStoneCore.Enums.Rarity.COMMON && c.Type == SabberStoneCore.Enums.CardType.MINION)
            .Select(c => c.Id).First(id => SoloStoneProfileSink.Tiers(id, 0).Any(x => x.Premium == 1));
        int threshold = SoloStoneProfileSink.Tiers(card, 0).First(x => x.Premium == 1).Threshold;
        var below = sink.GrantMastery(matchId, new Dictionary<string, int> { { card, threshold - 1 } }, new Dictionary<string, int> { { card, 1 } });
        Check(below.Count == 0, "a tier was granted below its threshold: " + string.Join(",", below.ToArray()));
        var granted = sink.GrantMastery(matchId, new Dictionary<string, int> { { card, threshold } }, new Dictionary<string, int> { { card, 3 } });
        Check(granted.Count == 1 && granted[0].StartsWith(card + " Golden"), "golden unlock: " + string.Join(",", granted.ToArray()));
        Check(sink.ClaimedTiers().Contains(card + ":1"), "mastery ledger row missing");
        int golden = 0;
        foreach (var row in (IEnumerable)SoloStoneProfileSink.F(sink.Data, "PremiumCollection"))
            if ((string)SoloStoneProfileSink.F(row, "Id") == card && (int)SoloStoneProfileSink.F(row, "Premium") == 1) golden = (int)SoloStoneProfileSink.F(row, "Count");
        Check(golden >= 1, "no golden copy in the collection");
        Check(sink.GrantMastery(matchId, new Dictionary<string, int> { { card, threshold + 50 } }, new Dictionary<string, int> { { card, 9 } }).Count(g => g.Contains("Golden")) == 0, "golden granted twice");
        Close(profile);
        var reopened = OpenProfile(path);                    // SoloStone's LocalCardMastery.Validate runs on load
        var again = new SoloStoneProfileSink(reopened);
        Check(again.ClaimedTiers().Contains(card + ":1"), "unlock lost after reopening");
        rewardReport.AppendLine("- real profile mastery: " + card + " golden x" + golden + " at " + threshold + " points (reloaded valid)");
        Close(reopened);
    }
}
