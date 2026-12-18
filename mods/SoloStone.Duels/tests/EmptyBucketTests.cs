using System;
using System.Collections.Generic;
using System.Linq;
using SoloStoneMods.Duels.Core;

/// <summary>0.29.1: one mandatory empty bucket from 4 wins, bucket rerolls (own state), Fabled once per run, save safety.</summary>
public static partial class DuelsTests
{
    static void RunEmptyBucketTests()
    {
        Run("buckets 0.29.1: empty buckets per win count (0-3 wins: none; 4-12 wins: exactly one, 3 choices, random position, legal cards)", EmptyByWins, null);
        Run("buckets 0.29.1: the empty bucket is selectable, adds no cards and the run continues; a normal bucket adds exactly its cards", EmptySelectable, null);
        Run("buckets 0.29.1: bucket reroll keeps exactly one empty bucket at 4+ wins, adds no cards, is spent once and survives a restart; treasure rerolls are separate", BucketReroll, null);
        Run("buckets 0.29.1: Fabled stays once per run through rerolls; with a Fabled bucket the screen is Fabled + normal + empty", FabledWithEmpty, null);
        Run("buckets 0.29.1: thin pools never get a second empty bucket; a committed pre-0.29.1 offer is kept on load", EmptyEdgeCases, null);
    }

    static RunManager BucketRun(string folder, long seed, int wins)
    {
        var m = ReadyRun(folder, seed);
        m.Current.Wins = wins;
        return m;
    }

    static void EmptyByWins()
    {
        var positions = new HashSet<int>();
        int screens = 0;
        for (int w = 0; w <= 12; w++)
            for (int s = 0; s < 4; s++)
            {
                var m = BucketRun(Work("empty-w" + (s % 2)), 740 + s, w);
                var o = m.Rewards.Buckets(m.Current, w + 1, 9100 + w * 13 + s);
                screens++;
                Check(o.Buckets.Count == 3, w + " wins: " + o.Buckets.Count + " buckets");
                int empty = o.Buckets.Count(RewardGenerator.IsEmptyBucket);
                Check(empty == (w >= 4 ? 1 : 0), w + " wins, seed " + s + ": " + empty + " empty buckets");
                if (empty == 1) { positions.Add(o.Buckets.FindIndex(RewardGenerator.IsEmptyBucket)); Check(o.Buckets.First(RewardGenerator.IsEmptyBucket).Cards.Count == 0, "the empty bucket has cards"); }
                foreach (var b in o.Buckets.Where(b => !RewardGenerator.IsEmptyBucket(b)))
                {
                    Check(b.Cards.Count > 0, w + " wins: a normal bucket without cards (" + b.Title + ")");
                    foreach (var c in b.Cards)
                    {
                        Check(SabberStoneCore.Model.Cards.FromId(c) != null, "unknown card " + c);
                        string why = pool.Ineligible(c, m.Current.HeroClasses);
                        Check(why == null || b.Category == "Fabled", c + " is not eligible: " + why);
                    }
                }
            }
        Check(positions.Count == 3, "the empty bucket only appeared in positions " + string.Join(",", positions.Select(p => p.ToString()).ToArray()));
        rewardReport.AppendLine("- empty buckets: " + screens + " screens over 0-12 wins; positions used " + string.Join(",", positions.OrderBy(p => p).Select(p => p.ToString()).ToArray()));
    }

    /// <summary>Plays wins until the run has 'wins' wins, taking reward index 0 each time; returns at the bucket offer of the last win.</summary>
    static RunManager WinTo(string folder, long seed, int wins)
    {
        var m = ReadyRun(folder, seed);
        while (m.Current.Wins < wins)
        {
            m.MarkMatchStarted(m.PrepareMatch());
            m.RecordResult("WON");
            if (m.Current.Wins == wins) break;
            while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
        }
        while (m.Current.Phase == RunPhase.Reward && m.CurrentOffer.Kind != "Bucket") m.ChooseReward(0);
        Check(m.Current.Phase == RunPhase.Reward && m.CurrentOffer.Kind == "Bucket", "no bucket offer at " + wins + " wins (" + m.Current.Phase + ")");
        return m;
    }

    static void EmptySelectable()
    {
        var m = WinTo(Work("empty-pick"), 751, 4);
        var o = m.CurrentOffer;
        int at = o.Buckets.FindIndex(RewardGenerator.IsEmptyBucket);
        Check(at >= 0 && o.Buckets.Count(RewardGenerator.IsEmptyBucket) == 1, "no single empty bucket at 4 wins");
        int deck = m.Current.Deck.Count;
        string why;
        Check(m.ChooseReward(at, "Bucket", o.Round, out why), "empty bucket refused: " + why);
        Check(m.Current.Deck.Count == deck, "the empty bucket added " + (m.Current.Deck.Count - deck) + " cards");
        Check(m.Current.Phase == RunPhase.Ready && m.Current.NextOpponent != null, "the run did not continue (" + m.Current.Phase + ")");
        Check(m.Current.RewardHistory.Last().CardsAdded.Count == 0, "reward history lists cards for the empty bucket");
        var n = WinTo(Work("empty-normal"), 752, 4);
        var no = n.CurrentOffer;
        int pick = no.Buckets.FindIndex(b => !RewardGenerator.IsEmptyBucket(b));
        var cards = new List<string>(no.Buckets[pick].Cards);
        int before = n.Current.Deck.Count;
        n.ChooseReward(pick);
        Check(n.Current.Deck.Count == before + cards.Count && cards.All(c => n.Current.Deck.Contains(c)), "a normal bucket did not add exactly its cards");
    }

    static void BucketReroll()
    {
        string folder = Work("bucket-reroll");
        var m = ReadyRun(folder, 761);
        // reach round 4 (wins 3 -> 4th win: an Active treasure offer, then the bucket offer)
        while (m.Current.Wins < 4)
        {
            m.MarkMatchStarted(m.PrepareMatch());
            m.RecordResult("WON");
            if (m.Current.Wins == 4) break;
            while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
        }
        Check(m.CurrentOffer != null && m.CurrentOffer.Kind == "Active", "round 4 starts with " + (m.CurrentOffer == null ? "nothing" : m.CurrentOffer.Kind));
        Check(m.RerollTreasures(m.CurrentOffer.Round, "Active") == null, "treasure reroll refused");
        m.ChooseReward(0);
        var o = m.CurrentOffer;
        Check(o.Kind == "Bucket" && o.RerollsUsed == 0 && m.RerollsLeft == 1, "the treasure reroll touched the bucket offer (used " + o.RerollsUsed + ", left " + m.RerollsLeft + ")");
        var deck = new List<string>(m.Current.Deck);
        var before = o.Buckets.Select(b => string.Join("|", b.Cards.OrderBy(c => c).ToArray())).OrderBy(s => s).ToList();
        string why = m.RerollBuckets(o.Round);
        Check(why == null, "bucket reroll refused: " + why);
        var after = m.CurrentOffer;
        Check(after.Buckets.Count == 3 && after.Buckets.Count(RewardGenerator.IsEmptyBucket) == 1, "after the reroll: " + after.Buckets.Count + " buckets, " + after.Buckets.Count(RewardGenerator.IsEmptyBucket) + " empty");
        Check(!after.Buckets.Select(b => string.Join("|", b.Cards.OrderBy(c => c).ToArray())).OrderBy(s => s).SequenceEqual(before), "the reroll repeated the same buckets");
        Check(m.Current.Deck.SequenceEqual(deck), "the reroll changed the deck");
        Check(after.OriginalBuckets != null && after.OriginalBuckets.Count == 3 && after.RerollsUsed == 1 && m.RerollsLeft == 0, "reroll state not recorded");
        Check(m.RerollBuckets(after.Round) != null, "a second bucket reroll was allowed");
        Check(m.RerollTreasures(after.Round, "Active") != null, "a treasure reroll was accepted on a bucket offer");
        var shown = after.Buckets.Select(b => b.Title + ":" + string.Join("|", b.Cards.ToArray())).ToList();
        var again = Reopen(folder); again.LoadCurrent();
        Check(again.CurrentOffer.Buckets.Select(b => b.Title + ":" + string.Join("|", b.Cards.ToArray())).SequenceEqual(shown), "rerolled buckets changed after a restart");
        Check(again.RerollsLeft == 0 && again.RerollBuckets(after.Round) != null, "the spent bucket reroll came back after a restart");
        string w2;
        Check(again.ChooseReward(0, "Bucket", after.Round, out w2), "choice after restart refused: " + w2);
        Check(again.RerollBuckets(after.Round) != null, "a reroll was accepted after the reward was taken");
    }

    static void FabledWithEmpty()
    {
        // Fabled already offered this run: no generated or rerolled screen brings it back
        for (int s = 0; s < 12; s++)
        {
            var m = BucketRun(Work("fabled-" + (s % 2)), 770 + s, 6);
            m.Current.FabledBucketOffered = true;
            var o = m.Rewards.Buckets(m.Current, 7, 9300 + s);
            Check(!o.Buckets.Any(b => b.Category == "Fabled"), "a second Fabled bucket (seed " + s + ")");
            Check(o.Buckets.Count(RewardGenerator.IsEmptyBucket) == 1, "seed " + s + ": not exactly one empty bucket");
        }
        // a screen with a Fabled bucket at 4+ wins: the empty bucket never replaces the Fabled one
        var r = BucketRun(Work("fabled-x"), 781, 5);
        for (int s = 0; s < 6; s++)
        {
            var offer = new RewardOffer { Kind = "Bucket", Round = 6, Seed = 50 + s };
            offer.Buckets.Add(new Bucket { Theme = "Fabled:", Category = "Fabled", Title = "Fabled", Cards = new List<string> { "CS2_029" } });
            offer.Buckets.Add(new Bucket { Theme = "A:", Category = "Archetype", Title = "A", Cards = new List<string> { "CS2_024" } });
            offer.Buckets.Add(new Bucket { Theme = "B:", Category = "Support", Title = "B", Cards = new List<string> { "CS2_023" } });
            r.Rewards.EnforceEmptyRule(r.Current, offer, 6, 50 + s);
            Check(offer.Buckets.Count == 3 && offer.Buckets.Count(b => b.Category == "Fabled") == 1 && offer.Buckets.Count(RewardGenerator.IsEmptyBucket) == 1,
                "Fabled screen: " + string.Join(",", offer.Buckets.Select(b => b.Category).ToArray()));
        }
    }

    static void EmptyEdgeCases()
    {
        var m = BucketRun(Work("empty-edge"), 791, 6);
        // two normal buckets only (thin pool): the empty bucket is added, not a second one later
        var thin = new RewardOffer { Kind = "Bucket", Round = 7, Seed = 1 };
        thin.Buckets.Add(new Bucket { Category = "Core", Title = "A", Cards = new List<string> { "CS2_024" } });
        thin.Buckets.Add(new Bucket { Category = "Core", Title = "B", Cards = new List<string> { "CS2_023" } });
        m.Rewards.EnforceEmptyRule(m.Current, thin, 7, 1);
        Check(thin.Buckets.Count == 3 && thin.Buckets.Count(RewardGenerator.IsEmptyBucket) == 1, "thin pool: " + thin.Buckets.Count + " buckets");
        m.Rewards.EnforceEmptyRule(m.Current, thin, 7, 1);
        Check(thin.Buckets.Count == 3 && thin.Buckets.Count(RewardGenerator.IsEmptyBucket) == 1, "enforcing twice changed the screen");
        // one normal bucket: no loot screen rather than two empty choices
        var one = new RewardOffer { Kind = "Bucket", Round = 7, Seed = 2 };
        one.Buckets.Add(new Bucket { Category = "Core", Title = "A", Cards = new List<string> { "CS2_024" } });
        m.Rewards.EnforceEmptyRule(m.Current, one, 7, 2);
        Check(one.Buckets.Count(RewardGenerator.IsEmptyBucket) == 0, "an empty bucket was added beside a single normal bucket");
        // below 4 wins a stray empty bucket is removed
        m.Current.Wins = 2;
        var early = new RewardOffer { Kind = "Bucket", Round = 3, Seed = 3 };
        early.Buckets.Add(new Bucket { Category = "Empty", Title = "E", LabelCardId = SoloStoneMods.Duels.Core.Buckets.BucketLabels.Empty });
        early.Buckets.Add(new Bucket { Category = "Core", Title = "A", Cards = new List<string> { "CS2_024" } });
        m.Rewards.EnforceEmptyRule(m.Current, early, 3, 3);
        Check(!early.Buckets.Any(RewardGenerator.IsEmptyBucket), "an empty bucket survived below 4 wins");
        // a committed offer saved by 0.29.0 (5 wins, no empty bucket) is kept as it was
        string folder = Work("empty-migrate");
        var s = WinTo(folder, 792, 5);
        var committed = s.CurrentOffer;
        committed.Buckets.RemoveAll(RewardGenerator.IsEmptyBucket);
        while (committed.Buckets.Count < 3) committed.Buckets.Add(new Bucket { Category = "Core", Title = "Old " + committed.Buckets.Count, Cards = new List<string> { "CS2_024" } });
        var titles = committed.Buckets.Select(b => b.Title).ToList();
        s.Store.Save(s.Current);
        var re = Reopen(folder); re.LoadCurrent();
        Check(re.CurrentOffer.Buckets.Select(b => b.Title).SequenceEqual(titles), "a committed offer was replaced on load");
    }
}
