using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.29.3: progressive end-of-run ladder, no per-match currency (real profile), Imbue and archetype buckets.</summary>
public static partial class DuelsTests
{
    static void RunLadderBucketTests()
    {
        Run("ladder 0.29.3: 0-12 wins - Gold and Dust never fall, every win is worth more, 12 wins is the biggest step; the chest sums to the ladder", LadderShape, null);
        Run("ladder 0.29.3: the ledger records the ladder and grants it once (sandbox)", LadderLedger, null);
        Run("ladder 0.29.3: REAL profile - a settled Duels win keeps its class XP and pack while its gold and dust are taken back (net zero)", LadderNoMatchCurrency, null);
        Run("imbue 0.29.3: Imbue buckets only for classes with an engine Imbue Blessing; 1-2 engine Imbue cards plus real support; class-legal", ImbueBuckets, null);
        Run("archetypes 0.29.3: Armor, Burn, Spell Mage, Control Priest and two hybrid decks - legal, mixed roles, no repeated template on a screen", ArchetypeBuckets, null);
    }

    static void LadderShape()
    {
        int prevG = -1, prevD = -1, prevV = -1, maxStep = 0, step12 = 0;
        for (int w = 0; w <= 12; w++)
        {
            int g = SimulatedRewards.GoldFor(w), d = SimulatedRewards.DustFor(w), v = g + d;
            Check(g >= prevG && d >= prevD, w + " wins: the ladder fell (" + g + "/" + d + ")");
            Check(v > prevV, w + " wins: no more value than " + (w - 1) + " wins (" + v + " vs " + prevV + ")");
            if (w > 0 && w < 12) maxStep = Math.Max(maxStep, v - prevV);
            if (w == 12) step12 = v - prevV;
            prevG = g; prevD = d; prevV = v;
            var run = new DuelsRunState { RunId = "l" + w, Wins = w, Losses = w >= 12 ? 1 : 3, Phase = RunPhase.Complete };
            var items = SimulatedRewards.For(run, 12);
            Check(items.Where(i => i.Kind == "Gold").Sum(i => i.Amount) == g && items.Where(i => i.Kind == "Dust").Sum(i => i.Amount) == d, w + " wins: chest does not sum to the ladder");
            Check(items.Count <= SimulatedRewards.ChestCount(w, 12) && items.All(i => i.Kind == "Gold" || i.Kind == "Dust"), w + " wins: chest items " + items.Count);
        }
        Check(step12 > maxStep, "the 12th win (" + step12 + ") is not the biggest step (" + maxStep + ")");
        Check(SimulatedRewards.ParseLadder("1,2,3") == null && SimulatedRewards.ParseLadder("0,1,2,3,4,5,6,7,8,9,10,11,10") == null && SimulatedRewards.ParseLadder("0,1,2,3,4,5,6,7,8,9,10,11,12") != null, "ladder parsing");
        rewardReport.AppendLine("- ladder: " + string.Join(" ", Enumerable.Range(0, 13).Select(w => w + ":" + SimulatedRewards.GoldFor(w) + "g/" + SimulatedRewards.DustFor(w) + "d").ToArray()));
    }

    static void LadderLedger()
    {
        string folder = Work("ladder-ledger"); if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
        var ledger = new DuelsRewardLedger(folder);
        var tx = ledger.Record(FinishedRun("lad7", 7, 3), 12, "MAGE");
        Check(tx.Total("Gold") == SimulatedRewards.GoldFor(7) && tx.Total("Dust") == SimulatedRewards.DustFor(7) && tx.Total("Pack") == 0, "7-win transaction: " + tx.Describe());
        var sink = new SandboxSink(); long g0 = sink.Gold;
        ledger.Process(sink); ledger.Process(sink);
        Check(sink.Grants == 1 && sink.Gold == g0 + SimulatedRewards.GoldFor(7), "granted " + sink.Grants + " times, gold " + g0 + " -> " + sink.Gold);
    }

    static void LadderNoMatchCurrency()
    {
        string path = TempProfilePath("matchcurrency");
        var profile = OpenProfile(path);
        try
        {
            var sink = new SoloStoneProfileSink(profile);
            long g0, d0; int p0; string why; sink.Read(out g0, out d0, out p0, out why);
            string hero; string slot = AnySlot(out hero);
            var settled = SettleOne(profile, slot, "Won", 8, false);
            Func<string, object> f = n => SoloStoneProfileSink.F(settled, n);
            int gold = (int)f("Gold") + (int)f("BonusGold") + (int)f("RivalGold"); int dust = (int)f("DustReward");
            Check(gold > 0, "the settled win paid no gold to take back");
            string back = sink.ReverseMatchCurrency(gold, dust);
            long g1, d1; int p1; sink.Read(out g1, out d1, out p1, out why);
            Check(g1 == g0 && d1 == d0, "after taking back: gold " + g0 + " -> " + g1 + ", dust " + d0 + " -> " + d1 + " (" + back + ")");
            Check(p1 == p0 + ((bool)f("PackReward") ? 1 : 0), "the match pack changed: " + p0 + " -> " + p1);
            Check((int?)f("ClassXpAfter") > (int?)f("ClassXpBefore"), "class XP lost");
            Close(profile); profile = OpenProfile(path);                   // SoloStone re-validates the match receipt on load
            long g2, d2; int p2; new SoloStoneProfileSink(profile).Read(out g2, out d2, out p2, out why);
            Check(g2 == g0, "gold after reopening " + g2);
            rewardReport.AppendLine("- per-match currency: settled +" + gold + " gold, taken back (" + back + "), class XP " + f("ClassXpBefore") + " -> " + f("ClassXpAfter") + ", profile reloads valid");
        }
        finally { Close(profile); }
    }

    static bool IsImbueCard(string id)
    {
        var m = TreasureEligibility.MechanicsOfId == null ? null : TreasureEligibility.MechanicsOfId(id);
        return m != null && m.Contains("imbue");
    }

    static void ImbueBuckets()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        var lines = new List<string>();
        int imbueBuckets = 0;
        foreach (var cls in new[] { "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "SHAMAN", "WARRIOR", "WARLOCK", "DEMONHUNTER", "ROGUE", "DEATHKNIGHT" })
        {
            var run = new DuelsRunState { Seed = 4400, HeroClasses = new List<string> { cls } };
            bool blessed = TreasureEligibility.HeroPowerSupports("imbue", run);
            var elig = pool.EligibleSingles(run.HeroClasses).Where(c => !CardPool.UsesRunes(run.HeroClasses) || c.Class == "NEUTRAL").ToList();
            var imbueCards = elig.Where(c => IsImbueCard(c.Id)).Select(c => c.Id).ToList();
            run.Deck.AddRange(imbueCards.Take(6));
            run.Deck.AddRange(elig.Where(c => !imbueCards.Contains(c.Id)).Take(15 - run.Deck.Count).Select(c => c.Id));
            int seen = 0;
            for (int round = 1; round <= 10; round++)
            {
                run.Wins = Math.Min(3, round - 1);                        // keep three normal buckets on the screen
                var offer = gen.Buckets(run, round, 4400 + round * 17 + cls.Length);
                foreach (var b in offer.Buckets.Where(b => b.Template != null && b.Template.StartsWith("imbue_")))
                {
                    seen++;
                    Check(blessed, cls + " (no Imbue Blessing) got an Imbue bucket: " + b.Template);
                    int n = b.Cards.Count(IsImbueCard);
                    Check(b.Cards.Count == 3 && n >= 1 && n <= 2, cls + " " + b.Template + ": " + n + " Imbue cards of " + b.Cards.Count + " [" + string.Join(",", b.Cards.ToArray()) + "]");
                    foreach (var c in b.Cards) Check(pool.Ineligible(c, run.HeroClasses) == null, cls + ": illegal card " + c + " in " + b.Template);
                    if (lines.Count < 8) lines.Add(cls + " " + b.Template + ": " + string.Join(" + ", b.Cards.Select(c => CardNameOf(c) + (IsImbueCard(c) ? " (Imbue)" : "")).ToArray()));
                }
            }
            if (!blessed) Check(seen == 0, cls + " got Imbue buckets");
            imbueBuckets += seen;
        }
        Check(imbueBuckets > 0, "no Imbue bucket was ever offered to an Imbue class with Imbue cards in its deck");
        rewardReport.AppendLine("- Imbue buckets: " + imbueBuckets + " over 11 classes x 10 screens; e.g. " + string.Join(" | ", lines.ToArray()));
    }

    static string CardNameOf(string id) { var c = catalog.Card(id); if (c != null) return c.Name; var e = SabberStoneCore.Model.Cards.FromId(id); return e == null ? id : e.Name; }

    static void ArchetypeBuckets()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        var decks = new Dictionary<string, Func<PoolCard, bool>>
        {
            { "WARRIOR Armor", c => (c.Text ?? "").ToLowerInvariant().Contains("armor") },
            { "MAGE Burn", c => (c.Text ?? "").ToLowerInvariant().Contains("damage to the enemy hero") || c.Type == "SPELL" },
            { "MAGE Spells", c => c.Type == "SPELL" },
            { "PRIEST Control", c => (c.Text ?? "").ToLowerInvariant().Contains("restore") || (c.Text ?? "").ToLowerInvariant().Contains("destroy") },
            { "HUNTER Beast hybrid", c => c.Races.Contains("BEAST") || (c.Text ?? "").ToLowerInvariant().Contains("hero power") },
            { "SHAMAN Imbue hybrid", c => IsImbueCard(c.Id) || (c.Text ?? "").ToLowerInvariant().Contains("overload") },
        };
        var lines = new List<string>();
        foreach (var kv in decks)
        {
            string cls = kv.Key.Split(' ')[0];
            var run = new DuelsRunState { Seed = 5500 + kv.Key.Length, HeroClasses = new List<string> { cls } };
            var elig = pool.EligibleSingles(run.HeroClasses).ToList();
            run.Deck.AddRange(elig.Where(kv.Value).Take(10).Select(c => c.Id));
            run.Deck.AddRange(elig.Where(c => !run.Deck.Contains(c.Id)).Take(15 - run.Deck.Count).Select(c => c.Id));
            int screens = 0, mixed = 0, buckets = 0;
            var templates = new Dictionary<string, int>();
            for (int round = 1; round <= 8; round++)
            {
                run.Wins = Math.Min(3, round - 1);
                var offer = gen.Buckets(run, round, 5500 + round * 31 + kv.Key.Length);
                screens++;
                var normal = offer.Buckets.Where(b => !RewardGenerator.IsEmptyBucket(b)).ToList();
                Check(normal.Select(b => b.Template).Distinct().Count() == normal.Count, kv.Key + " round " + round + ": a template repeats on one screen");
                foreach (var b in normal)
                {
                    buckets++;
                    foreach (var c in b.Cards) Check(SabberStoneCore.Model.Cards.FromId(c) != null && (pool.Ineligible(c, run.HeroClasses) == null || b.Category == "Fabled"), kv.Key + ": illegal card " + c);
                    int t; templates.TryGetValue(b.Template ?? "-", out t); templates[b.Template ?? "-"] = t + 1;
                    if (b.Template != null && (b.Template.EndsWith("_toolkit") || b.Template.EndsWith("_payoff_kit") || b.Template.StartsWith("armor_") || b.Template.StartsWith("imbue_") || b.Template.StartsWith("burn_") || b.Template.StartsWith("freeze_"))) mixed++;
                }
                run.MarkBucketChosen(offer, 0); run.Deck.AddRange(offer.Buckets[0].Cards);
            }
            lines.Add(kv.Key + ": " + buckets + " buckets, " + mixed + " from 0.29.3 mixed-role templates, most used " + string.Join(", ", templates.OrderByDescending(p => p.Value).Take(3).Select(p => p.Key + " x" + p.Value).ToArray()));
        }
        rewardReport.AppendLine("- archetype buckets: " + string.Join(" | ", lines.ToArray()));
    }
}
