using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Opponents;
using SoloStoneMods.Duels.Engine;

/// <summary>0.31.1: buckets follow the treasure of their round, rebuilt offers count once, bot packages and profiles, kept runs.</summary>
public static partial class DuelsTests
{
    static void RunRewardOrderTests()
    {
        Run("rewards 0.31.1: the bucket offer is built after the treasure of its round (it depends on the choice), once, deterministic, saved", BucketsFollowTreasure, null);
        Run("rewards 0.31.1: a 0.31.0 save with both offers pending keeps its bucket offer; rounds without a treasure are unchanged", OldPendingOffers, null);
        Run("rewards 0.31.1: an incomplete offer rebuilt on load keeps spent rerolls and counts once in the history and counters", RebuiltOfferCountsOnce, null);
        Run("opponents 0.31.1: the build package follows a passive at once; archetype profiles are cached by their key cards", BotPackage, null);
        Run("saves 0.31.1: a run that needs a disabled expansion is kept (not quarantined), a new run is possible, it continues later", HeldRun, null);
    }

    static string OfferKey(RewardOffer o) { return string.Join("/", o.Buckets.Select(b => b.Title + ":" + string.Join(",", b.Cards.ToArray())).ToArray()); }

    static RunManager AtRound(string folder, long seed, int round)
    {
        OpponentGenerator.VirtualSettings = null;
        var m = ReadyRun(folder, seed);
        for (int r = 1; r <= round; r++)
        {
            m.MarkMatchStarted(m.PrepareMatch());
            m.RecordResult("WON");
            if (r < round) while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
        }
        return m;
    }

    static void BucketsFollowTreasure()
    {
        int differ = 0, pairs = 0;
        foreach (int round in new[] { 1, 2, 3, 4 })
            for (int s = 0; s < 3; s++)
            {
                var keys = new List<string>();
                for (int choice = 0; choice < 3; choice++)
                {
                    string folder = Work("order-" + round + "-" + s + "-" + choice);
                    var m = AtRound(folder, 4100 + s, round);
                    Check(m.CurrentOffer.Kind != "Bucket" && m.Current.PendingOffers.Count == 1 && m.Current.BucketDue == round, "round " + round + ": " + m.CurrentOffer.Kind + " due " + m.Current.BucketDue);
                    Check(!m.Current.BucketOffers.Any(b => b.Round == round), "the bucket offer already exists");
                    // a restart before the choice loses nothing
                    var re = Reopen(folder); re.LoadCurrent();
                    Check(re.Current.BucketDue == round && re.CurrentOffer.Treasures.SequenceEqual(m.CurrentOffer.Treasures), "restart before the treasure choice");
                    if (choice == 0 && round >= 2) Check(re.RerollTreasures(round, re.CurrentOffer.Kind) == null && re.Current.BucketDue == round, "a treasure reroll lost the bucket offer");
                    re = Reopen(folder); re.LoadCurrent();
                    re.ChooseReward(choice);
                    Check(re.Current.Phase == RunPhase.Reward && re.CurrentOffer.Kind == "Bucket" && re.CurrentOffer.Round == round && re.CurrentOffer.Buckets.Count == 3 && re.Current.BucketDue == 0 && re.Current.PendingOffers.Count == 1, "no bucket offer after the treasure");
                    string key = OfferKey(re.CurrentOffer);
                    keys.Add(key);
                    var again = Reopen(folder); again.LoadCurrent();
                    Check(OfferKey(again.CurrentOffer) == key && again.Current.BucketOffers.Count(b => b.Round == round) == 3, "the offer changed or was recorded twice after a restart");
                    // the same choice gives the same offer
                    var copy = MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(re.Current));
                    copy.BucketOffers.RemoveAll(b => b.Round == round);
                    int deck = again.Current.Deck.Count;
                    again.ChooseReward(0);
                    Check(again.Current.Phase == RunPhase.Ready && again.Current.PendingOffers.Count == 0 && again.Current.Deck.Count >= deck, "the run did not continue");
                    if (choice == 0 && round >= 2) break;   // its treasures were rerolled: not comparable with the other choices
                }
                for (int i = 1; i < keys.Count; i++) { pairs++; if (keys[i] != keys[0]) differ++; }
                if (round == 1 && s == 0)
                {
                    var a = AtRound(Work("order-d1"), 4100, 1); var b = AtRound(Work("order-d2"), 4100, 1);
                    a.ChooseReward(1); b.ChooseReward(1);
                    Check(OfferKey(a.CurrentOffer) == OfferKey(b.CurrentOffer), "the same run and choice gave two offers");
                }
            }
        // round 1 and 3 passives with different texts change the profile: at least some offers must differ
        Check(pairs >= 4 && differ >= 1, "the bucket offer never depends on the treasure (" + differ + " of " + pairs + " pairs differ)");
        Console.WriteLine("  bucket offers after the treasure: " + differ + " of " + pairs + " pairs of choices differ");
        // Chef deck: an Active that breaks the condition (forced by hand) frees the buckets, a safe one keeps them
        var chef = CondRun("DRUID", CondDeck("chef", 3, true), 1, null);
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        var bigActive = new[] { "Active1", "Active2" }.SelectMany(registry.TreasurePool).Where(registry.IsPlayable).First(t => EngineCards.Get(t).Cost > 3);
        var safeOffer = gen.Buckets(chef, 2, 5); chef.ActiveTreasures.Add(bigActive); var freeOffer = gen.Buckets(chef, 2, 5);
        Check(safeOffer.Buckets.SelectMany(b => b.Cards).Select(pool.Get).All(c => c == null || c.Cost <= 3) && freeOffer.Buckets.SelectMany(b => b.Cards).Select(pool.Get).Any(c => c != null && c.Cost > 3), "the taken Active does not reach the bucket offer");
    }

    static void OldPendingOffers()
    {
        string folder = Work("order-old");
        var m = AtRound(folder, 4200, 2);
        Check(m.CurrentOffer.Kind == "Active", "setup");
        // as 0.31.0 saved it: both offers, nothing due
        var old = m.Rewards.Buckets(m.Current, 2, DuelsRandom.For(m.Current.Seed, "reward", 2).Next(int.MaxValue));
        m.Current.PendingOffers.Add(old); m.Current.BucketDue = 0;
        m.Store.Save(m.Current);
        string key = OfferKey(old);
        var re = Reopen(folder); re.LoadCurrent();
        re.ChooseReward(0);
        Check(re.CurrentOffer.Kind == "Bucket" && OfferKey(re.CurrentOffer) == key, "the saved bucket offer was replaced");
        re.ChooseReward(0);
        Check(re.Current.Phase == RunPhase.Ready, "run did not continue");
        // a save without the field
        string json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(re.Store.CurrentPath), "\"BucketDue\"\\s*:\\s*0\\s*,", "");
        File.WriteAllText(re.Store.CurrentPath, json);
        var plain = Reopen(folder); Check(plain.LoadCurrent() != null && plain.Current.BucketDue == 0, "a save without BucketDue does not load");
        // round 6 has no treasure: buckets at once, the same as the generator gives for the state after the match
        var six = AtRound(Work("order-six"), 4201, 6);
        Check(six.CurrentOffer.Kind == "Bucket" && six.Current.BucketDue == 0, "round 6: " + six.CurrentOffer.Kind);
    }

    static void RebuiltOfferCountsOnce()
    {
        string folder = Work("order-rebuild");
        var m = AtRound(folder, 4300, 6);
        Check(m.CurrentOffer.Kind == "Bucket" && m.RerollBuckets(6) == null && m.RerollsLeft == 0, "setup");
        int history = m.Current.BucketHistory.Count, empties = m.Current.EmptyBucketsOffered, boom = m.Current.LegendaryBoomOffers; bool fabled = m.Current.FabledBucketOffered;
        int offered = m.Current.BucketOffers.Count;
        m.CurrentOffer.Buckets.RemoveAt(2);                                        // the 0.6.0 state
        bool emptyLost = !m.CurrentOffer.Buckets.Any(RewardGenerator.IsEmptyBucket);
        m.Store.Save(m.Current);
        var re = Reopen(folder); re.LoadCurrent();
        Check(re.CurrentOffer.Buckets.Count == 3, "not rebuilt");
        Check(re.RerollsLeft == 0 && re.CurrentOffer.RerollsUsed == 1 && re.RerollBuckets(6) != null, "the spent reroll came back (left " + re.RerollsLeft + ")");
        Check(re.Current.EmptyBucketsOffered <= empties + (emptyLost ? 1 : 0), "empty buckets counted twice: " + empties + " -> " + re.Current.EmptyBucketsOffered);
        Check(re.Current.BucketHistory.Count <= Math.Min(30, history + 2), "history grew from " + history + " to " + re.Current.BucketHistory.Count);
        Check(re.Current.LegendaryBoomOffers <= Math.Max(boom, 1) && (re.Current.FabledBucketOffered || !fabled || re.Current.FabledBucketRound == 0), "Boom / Fabled counters");
        Check(re.Current.BucketOffers.Count(b => b.Round == 6) == 3 && re.Current.BucketOffers.Count == offered, "offer records " + offered + " -> " + re.Current.BucketOffers.Count);
        var twice = Reopen(folder); twice.LoadCurrent();
        Check(OfferKey(twice.CurrentOffer) == OfferKey(re.CurrentOffer) && twice.Current.BucketHistory.Count == re.Current.BucketHistory.Count, "a second load rebuilt again");
    }

    static void BotPackage()
    {
        OppSetup("Standard");
        try
        {
            var syn = oppMm.Builder.Synergy;
            // profiles: two different key sets of one size
            var a = oppMm.Builder.Archetypes.First(x => x.KeyCards.Count >= 6);
            var p1 = syn.Archetype(a, a.KeyCards.Take(3).ToList()); var p2 = syn.Archetype(a, a.KeyCards.Skip(3).Take(3).ToList()); var p3 = syn.Archetype(a, a.KeyCards.Take(3).Reverse().ToList());
            Check(!ReferenceEquals(p1, p2), "two key sets share one cached profile");
            Check(ReferenceEquals(p1, p3), "the same key cards in another order are a second profile");
            // passives: after Advance the package equals a fresh one, and a run whose passive names a tag carries it while buckets are picked
            int withPassive = 0;
            for (int s = 0; s < 20; s++)
            {
                var vr = oppMm.Builder.Build(oppMm.Population.Players[s], OpponentGenerator.VirtualSettings.Mode, DuelsRandom.For(7000 + s, "pkg", 0), null, null);
                var start = new Dictionary<string, double>(vr.Package);
                oppMm.Simulator.Advance(vr, 3, 1, OpponentGenerator.VirtualSettings.Mode);
                Check(vr.Passives.Count == 2, "passives " + vr.Passives.Count);
                var fresh = syn.Package(vr, vr.LegalKeys);
                Check(fresh.Count == vr.Package.Count && fresh.All(kv => Math.Abs(vr.Package[kv.Key] - kv.Value) < 1e-9), "the package is not the run's own");
                if (fresh.Any(kv => !start.ContainsKey(kv.Key) || Math.Abs(start[kv.Key] - kv.Value) > 1e-9)) withPassive++;
            }
            Check(withPassive >= 3, "passives never change a package (" + withPassive + " of 20)");
            // determinism
            var left = oppMm.Builder.Build(oppMm.Population.Players[8], OpponentGenerator.VirtualSettings.Mode, DuelsRandom.For(1, "pkg", 1), null, null); oppMm.Simulator.Advance(left, 4, 1, OpponentGenerator.VirtualSettings.Mode);
            var right = oppMm.Builder.Build(oppMm.Population.Players[8], OpponentGenerator.VirtualSettings.Mode, DuelsRandom.For(1, "pkg", 1), null, null); oppMm.Simulator.Advance(right, 4, 1, OpponentGenerator.VirtualSettings.Mode);
            Check(left.Deck.SequenceEqual(right.Deck) && left.Passives.SequenceEqual(right.Passives) && left.Actives.SequenceEqual(right.Actives), "the simulated run is not deterministic");
            Console.WriteLine("  bot packages changed by a passive: " + withPassive + "/20");
        }
        finally { OppTeardown(); }
    }

    static void HeldRun()
    {
        OpponentGenerator.VirtualSettings = null;
        string folder = Work("held-" + DateTime.UtcNow.Ticks);
        var m = ReadyRun(folder, 4400);
        m.MarkMatchStarted(m.PrepareMatch()); m.RecordResult("WON");
        string id = m.Current.RunId;
        // a card of an expansion that is off: the engine without the plugin does not know this id
        m.Current.Deck.Add("TTN_999"); m.Current.Deck.Add("WW_999");
        m.Store.Save(m.Current); m.Store.Save(m.Current);                          // also the backup
        var off = Reopen(folder);
        Check(off.LoadCurrent() == null, "a run with unknown cards was loaded");
        Check(off.Store.HeldNotice != null && off.Store.HeldNotice.Contains("TITANS") && off.Store.HeldNotice.Contains("Badlands"), "notice " + off.Store.HeldNotice);
        Check(File.Exists(Path.Combine(folder, "held-" + id + ".json")) && File.Exists(Path.Combine(folder, "held-" + id + ".json.bak")) && !File.Exists(off.Store.CurrentPath) && !File.Exists(off.Store.BackupPath), "the run was not set aside");
        Check(Directory.GetFiles(folder, "*.corrupt-*").Length == 0, "the run was quarantined");
        // still off: stays aside, a new run is possible and is not overwritten by it
        var still = Reopen(folder); Check(still.LoadCurrent() == null && still.Store.HeldNotice != null, "second start");
        still.NewRun(77); string second = still.Current.RunId;
        var both = Reopen(folder); Check(both.LoadCurrent() != null && both.Current.RunId == second, "the new run was replaced by the kept one");
        both.Abandon(RetireOriginForTest());
        // "enabled again": the cards are known (here: the kept file gets known cards instead, the same check passes)
        string held = Path.Combine(folder, "held-" + id + ".json");
        File.WriteAllText(held, File.ReadAllText(held).Replace("TTN_999", filler).Replace("WW_999", filler));
        var on = Reopen(folder); var run = on.LoadCurrent();
        Check(run != null && run.RunId == id && on.Store.HeldNotice == null && !File.Exists(held) && File.Exists(on.Store.CurrentPath), "the kept run did not continue");
        Check(run.Phase == RunPhase.Reward && on.CurrentOffer != null, "the pending reward was lost: " + run.Phase);
        // a really unknown card is still refused
        on.Current.Deck.Add("XYZ_1"); on.Store.Save(on.Current);
        Check(on.Validate(on.Current) != null && !on.Validate(on.Current).StartsWith(SaveStore.Hold), "unknown card accepted or held");
        // a run whose backup is an earlier, valid state: the backup is not loaded instead of the kept run
        string f2 = Work("held2-" + DateTime.UtcNow.Ticks);
        var n = ReadyRun(f2, 4401);
        n.Store.Save(n.Current); n.Current.Deck.Add("RLK_999"); n.Store.Save(n.Current);
        var r2 = Reopen(f2); Check(r2.LoadCurrent() == null && r2.Store.HeldNotice.Contains("Lich King"), "an earlier state of the kept run was loaded");
    }

    static string RetireOriginForTest()
    {
        return typeof(RetireOrigin).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).Where(f => f.FieldType == typeof(string)).Select(f => (string)f.GetValue(null)).First(RetireOrigin.IsValid);
    }
}
