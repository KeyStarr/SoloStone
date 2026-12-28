using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static ReplyTests;

// Phase 3 Wild AI Audit deterministic regression tests (strictly public information).
public static class WildAiAuditRegressionTests
{
    public static void TestEtcSideboardUnmaskedForOwnerMaskedForOpponent()
    {
        var main = Enumerable.Repeat("CS2_182", 2).Concat(Enumerable.Repeat("CS2_120", 2)).Concat(Enumerable.Repeat("CS2_172", 2))
            .Concat(Enumerable.Repeat("CS2_141", 2)).Concat(Enumerable.Repeat("CS2_142", 2)).Concat(Enumerable.Repeat("CS2_168", 2))
            .Concat(Enumerable.Repeat("CS2_171", 2)).Concat(Enumerable.Repeat("CS2_189", 2)).Concat(Enumerable.Repeat("CS2_119", 2))
            .Concat(Enumerable.Repeat("CS2_121", 2)).Concat(Enumerable.Repeat("CS2_122", 2)).Concat(Enumerable.Repeat("CS2_124", 2))
            .Concat(Enumerable.Repeat("CS2_125", 2)).Concat(Enumerable.Repeat("CS2_127", 2)).Concat(new[] { "CS2_118", "ETC_080" }).ToArray();
        var sb = new Dictionary<string, string[]> { ["ETC_080"] = new[] { "DRG_069", "REV_946", "REV_238" } };
        var cfg = new GameConfig {
            FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = main.Select(Cards.FromId).ToList(), Player2Deck = main.Select(Cards.FromId).ToList(),
            Player1Sideboards = sb, Player2Sideboards = sb,
            StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 42
        };
        var g = new Game(cfg); g.StartGame(); g.MainReady();
        g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
        var etc = Entity.FromCard(g.Player1, Cards.FromId("ETC_080"), zone: g.Player1.HandZone);
        Check(g.Process(PlayCardTask.Minion(g.Player1, etc, 0)), "play ETC");
        Check(g.Player1.Choice != null, "ETC opened band choice");

        // Owner's fair view sees all three actual sideboard cards and receives the chosen card when simulating CHOOSE.
        var ownerView = FairBotState.Create(g, 1, 7, DeckStyle.Tempo);
        var ownerRemaining = DeckbuildingRules.Remaining(ownerView.FingerprintGame.Player1, DeckbuildingRules.EtcBandManager).ToArray();
        Check(ownerRemaining.Length == 3
            && ownerRemaining.Select(c => c.Card.Id).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(new[] { "DRG_069", "REV_238", "REV_946" }),
            "owner fair view sees all 3 actual ETC sideboard cards: " + string.Join(",", ownerRemaining.Select(c => c.Card.Id)));
        var pickAction = ownerView.Actions.First(a => a.Type == PlayerTaskType.CHOOSE);
        int beforeHand = ownerView.Facts.Own.Hand.Count;
        var after = ownerView.Apply(pickAction);
        Check(after.Facts.Own.Hand.Count == beforeHand + 1, "owner fair view received ETC band pick");

        // Opponent's fair view strips payload keys (Remaining=0) and masks every sideboard card identity (no leaked IDs).
        var oppView = FairBotState.Create(g, 2, 7, DeckStyle.Tempo);
        var p1Remaining = DeckbuildingRules.Remaining(oppView.FingerprintGame.Player1, DeckbuildingRules.EtcBandManager).ToArray();
        var leaked = oppView.FingerprintGame.IdEntityDic.Values
            .Where(c => c.Controller == oppView.FingerprintGame.Player1
                && (c.Card.Id == "DRG_069" || c.Card.Id == "REV_946" || c.Card.Id == "REV_238")).ToArray();
        Check(p1Remaining.Length == 0 && leaked.Length == 0,
            $"opponent fair view hides all 3 player1 sideboard cards (remaining={p1Remaining.Length}, leaked={leaked.Length})");
    }

    public static void TestGuffHeroPowerUnmaskedAndRampsAboveTen()
    {
        var g = Fixture(CardClass.DRUID);
        g.Player1[GameTag.MAXRESOURCES] = 20;
        g.Player1.BaseMana = 11;
        g.Player1.UsedMana = 0;
        var hp = (HeroPower)Entity.FromCard(g.Player1, Cards.FromId("AV_205p"));
        g.Player1.Hero.HeroPower = hp;
        Entity.FromCard(g.Player1, Cards.FromId("CS2_182"), zone: g.Player1.DeckZone);
        var view = View(g);
        Check(view.Facts.Own.MaxMana == 20, "FairPlayer exposes MaxMana 20");
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var g2 = Fixture(CardClass.DRUID);
        g2.Player1[GameTag.MAXRESOURCES] = 20;
        g2.Player1.BaseMana = 12;
        double e11 = DeckPlanEvaluator.ExtraCrystals(view.Facts.Own, view.Facts, false);
        double e12 = DeckPlanEvaluator.ExtraCrystals(View(g2).Facts.Own, View(g2).Facts, false);
        Check(e12 > e11, "ExtraCrystals increases above 10 mana with MaxMana=20: " + e11 + " vs " + e12);

        // Activate Guff Hero Power and verify both Choose One branches simulate cleanly (direct Choose options or post-activation CHOOSE).
        var hpActions = view.Actions.Where(a => a.Type == PlayerTaskType.HERO_POWER).ToArray();
        bool sawDraw = false, sawRamp = false;
        if (hpActions.Length >= 2)
        {
            foreach (var hpAct in hpActions)
            {
                var res = view.Apply(hpAct);
                if (res.Facts.Own.Hand.Count == view.Facts.Own.Hand.Count + 1) sawDraw = true;
                if (res.Facts.Own.BaseMana == view.Facts.Own.BaseMana + 1) sawRamp = true;
            }
        }
        else
        {
            var afterHp = view.Apply(hpActions[0]);
            var choices = afterHp.Actions.Where(a => a.Type == PlayerTaskType.CHOOSE).ToArray();
            Check(choices.Length == 2, $"Guff AV_205p offers 2 Choose One branches, got hp={hpActions.Length} choose={choices.Length}");
            foreach (var ch in choices)
            {
                var res = afterHp.Apply(ch);
                if (res.Facts.Own.Hand.Count == afterHp.Facts.Own.Hand.Count + 1) sawDraw = true;
                if (res.Facts.Own.BaseMana == afterHp.Facts.Own.BaseMana + 1) sawRamp = true;
            }
        }
        Check(sawDraw && sawRamp, $"Guff Hero Power branches simulated draw={sawDraw} ramp={sawRamp} (hpActions={hpActions.Length})");
    }

    public static void TestExhaustedTurnBudgetUsesBoundedFallbackNotFirstLegal()
    {
        var g = Fixture();
        g.Player1.BaseMana = 1; g.Player1.UsedMana = 0;
        var own = Board(g, true, "NEW1_009"); // 2/2
        own[GameTag.ATK] = 2; own.BaseHealth = 2; own.IsExhausted = false;
        var taunt = Board(g, false, "CORE_KAR_061"); // 4/6 taunt
        taunt[GameTag.ATK] = 4; taunt.BaseHealth = 6; taunt[GameTag.TAUNT] = 1;
        var pilot = new GoldenPilot(NpcCatalog.All[0]);
        var view = View(g);
        var ctx = new GoldenContext(g.Turn, 0, 13, pilot.Profile);
        // Drain turn budget completely.
        pilot.Job(view, ctx);
        pilot.ChargePlan(pilot.Profile.Budget.TurnNodes);
        var dec = pilot.Decide(view, ctx);
        Check(dec.Action.Type == PlayerTaskType.END_TURN, "bounded fallback refused to suicide 2/2 into 4/6 taunt, got: " + dec.Action);

        // Non-pass drained-budget position: bounded minimum-answer fallback scores and picks playing the minion over END_TURN.
        var g2 = Fixture(CardClass.MAGE);
        g2.Player1.BaseMana = 4; g2.Player1.UsedMana = 0;
        var yeti = Entity.FromCard(g2.Player1, Cards.FromId("CS2_182"), zone: g2.Player1.HandZone);
        var pilot2 = new GoldenPilot(NpcCatalog.All[0]);
        var view2 = View(g2);
        var ctx2 = new GoldenContext(g2.Turn, 0, 17, pilot2.Profile);
        pilot2.Job(view2, ctx2);
        pilot2.ChargePlan(pilot2.Profile.Budget.TurnNodes);
        var dec2 = pilot2.Decide(view2, ctx2);
        Check(dec2.SearchInfo?.FallbackWhy == "minimum-answer:Nodes:turn-budget-spent",
            "drained budget used minimum-answer fallback, got: " + dec2.SearchInfo?.FallbackWhy);
        Check(dec2.Action.Type == PlayerTaskType.PLAY_CARD && dec2.Action.Source == yeti.Id,
            "bounded fallback played Yeti instead of passing, got: " + dec2.Action);
    }

    public static void TestLocalBotScoresWildLocationsAboveEndTurn()
    {
        var g = Fixture(CardClass.WARLOCK);
        var loc = Entity.FromCard(g.Player1, Cards.FromId("WON_103"), zone: g.Player1.BoardZone);
        loc[GameTag.DURABILITY] = 2;
        var opts = g.Player1.Options();
        var activate = opts.First(o => o.PlayerTaskType == PlayerTaskType.ACTIVATE_LOCATION && o.Source?.Id == loc.Id);
        var end = opts.First(o => o.PlayerTaskType == PlayerTaskType.END_TURN);
        Check(LocalBot.Score(activate) > LocalBot.Score(end), "Wild Location WON_103 scores above END_TURN");
    }

    public static void TestHandCardCurveWindowAndHandbuffStats()
    {
        var g = Fixture();
        g.Turn = 1; g.Player1.BaseMana = 1;
        var big = Entity.FromCard(g.Player1, Cards.FromId("ONY_029"), zone: g.Player1.HandZone); // 10m
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        double earlyVal = eval.Hand(View(g).Facts.Own.Hand, 1);
        double lateVal = eval.Hand(View(g).Facts.Own.Hand, 8);
        Check(earlyVal < lateVal, "10m card valued lower on turn 1 than turn 8: " + earlyVal + " vs " + lateVal);

        var g2 = Fixture();
        var m = Entity.FromCard(g2.Player1, Cards.FromId("CS2_182"), zone: g2.Player1.HandZone); // 4/5
        double plain = eval.Hand(View(g2).Facts.Own.Hand, 4);
        m[GameTag.ATK] = 6; m[GameTag.HEALTH] = 7;
        double buffed = eval.Hand(View(g2).Facts.Own.Hand, 4);
        Check(buffed > plain, "handbuffed minion in hand increases Hand() value: " + plain + " vs " + buffed);

        // Quest reward deduction uses actual player.BaseMana, not default 10 (no over-deduction for early expensive rewards).
        var gQ = Fixture(CardClass.MAGE);
        gQ.Turn = 2; gQ.Player1.BaseMana = 2;
        var gQBase = gQ.CloneExact();
        var reward = Entity.FromCard(gQ.Player1, Cards.FromId("SW_450t4"), zone: gQ.Player1.HandZone); // 5m quest reward
        var fWith = View(gQ).Facts;
        var fWithout = View(gQBase).Facts;
        var fHigh = Fixture(CardClass.MAGE); fHigh.Turn = 2; fHigh.Player1.BaseMana = 10;
        var rewardHigh = Entity.FromCard(fHigh.Player1, Cards.FromId("SW_450t4"), zone: fHigh.Player1.HandZone);
        double handAt2 = eval.Hand(fWith.Own.Hand, 2);
        double handAt10 = eval.Hand(View(fHigh).Facts.Own.Hand, 10);
        Check(handAt10 > handAt2, $"reward Hand() higher at BaseMana 10 ({handAt10:F2}) than 2 ({handAt2:F2})");
        double qaWith = eval.QuestAssets(fWith.Own, fWith.Own.Hand, true);
        double expectedHeld = 0.8 * eval.RewardPotential("SW_450t4", fWith.Own) / (1 + 0.13 * Math.Max(0, 5 - 2));
        double expectedQa = Math.Max(0, expectedHeld - handAt2);
        Check(Math.Abs(qaWith - expectedQa) < 0.01,
            $"QuestAssets exact held deduction at BaseMana 2: actual={qaWith:F4}, expected={expectedQa:F4} (held={expectedHeld:F4}, handAt2={handAt2:F4})");
        Check(Math.Abs(handAt10 - handAt2) > 1.0,
            $"default-10 deduction would differ materially (handAt10={handAt10:F2}, handAt2={handAt2:F2})");
    }

    public static void TestWildfireAndImbueHeroPowerValue()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var g = Fixture(CardClass.MAGE);
        g.Turn = 6; g.Player1.BaseMana = 6; g.Player1.UsedMana = 0;
        double plain = View(g).Evaluate(eval);
        g.Player1.Hero[GameTag.HEROPOWER_DAMAGE] = 1;
        double buffed = View(g).Evaluate(eval);
        Check(buffed > plain, "HEROPOWER_DAMAGE increases score: " + plain + " vs " + buffed);

        var gImb = Fixture(CardClass.DRUID);
        gImb.Turn = 4; gImb.Player1.BaseMana = 4;
        gImb.Player1.Hero.HeroPower = (HeroPower)Entity.FromCard(gImb.Player1, Cards.FromId("EDR_847p"));
        double i0 = View(gImb).Evaluate(eval);
        gImb.Player1[GameTag.IMBUE] = 2;
        double i2 = View(gImb).Evaluate(eval);
        Check(i2 > i0, "ImbueCount increases score with active EDR_847p blessing: " + i0 + " vs " + i2);

        // Replacing the Imbue Hero Power with Guff (AV_205p) removes the Imbue bonus.
        gImb.Player1.Hero.HeroPower = (HeroPower)Entity.FromCard(gImb.Player1, Cards.FromId("AV_205p"));
        gImb.Player1[GameTag.IMBUE] = 0;
        double guff0 = View(gImb).Evaluate(eval);
        gImb.Player1[GameTag.IMBUE] = 2;
        double guff2 = View(gImb).Evaluate(eval);
        Check(Math.Abs(guff2 - guff0) < 1e-9, $"replaced Hero Power drops Imbue bonus: guff0={guff0:F2} guff2={guff2:F2}");

        // Reinstalling the active Imbue blessing restores the bonus.
        gImb.Player1.Hero.HeroPower = (HeroPower)Entity.FromCard(gImb.Player1, Cards.FromId("EDR_847p"));
        double restored = View(gImb).Evaluate(eval);
        Check(restored > i0, "reinstalling EDR_847p restores Imbue bonus: " + restored + " vs " + i0);
    }

    public static void TestSolidAlibiCapsPublicFaceDamage()
    {
        var g = Fixture(CardClass.MAGE);
        var big = Board(g, false, "CS2_182"); big[GameTag.ATK] = 6; big.BaseHealth = 6;
        big.IsExhausted = false;
        var before = View(g).Facts;
        long dmgBefore = DeckPlanEvaluator.PublicFaceDamage(before.Own, before.Opponent, before.CurrentPlayerId);
        Check(dmgBefore >= 6, "uncapped threat >= 6, got " + dmgBefore);

        Generic.AddEnchantmentBlock(g, Cards.FromId("REV_504e"), g.Player1.Hero, g.Player1.Hero);
        var after = View(g).Facts;
        Check(after.Own.HeroDamageCappedToOne, "Solid Alibi sets HeroDamageCappedToOne");
        long dmgAfter = DeckPlanEvaluator.PublicFaceDamage(after.Own, after.Opponent, after.CurrentPlayerId);
        Check(dmgAfter == 1, "Solid Alibi caps 6-attack threat to 1, got " + dmgAfter);
    }

    public static void TestHighlanderWaitingAndUldumQuestFeasibility()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var gReno = Fixture(CardClass.WARRIOR);
        gReno.Turn = 6; gReno.Player1.BaseMana = 6; gReno.Player1.UsedMana = 0;
        gReno.Player1.Hero[GameTag.HEALTH] = 40;
        gReno.Player1.Hero.Damage = 10; // 30 HP / 40 max
        var reno = Entity.FromCard(gReno.Player1, Cards.FromId("LOE_011"), zone: gReno.Player1.HandZone);
        var healthy = View(gReno);
        var hJob = TurnPlanner.Job(healthy, NpcCatalog.All[0], DeckPlans.DragonWarrior, 71, 2000);
        Run(hJob);
        Check(hJob.Result.Line.All(a => a.Source != reno.Id),
            "holds Reno Jackson at 30/40 HP: " + PlannerTests.Describe(hJob.Result));

        gReno.Player1.Hero.Damage = 28; // 12 HP / 40 max
        var low = View(gReno);
        var lJob = TurnPlanner.Job(low, NpcCatalog.All[0], DeckPlans.DragonWarrior, 71, 2000);
        Run(lJob);
        Check(lJob.Result.Line.Any(a => a.Source == reno.Id),
            "plays Reno Jackson at 12/40 HP: " + PlannerTests.Describe(lJob.Result));

        var gZ = Fixture(CardClass.ROGUE);
        gZ.Turn = 3; gZ.Player1.BaseMana = 2; gZ.Player1.UsedMana = 0; gZ.Player2.BaseMana = 2;
        var zeph = Entity.FromCard(gZ.Player1, Cards.FromId("ULD_003"), zone: gZ.Player1.HandZone);
        var zView = View(gZ);
        var zJob = TurnPlanner.Job(zView, NpcCatalog.All[0], DeckPlans.DragonWarrior, 71, 1926);
        Run(zJob);
        var zEnd = zView.Apply(zView.Actions.Single(a => a.Type == PlayerTaskType.END_TURN));
        var zPlay = zView.Apply(zView.Actions.First(a => a.Source == zeph.Id));
        Check(zJob.Result.Line.All(a => a.Source != zeph.Id),
            $"holds Zephrys on empty turn 3 board at 2 mana (end={zEnd.Evaluate(eval):F2} play={zPlay.Evaluate(eval):F2} cands={string.Join(" | ", zJob.Result.Candidates.Select(p => p.Key + "=" + p.Value.ToString("F2")))})");

        var gU = Fixture(CardClass.PRIEST);
        var q = (Spell)Entity.FromCard(gU.Player1, Cards.FromId("ULD_724"), zone: gU.Player1.SecretZone);
        q.QuestProgress = 5;
        for (int i = 0; i < 8; i++) Entity.FromCard(gU.Player1, Cards.FromId("CS2_182"), zone: gU.Player1.DeckZone);
        var f = View(gU).Facts;
        double qVal = eval.QuestAssets(f.Own, f.Own.Hand, true);
        Check(qVal > 10, "ULD_724 retains strong feasibility with Priest HP: " + qVal);
    }

    public static void TestOpponentQuestInternalTagsRedacted()
    {
        var g1 = Fixture(CardClass.WARRIOR);
        var q1 = (Spell)Entity.FromCard(g1.Player2, Cards.FromId("SW_313"), zone: g1.Player2.SecretZone);
        q1.QuestProgress = 1;
        q1[(GameTag)33070] = 64001; // secret played-card id
        q1[(GameTag)33071] = 64002;

        var g2 = Fixture(CardClass.WARRIOR);
        var q2 = (Spell)Entity.FromCard(g2.Player2, Cards.FromId("SW_313"), zone: g2.Player2.SecretZone);
        q2.QuestProgress = 1;
        q2[(GameTag)33070] = 99991;
        q2[(GameTag)33071] = 99992;

        var v1 = FairBotState.Create(g1, 1, 7, DeckStyle.Tempo);
        var v2 = FairBotState.Create(g2, 1, 7, DeckStyle.Tempo);
        Check(!v1.Facts.Opponent.Quests[0].Tags.ContainsKey((GameTag)33070), "opponent SW_313 tag 33070 redacted");
        Check(GoldenPublicKey.For(v1) == GoldenPublicKey.For(v2), "GoldenPublicKey invariant to opponent private quest tracking tags");

        var g3 = Fixture(CardClass.WARRIOR);
        var q3 = (Spell)Entity.FromCard(g3.Player2, Cards.FromId("SW_039"), zone: g3.Player2.SecretZone);
        q3[(GameTag)33070] = 55;
        var v3 = FairBotState.Create(g3, 1, 7, DeckStyle.Tempo);
        Check(!v3.Facts.Opponent.Quests[0].Tags.ContainsKey((GameTag)33070), "opponent SW_039 drawn entity tag redacted");
    }

    public static void TestGuaranteedHandRewardFilter()
    {
        Check(!QuestValue.IsGuaranteedHandReward("ULD_724p"), "Uldum HP not guaranteed hand reward");
        Check(!QuestValue.IsGuaranteedHandReward("SW_052t"), "Rogue random Spy Gizmo stage not guaranteed hand reward");
        Check(!QuestValue.IsGuaranteedHandReward("SW_028t"), "Intermediate Stormwind stage not guaranteed hand reward");
        Check(!QuestValue.IsGuaranteedHandReward("TLC_426e"), "TLC_426e not guaranteed hand reward");
        Check(QuestValue.IsGuaranteedHandReward("SW_028t5"), "Final Stormwind reward is guaranteed hand reward");
        Check(QuestValue.IsGuaranteedHandReward("TLC_817t3"), "TLC_817t3 is guaranteed hand reward");
    }

    public static void TestSolidAlibiPreservesFullBlockerDamageInThreatSearch()
    {
        var g = Fixture(CardClass.MAGE);
        var taunt = Board(g, true, "CS2_182"); taunt[GameTag.ATK] = 0; taunt.BaseHealth = 5; taunt[GameTag.TAUNT] = 1;
        var a1 = Board(g, false, "CS2_182"); a1[GameTag.ATK] = 6; a1.BaseHealth = 6; a1.IsExhausted = false;
        var a2 = Board(g, false, "CS2_182"); a2[GameTag.ATK] = 6; a2.BaseHealth = 6; a2.IsExhausted = false;
        Generic.AddEnchantmentBlock(g, Cards.FromId("REV_504e"), g.Player1.Hero, g.Player1.Hero);
        var f = View(g).Facts;
        long dmg = DeckPlanEvaluator.PublicFaceDamage(f.Own, f.Opponent, f.CurrentPlayerId);
        Check(dmg == 1, "Solid Alibi with 5-HP Taunt vs two 6/6s allows 1 face damage (got " + dmg + ")");
    }

    public static void TestExtraCrystalsMonotonicThroughCapAndAboveTwenty()
    {
        var g19 = Fixture(CardClass.DRUID); g19.Turn = 24; g19.Player1[GameTag.MAXRESOURCES] = 20; g19.Player1.BaseMana = 19;
        var g20 = Fixture(CardClass.DRUID); g20.Turn = 24; g20.Player1[GameTag.MAXRESOURCES] = 20; g20.Player1.BaseMana = 20;
        var g23 = Fixture(CardClass.DRUID); g23.Turn = 24; g23.Player1[GameTag.MAXRESOURCES] = 23; g23.Player1.BaseMana = 23;
        double e19 = DeckPlanEvaluator.ExtraCrystals(View(g19).Facts.Own, View(g19).Facts, false);
        double e20 = DeckPlanEvaluator.ExtraCrystals(View(g20).Facts.Own, View(g20).Facts, false);
        double e23 = DeckPlanEvaluator.ExtraCrystals(View(g23).Facts.Own, View(g23).Facts, false);
        Check(e20 > e19 && e23 > e20, $"ExtraCrystals monotonic through caps: 19={e19:F1} 20={e20:F1} 23={e23:F1}");
        Check(View(g23).Facts.Own.MaxMana == 23, "MaxMana preserves values above 20");
    }

    public static void TestGoldenPublicKeyIncludesNewFields()
    {
        var g = Fixture(CardClass.DRUID);
        string k0 = GoldenPublicKey.For(View(g));
        g.Player1[GameTag.MAXRESOURCES] = 20;
        string kMax = GoldenPublicKey.For(View(g));
        Check(kMax != k0, "GoldenPublicKey distinguishes MaxMana");
        g.Player1[GameTag.IMBUE] = 2;
        string kImb = GoldenPublicKey.For(View(g));
        Check(kImb != kMax, "GoldenPublicKey distinguishes ImbueCount");
        Generic.AddEnchantmentBlock(g, Cards.FromId("REV_504e"), g.Player1.Hero, g.Player1.Hero);
        string kCap = GoldenPublicKey.For(View(g));
        Check(kCap != kImb, "GoldenPublicKey distinguishes HeroDamageCappedToOne");
    }

    public static void TestFallbackActionGuardsZeroValueTitanWhenOrderedFirst()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var gBad = Fixture(CardClass.PALADIN);
        gBad.Player1.UsedMana = 10;
        var amitus = Board(gBad, true, "TTN_858"); // Pacified on empty enemy board
        amitus[GameTag.TITAN_ABILITY_USED_1] = 1;
        amitus[GameTag.TITAN_ABILITY_USED_2] = 1;
        var sBad = View(gBad);
        Check(sBad.OrderedActions.First().Type == PlayerTaskType.ACTIVATE_TITAN, "setup: Titan ordered first");
        var badJob = new BoundedFallbackJob(sBad, sBad.Actions, evaluator: eval);
        while (!badJob.IsDone) badJob.StepNode();
        Check(badJob.Result.Type == PlayerTaskType.END_TURN,
            "BoundedFallbackJob skips zero-value Amitus Pacified on empty board even when ordered first, got: " + badJob.Result);

        var gGood = Fixture(CardClass.PRIEST);
        gGood.Player1.UsedMana = 10;
        Board(gGood, true, "TTN_429"); // Aman'Thul vs enemy minion
        Board(gGood, false, "CS2_200");
        var sGood = View(gGood);
        var goodJob = new BoundedFallbackJob(sGood, sGood.Actions, evaluator: eval);
        while (!goodJob.IsDone) goodJob.StepNode();
        Check(goodJob.Result.Type == PlayerTaskType.ACTIVATE_TITAN,
            "BoundedFallbackJob still activates beneficial ready Titan, got: " + goodJob.Result);
    }

    public static void TestEvenShamanZilliaxKeepsGennActive()
    {
        var main = Enumerable.Repeat("WON_091", 2).Concat(Enumerable.Repeat("REV_838", 2))
            .Concat(Enumerable.Repeat("REV_917", 2)).Concat(Enumerable.Repeat("TSC_922", 2))
            .Concat(Enumerable.Repeat("ULD_413", 2)).Concat(Enumerable.Repeat("OG_028", 2))
            .Concat(Enumerable.Repeat("CFM_696", 2)).Concat(Enumerable.Repeat("AT_052", 2))
            .Concat(Enumerable.Repeat("GVG_038", 2)).Concat(Enumerable.Repeat("DAL_047", 2))
            .Concat(Enumerable.Repeat("OG_024", 2)).Concat(Enumerable.Repeat("WORK_011", 2))
            .Concat(Enumerable.Repeat("ULD_171", 2)).Concat(new[] { "GIL_692", "REV_921", "TOY_330", "TTN_800" }).ToArray();
        var cfg = new GameConfig {
            FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.SHAMAN, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = main.Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat("CS2_182", 30).Select(Cards.FromId).ToList(),
            Player1Sideboards = new Dictionary<string, string[]> { ["TOY_330"] = new[] { "TOY_330t97", "TOY_330t98", "TOY_330t6" } },
            StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 11
        };
        var g = new Game(cfg); g.StartGame(); g.MainReady();
        Check(g.Player1.Hero.HeroPower.Cost == 1, "Even Shaman with 4+4 Zilliax starts with 1-cost Hero Power (got " + g.Player1.Hero.HeroPower.Cost + ")");
    }

    public static void TestFallbackActionKeepsEndTurnCutoffAbovePenalizedHeal()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var g = Fixture(CardClass.PRIEST);
        g.Player1.UsedMana = 8; // 2 mana left for Priest heal
        g.Player2.Hero.Damage = 5;
        Board(g, true, "TTN_858"); // Amitus with 1 zero-value Pacified left vs empty enemy board
        var amitus = g.Player1.BoardZone[0];
        amitus[GameTag.TITAN_ABILITY_USED_1] = 1;
        amitus[GameTag.TITAN_ABILITY_USED_2] = 1;
        var s = View(g);
        var job = new BoundedFallbackJob(s, s.Actions, evaluator: eval);
        while (!job.IsDone) job.StepNode();
        Check(job.Result.Type == PlayerTaskType.END_TURN,
            "BoundedFallbackJob stopped at END_TURN instead of penalized enemy heal, got: " + job.Result);
    }

    public static void TestOpponentQuestProgressReconstructedForTlc229AndSw450()
    {
        // TLC_229: duplicate Beast after fair-view roundtrip must NOT advance; distinct Murloc MUST advance.
        var g1 = Fixture(CardClass.SHAMAN);
        g1.Player2.BaseMana = 10; g1.Player2.UsedMana = 0;
        g1.CurrentPlayer = g1.Player2;
        var tlc = Entity.FromCard(g1.Player2, Cards.FromId("TLC_229"), zone: g1.Player2.HandZone);
        Check(g1.Process(PlayCardTask.Spell(g1.Player2, tlc)), "play TLC_229");
        var beast1 = Entity.FromCard(g1.Player2, Cards.FromId("CS2_172"), zone: g1.Player2.HandZone);
        Check(g1.Process(PlayCardTask.Minion(g1.Player2, beast1, 0)), "play first Beast");
        var beast2 = Entity.FromCard(g1.Player2, Cards.FromId("CS2_172"), zone: g1.Player2.HandZone);
        var murloc = Entity.FromCard(g1.Player2, Cards.FromId("EX1_506"), zone: g1.Player2.HandZone);
        var oppView = FairBotState.Create(g1, 1, 7, DeckStyle.Tempo);
        var oppQ = oppView.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_229");
        Check(oppQ.QuestProgress == 1 && oppQ[(GameTag)33060] != 0, "TLC_229 reconstructed race mask 33060");
        // Verify duplicate Beast does not advance inside reply simulation, distinct Murloc does.
        var simDup = oppView.FingerprintGame.CloneExact();
        var simBeast = Entity.FromCard(simDup.Player2, Cards.FromId("CS2_172"), zone: simDup.Player2.HandZone);
        Check(simDup.Process(PlayCardTask.Minion(simDup.Player2, simBeast, simDup.Player2.BoardZone.Count)), "sim duplicate Beast");
        Check(simDup.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_229").QuestProgress == 1,
            "reconstructed TLC_229 rejects duplicate Beast in reply sim");
        var simNew = oppView.FingerprintGame.CloneExact();
        var simMurloc = Entity.FromCard(simNew.Player2, Cards.FromId("EX1_506"), zone: simNew.Player2.HandZone);
        Check(simNew.Process(PlayCardTask.Minion(simNew.Player2, simMurloc, simNew.Player2.BoardZone.Count)), "sim Murloc");
        Check(simNew.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_229").QuestProgress == 2,
            "reconstructed TLC_229 advances on distinct Murloc in reply sim");

        // SW_450: duplicate public Fire spell must NOT double-count; Frost spell MUST advance.
        var g2 = Fixture(CardClass.MAGE);
        g2.Player2.BaseMana = 10; g2.Player2.UsedMana = 0;
        g2.CurrentPlayer = g2.Player2;
        var sw450 = Entity.FromCard(g2.Player2, Cards.FromId("SW_450"), zone: g2.Player2.HandZone);
        Check(g2.Process(PlayCardTask.Spell(g2.Player2, sw450)), "play SW_450");
        var fire1 = Entity.FromCard(g2.Player2, Cards.FromId("CS2_029"), zone: g2.Player2.HandZone);
        Check(g2.Process(PlayCardTask.SpellTarget(g2.Player2, fire1, g2.Player1.Hero)), "cast Fireball");
        var fairMage = FairBotState.Create(g2, 1, 7, DeckStyle.Tempo);
        var fairQ = fairMage.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450");
        Check(fairQ.QuestProgress == 1 && (fairQ[(GameTag)33075] & 1) == 1, "SW_450 reconstructed Fire bit");
        var simFire = fairMage.FingerprintGame.CloneExact();
        var fire2 = Entity.FromCard(simFire.Player2, Cards.FromId("CS2_029"), zone: simFire.Player2.HandZone);
        Check(simFire.Process(PlayCardTask.SpellTarget(simFire.Player2, fire2, simFire.Player1.Hero)), "sim duplicate Fireball");
        Check(simFire.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450").QuestProgress == 1,
            "reconstructed SW_450 rejects duplicate Fireball in reply sim");
        var simFrost = fairMage.FingerprintGame.CloneExact();
        var frost = Entity.FromCard(simFrost.Player2, Cards.FromId("CS2_024"), zone: simFrost.Player2.HandZone);
        Check(simFrost.Process(PlayCardTask.SpellTarget(simFrost.Player2, frost, simFrost.Player1.Hero)), "sim Frostbolt");
        Check(simFrost.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450").QuestProgress == 2,
            "reconstructed SW_450 advances on Frostbolt in reply sim");
    }

    private static string FairFingerprint(FairBotState state)
    {
        var g = state.FingerprintGame;
        string Tags(IEntity e) => string.Join(",", e.NativeTags.OrderBy(p => (int)p.Key).Select(p => (int)p.Key + "=" + p.Value));
        return "p1:" + Tags(g.Player1) + "|p2:" + Tags(g.Player2)
            + "|e:" + string.Join(";", g.IdEntityDic.Values.OrderBy(e => e.Id).Select(e => e.Id + ":" + e.Card.Id + ":" + Tags(e)))
            + "|h:" + g.HistoryFacts.CanonicalText()
            + "|k:" + GoldenPublicKey.For(state);
    }

    public static void TestHiddenSecretQuestFingerprintInvariance()
    {
        Game BuildMage(string secretId)
        {
            var g = Fixture(CardClass.MAGE);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            var q = Entity.FromCard(g.Player2, Cards.FromId("SW_450"), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Spell(g.Player2, q)), "play SW_450");
            var sec = Entity.FromCard(g.Player2, Cards.FromId(secretId), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Spell(g.Player2, sec)), "play hidden Secret " + secretId);
            return g;
        }
        var secretOpts = new FairOptions { RemoveOpponentSecrets = true };
        var mFire = FairBotState.Create(BuildMage("EX1_594"), 1, 7, DeckStyle.Tempo, secretOpts);
        var mFrost = FairBotState.Create(BuildMage("EX1_295"), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(FairFingerprint(mFire) == FairFingerprint(mFrost), "SW_450 hidden Fire vs Frost Secret fingerprint invariant");
        Check(GoldenPublicKey.For(mFire) == GoldenPublicKey.For(mFrost), "SW_450 hidden Fire vs Frost Secret GoldenPublicKey invariant");

        Game BuildPaladin(string secretId)
        {
            var g = Fixture(CardClass.PALADIN);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            var q = Entity.FromCard(g.Player2, Cards.FromId("SW_313"), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Spell(g.Player2, q)), "play SW_313");
            var sec = Entity.FromCard(g.Player2, Cards.FromId(secretId), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Spell(g.Player2, sec)), "play hidden 1m Secret " + secretId);
            return g;
        }
        var p1 = FairBotState.Create(BuildPaladin("EX1_130"), 1, 7, DeckStyle.Tempo, secretOpts);
        var p2 = FairBotState.Create(BuildPaladin("EX1_132"), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(FairFingerprint(p1) == FairFingerprint(p2), "SW_313 hidden 1m Secrets fingerprint invariant");
        Check(GoldenPublicKey.For(p1) == GoldenPublicKey.For(p2), "SW_313 hidden 1m Secrets GoldenPublicKey invariant");
    }

    public static void TestOpponentControllerQuestTagsSanitized()
    {
        Game Build(int offset)
        {
            var g = Fixture(CardClass.HUNTER);
            var q = (Spell)Entity.FromCard(g.Player2, Cards.FromId("SW_322"), zone: g.Player2.SecretZone);
            q.QuestProgress = 1;
            for (int t = 33070; t <= 33077; t++) g.Player2[(GameTag)t] = offset + t;
            return g;
        }
        var v1 = FairBotState.Create(Build(100), 1, 7, DeckStyle.Tempo);
        var v2 = FairBotState.Create(Build(900), 1, 7, DeckStyle.Tempo);
        Check(!v1.FingerprintGame.Player2.NativeTags.Keys.Any(t => (int)t >= 33070 && (int)t <= 33079),
            "opponent controller 33070..33079 tags stripped in FairBotState");
        Check(FairFingerprint(v1) == FairFingerprint(v2), "fingerprint invariant to opponent controller quest tags");
        Check(GoldenPublicKey.For(v1) == GoldenPublicKey.For(v2), "GoldenPublicKey invariant to opponent controller quest tags");
    }

    public static void TestBurnReserveUnaffectedByClearingLastEnemyMinion()
    {
        var plan = new DeckPlan("test-burn-reserve", "test", new MatchupClasses[0],
            new MulliganRule[0], new CardRoleEntry[0],
            new[] { new HoldRule(HoldCondition.BurnReserve, 11, new[] { "CS2_029", "EX1_279" }) },
            new RemovalThreshold[0], new AggressionPoint[0], new PlanHint[0],
            new DiscoverPreference[0], new RewindPreference[0], DeckPlans.DragonWarrior.Weights);
        var eval = new DeckPlanEvaluator(plan);
        var g = Fixture(CardClass.MAGE);
        g.Turn = 8; g.Player1.BaseMana = 8; g.Player1.UsedMana = 0;
        Entity.FromCard(g.Player1, Cards.FromId("CS2_029"), zone: g.Player1.HandZone);
        Entity.FromCard(g.Player1, Cards.FromId("EX1_279"), zone: g.Player1.HandZone);
        double empty = View(g).Evaluate(eval);
        Board(g, false, "CS2_168"); // 1/1 Murloc
        double withMinion = View(g).Evaluate(eval);
        Check(empty > withMinion, $"clearing lone enemy minion must not drop BurnReserve value: empty={empty:F2} with11={withMinion:F2}");
    }

    public static void TestSolidAlibiCapsIncomingDamageAndSeparatesCache()
    {
        var g = Fixture(CardClass.MAGE);
        g.Player2.BaseMana = 8; g.Player2.UsedMana = 0;
        g.Player2.Hero.HeroPower = (HeroPower)Entity.FromCard(g.Player2, Cards.FromId("DS1h_292")); // Steady Shot (2 dmg)
        Entity.FromCard(g.Player2, Cards.FromId("CS2_029"), zone: g.Player2.HandZone); // Fireball (6 dmg)
        Entity.FromCard(g.Player2, Cards.FromId("CS2_173"), zone: g.Player2.HandZone); // Bluegill Charge (2 dmg)
        var gUncapped = g.CloneExact();
        var gCapped = g.CloneExact();
        Generic.AddEnchantmentBlock(gCapped, Cards.FromId("REV_504e"), gCapped.Player1.Hero, gCapped.Player1.Hero);

        FairFacts Facts(Game game) => new FairFacts(game, game.Player1, 0, new Dictionary<string, int>());
        var eval1 = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var eval2 = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        // Same evaluator in forward order (uncapped -> capped) and reversed order (capped -> uncapped).
        double u1 = eval1.PublicIncomingDamage(Facts(gUncapped));
        double c1 = eval1.PublicIncomingDamage(Facts(gCapped));
        double c2 = eval2.PublicIncomingDamage(Facts(gCapped));
        double u2 = eval2.PublicIncomingDamage(Facts(gUncapped));
        Check(u1 == 10 && c1 == 3 && c2 == 3 && u2 == 10,
            $"Solid Alibi caps PublicIncomingDamage (10 -> 3) and separates cache: u1={u1:F2} c1={c1:F2} u2={u2:F2} c2={c2:F2}");
    }

    public static void TestStageTwoHiddenSecretQuestReconstruction()
    {
        var secretOpts = new FairOptions { RemoveOpponentSecrets = true };

        // SW_450 Stage 1 completed via Fire + Frost + hidden Arcane Secret (EX1_287), then Stage 2 plays public Fireball.
        var gMage = Fixture(CardClass.MAGE);
        gMage.Player2.BaseMana = 10; gMage.Player2.UsedMana = 0; gMage.CurrentPlayer = gMage.Player2;
        Check(gMage.Process(PlayCardTask.Spell(gMage.Player2, Entity.FromCard(gMage.Player2, Cards.FromId("SW_450"), zone: gMage.Player2.HandZone))), "play SW_450");
        Check(gMage.Process(PlayCardTask.SpellTarget(gMage.Player2, Entity.FromCard(gMage.Player2, Cards.FromId("CS2_029"), zone: gMage.Player2.HandZone), gMage.Player1.Hero)), "stage1 Fireball");
        Check(gMage.Process(PlayCardTask.SpellTarget(gMage.Player2, Entity.FromCard(gMage.Player2, Cards.FromId("CS2_024"), zone: gMage.Player2.HandZone), gMage.Player1.Hero)), "stage1 Frostbolt");
        Check(gMage.Process(PlayCardTask.Spell(gMage.Player2, Entity.FromCard(gMage.Player2, Cards.FromId("EX1_287"), zone: gMage.Player2.HandZone))), "stage1 hidden Arcane Secret");
        var sw450t = gMage.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t");
        gMage.Player2.BaseMana = 10; gMage.Player2.UsedMana = 0;
        Check(gMage.Process(PlayCardTask.SpellTarget(gMage.Player2, Entity.FromCard(gMage.Player2, Cards.FromId("CS2_029"), zone: gMage.Player2.HandZone), gMage.Player1.Hero)), "stage2 Fireball");
        Check(sw450t.QuestProgress == 1, "setup SW_450t progress=1");

        var fairMage = FairBotState.Create(gMage, 1, 7, DeckStyle.Tempo, secretOpts);
        var fairQ = fairMage.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t");
        Check((fairQ[(GameTag)33075] & 1) == 1, "SW_450t reconstructed Stage 2 Fire bit after hidden Secret Stage 1");
        var simDupFire = fairMage.FingerprintGame.CloneExact();
        simDupFire.Player2.BaseMana = 10; simDupFire.Player2.UsedMana = 0;
        Check(simDupFire.Process(PlayCardTask.SpellTarget(simDupFire.Player2, Entity.FromCard(simDupFire.Player2, Cards.FromId("CS2_029"), zone: simDupFire.Player2.HandZone), simDupFire.Player1.Hero)), "sim stage2 dup Fireball");
        Check(simDupFire.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t").QuestProgress == 1, "SW_450t rejects dup Fireball after hidden Secret Stage 1");
        var simFrost = fairMage.FingerprintGame.CloneExact();
        simFrost.Player2.BaseMana = 10; simFrost.Player2.UsedMana = 0;
        Check(simFrost.Process(PlayCardTask.SpellTarget(simFrost.Player2, Entity.FromCard(simFrost.Player2, Cards.FromId("CS2_024"), zone: simFrost.Player2.HandZone), simFrost.Player1.Hero)), "sim stage2 Frostbolt");
        Check(simFrost.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t").QuestProgress == 2, "SW_450t advances on Frostbolt after hidden Secret Stage 1");

        // SW_313 Stage 1 completed via two 1-cost minions + hidden 1-cost Secret (EX1_130), then Stage 2 plays public 1-cost EX1_008.
        var gPal = Fixture(CardClass.PALADIN);
        gPal.Player2.BaseMana = 10; gPal.Player2.UsedMana = 0; gPal.CurrentPlayer = gPal.Player2;
        Check(gPal.Process(PlayCardTask.Spell(gPal.Player2, Entity.FromCard(gPal.Player2, Cards.FromId("SW_313"), zone: gPal.Player2.HandZone))), "play SW_313");
        Check(gPal.Process(PlayCardTask.Minion(gPal.Player2, Entity.FromCard(gPal.Player2, Cards.FromId("EX1_008"), zone: gPal.Player2.HandZone), 0)), "stage1 EX1_008");
        Check(gPal.Process(PlayCardTask.Minion(gPal.Player2, Entity.FromCard(gPal.Player2, Cards.FromId("CS2_168"), zone: gPal.Player2.HandZone), 1)), "stage1 CS2_168");
        Check(gPal.Process(PlayCardTask.Spell(gPal.Player2, Entity.FromCard(gPal.Player2, Cards.FromId("EX1_130"), zone: gPal.Player2.HandZone))), "stage1 hidden 1m Secret");
        var sw313t = gPal.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t");
        Check(gPal.Process(PlayCardTask.Minion(gPal.Player2, Entity.FromCard(gPal.Player2, Cards.FromId("EX1_008"), zone: gPal.Player2.HandZone), 2)), "stage2 EX1_008");
        Check(sw313t.QuestProgress == 1, "setup SW_313t progress=1");

        var fairPal = FairBotState.Create(gPal, 1, 7, DeckStyle.Tempo, secretOpts);
        var fairPalQ = fairPal.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t");
        Check(fairPalQ[(GameTag)33070] == Cards.FromId("EX1_008").Identity, "SW_313t reconstructed Stage 2 EX1_008 identity after hidden Secret Stage 1");
        var simDupPal = fairPal.FingerprintGame.CloneExact();
        Check(simDupPal.Process(PlayCardTask.Minion(simDupPal.Player2, Entity.FromCard(simDupPal.Player2, Cards.FromId("EX1_008"), zone: simDupPal.Player2.HandZone), 3)), "sim stage2 dup EX1_008");
        Check(simDupPal.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t").QuestProgress == 1, "SW_313t rejects dup EX1_008 after hidden Secret Stage 1");
        var simNewPal = fairPal.FingerprintGame.CloneExact();
        Check(simNewPal.Process(PlayCardTask.Minion(simNewPal.Player2, Entity.FromCard(simNewPal.Player2, Cards.FromId("CS2_168"), zone: simNewPal.Player2.HandZone), 3)), "sim stage2 CS2_168");
        Check(simNewPal.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t").QuestProgress == 2, "SW_313t advances on CS2_168 after hidden Secret Stage 1");

        // Zero leak check: completing SW_313 Stage 1 with two different hidden 1-cost Secrets yields identical fair fingerprint.
        FairBotState PalStage2(string secretId)
        {
            var g = Fixture(CardClass.PALADIN);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("SW_313"), zone: g.Player2.HandZone))), "play SW_313");
            Check(g.Process(PlayCardTask.Minion(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("EX1_008"), zone: g.Player2.HandZone), 0)), "s1 EX1_008");
            Check(g.Process(PlayCardTask.Minion(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("CS2_168"), zone: g.Player2.HandZone), 1)), "s1 CS2_168");
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId(secretId), zone: g.Player2.HandZone))), "s1 secret " + secretId);
            Check(g.Process(PlayCardTask.Minion(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("EX1_008"), zone: g.Player2.HandZone), 2)), "s2 EX1_008");
            return FairBotState.Create(g, 1, 7, DeckStyle.Tempo, secretOpts);
        }
        var palA = PalStage2("EX1_130");
        var palB = PalStage2("EX1_132");
        Check(FairFingerprint(palA) == FairFingerprint(palB), "SW_313t fingerprint invariant to which hidden 1-cost Secret completed Stage 1");
    }

    public static void TestCounteredAndRepeatEventsExcludedFromQuestReconstruction()
    {
        var secretOpts = new FairOptions { RemoveOpponentSecrets = true };

        // 1. TLC_229: Countered Beast (MAW_006 Objection!) followed by Murloc -> mask MUST be Murloc (32), NOT Beast (1).
        var gTlc = Fixture(CardClass.SHAMAN);
        gTlc.Player1.BaseMana = 10; gTlc.Player1.UsedMana = 0; gTlc.CurrentPlayer = gTlc.Player1;
        var maw1 = Entity.FromCard(gTlc.Player1, Cards.FromId("MAW_006"), zone: gTlc.Player1.HandZone);
        Check(gTlc.Process(PlayCardTask.Spell(gTlc.Player1, maw1)), "cast MAW_006 for TLC_229");
        maw1.IsExhausted = false;
        gTlc.Player2.BaseMana = 10; gTlc.Player2.UsedMana = 0; gTlc.CurrentPlayer = gTlc.Player2;
        Check(gTlc.Process(PlayCardTask.Spell(gTlc.Player2, Entity.FromCard(gTlc.Player2, Cards.FromId("TLC_229"), zone: gTlc.Player2.HandZone))), "play TLC_229");
        Check(gTlc.Process(PlayCardTask.Minion(gTlc.Player2, Entity.FromCard(gTlc.Player2, Cards.FromId("CS2_172"), zone: gTlc.Player2.HandZone), 0)), "play countered Beast");
        Check(gTlc.Process(PlayCardTask.Minion(gTlc.Player2, Entity.FromCard(gTlc.Player2, Cards.FromId("EX1_506"), zone: gTlc.Player2.HandZone), 0)), "play Murloc");
        var fairTlc = FairBotState.Create(gTlc, 1, 7, DeckStyle.Tempo, secretOpts);
        int tlcMask = fairTlc.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_229")[(GameTag)33060];
        Check(tlcMask == 32, $"TLC_229 excluded countered Beast and kept Murloc mask 32, got {tlcMask}");

        // 2. SW_433: Countered 2-cost minion (MAW_006 Objection!) followed by 3-cost minion -> mask MUST be 2, NOT 3.
        var gPr = Fixture(CardClass.PRIEST);
        gPr.Player1.BaseMana = 10; gPr.Player1.UsedMana = 0; gPr.CurrentPlayer = gPr.Player1;
        var maw2 = Entity.FromCard(gPr.Player1, Cards.FromId("MAW_006"), zone: gPr.Player1.HandZone);
        Check(gPr.Process(PlayCardTask.Spell(gPr.Player1, maw2)), "cast MAW_006 for SW_433");
        maw2.IsExhausted = false;
        gPr.Player2.BaseMana = 10; gPr.Player2.UsedMana = 0; gPr.CurrentPlayer = gPr.Player2;
        Check(gPr.Process(PlayCardTask.Spell(gPr.Player2, Entity.FromCard(gPr.Player2, Cards.FromId("SW_433"), zone: gPr.Player2.HandZone))), "play SW_433");
        Check(gPr.Process(PlayCardTask.Minion(gPr.Player2, Entity.FromCard(gPr.Player2, Cards.FromId("CS2_172"), zone: gPr.Player2.HandZone), 0)), "play countered 2m");
        Check(gPr.Process(PlayCardTask.Minion(gPr.Player2, Entity.FromCard(gPr.Player2, Cards.FromId("CS2_122"), zone: gPr.Player2.HandZone), 0)), "play 3m");
        var fairPr = FairBotState.Create(gPr, 1, 7, DeckStyle.Tempo, secretOpts);
        int prMask = fairPr.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(prMask == 2, $"SW_433 excluded countered 2m and kept 3m mask 2, got {prMask}");

        // 3. SW_450: Grey Sage Parrot (DED_515) repeating Fire (CS2_032) followed by Frostbolt -> mask MUST be Frost (2), NOT 3.
        var gMg = Fixture(CardClass.MAGE);
        gMg.Player2.BaseMana = 10; gMg.Player2.UsedMana = 0; gMg.CurrentPlayer = gMg.Player2;
        Check(gMg.Process(PlayCardTask.Spell(gMg.Player2, Entity.FromCard(gMg.Player2, Cards.FromId("CS2_032"), zone: gMg.Player2.HandZone))), "cast Flamestrike before quest");
        gMg.Player2.BaseMana = 10; gMg.Player2.UsedMana = 0;
        Check(gMg.Process(PlayCardTask.Spell(gMg.Player2, Entity.FromCard(gMg.Player2, Cards.FromId("SW_450"), zone: gMg.Player2.HandZone))), "play SW_450");
        Check(gMg.Process(PlayCardTask.Minion(gMg.Player2, Entity.FromCard(gMg.Player2, Cards.FromId("DED_515"), zone: gMg.Player2.HandZone), 0)), "play Grey Sage Parrot");
        Check(gMg.Process(PlayCardTask.SpellTarget(gMg.Player2, Entity.FromCard(gMg.Player2, Cards.FromId("CS2_024"), zone: gMg.Player2.HandZone), gMg.Player1.Hero)), "cast Frostbolt");
        var fairMg = FairBotState.Create(gMg, 1, 7, DeckStyle.Tempo, secretOpts);
        int mgMask = fairMg.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450")[(GameTag)33075];
        Check(mgMask == 2, $"SW_450 excluded Parrot repeat Fire and kept Frost mask 2, got {mgMask}");
    }

    public static void TestExhaustedGoldenPilotRespectsDoomedMinionsNightmare()
    {
        var g = Fixture();
        g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
        var yeti = Board(g, true, "CS2_182");
        yeti.IsExhausted = true;
        var nightmare = Entity.FromCard(g.Player1, Cards.FromId("DREAM_05"), zone: g.Player1.HandZone);
        var baseProfile = NpcCatalog.All[0];
        var profile = baseProfile.WithFixes(new AiFixes());
        var pilot = new GoldenPilot(profile);
        var view = View(g);
        var ctx = new GoldenContext(g.Turn, 0, 19, profile);
        pilot.Job(view, ctx);
        pilot.ChargePlan(profile.Budget.TurnNodes);
        var dec = pilot.Decide(view, ctx);
        Check(dec.Action.Source != nightmare.Id,
            "drained-budget GoldenPilot with doomed-minions did not cast Nightmare on exhausted Yeti, got: " + dec.Action);
    }

    public static void TestCloneExactQuestEdgeCasesAndSuspendedBattlecry()
    {
        var secretOpts = new FairOptions { RemoveOpponentSecrets = true };

        // 1. Empty PowerHistory (CloneExact) after hidden Secret completed Stage 1: conservatively omits Stage 2 mask.
        var gHidden = Fixture(CardClass.MAGE);
        gHidden.Player2.BaseMana = 10; gHidden.Player2.UsedMana = 0; gHidden.CurrentPlayer = gHidden.Player2;
        Check(gHidden.Process(PlayCardTask.Spell(gHidden.Player2, Entity.FromCard(gHidden.Player2, Cards.FromId("SW_450"), zone: gHidden.Player2.HandZone))), "play SW_450");
        Check(gHidden.Process(PlayCardTask.SpellTarget(gHidden.Player2, Entity.FromCard(gHidden.Player2, Cards.FromId("CS2_029"), zone: gHidden.Player2.HandZone), gHidden.Player1.Hero)), "s1 Fire");
        Check(gHidden.Process(PlayCardTask.SpellTarget(gHidden.Player2, Entity.FromCard(gHidden.Player2, Cards.FromId("CS2_024"), zone: gHidden.Player2.HandZone), gHidden.Player1.Hero)), "s1 Frost");
        Check(gHidden.Process(PlayCardTask.Spell(gHidden.Player2, Entity.FromCard(gHidden.Player2, Cards.FromId("EX1_287"), zone: gHidden.Player2.HandZone))), "s1 hidden Arcane");
        gHidden.Player2.BaseMana = 10; gHidden.Player2.UsedMana = 0;
        Check(gHidden.Process(PlayCardTask.SpellTarget(gHidden.Player2, Entity.FromCard(gHidden.Player2, Cards.FromId("CS2_029"), zone: gHidden.Player2.HandZone), gHidden.Player1.Hero)), "s2 Fire");
        var fairHiddenCloned = FairBotState.Create(gHidden.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairHiddenCloned.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_450t"), "sub1 SW_450t present");
        int hiddenMask = fairHiddenCloned.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t")[(GameTag)33075];
        Check(hiddenMask == 0, $"CloneExact after hidden Secret Stage 1 omits uncertain SW_450t mask, got {hiddenMask}");

        // 2. Empty PowerHistory (CloneExact) after countered minion (MAW_006 Objection!) still excludes countered minion.
        var gCnt = Fixture(CardClass.SHAMAN);
        gCnt.Player1.BaseMana = 10; gCnt.Player1.UsedMana = 0; gCnt.CurrentPlayer = gCnt.Player1;
        var maw = Entity.FromCard(gCnt.Player1, Cards.FromId("MAW_006"), zone: gCnt.Player1.HandZone);
        Check(gCnt.Process(PlayCardTask.Spell(gCnt.Player1, maw)), "cast MAW_006");
        maw.IsExhausted = false;
        gCnt.Player2.BaseMana = 10; gCnt.Player2.UsedMana = 0; gCnt.CurrentPlayer = gCnt.Player2;
        Check(gCnt.Process(PlayCardTask.Spell(gCnt.Player2, Entity.FromCard(gCnt.Player2, Cards.FromId("TLC_229"), zone: gCnt.Player2.HandZone))), "play TLC_229");
        Check(gCnt.Process(PlayCardTask.Minion(gCnt.Player2, Entity.FromCard(gCnt.Player2, Cards.FromId("CS2_172"), zone: gCnt.Player2.HandZone), 0)), "countered Beast");
        Check(gCnt.Process(PlayCardTask.Minion(gCnt.Player2, Entity.FromCard(gCnt.Player2, Cards.FromId("EX1_506"), zone: gCnt.Player2.HandZone), 0)), "Murloc");
        var fairCntCloned = FairBotState.Create(gCnt.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairCntCloned.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "TLC_229"), "sub2 TLC_229 present");
        int cntMask = fairCntCloned.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_229")[(GameTag)33060];
        Check(cntMask == 32, $"CloneExact TLC_229 excludes countered Beast and keeps Murloc 32, got {cntMask}");

        // 3. Magnetic minion attached to friendly Mech on a full board qualifies with NO MinionSummonedFact through CloneExact.
        var gMag = Fixture(CardClass.SHAMAN);
        gMag.Player2.BaseMana = 10; gMag.Player2.UsedMana = 0; gMag.CurrentPlayer = gMag.Player2;
        Check(gMag.Process(PlayCardTask.Minion(gMag.Player2, Entity.FromCard(gMag.Player2, Cards.FromId("GVG_093"), zone: gMag.Player2.HandZone), 0)), "play Mech host at slot 0");
        for (int i = 0; i < 6; i++)
            Entity.FromCard(gMag.Player2, Cards.FromId("CS2_182"), zone: gMag.Player2.BoardZone);
        Check(gMag.Player2.BoardZone.Count == 7, "board filled to 7 minions before Magnetic play");
        Check(gMag.Process(PlayCardTask.Spell(gMag.Player2, Entity.FromCard(gMag.Player2, Cards.FromId("TLC_229"), zone: gMag.Player2.HandZone))), "play TLC_229");
        var venom = Entity.FromCard(gMag.Player2, Cards.FromId("BOT_035"), zone: gMag.Player2.HandZone);
        Check(gMag.Process(PlayCardTask.Any(gMag.Player2, venom, zonePosition: 0)), "attach Magnetic Venomizer on full board");
        Check(gMag.Player2.BoardZone.Count == 7, $"full-board Magnetic attach stays at 7 minions, got {gMag.Player2.BoardZone.Count}");
        var magPlay = gMag.HistoryFacts.Query.Events<CardPlayedFact>().Last(f => f.EntityId == venom.Id);
        Check(!gMag.HistoryFacts.Query.Events<MinionSummonedFact>().Any(f => f.FromPlayId == magPlay.PlayId),
            "full-board Magnetic attach emitted no MinionSummonedFact");
        var fairMagCloned = FairBotState.Create(gMag.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairMagCloned.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "TLC_229"), "sub3 TLC_229 present");
        var qMag = fairMagCloned.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_229");
        Check(qMag[(GameTag)33060] == 16, $"CloneExact TLC_229 preserves Magnetic Mech race mask 16, got {qMag[(GameTag)33060]}");

        // 4. Bounced minion replayed at different cost under SW_433 uses exact occurrence index (cost 3, not cost 2).
        var gBounce = Fixture(CardClass.PRIEST);
        gBounce.Player2.BaseMana = 10; gBounce.Player2.UsedMana = 0; gBounce.CurrentPlayer = gBounce.Player2;
        var m = Entity.FromCard(gBounce.Player2, Cards.FromId("CS2_172"), zone: gBounce.Player2.HandZone); // 2-cost
        Check(gBounce.Process(PlayCardTask.Minion(gBounce.Player2, m, 0)), "play 2-cost before quest");
        gBounce.Player2.BoardZone.Remove((Minion)m);
        gBounce.Player2.HandZone.Add(m);
        m[GameTag.COST] = 3;
        gBounce.Player2.BaseMana = 10; gBounce.Player2.UsedMana = 0;
        Check(gBounce.Process(PlayCardTask.Spell(gBounce.Player2, Entity.FromCard(gBounce.Player2, Cards.FromId("SW_433"), zone: gBounce.Player2.HandZone))), "play SW_433");
        Check(gBounce.Process(PlayCardTask.Minion(gBounce.Player2, m, 0)), "replay same entity at 3-cost");
        var fairBounce = FairBotState.Create(gBounce, 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairBounce.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_433"), "sub4 SW_433 present");
        int bounceMask = fairBounce.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(bounceMask == 2, $"bounced minion replayed at cost 3 gives SW_433 mask 2, got {bounceMask}");

        // 5. Suspended Battlecry (Zephrys 2-cost) followed by normal 3-cost play preserves BOTH bits (mask 3).
        var gSusp = Fixture(CardClass.PRIEST);
        gSusp.Player2.BaseMana = 10; gSusp.Player2.UsedMana = 0; gSusp.CurrentPlayer = gSusp.Player2;
        Entity.FromCard(gSusp.Player2, Cards.FromId("CS2_182"), zone: gSusp.Player2.DeckZone); // singleton deck for Zephrys
        Check(gSusp.Process(PlayCardTask.Spell(gSusp.Player2, Entity.FromCard(gSusp.Player2, Cards.FromId("SW_433"), zone: gSusp.Player2.HandZone))), "play SW_433");
        var zeph = Entity.FromCard(gSusp.Player2, Cards.FromId("ULD_003"), zone: gSusp.Player2.HandZone);
        Check(gSusp.Process(PlayCardTask.Minion(gSusp.Player2, zeph, 0)), "play Zephrys (2m)");
        if (gSusp.Player2.Choice != null)
            Check(gSusp.Process(ChooseTask.Pick(gSusp.Player2, gSusp.Player2.Choice.Choices[0])), "pick Zephrys wish");
        Check(gSusp.Process(PlayCardTask.Minion(gSusp.Player2, Entity.FromCard(gSusp.Player2, Cards.FromId("CS2_122"), zone: gSusp.Player2.HandZone), 0)), "play 3m Raid Leader");
        var fairSusp = FairBotState.Create(gSusp, 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairSusp.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_433"), "sub5 SW_433 present");
        int suspMask = fairSusp.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(suspMask == 3, $"suspended Zephrys (2m) + normal 3m gives SW_433 mask 3, got {suspMask}");

        // 6. Hidden 3-cost Secret advancing SW_433 keeps its always-public PaidCost bit (2) without leaking Secret identity.
        FairBotState BuildHiddenCost(string secretId)
        {
            var g = Fixture(CardClass.PRIEST);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("SW_433"), zone: g.Player2.HandZone))), "play SW_433");
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId(secretId), zone: g.Player2.HandZone))), "play hidden 3m Secret " + secretId);
            return FairBotState.Create(g, 1, 7, DeckStyle.Tempo, secretOpts);
        }
        var hs1 = BuildHiddenCost("EX1_295");
        var hs2 = BuildHiddenCost("EX1_594");
        Check(hs1.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_433"), "sub6 SW_433 present");
        int hsMask = hs1.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(hsMask == 2, $"hidden 3-cost Secret preserves SW_433 3-cost bit 2, got {hsMask}");
        Check(FairFingerprint(hs1) == FairFingerprint(hs2), "hidden 3-cost Secrets produce identical SW_433 fair fingerprint");

        // 7. Spell resolved once before SW_433, returned to hand, then countered on replay: countered replay MUST NOT count under CloneExact.
        var gSpellReplay = Fixture(CardClass.PRIEST);
        gSpellReplay.Player2.BaseMana = 10; gSpellReplay.Player2.UsedMana = 0; gSpellReplay.CurrentPlayer = gSpellReplay.Player2;
        var spell = Entity.FromCard(gSpellReplay.Player2, Cards.FromId("CS2_024"), zone: gSpellReplay.Player2.HandZone); // 2-cost spell
        Check(gSpellReplay.Process(PlayCardTask.SpellTarget(gSpellReplay.Player2, spell, gSpellReplay.Player1.Hero)), "resolve 2m spell before quest");
        gSpellReplay.Player2.GraveyardZone.Remove(spell);
        gSpellReplay.Player2.HandZone.Add(spell);
        Check(gSpellReplay.Process(PlayCardTask.Spell(gSpellReplay.Player2, Entity.FromCard(gSpellReplay.Player2, Cards.FromId("SW_433"), zone: gSpellReplay.Player2.HandZone))), "play SW_433");
        gSpellReplay.Player1.BaseMana = 10; gSpellReplay.Player1.UsedMana = 0; gSpellReplay.CurrentPlayer = gSpellReplay.Player1;
        var cs = Entity.FromCard(gSpellReplay.Player1, Cards.FromId("EX1_287"), zone: gSpellReplay.Player1.HandZone);
        Check(gSpellReplay.Process(PlayCardTask.Spell(gSpellReplay.Player1, cs)), "cast Counterspell");
        cs.IsExhausted = false;
        gSpellReplay.Player2.BaseMana = 10; gSpellReplay.Player2.UsedMana = 0; gSpellReplay.CurrentPlayer = gSpellReplay.Player2;
        Check(gSpellReplay.Process(PlayCardTask.SpellTarget(gSpellReplay.Player2, spell, gSpellReplay.Player1.Hero)), "countered replay of 2m spell");
        Check(gSpellReplay.Process(PlayCardTask.Minion(gSpellReplay.Player2, Entity.FromCard(gSpellReplay.Player2, Cards.FromId("CS2_122"), zone: gSpellReplay.Player2.HandZone), 0)), "play 3m after countered replay");
        var fairSpellReplay = FairBotState.Create(gSpellReplay.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairSpellReplay.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_433"), "sub7 SW_433 present");
        int srMask = fairSpellReplay.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(srMask == 2, $"CloneExact countered replay of previously resolved 2m spell + 3m play gives SW_433 mask 2, got {srMask}");

        // 8. Partial PowerHistory (CloneExact(history: true) + subsequent progress) preserves pre-fork progress (mask 3).
        var gPart = Fixture(CardClass.PRIEST);
        gPart.Player2.BaseMana = 10; gPart.Player2.UsedMana = 0; gPart.CurrentPlayer = gPart.Player2;
        Check(gPart.Process(PlayCardTask.Spell(gPart.Player2, Entity.FromCard(gPart.Player2, Cards.FromId("SW_433"), zone: gPart.Player2.HandZone))), "play SW_433");
        Check(gPart.Process(PlayCardTask.Minion(gPart.Player2, Entity.FromCard(gPart.Player2, Cards.FromId("CS2_172"), zone: gPart.Player2.HandZone), 0)), "play 2m before fork");
        var gFork = gPart.CloneExact(history: true);
        Check(gFork.Process(PlayCardTask.Minion(gFork.Player2, Entity.FromCard(gFork.Player2, Cards.FromId("CS2_122"), zone: gFork.Player2.HandZone), 0)), "play 3m after fork");
        var fairPart = FairBotState.Create(gFork, 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairPart.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_433"), "sub8 SW_433 present");
        int partMask = fairPart.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(partMask == 3, $"partial PowerHistory after CloneExact(history: true) retains pre-fork 2m + post-fork 3m (mask 3), got {partMask}");

        // 9. Combined bounce + CloneExact(history: true): suffix alignment picks the post-fork 3m replay (mask 2, not pre-fork 2m mask 1).
        var gBounceFork = Fixture(CardClass.PRIEST);
        gBounceFork.Player2.BaseMana = 10; gBounceFork.Player2.UsedMana = 0; gBounceFork.CurrentPlayer = gBounceFork.Player2;
        var bfMinion = Entity.FromCard(gBounceFork.Player2, Cards.FromId("CS2_172"), zone: gBounceFork.Player2.HandZone); // 2m
        Check(gBounceFork.Process(PlayCardTask.Minion(gBounceFork.Player2, bfMinion, 0)), "play 2m before bounce+fork");
        gBounceFork.Player2.BoardZone.Remove((Minion)bfMinion);
        gBounceFork.Player2.HandZone.Add(bfMinion);
        bfMinion[GameTag.COST] = 3;
        Check(gBounceFork.Process(PlayCardTask.Spell(gBounceFork.Player2, Entity.FromCard(gBounceFork.Player2, Cards.FromId("SW_433"), zone: gBounceFork.Player2.HandZone))), "play SW_433 before fork");
        var gBounceForked = gBounceFork.CloneExact(history: true);
        var bfReplay = gBounceForked.Player2.HandZone.Single(c => c.Id == bfMinion.Id);
        Check(gBounceForked.Process(PlayCardTask.Minion(gBounceForked.Player2, bfReplay, 0)), "replay bounced minion at 3m after fork");
        var fairBounceFork = FairBotState.Create(gBounceForked, 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairBounceFork.FingerprintGame.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_433"), "sub9 SW_433 present");
        int bfMask = fairBounceFork.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(bfMask == 2, $"bounced minion replayed at 3m after CloneExact(history: true) gives SW_433 mask 2, got {bfMask}");

        // 10. Cross-controller steal (DEEP_021 preserves entity ID) + Location activation under SW_433.
        var gSteal = Fixture(CardClass.PRIEST);
        gSteal.Player1.BaseMana = 10; gSteal.Player1.UsedMana = 0; gSteal.CurrentPlayer = gSteal.Player1;
        var stolenTarget = Entity.FromCard(gSteal.Player1, Cards.FromId("CS2_122"), zone: gSteal.Player1.HandZone); // 3m
        Check(gSteal.Process(PlayCardTask.Minion(gSteal.Player1, stolenTarget, 0)), "P1 plays 3m minion");
        gSteal.Player2.BaseMana = 10; gSteal.Player2.UsedMana = 0; gSteal.CurrentPlayer = gSteal.Player2;
        var swSteal = Entity.FromCard(gSteal.Player2, Cards.FromId("DEEP_021"), zone: gSteal.Player2.HandZone);
        Check(gSteal.Process(PlayCardTask.SpellTarget(gSteal.Player2, swSteal, (ICharacter)stolenTarget)), "P2 casts DEEP_021");
        Check(gSteal.Player2.HandZone.Any(c => c.Id == stolenTarget.Id), "DEEP_021 preserved entity ID in P2 hand");
        Check(gSteal.Process(PlayCardTask.Spell(gSteal.Player2, Entity.FromCard(gSteal.Player2, Cards.FromId("SW_433"), zone: gSteal.Player2.HandZone))), "P2 plays SW_433");
        var stolenInP2 = gSteal.Player2.HandZone.Single(c => c.Id == stolenTarget.Id);
        Check(gSteal.Process(PlayCardTask.Minion(gSteal.Player2, stolenInP2, 0)), "P2 replays stolen 3m minion");
        var fairSteal = FairBotState.Create(gSteal, 1, 7, DeckStyle.Tempo, secretOpts);
        int stealMask = fairSteal.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(stealMask == 2, $"cross-controller DEEP_021 replay at 3m gives SW_433 mask 2, got {stealMask}");

        var gLoc = Fixture(CardClass.PRIEST);
        gLoc.Player2.BaseMana = 10; gLoc.Player2.UsedMana = 0; gLoc.CurrentPlayer = gLoc.Player2;
        Check(gLoc.Process(PlayCardTask.Spell(gLoc.Player2, Entity.FromCard(gLoc.Player2, Cards.FromId("SW_433"), zone: gLoc.Player2.HandZone))), "play SW_433 for location");
        var locCard = Entity.FromCard(gLoc.Player2, Cards.FromId("WON_103"), zone: gLoc.Player2.HandZone);
        locCard[GameTag.COST] = 3;
        Check(gLoc.Process(PlayCardTask.Any(gLoc.Player2, locCard)), "play 3m Location");
        var locOpt = gLoc.Player2.Options().FirstOrDefault(o => o.PlayerTaskType == PlayerTaskType.ACTIVATE_LOCATION && o.Source?.Id == locCard.Id);
        if (locOpt != null) Check(gLoc.Process(locOpt), "activate Location on board");
        var fairLoc = FairBotState.Create(gLoc, 1, 7, DeckStyle.Tempo, secretOpts);
        int locMask = fairLoc.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(locMask == 2, $"3m Location play + activation keeps SW_433 mask 2, got {locMask}");

        // 11. SW_450 preserves publicly established school (Frost) after hidden Ice Block suppresses duplicate trigger (Stages 0 & 1).
        var gMage0 = Fixture(CardClass.MAGE);
        gMage0.Player2.BaseMana = 10; gMage0.Player2.UsedMana = 0; gMage0.CurrentPlayer = gMage0.Player2;
        Check(gMage0.Process(PlayCardTask.Spell(gMage0.Player2, Entity.FromCard(gMage0.Player2, Cards.FromId("SW_450"), zone: gMage0.Player2.HandZone))), "play SW_450");
        Check(gMage0.Process(PlayCardTask.Spell(gMage0.Player2, Entity.FromCard(gMage0.Player2, Cards.FromId("EX1_295"), zone: gMage0.Player2.HandZone))), "play hidden EX1_295");
        Check(gMage0.Process(PlayCardTask.SpellTarget(gMage0.Player2, Entity.FromCard(gMage0.Player2, Cards.FromId("CS2_024"), zone: gMage0.Player2.HandZone), gMage0.Player1.Hero)), "play public CS2_024");
        var fairMage0 = FairBotState.Create(gMage0, 1, 7, DeckStyle.Tempo, secretOpts);
        var qMage0 = fairMage0.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450");
        Check(qMage0[(GameTag)33075] == 2, $"SW_450 stage 0 retains public Frost bit (2) after hidden EX1_295, got {qMage0[(GameTag)33075]}");
        var simMage0 = fairMage0.FingerprintGame.CloneExact();
        simMage0.Player2.BaseMana = 10; simMage0.Player2.UsedMana = 0; simMage0.CurrentPlayer = simMage0.Player2;
        Check(simMage0.Process(PlayCardTask.SpellTarget(simMage0.Player2, Entity.FromCard(simMage0.Player2, Cards.FromId("CS2_024"), zone: simMage0.Player2.HandZone), simMage0.Player1.Hero)), "sim second CS2_024 stage 0");
        Check(simMage0.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450").QuestProgress == 1, "simulated second Frostbolt must not advance SW_450 stage 0");

        var gMage1 = Fixture(CardClass.MAGE);
        Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_029"), zone: gMage1.Player2.DeckZone);
        Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_024"), zone: gMage1.Player2.DeckZone);
        Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_023"), zone: gMage1.Player2.DeckZone);
        gMage1.Player2.BaseMana = 10; gMage1.Player2.UsedMana = 0; gMage1.CurrentPlayer = gMage1.Player2;
        Check(gMage1.Process(PlayCardTask.Spell(gMage1.Player2, Entity.FromCard(gMage1.Player2, Cards.FromId("SW_450"), zone: gMage1.Player2.HandZone))), "play SW_450 for stage 1");
        Check(gMage1.Process(PlayCardTask.SpellTarget(gMage1.Player2, Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_029"), zone: gMage1.Player2.HandZone), gMage1.Player1.Hero)), "advance stage 0 Fire");
        Check(gMage1.Process(PlayCardTask.SpellTarget(gMage1.Player2, Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_024"), zone: gMage1.Player2.HandZone), gMage1.Player1.Hero)), "advance stage 0 Frost");
        Check(gMage1.Process(PlayCardTask.Spell(gMage1.Player2, Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_023"), zone: gMage1.Player2.HandZone))), "advance stage 0 Arcane");
        gMage1.Player2.BaseMana = 10; gMage1.Player2.UsedMana = 0;
        Check(gMage1.Process(PlayCardTask.Spell(gMage1.Player2, Entity.FromCard(gMage1.Player2, Cards.FromId("EX1_295"), zone: gMage1.Player2.HandZone))), "stage 1 hidden EX1_295");
        Check(gMage1.Process(PlayCardTask.SpellTarget(gMage1.Player2, Entity.FromCard(gMage1.Player2, Cards.FromId("CS2_024"), zone: gMage1.Player2.HandZone), gMage1.Player1.Hero)), "stage 1 public CS2_024");
        var fairMage1 = FairBotState.Create(gMage1, 1, 7, DeckStyle.Tempo, secretOpts);
        var qMage1 = fairMage1.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t");
        Check(qMage1[(GameTag)33075] == 2, $"SW_450t stage 1 retains public Frost bit (2) after hidden EX1_295, got {qMage1[(GameTag)33075]}");
        var simMage1 = fairMage1.FingerprintGame.CloneExact();
        simMage1.Player2.BaseMana = 10; simMage1.Player2.UsedMana = 0; simMage1.CurrentPlayer = simMage1.Player2;
        Check(simMage1.Process(PlayCardTask.SpellTarget(simMage1.Player2, Entity.FromCard(simMage1.Player2, Cards.FromId("CS2_024"), zone: simMage1.Player2.HandZone), simMage1.Player1.Hero)), "sim second CS2_024 stage 1");
        Check(simMage1.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t").QuestProgress == 1, "simulated second Frostbolt must not advance SW_450t stage 1");

        // Packet-free CloneExact() also retains SW_450t Frost bit after post-boundary hidden Secret.
        var fairMage1Exact = FairBotState.Create(gMage1.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        var qMage1Exact = fairMage1Exact.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t");
        Check(qMage1Exact[(GameTag)33075] == 2, $"SW_450t packet-free CloneExact retains public Frost bit (2) after hidden EX1_295, got {qMage1Exact[(GameTag)33075]}");

        // Packet-free CloneExact() retains SW_313t public 1-cost minion after post-boundary hidden 1-cost Secret,
        // and omits when a hidden 1-cost Secret occurred before the Stage 1 boundary.
        var gPal1Exact = Fixture(CardClass.PALADIN);
        gPal1Exact.Player2.BaseMana = 10; gPal1Exact.Player2.UsedMana = 0; gPal1Exact.CurrentPlayer = gPal1Exact.Player2;
        Check(gPal1Exact.Process(PlayCardTask.Spell(gPal1Exact.Player2, Entity.FromCard(gPal1Exact.Player2, Cards.FromId("SW_313"), zone: gPal1Exact.Player2.HandZone))), "p1x SW_313");
        Check(gPal1Exact.Process(PlayCardTask.Minion(gPal1Exact.Player2, Entity.FromCard(gPal1Exact.Player2, Cards.FromId("CS2_168"), zone: gPal1Exact.Player2.HandZone), 0)), "p1x s0 raider");
        Check(gPal1Exact.Process(PlayCardTask.Minion(gPal1Exact.Player2, Entity.FromCard(gPal1Exact.Player2, Cards.FromId("EX1_029"), zone: gPal1Exact.Player2.HandZone), 0)), "p1x s0 leper");
        Check(gPal1Exact.Process(PlayCardTask.Minion(gPal1Exact.Player2, Entity.FromCard(gPal1Exact.Player2, Cards.FromId("EX1_008"), zone: gPal1Exact.Player2.HandZone), 0)), "p1x s0 squire");
        gPal1Exact.Player2.BaseMana = 10; gPal1Exact.Player2.UsedMana = 0;
        Check(gPal1Exact.Process(PlayCardTask.Spell(gPal1Exact.Player2, Entity.FromCard(gPal1Exact.Player2, Cards.FromId("EX1_130"), zone: gPal1Exact.Player2.HandZone))), "p1x s1 hidden Noble Sacrifice");
        var p1xRaider = Cards.FromId("CS2_168");
        Check(gPal1Exact.Process(PlayCardTask.Minion(gPal1Exact.Player2, Entity.FromCard(gPal1Exact.Player2, p1xRaider, zone: gPal1Exact.Player2.HandZone), 0)), "p1x s1 public raider");
        var fairPal1Exact = FairBotState.Create(gPal1Exact.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        var qPal1Exact = fairPal1Exact.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t");
        Check(qPal1Exact[(GameTag)33070] == p1xRaider.Identity,
            $"SW_313t packet-free CloneExact retains public CS2_168 ({p1xRaider.Identity}) after hidden EX1_130, got {qPal1Exact[(GameTag)33070]}");

        var gPal0Hidden = Fixture(CardClass.PALADIN);
        gPal0Hidden.Player2.BaseMana = 10; gPal0Hidden.Player2.UsedMana = 0; gPal0Hidden.CurrentPlayer = gPal0Hidden.Player2;
        Check(gPal0Hidden.Process(PlayCardTask.Spell(gPal0Hidden.Player2, Entity.FromCard(gPal0Hidden.Player2, Cards.FromId("SW_313"), zone: gPal0Hidden.Player2.HandZone))), "p0h SW_313");
        Check(gPal0Hidden.Process(PlayCardTask.Minion(gPal0Hidden.Player2, Entity.FromCard(gPal0Hidden.Player2, Cards.FromId("CS2_168"), zone: gPal0Hidden.Player2.HandZone), 0)), "p0h s0 raider");
        Check(gPal0Hidden.Process(PlayCardTask.Minion(gPal0Hidden.Player2, Entity.FromCard(gPal0Hidden.Player2, Cards.FromId("EX1_029"), zone: gPal0Hidden.Player2.HandZone), 0)), "p0h s0 leper");
        Check(gPal0Hidden.Process(PlayCardTask.Spell(gPal0Hidden.Player2, Entity.FromCard(gPal0Hidden.Player2, Cards.FromId("EX1_130"), zone: gPal0Hidden.Player2.HandZone))), "p0h s0 hidden Noble Sacrifice");
        gPal0Hidden.Player2.BaseMana = 10; gPal0Hidden.Player2.UsedMana = 0;
        Check(gPal0Hidden.Process(PlayCardTask.Minion(gPal0Hidden.Player2, Entity.FromCard(gPal0Hidden.Player2, Cards.FromId("CS2_168"), zone: gPal0Hidden.Player2.HandZone), 0)), "p0h s1 raider");
        var fairPal0Hidden = FairBotState.Create(gPal0Hidden.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        var qPal0Hidden = fairPal0Hidden.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t");
        Check(qPal0Hidden[(GameTag)33070] == 0,
            $"SW_313t packet-free CloneExact omits slot when hidden 1-cost Secret preceded Stage 1 boundary, got {qPal0Hidden[(GameTag)33070]}");

        // 12. Cross-board summon (JAIL_461 played onto opposing board) preserves SW_433 cost bit.
        var gCross = Fixture(CardClass.PRIEST);
        gCross.Player2.BaseMana = 10; gCross.Player2.UsedMana = 0; gCross.CurrentPlayer = gCross.Player2;
        Check(gCross.Process(PlayCardTask.Spell(gCross.Player2, Entity.FromCard(gCross.Player2, Cards.FromId("SW_433"), zone: gCross.Player2.HandZone))), "play SW_433 for JAIL_461");
        var jail = Entity.FromCard(gCross.Player2, Cards.FromId("JAIL_461"), zone: gCross.Player2.HandZone);
        jail[GameTag.COST] = 3;
        Check(gCross.Process(PlayCardTask.Any(gCross.Player2, jail, null, 0, 2)), "play JAIL_461 onto opposing board");
        Check(gCross.HistoryFacts.Query.Events<MinionSummonedFact>().Any(f => f.EntityId == jail.Id && f.ControllerId == gCross.Player1.Id),
            "JAIL_461 MinionSummonedFact belongs to opposing destination controller");
        var fairCross = FairBotState.Create(gCross.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int crossMask = fairCross.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
        Check(crossMask == 2, $"JAIL_461 cross-board summon keeps SW_433 3-cost bit (2), got {crossMask}");

        // 13. Partial PowerHistory on SW_450t and SW_313t after hidden Secret retains individually confirmed triggers.
        var gMagePart = Fixture(CardClass.MAGE);
        Entity.FromCard(gMagePart.Player2, Cards.FromId("CS2_029"), zone: gMagePart.Player2.DeckZone);
        gMagePart.Player2.BaseMana = 10; gMagePart.Player2.UsedMana = 0; gMagePart.CurrentPlayer = gMagePart.Player2;
        Check(gMagePart.Process(PlayCardTask.Spell(gMagePart.Player2, Entity.FromCard(gMagePart.Player2, Cards.FromId("SW_450"), zone: gMagePart.Player2.HandZone))), "mp play SW_450");
        Check(gMagePart.Process(PlayCardTask.SpellTarget(gMagePart.Player2, Entity.FromCard(gMagePart.Player2, Cards.FromId("CS2_029"), zone: gMagePart.Player2.HandZone), gMagePart.Player1.Hero)), "mp Fire");
        Check(gMagePart.Process(PlayCardTask.Spell(gMagePart.Player2, Entity.FromCard(gMagePart.Player2, Cards.FromId("CS2_023"), zone: gMagePart.Player2.HandZone))), "mp Arcane");
        gMagePart.Player2.BaseMana = 10; gMagePart.Player2.UsedMana = 0;
        Check(gMagePart.Process(PlayCardTask.Spell(gMagePart.Player2, Entity.FromCard(gMagePart.Player2, Cards.FromId("EX1_295"), zone: gMagePart.Player2.HandZone))), "mp hidden Ice Block");
        gMagePart.Player2.BaseMana = 10; gMagePart.Player2.UsedMana = 0;
        Check(gMagePart.Process(PlayCardTask.SpellTarget(gMagePart.Player2, Entity.FromCard(gMagePart.Player2, Cards.FromId("CS2_029"), zone: gMagePart.Player2.HandZone), gMagePart.Player1.Hero)), "mp stage1 Fire before fork");
        var gMageForked = gMagePart.CloneExact(history: true);
        Check(gMageForked.Process(PlayCardTask.SpellTarget(gMageForked.Player2, Entity.FromCard(gMageForked.Player2, Cards.FromId("CS2_024"), zone: gMageForked.Player2.HandZone), gMageForked.Player1.Hero)), "mp stage1 Frost after fork");
        var fairMagePart = FairBotState.Create(gMageForked, 1, 7, DeckStyle.Tempo, secretOpts);
        int mpMask = fairMagePart.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t")[(GameTag)33075];
        Check((mpMask & 2) != 0, $"SW_450t partial PowerHistory after hidden Secret retains post-fork Frost bit (2), got {mpMask}");

        var gPalPart = Fixture(CardClass.PALADIN);
        gPalPart.Player2.BaseMana = 10; gPalPart.Player2.UsedMana = 0; gPalPart.CurrentPlayer = gPalPart.Player2;
        Check(gPalPart.Process(PlayCardTask.Spell(gPalPart.Player2, Entity.FromCard(gPalPart.Player2, Cards.FromId("SW_313"), zone: gPalPart.Player2.HandZone))), "pp play SW_313");
        Check(gPalPart.Process(PlayCardTask.Minion(gPalPart.Player2, Entity.FromCard(gPalPart.Player2, Cards.FromId("CS2_168"), zone: gPalPart.Player2.HandZone), 0)), "pp 1m Murloc Raider");
        Check(gPalPart.Process(PlayCardTask.Minion(gPalPart.Player2, Entity.FromCard(gPalPart.Player2, Cards.FromId("EX1_029"), zone: gPalPart.Player2.HandZone), 0)), "pp 1m Leper Gnome");
        Check(gPalPart.Process(PlayCardTask.Spell(gPalPart.Player2, Entity.FromCard(gPalPart.Player2, Cards.FromId("EX1_130"), zone: gPalPart.Player2.HandZone))), "pp hidden 1m Noble Sacrifice");
        gPalPart.Player2.BaseMana = 10; gPalPart.Player2.UsedMana = 0;
        Check(gPalPart.Process(PlayCardTask.Minion(gPalPart.Player2, Entity.FromCard(gPalPart.Player2, Cards.FromId("CS2_168"), zone: gPalPart.Player2.HandZone), 0)), "pp stage1 Murloc Raider before fork");
        var gPalForked = gPalPart.CloneExact(history: true);
        var raiderCard = Cards.FromId("CS2_168");
        var squireCard = Cards.FromId("EX1_008");
        Check(gPalForked.Process(PlayCardTask.Minion(gPalForked.Player2, Entity.FromCard(gPalForked.Player2, raiderCard, zone: gPalForked.Player2.HandZone), 0)), "pp stage1 duplicate Murloc Raider after fork");
        Check(gPalForked.Process(PlayCardTask.Minion(gPalForked.Player2, Entity.FromCard(gPalForked.Player2, squireCard, zone: gPalForked.Player2.HandZone), 0)), "pp stage1 Argent Squire after fork");
        var fairPalPart = FairBotState.Create(gPalForked, 1, 7, DeckStyle.Tempo, secretOpts);
        var qPalPart = fairPalPart.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t");
        int[] palSeen = { qPalPart[(GameTag)33070], qPalPart[(GameTag)33071], qPalPart[(GameTag)33072] };
        Check(palSeen.Contains(raiderCard.Identity) && palSeen.Contains(squireCard.Identity),
            $"SW_313t partial PowerHistory retains duplicate Raider ({raiderCard.Identity}) + Squire ({squireCard.Identity}), got [{string.Join(",", palSeen)}]");
        var simPalPart = fairPalPart.FingerprintGame.CloneExact();
        simPalPart.Player2.BaseMana = 10; simPalPart.Player2.UsedMana = 0; simPalPart.CurrentPlayer = simPalPart.Player2;
        Check(simPalPart.Process(PlayCardTask.Minion(simPalPart.Player2, Entity.FromCard(simPalPart.Player2, raiderCard, zone: simPalPart.Player2.HandZone), 0)), "sim another Murloc Raider on SW_313t");
        Check(simPalPart.Player2.SecretZone.ModernQuests.SingleOrDefault(q => q.Card.Id == "SW_313t")?.QuestProgress == 2,
            "simulated duplicate Murloc Raider must keep SW_313t at QuestProgress 2");

        // 14. Partial PowerHistory on SW_450t preserves public duplicate school played BEFORE the first post-fork progress packet.
        var gPreDup = Fixture(CardClass.MAGE);
        Entity.FromCard(gPreDup.Player2, Cards.FromId("CS2_029"), zone: gPreDup.Player2.DeckZone);
        Entity.FromCard(gPreDup.Player2, Cards.FromId("CS2_024"), zone: gPreDup.Player2.DeckZone);
        Entity.FromCard(gPreDup.Player2, Cards.FromId("CS2_023"), zone: gPreDup.Player2.DeckZone);
        gPreDup.Player2.BaseMana = 10; gPreDup.Player2.UsedMana = 0; gPreDup.CurrentPlayer = gPreDup.Player2;
        Check(gPreDup.Process(PlayCardTask.Spell(gPreDup.Player2, Entity.FromCard(gPreDup.Player2, Cards.FromId("SW_450"), zone: gPreDup.Player2.HandZone))), "pd play SW_450");
        Check(gPreDup.Process(PlayCardTask.SpellTarget(gPreDup.Player2, Entity.FromCard(gPreDup.Player2, Cards.FromId("CS2_029"), zone: gPreDup.Player2.HandZone), gPreDup.Player1.Hero)), "pd stage0 Fire");
        Check(gPreDup.Process(PlayCardTask.SpellTarget(gPreDup.Player2, Entity.FromCard(gPreDup.Player2, Cards.FromId("CS2_024"), zone: gPreDup.Player2.HandZone), gPreDup.Player1.Hero)), "pd stage0 Frost");
        Check(gPreDup.Process(PlayCardTask.Spell(gPreDup.Player2, Entity.FromCard(gPreDup.Player2, Cards.FromId("CS2_023"), zone: gPreDup.Player2.HandZone))), "pd stage0 Arcane");
        gPreDup.Player2.BaseMana = 10; gPreDup.Player2.UsedMana = 0;
        Check(gPreDup.Process(PlayCardTask.Spell(gPreDup.Player2, Entity.FromCard(gPreDup.Player2, Cards.FromId("EX1_295"), zone: gPreDup.Player2.HandZone))), "pd stage1 hidden Ice Block");
        var gPreDupFork = gPreDup.CloneExact(history: true);
        gPreDupFork.Player2.BaseMana = 10; gPreDupFork.Player2.UsedMana = 0;
        Check(gPreDupFork.Process(PlayCardTask.SpellTarget(gPreDupFork.Player2, Entity.FromCard(gPreDupFork.Player2, Cards.FromId("CS2_024"), zone: gPreDupFork.Player2.HandZone), gPreDupFork.Player1.Hero)), "pd post-fork duplicate Frostbolt");
        Check(gPreDupFork.Process(PlayCardTask.SpellTarget(gPreDupFork.Player2, Entity.FromCard(gPreDupFork.Player2, Cards.FromId("CS2_029"), zone: gPreDupFork.Player2.HandZone), gPreDupFork.Player1.Hero)), "pd post-fork Fireball");
        var fairPreDup = FairBotState.Create(gPreDupFork, 1, 7, DeckStyle.Tempo, secretOpts);
        var qPreDup = fairPreDup.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t");
        Check(qPreDup[(GameTag)33075] == 3, $"SW_450t partial PowerHistory retains pre-progress Frost + Fire (mask 3), got {qPreDup[(GameTag)33075]}");
        var simPreDup = fairPreDup.FingerprintGame.CloneExact();
        simPreDup.Player2.BaseMana = 10; simPreDup.Player2.UsedMana = 0; simPreDup.CurrentPlayer = simPreDup.Player2;
        Check(simPreDup.Process(PlayCardTask.SpellTarget(simPreDup.Player2, Entity.FromCard(simPreDup.Player2, Cards.FromId("CS2_024"), zone: simPreDup.Player2.HandZone), simPreDup.Player1.Hero)), "sim second Frostbolt on pre-dup SW_450t");
        Check(simPreDup.Player2.SecretZone.ModernQuests.SingleOrDefault(q => q.Card.Id == "SW_450t")?.QuestProgress == 2, "simulated second Frostbolt must keep SW_450t at QuestProgress 2");

        // 15. SW_313 resolves post-Battlecry identity (discounted Faceless Manipulator copying Murloc Raider) and caps slots at QuestProgress.
        var gFaceless = Fixture(CardClass.PALADIN);
        gFaceless.Player2.BaseMana = 10; gFaceless.Player2.UsedMana = 0; gFaceless.CurrentPlayer = gFaceless.Player2;
        Check(gFaceless.Process(PlayCardTask.Spell(gFaceless.Player2, Entity.FromCard(gFaceless.Player2, Cards.FromId("SW_313"), zone: gFaceless.Player2.HandZone))), "fm play SW_313");
        var fmRaider = Entity.FromCard(gFaceless.Player2, Cards.FromId("CS2_168"), zone: gFaceless.Player2.HandZone);
        Check(gFaceless.Process(PlayCardTask.Minion(gFaceless.Player2, fmRaider, 0)), "fm play Murloc Raider");
        var faceless = Entity.FromCard(gFaceless.Player2, Cards.FromId("EX1_564"), zone: gFaceless.Player2.HandZone);
        faceless[GameTag.COST] = 1;
        Check(gFaceless.Process(PlayCardTask.MinionTarget(gFaceless.Player2, faceless, (ICharacter)fmRaider)), "fm play 1m Faceless copying Raider");
        Check(gFaceless.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313").QuestProgress == 1,
            "Faceless copying Raider keeps SW_313 QuestProgress at 1");
        foreach (var src in new[] { gFaceless, gFaceless.CloneExact() })
        {
            var fairFm = FairBotState.Create(src, 1, 7, DeckStyle.Tempo, secretOpts);
            var qFm = fairFm.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313");
            Check(qFm[(GameTag)33070] == fmRaider.Card.Identity && qFm[(GameTag)33071] == 0 && qFm[(GameTag)33072] == 0,
                $"SW_313 post-transform tracks only Raider ({fmRaider.Card.Identity}), got [{qFm[(GameTag)33070]},{qFm[(GameTag)33071]},{qFm[(GameTag)33072]}]");
            var simFm = fairFm.FingerprintGame.CloneExact();
            simFm.Player2.BaseMana = 10; simFm.Player2.UsedMana = 0; simFm.CurrentPlayer = simFm.Player2;
            Check(simFm.Process(PlayCardTask.Minion(simFm.Player2, Entity.FromCard(simFm.Player2, Cards.FromId("EX1_008"), zone: simFm.Player2.HandZone), 0)), "fm sim Squire");
            Check(simFm.Process(PlayCardTask.Minion(simFm.Player2, Entity.FromCard(simFm.Player2, Cards.FromId("EX1_029"), zone: simFm.Player2.HandZone), 0)), "fm sim Leper Gnome");
            Check(simFm.Player2.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_313t"),
                "SW_313 completes to SW_313t after 2 distinct post-Faceless 1-cost cards");
        }

        // 16. SW_313 tracks transformed identity by Incarnation even after Psychic Scream zeros projected entity IDs.
        var gScream = Fixture(CardClass.PALADIN);
        gScream.Player1.BaseMana = 10; gScream.Player1.UsedMana = 0; gScream.CurrentPlayer = gScream.Player1;
        var p1Raider = Entity.FromCard(gScream.Player1, Cards.FromId("CS2_168"), zone: gScream.Player1.HandZone);
        Check(gScream.Process(PlayCardTask.Minion(gScream.Player1, p1Raider, 0)), "ps P1 plays Murloc Raider");
        gScream.Player2.BaseMana = 10; gScream.Player2.UsedMana = 0; gScream.CurrentPlayer = gScream.Player2;
        Check(gScream.Process(PlayCardTask.Spell(gScream.Player2, Entity.FromCard(gScream.Player2, Cards.FromId("SW_313"), zone: gScream.Player2.HandZone))), "ps P2 plays SW_313");
        var psFaceless = Entity.FromCard(gScream.Player2, Cards.FromId("EX1_564"), zone: gScream.Player2.HandZone);
        psFaceless[GameTag.COST] = 1;
        Check(gScream.Process(PlayCardTask.MinionTarget(gScream.Player2, psFaceless, (ICharacter)p1Raider)), "ps P2 plays 1m Faceless copying P1 Raider");
        gScream.Player1.BaseMana = 10; gScream.Player1.UsedMana = 0; gScream.CurrentPlayer = gScream.Player1;
        Check(gScream.Process(PlayCardTask.Spell(gScream.Player1, Entity.FromCard(gScream.Player1, Cards.FromId("LOOT_008"), zone: gScream.Player1.HandZone))), "ps P1 casts Psychic Scream");
        foreach (var src in new[] { gScream, gScream.CloneExact() })
        {
            var fairPs = FairBotState.Create(src, 1, 7, DeckStyle.Tempo, secretOpts);
            var qPs = fairPs.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313");
            Check(qPs[(GameTag)33070] == p1Raider.Card.Identity && qPs[(GameTag)33071] == 0,
                $"SW_313 post-Psychic-Scream tracks Raider ({p1Raider.Card.Identity}) by incarnation, got [{qPs[(GameTag)33070]},{qPs[(GameTag)33071]}]");
            var simPs = fairPs.FingerprintGame.CloneExact();
            simPs.Player2.BaseMana = 10; simPs.Player2.UsedMana = 0; simPs.CurrentPlayer = simPs.Player2;
            Check(simPs.Process(PlayCardTask.Minion(simPs.Player2, Entity.FromCard(simPs.Player2, Cards.FromId("CS2_168"), zone: simPs.Player2.HandZone), 0)), "ps sim another Raider");
            Check(simPs.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313").QuestProgress == 1,
                "post-Psychic-Scream Raider replay must keep SW_313 at QuestProgress 1");
        }

        // 17. Okani-countered spell that still advances SW_450 and SW_433 in the engine preserves confirmed wire progress triggers.
        FairBotState RunOkaniQuest(string questId, out Game raw)
        {
            var g = Fixture(CardClass.MAGE);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId(questId), zone: g.Player2.HandZone))), "okq P2 plays " + questId);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0; g.CurrentPlayer = g.Player1;
            var ok = Entity.FromCard(g.Player1, Cards.FromId("TSC_032"), zone: g.Player1.HandZone);
            Check(g.Process(PlayCardTask.Minion(g.Player1, ok, 0)), "okq P1 plays Okani");
            var dec = g.GetPendingDecisions().Single(d => d.ControllerId == g.Player1.Id);
            var pick = dec.Options.Single(o => g.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(dec.Id, dec.ControllerId, new[] { pick }), out var okErr), "okq P1 picks Counter Spell: " + okErr);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            Check(g.Process(PlayCardTask.SpellTarget(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("CS2_024"), zone: g.Player2.HandZone), g.Player1.Hero)), "okq P2 plays Okani-countered Frostbolt");
            raw = g;
            return FairBotState.Create(g, 1, 7, DeckStyle.Tempo, secretOpts);
        }
        var fairOk433 = RunOkaniQuest("SW_433", out var rawOk433);
        foreach (var fv in new[] { fairOk433, FairBotState.Create(rawOk433.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts) })
        {
            int okSw433 = fv.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433")[(GameTag)33075];
            Check(okSw433 == 1, $"Okani-countered Frostbolt preserves SW_433=1 (got {okSw433})");
        }
        var fairOkQ = RunOkaniQuest("SW_450", out var rawOk450);
        foreach (var fv in new[] { fairOkQ, FairBotState.Create(rawOk450.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts) })
        {
            int okSw450 = fv.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450")[(GameTag)33075];
            Check(okSw450 == 2, $"Okani-countered Frostbolt preserves SW_450=2 (got {okSw450})");
            var simOkQ = fv.FingerprintGame.CloneExact();
            simOkQ.Player2.BaseMana = 10; simOkQ.Player2.UsedMana = 0; simOkQ.CurrentPlayer = simOkQ.Player2;
            Check(simOkQ.Process(PlayCardTask.SpellTarget(simOkQ.Player2, Entity.FromCard(simOkQ.Player2, Cards.FromId("CS2_024"), zone: simOkQ.Player2.HandZone), simOkQ.Player1.Hero)), "okq sim duplicate Frostbolt");
            Check(simOkQ.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450").QuestProgress == 1,
                "simulated duplicate Frostbolt after Okani-countered Frostbolt keeps SW_450 at QuestProgress 1");
        }

        // Hidden completed Secret + Counterspell-countered Fireball under SW_450 on packet-free CloneExact must NOT attribute Fireball.
        var gHiddenCnt = Fixture(CardClass.MAGE);
        gHiddenCnt.Player2.BaseMana = 10; gHiddenCnt.Player2.UsedMana = 0; gHiddenCnt.CurrentPlayer = gHiddenCnt.Player2;
        Check(gHiddenCnt.Process(PlayCardTask.Spell(gHiddenCnt.Player2, Entity.FromCard(gHiddenCnt.Player2, Cards.FromId("SW_450"), zone: gHiddenCnt.Player2.HandZone))), "hc P2 SW_450");
        gHiddenCnt.Player1.BaseMana = 10; gHiddenCnt.Player1.UsedMana = 0; gHiddenCnt.CurrentPlayer = gHiddenCnt.Player1;
        var csHc = Entity.FromCard(gHiddenCnt.Player1, Cards.FromId("EX1_287"), zone: gHiddenCnt.Player1.HandZone);
        Check(gHiddenCnt.Process(PlayCardTask.Spell(gHiddenCnt.Player1, csHc)), "hc P1 Counterspell");
        csHc.IsExhausted = false;
        gHiddenCnt.Player2.BaseMana = 10; gHiddenCnt.Player2.UsedMana = 0; gHiddenCnt.CurrentPlayer = gHiddenCnt.Player2;
        Check(gHiddenCnt.Process(PlayCardTask.SpellTarget(gHiddenCnt.Player2, Entity.FromCard(gHiddenCnt.Player2, Cards.FromId("CS2_029"), zone: gHiddenCnt.Player2.HandZone), gHiddenCnt.Player1.Hero)), "hc countered Fireball");
        gHiddenCnt.Player2.BaseMana = 10; gHiddenCnt.Player2.UsedMana = 0;
        Check(gHiddenCnt.Process(PlayCardTask.Spell(gHiddenCnt.Player2, Entity.FromCard(gHiddenCnt.Player2, Cards.FromId("EX1_295"), zone: gHiddenCnt.Player2.HandZone))), "hc hidden Ice Block");
        var fairHc = FairBotState.Create(gHiddenCnt.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int hcMask = fairHc.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450")[(GameTag)33075];
        Check(hcMask == 0, $"Counterspell Fireball + hidden Ice Block on CloneExact keeps SW_450 mask 0, got {hcMask}");

        // 18. Packet-free CloneExact() countered-spell recovery on SW_450t (stage 1) and SW_313 (stage 0).
        var gOkStage1 = Fixture(CardClass.MAGE);
        Entity.FromCard(gOkStage1.Player2, Cards.FromId("CS2_029"), zone: gOkStage1.Player2.DeckZone);
        gOkStage1.Player2.BaseMana = 10; gOkStage1.Player2.UsedMana = 0; gOkStage1.CurrentPlayer = gOkStage1.Player2;
        Check(gOkStage1.Process(PlayCardTask.Spell(gOkStage1.Player2, Entity.FromCard(gOkStage1.Player2, Cards.FromId("SW_450"), zone: gOkStage1.Player2.HandZone))), "os1 SW_450");
        Check(gOkStage1.Process(PlayCardTask.SpellTarget(gOkStage1.Player2, Entity.FromCard(gOkStage1.Player2, Cards.FromId("CS2_029"), zone: gOkStage1.Player2.HandZone), gOkStage1.Player1.Hero)), "os1 Fire");
        Check(gOkStage1.Process(PlayCardTask.SpellTarget(gOkStage1.Player2, Entity.FromCard(gOkStage1.Player2, Cards.FromId("CS2_024"), zone: gOkStage1.Player2.HandZone), gOkStage1.Player1.Hero)), "os1 Frost");
        Check(gOkStage1.Process(PlayCardTask.Spell(gOkStage1.Player2, Entity.FromCard(gOkStage1.Player2, Cards.FromId("CS2_023"), zone: gOkStage1.Player2.HandZone))), "os1 Arcane");
        gOkStage1.Player1.BaseMana = 10; gOkStage1.Player1.UsedMana = 0; gOkStage1.CurrentPlayer = gOkStage1.Player1;
        var okStage1 = Entity.FromCard(gOkStage1.Player1, Cards.FromId("TSC_032"), zone: gOkStage1.Player1.HandZone);
        Check(gOkStage1.Process(PlayCardTask.Minion(gOkStage1.Player1, okStage1, 0)), "os1 P1 Okani");
        var decOs1 = gOkStage1.GetPendingDecisions().Single(d => d.ControllerId == gOkStage1.Player1.Id);
        var pickOs1 = decOs1.Options.Single(o => gOkStage1.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gOkStage1.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decOs1.Id, decOs1.ControllerId, new[] { pickOs1 }), out var os1Err), "os1 pick Counter Spell: " + os1Err);
        gOkStage1.Player2.BaseMana = 10; gOkStage1.Player2.UsedMana = 0; gOkStage1.CurrentPlayer = gOkStage1.Player2;
        Check(gOkStage1.Process(PlayCardTask.SpellTarget(gOkStage1.Player2, Entity.FromCard(gOkStage1.Player2, Cards.FromId("CS2_024"), zone: gOkStage1.Player2.HandZone), gOkStage1.Player1.Hero)), "os1 Okani-countered Frostbolt");
        var fairOs1 = FairBotState.Create(gOkStage1.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int os1Mask = fairOs1.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t")[(GameTag)33075];
        Check(os1Mask == 2, $"SW_450t packet-free CloneExact recovers Okani-countered Frostbolt (mask 2), got {os1Mask}");
        var simOs1 = fairOs1.FingerprintGame.CloneExact();
        simOs1.Player2.BaseMana = 10; simOs1.Player2.UsedMana = 0; simOs1.CurrentPlayer = simOs1.Player2;
        Check(simOs1.Process(PlayCardTask.SpellTarget(simOs1.Player2, Entity.FromCard(simOs1.Player2, Cards.FromId("CS2_024"), zone: simOs1.Player2.HandZone), simOs1.Player1.Hero)), "os1 sim dup Frostbolt");
        Check(simOs1.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t").QuestProgress == 1,
            "simulated duplicate Frostbolt on SW_450t stays at QuestProgress 1");

        var gOkPal = Fixture(CardClass.PALADIN);
        gOkPal.Player2.BaseMana = 10; gOkPal.Player2.UsedMana = 0; gOkPal.CurrentPlayer = gOkPal.Player2;
        Check(gOkPal.Process(PlayCardTask.Spell(gOkPal.Player2, Entity.FromCard(gOkPal.Player2, Cards.FromId("SW_313"), zone: gOkPal.Player2.HandZone))), "okp SW_313");
        gOkPal.Player1.BaseMana = 10; gOkPal.Player1.UsedMana = 0; gOkPal.CurrentPlayer = gOkPal.Player1;
        var okPal = Entity.FromCard(gOkPal.Player1, Cards.FromId("TSC_032"), zone: gOkPal.Player1.HandZone);
        Check(gOkPal.Process(PlayCardTask.Minion(gOkPal.Player1, okPal, 0)), "okp P1 Okani");
        var decOkp = gOkPal.GetPendingDecisions().Single(d => d.ControllerId == gOkPal.Player1.Id);
        var pickOkp = decOkp.Options.Single(o => gOkPal.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gOkPal.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decOkp.Id, decOkp.ControllerId, new[] { pickOkp }), out var okpErr), "okp pick Counter Spell: " + okpErr);
        gOkPal.Player2.BaseMana = 10; gOkPal.Player2.UsedMana = 0; gOkPal.CurrentPlayer = gOkPal.Player2;
        var mirrorImg = Cards.FromId("CS2_027"); // 1-cost spell
        Check(gOkPal.Process(PlayCardTask.Spell(gOkPal.Player2, Entity.FromCard(gOkPal.Player2, mirrorImg, zone: gOkPal.Player2.HandZone))), "okp Okani-countered Mirror Image");
        var fairOkp = FairBotState.Create(gOkPal.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        var qOkp = fairOkp.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313");
        Check(qOkp[(GameTag)33070] == mirrorImg.Identity,
            $"SW_313 packet-free CloneExact recovers Okani-countered Mirror Image ({mirrorImg.Identity}), got {qOkp[(GameTag)33070]}");
        var simOkp = fairOkp.FingerprintGame.CloneExact();
        simOkp.Player2.BaseMana = 10; simOkp.Player2.UsedMana = 0; simOkp.CurrentPlayer = simOkp.Player2;
        Check(simOkp.Process(PlayCardTask.Spell(simOkp.Player2, Entity.FromCard(simOkp.Player2, mirrorImg, zone: simOkp.Player2.HandZone))), "okp sim dup Mirror Image");
        Check(simOkp.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313").QuestProgress == 1,
            "simulated duplicate Mirror Image on SW_313 stays at QuestProgress 1");

        // 19. Packet-free CloneExact() earlier-stage Okani-countered spell completion (Mage SW_450t, Priest SW_433t, Paladin SW_313t).
        Game BuildMageS0Okani(string s1SpellId)
        {
            var g = Fixture(CardClass.MAGE);
            Entity.FromCard(g.Player2, Cards.FromId("CS2_029"), zone: g.Player2.DeckZone);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("SW_450"), zone: g.Player2.HandZone))), "ms0 SW_450");
            Check(g.Process(PlayCardTask.SpellTarget(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("CS2_029"), zone: g.Player2.HandZone), g.Player1.Hero)), "ms0 Fire");
            Check(g.Process(PlayCardTask.Spell(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("CS2_023"), zone: g.Player2.HandZone))), "ms0 Arcane");
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0; g.CurrentPlayer = g.Player1;
            var ok = Entity.FromCard(g.Player1, Cards.FromId("TSC_032"), zone: g.Player1.HandZone);
            Check(g.Process(PlayCardTask.Minion(g.Player1, ok, 0)), "ms0 P1 Okani");
            var dec = g.GetPendingDecisions().Single(d => d.ControllerId == g.Player1.Id);
            var pick = dec.Options.Single(o => g.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(dec.Id, dec.ControllerId, new[] { pick }), out var err), "ms0 pick Counter Spell: " + err);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            Check(g.Process(PlayCardTask.SpellTarget(g.Player2, Entity.FromCard(g.Player2, Cards.FromId("CS2_024"), zone: g.Player2.HandZone), g.Player1.Hero)), "ms0 Okani-countered Frostbolt");
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0;
            Check(g.Process(PlayCardTask.SpellTarget(g.Player2, Entity.FromCard(g.Player2, Cards.FromId(s1SpellId), zone: g.Player2.HandZone), g.Player1.Hero)), "ms0 s1 " + s1SpellId);
            return g;
        }
        var fairMs0Fire = FairBotState.Create(BuildMageS0Okani("CS2_029").CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairMs0Fire.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t")[(GameTag)33075] == 1,
            "SW_450t packet-free CloneExact recovers Stage 1 Fire (1) after Okani-countered Stage 0 Frostbolt");
        var fairMs0Frost = FairBotState.Create(BuildMageS0Okani("CS2_024").CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        Check(fairMs0Frost.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t")[(GameTag)33075] == 2,
            "SW_450t packet-free CloneExact recovers Stage 1 Frost (2) after Okani-countered Stage 0 Frostbolt");

        var gPrS0Ok = Fixture(CardClass.PRIEST);
        gPrS0Ok.Player2.BaseMana = 10; gPrS0Ok.Player2.UsedMana = 0; gPrS0Ok.CurrentPlayer = gPrS0Ok.Player2;
        Check(gPrS0Ok.Process(PlayCardTask.Spell(gPrS0Ok.Player2, Entity.FromCard(gPrS0Ok.Player2, Cards.FromId("SW_433"), zone: gPrS0Ok.Player2.HandZone))), "ps0 SW_433");
        Check(gPrS0Ok.Process(PlayCardTask.Minion(gPrS0Ok.Player2, Entity.FromCard(gPrS0Ok.Player2, Cards.FromId("CS2_172"), zone: gPrS0Ok.Player2.HandZone), 0)), "ps0 2m");
        Check(gPrS0Ok.Process(PlayCardTask.Minion(gPrS0Ok.Player2, Entity.FromCard(gPrS0Ok.Player2, Cards.FromId("CS2_122"), zone: gPrS0Ok.Player2.HandZone), 0)), "ps0 3m");
        gPrS0Ok.Player1.BaseMana = 10; gPrS0Ok.Player1.UsedMana = 0; gPrS0Ok.CurrentPlayer = gPrS0Ok.Player1;
        var okPrS0 = Entity.FromCard(gPrS0Ok.Player1, Cards.FromId("TSC_032"), zone: gPrS0Ok.Player1.HandZone);
        Check(gPrS0Ok.Process(PlayCardTask.Minion(gPrS0Ok.Player1, okPrS0, 0)), "ps0 P1 Okani");
        var decPrS0 = gPrS0Ok.GetPendingDecisions().Single(d => d.ControllerId == gPrS0Ok.Player1.Id);
        var pickPrS0 = decPrS0.Options.Single(o => gPrS0Ok.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gPrS0Ok.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decPrS0.Id, decPrS0.ControllerId, new[] { pickPrS0 }), out var prS0Err), "ps0 pick Counter Spell: " + prS0Err);
        gPrS0Ok.Player2.BaseMana = 10; gPrS0Ok.Player2.UsedMana = 0; gPrS0Ok.CurrentPlayer = gPrS0Ok.Player2;
        Check(gPrS0Ok.Process(PlayCardTask.SpellTarget(gPrS0Ok.Player2, Entity.FromCard(gPrS0Ok.Player2, Cards.FromId("CS2_029"), zone: gPrS0Ok.Player2.HandZone), gPrS0Ok.Player1.Hero)), "ps0 Okani-countered 4m Fireball");
        gPrS0Ok.Player2.BaseMana = 10; gPrS0Ok.Player2.UsedMana = 0;
        Check(gPrS0Ok.Process(PlayCardTask.Minion(gPrS0Ok.Player2, Entity.FromCard(gPrS0Ok.Player2, Cards.FromId("CS2_187"), zone: gPrS0Ok.Player2.HandZone), 0)), "ps0 s1 5m");
        var fairPrS0 = FairBotState.Create(gPrS0Ok.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int prS0Mask = fairPrS0.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_433t")[(GameTag)33075];
        Check(prS0Mask == 1, $"SW_433t packet-free CloneExact recovers Stage 1 5m bit (1) after Okani-countered Stage 0 4m spell, got {prS0Mask}");

        var gPalS0Ok = Fixture(CardClass.PALADIN);
        gPalS0Ok.Player2.BaseMana = 10; gPalS0Ok.Player2.UsedMana = 0; gPalS0Ok.CurrentPlayer = gPalS0Ok.Player2;
        Check(gPalS0Ok.Process(PlayCardTask.Spell(gPalS0Ok.Player2, Entity.FromCard(gPalS0Ok.Player2, Cards.FromId("SW_313"), zone: gPalS0Ok.Player2.HandZone))), "pls0 SW_313");
        Check(gPalS0Ok.Process(PlayCardTask.Minion(gPalS0Ok.Player2, Entity.FromCard(gPalS0Ok.Player2, Cards.FromId("CS2_168"), zone: gPalS0Ok.Player2.HandZone), 0)), "pls0 1m A");
        Check(gPalS0Ok.Process(PlayCardTask.Minion(gPalS0Ok.Player2, Entity.FromCard(gPalS0Ok.Player2, Cards.FromId("EX1_029"), zone: gPalS0Ok.Player2.HandZone), 0)), "pls0 1m B");
        gPalS0Ok.Player1.BaseMana = 10; gPalS0Ok.Player1.UsedMana = 0; gPalS0Ok.CurrentPlayer = gPalS0Ok.Player1;
        var okPalS0 = Entity.FromCard(gPalS0Ok.Player1, Cards.FromId("TSC_032"), zone: gPalS0Ok.Player1.HandZone);
        Check(gPalS0Ok.Process(PlayCardTask.Minion(gPalS0Ok.Player1, okPalS0, 0)), "pls0 P1 Okani");
        var decPalS0 = gPalS0Ok.GetPendingDecisions().Single(d => d.ControllerId == gPalS0Ok.Player1.Id);
        var pickPalS0 = decPalS0.Options.Single(o => gPalS0Ok.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gPalS0Ok.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decPalS0.Id, decPalS0.ControllerId, new[] { pickPalS0 }), out var palS0Err), "pls0 pick Counter Spell: " + palS0Err);
        gPalS0Ok.Player2.BaseMana = 10; gPalS0Ok.Player2.UsedMana = 0; gPalS0Ok.CurrentPlayer = gPalS0Ok.Player2;
        Check(gPalS0Ok.Process(PlayCardTask.Spell(gPalS0Ok.Player2, Entity.FromCard(gPalS0Ok.Player2, Cards.FromId("CS2_027"), zone: gPalS0Ok.Player2.HandZone))), "pls0 Okani-countered 1m C");
        var palS1D = Cards.FromId("EX1_008");
        Check(gPalS0Ok.Process(PlayCardTask.Minion(gPalS0Ok.Player2, Entity.FromCard(gPalS0Ok.Player2, palS1D, zone: gPalS0Ok.Player2.HandZone), 0)), "pls0 s1 1m D");
        var fairPalS0 = FairBotState.Create(gPalS0Ok.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int palS0Slot = fairPalS0.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t")[(GameTag)33070];
        Check(palS0Slot == palS1D.Identity,
            $"SW_313t packet-free CloneExact recovers Stage 1 1m D ({palS1D.Identity}) after Okani-countered Stage 0 1m spell, got {palS0Slot}");

        // 20. Combined Okani-countered Stage 0 completion + hidden Secret in Stage 1 on packet-free CloneExact().
        var gMs0Sec = Fixture(CardClass.MAGE);
        Entity.FromCard(gMs0Sec.Player2, Cards.FromId("CS2_029"), zone: gMs0Sec.Player2.DeckZone);
        gMs0Sec.Player2.BaseMana = 10; gMs0Sec.Player2.UsedMana = 0; gMs0Sec.CurrentPlayer = gMs0Sec.Player2;
        Check(gMs0Sec.Process(PlayCardTask.Spell(gMs0Sec.Player2, Entity.FromCard(gMs0Sec.Player2, Cards.FromId("SW_450"), zone: gMs0Sec.Player2.HandZone))), "ms0sec SW_450");
        Check(gMs0Sec.Process(PlayCardTask.SpellTarget(gMs0Sec.Player2, Entity.FromCard(gMs0Sec.Player2, Cards.FromId("CS2_029"), zone: gMs0Sec.Player2.HandZone), gMs0Sec.Player1.Hero)), "ms0sec Fire");
        Check(gMs0Sec.Process(PlayCardTask.Spell(gMs0Sec.Player2, Entity.FromCard(gMs0Sec.Player2, Cards.FromId("CS2_023"), zone: gMs0Sec.Player2.HandZone))), "ms0sec Arcane");
        gMs0Sec.Player1.BaseMana = 10; gMs0Sec.Player1.UsedMana = 0; gMs0Sec.CurrentPlayer = gMs0Sec.Player1;
        var okMs0Sec = Entity.FromCard(gMs0Sec.Player1, Cards.FromId("TSC_032"), zone: gMs0Sec.Player1.HandZone);
        Check(gMs0Sec.Process(PlayCardTask.Minion(gMs0Sec.Player1, okMs0Sec, 0)), "ms0sec P1 Okani");
        var decMs0Sec = gMs0Sec.GetPendingDecisions().Single(d => d.ControllerId == gMs0Sec.Player1.Id);
        var pickMs0Sec = decMs0Sec.Options.Single(o => gMs0Sec.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gMs0Sec.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decMs0Sec.Id, decMs0Sec.ControllerId, new[] { pickMs0Sec }), out var ms0SecErr), "ms0sec pick Counter Spell: " + ms0SecErr);
        gMs0Sec.Player2.BaseMana = 10; gMs0Sec.Player2.UsedMana = 0; gMs0Sec.CurrentPlayer = gMs0Sec.Player2;
        Check(gMs0Sec.Process(PlayCardTask.SpellTarget(gMs0Sec.Player2, Entity.FromCard(gMs0Sec.Player2, Cards.FromId("CS2_024"), zone: gMs0Sec.Player2.HandZone), gMs0Sec.Player1.Hero)), "ms0sec Okani-countered Frostbolt");
        gMs0Sec.Player2.BaseMana = 10; gMs0Sec.Player2.UsedMana = 0;
        Check(gMs0Sec.Process(PlayCardTask.Spell(gMs0Sec.Player2, Entity.FromCard(gMs0Sec.Player2, Cards.FromId("EX1_295"), zone: gMs0Sec.Player2.HandZone))), "ms0sec s1 hidden Ice Block");
        gMs0Sec.Player2.BaseMana = 10; gMs0Sec.Player2.UsedMana = 0;
        Check(gMs0Sec.Process(PlayCardTask.SpellTarget(gMs0Sec.Player2, Entity.FromCard(gMs0Sec.Player2, Cards.FromId("CS2_029"), zone: gMs0Sec.Player2.HandZone), gMs0Sec.Player1.Hero)), "ms0sec s1 Fireball");
        var fairMs0Sec = FairBotState.Create(gMs0Sec.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int ms0SecMask = fairMs0Sec.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t")[(GameTag)33075];
        Check(ms0SecMask == 1, $"SW_450t Okani+Secret packet-free CloneExact recovers Fire bit (1), got {ms0SecMask}");
        var simMs0Sec = fairMs0Sec.FingerprintGame.CloneExact();
        simMs0Sec.Player2.BaseMana = 10; simMs0Sec.Player2.UsedMana = 0; simMs0Sec.CurrentPlayer = simMs0Sec.Player2;
        Check(simMs0Sec.Process(PlayCardTask.SpellTarget(simMs0Sec.Player2, Entity.FromCard(simMs0Sec.Player2, Cards.FromId("CS2_029"), zone: simMs0Sec.Player2.HandZone), simMs0Sec.Player1.Hero)), "ms0sec sim dup Fireball");
        Check(simMs0Sec.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_450t").QuestProgress == 2,
            "SW_450t Okani+Secret simulated duplicate Fireball stays at QuestProgress 2");

        var gPalS0Sec = Fixture(CardClass.PALADIN);
        gPalS0Sec.Player2.BaseMana = 10; gPalS0Sec.Player2.UsedMana = 0; gPalS0Sec.CurrentPlayer = gPalS0Sec.Player2;
        Check(gPalS0Sec.Process(PlayCardTask.Spell(gPalS0Sec.Player2, Entity.FromCard(gPalS0Sec.Player2, Cards.FromId("SW_313"), zone: gPalS0Sec.Player2.HandZone))), "pls0sec SW_313");
        Check(gPalS0Sec.Process(PlayCardTask.Minion(gPalS0Sec.Player2, Entity.FromCard(gPalS0Sec.Player2, Cards.FromId("CS2_168"), zone: gPalS0Sec.Player2.HandZone), 0)), "pls0sec 1m A");
        Check(gPalS0Sec.Process(PlayCardTask.Minion(gPalS0Sec.Player2, Entity.FromCard(gPalS0Sec.Player2, Cards.FromId("EX1_029"), zone: gPalS0Sec.Player2.HandZone), 0)), "pls0sec 1m B");
        gPalS0Sec.Player1.BaseMana = 10; gPalS0Sec.Player1.UsedMana = 0; gPalS0Sec.CurrentPlayer = gPalS0Sec.Player1;
        var okPalS0Sec = Entity.FromCard(gPalS0Sec.Player1, Cards.FromId("TSC_032"), zone: gPalS0Sec.Player1.HandZone);
        Check(gPalS0Sec.Process(PlayCardTask.Minion(gPalS0Sec.Player1, okPalS0Sec, 0)), "pls0sec P1 Okani");
        var decPalS0Sec = gPalS0Sec.GetPendingDecisions().Single(d => d.ControllerId == gPalS0Sec.Player1.Id);
        var pickPalS0Sec = decPalS0Sec.Options.Single(o => gPalS0Sec.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gPalS0Sec.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decPalS0Sec.Id, decPalS0Sec.ControllerId, new[] { pickPalS0Sec }), out var palS0SecErr), "pls0sec pick Counter Spell: " + palS0SecErr);
        gPalS0Sec.Player2.BaseMana = 10; gPalS0Sec.Player2.UsedMana = 0; gPalS0Sec.CurrentPlayer = gPalS0Sec.Player2;
        Check(gPalS0Sec.Process(PlayCardTask.Spell(gPalS0Sec.Player2, Entity.FromCard(gPalS0Sec.Player2, Cards.FromId("CS2_027"), zone: gPalS0Sec.Player2.HandZone))), "pls0sec Okani-countered 1m C");
        gPalS0Sec.Player2.BaseMana = 10; gPalS0Sec.Player2.UsedMana = 0;
        Check(gPalS0Sec.Process(PlayCardTask.Spell(gPalS0Sec.Player2, Entity.FromCard(gPalS0Sec.Player2, Cards.FromId("EX1_130"), zone: gPalS0Sec.Player2.HandZone))), "pls0sec s1 hidden Noble Sacrifice");
        var palS1SecD = Cards.FromId("EX1_008");
        Check(gPalS0Sec.Process(PlayCardTask.Minion(gPalS0Sec.Player2, Entity.FromCard(gPalS0Sec.Player2, palS1SecD, zone: gPalS0Sec.Player2.HandZone), 0)), "pls0sec s1 1m D");
        var fairPalS0Sec = FairBotState.Create(gPalS0Sec.CloneExact(), 1, 7, DeckStyle.Tempo, secretOpts);
        int palS0SecSlot = fairPalS0Sec.FingerprintGame.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t")[(GameTag)33070];
        Check(palS0SecSlot == palS1SecD.Identity,
            $"SW_313t Okani+Secret packet-free CloneExact recovers 1m D ({palS1SecD.Identity}), got {palS0SecSlot}");
        var simPalS0Sec = fairPalS0Sec.FingerprintGame.CloneExact();
        simPalS0Sec.Player2.BaseMana = 10; simPalS0Sec.Player2.UsedMana = 0; simPalS0Sec.CurrentPlayer = simPalS0Sec.Player2;
        Check(simPalS0Sec.Process(PlayCardTask.Minion(simPalS0Sec.Player2, Entity.FromCard(simPalS0Sec.Player2, palS1SecD, zone: simPalS0Sec.Player2.HandZone), 0)), "pls0sec sim dup 1m D");
        Check(simPalS0Sec.Player2.SecretZone.ModernQuests.Single(q => q.Card.Id == "SW_313t").QuestProgress == 2,
            "SW_313t Okani+Secret simulated duplicate 1m D stays at QuestProgress 2");
    }

    public static void TestOkaniSecretChoiceRedactedForOpponent()
    {
        FairBotState BuildOkani(string pickCardId, out int mutanusId)
        {
            var g = Fixture(CardClass.MAGE);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            var ok = Entity.FromCard(g.Player2, Cards.FromId("TSC_032"), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Minion(g.Player2, ok, 0)), "P2 plays Okani");
            var dec = g.GetPendingDecisions().Single(d => d.ControllerId == g.Player2.Id);
            var pick = dec.Options.Single(o => g.IdEntityDic[o.EntityId].Card.Id == pickCardId).OptionId;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(dec.Id, dec.ControllerId, new[] { pick }), out var okErr), "P2 picks " + pickCardId + ": " + okErr);
            for (int i = 0; i < 3; i++) Entity.FromCard(g.Player2, Cards.FromId("CS2_182"), zone: g.Player2.HandZone);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0; g.CurrentPlayer = g.Player1;
            mutanusId = Entity.FromCard(g.Player1, Cards.FromId("WC_030"), zone: g.Player1.HandZone).Id;
            return FairBotState.Create(g, 1, 7, DeckStyle.Tempo);
        }
        var vMinion = BuildOkani("TSC_032t", out int m1);
        var vSpell = BuildOkani("TSC_032t2", out int m2);
        Check(FairFingerprint(vMinion) == FairFingerprint(vSpell), "Okani minion vs spell choice produces identical FairFingerprint");
        Check(GoldenPublicKey.For(vMinion) == GoldenPublicKey.For(vSpell), "Okani minion vs spell choice produces identical GoldenPublicKey");
        Check(vMinion.FingerprintGame.Player2.BoardZone.Single(m => m.Card.Id == "TSC_032")[(GameTag)31091] == 0, "Okani tag 31091 redacted");
        Check(!vMinion.FingerprintGame.IdEntityDic.Values.OfType<Enchantment>().Any(e => e.Card.Id == "TSC_032e3" && e[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0),
            "Okani TSC_032e3 TAG_SCRIPT_DATA_NUM_1 redacted");
        var afterM1 = vMinion.Apply(vMinion.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == m1));
        var afterM2 = vSpell.Apply(vSpell.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == m2));
        Check(afterM1.Facts.Own.UnconfirmedMutanusUnknowns.SequenceEqual(new[] { 3 })
            && afterM2.Facts.Own.UnconfirmedMutanusUnknowns.SequenceEqual(new[] { 3 }),
            "Okani secret choice does not leak into Mutanus disruption credit");

        // Stolen opposing Okani (e.g. Sylvanas EX1_016) still has opponent provenance and MUST be redacted.
        FairBotState BuildStolenOkani(string pickCardId)
        {
            var g = Fixture(CardClass.MAGE);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            var ok = Entity.FromCard(g.Player2, Cards.FromId("TSC_032"), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Minion(g.Player2, ok, 0)), "steal: P2 plays Okani");
            var dec = g.GetPendingDecisions().Single(d => d.ControllerId == g.Player2.Id);
            var pick = dec.Options.Single(o => g.IdEntityDic[o.EntityId].Card.Id == pickCardId).OptionId;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(dec.Id, dec.ControllerId, new[] { pick }), out var okErr), "steal: P2 picks " + pickCardId + ": " + okErr);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0; g.CurrentPlayer = g.Player1;
            var syl = Board(g, true, "EX1_016");
            syl.ToBeDestroyed = true;
            g.DeathProcessingAndAuraUpdate();
            Check(g.Player1.BoardZone.Any(m => m.Id == ok.Id), "steal: P1 now controls opposing Okani");
            return FairBotState.Create(g, 1, 7, DeckStyle.Tempo);
        }
        var stolenMin = BuildStolenOkani("TSC_032t");
        var stolenSpl = BuildStolenOkani("TSC_032t2");
        Check(FairFingerprint(stolenMin) == FairFingerprint(stolenSpl), "stolen Okani minion vs spell choice identical FairFingerprint");
        Check(GoldenPublicKey.For(stolenMin) == GoldenPublicKey.For(stolenSpl), "stolen Okani minion vs spell choice identical GoldenPublicKey");
        Check(stolenMin.FingerprintGame.Player1.BoardZone.Single(m => m.Card.Id == "TSC_032")[(GameTag)31091] == 0, "stolen Okani tag 31091 redacted");
        Check(!stolenMin.FingerprintGame.IdEntityDic.Values.OfType<Enchantment>().Any(e => e.Card.Id == "TSC_032e3" && e[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0),
            "stolen Okani TSC_032e3 payload redacted");

        // Reply projection: bot's own Okani choice stays hidden in opponent Policy search, preserved in Actual outcome replay.
        var gOwnOk = Fixture(CardClass.MAGE);
        gOwnOk.Player1.BaseMana = 10; gOwnOk.Player1.UsedMana = 0; gOwnOk.CurrentPlayer = gOwnOk.Player1;
        var ownOk = Entity.FromCard(gOwnOk.Player1, Cards.FromId("TSC_032"), zone: gOwnOk.Player1.HandZone);
        Check(gOwnOk.Process(PlayCardTask.Minion(gOwnOk.Player1, ownOk, 0)), "reply: P1 plays own Okani");
        var decOwn = gOwnOk.GetPendingDecisions().Single(d => d.ControllerId == gOwnOk.Player1.Id);
        var ownPick = decOwn.Options.Single(o => gOwnOk.IdEntityDic[o.EntityId].Card.Id == "TSC_032t2").OptionId;
        Check(gOwnOk.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decOwn.Id, decOwn.ControllerId, new[] { ownPick }), out var ownErr), "reply: P1 picks Counter Spell: " + ownErr);
        Entity.FromCard(gOwnOk.Player2, Cards.FromId("CS2_024"), zone: gOwnOk.Player2.HandZone);
        var ownReplyEnd = FairBotState.Create(gOwnOk, 1, 7, DeckStyle.Tempo, new FairOptions { MaterializeOwnDeckTriggers = true }).ForReplyEndTurn();
        int unkCount = ownReplyEnd.Facts.Opponent.Hand.Count(c => c.Unknown);
        var (actualReply, policyReply) = ownReplyEnd.SampleReplyRoots(Enumerable.Repeat("CS2_024", unkCount).ToArray(), 7, false, searchPolicy: true);
        Check(policyReply != null && policyReply.FingerprintGame.Player1.BoardZone.Single(m => m.Card.Id == "TSC_032")[(GameTag)31091] == 0,
            "Policy reply masks bot's own Okani choice");
        Check(actualReply.FingerprintGame.Player1.BoardZone.Single(m => m.Card.Id == "TSC_032")[(GameTag)31091] == 2,
            "Actual reply preserves bot's own Okani choice (2)");
        var afterFrost = actualReply.Apply(actualReply.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Target == actualReply.FingerprintGame.Player1.Hero.Id));
        Check(afterFrost.FingerprintGame.Player1.Hero.Damage == 0, "Actual reply Okani countered opponent Frostbolt (0 hero damage)");

        // NeedsActualReplay triggers TurnPlanner replay allowance even when HasOwnSecrets == false.
        var ownOkView = FairBotState.Create(gOwnOk, 1, 7, DeckStyle.Tempo, new FairOptions { MaterializeOwnDeckTriggers = true });
        Check(!ownOkView.HasOwnSecrets && ownOkView.HasOwnOkaniChoice && ownOkView.NeedsActualReplay,
            "own Okani choice sets NeedsActualReplay with no Secrets");
        var plannerJob = TurnPlanner.Job(ownOkView, NpcCatalog.All[0], DeckPlans.DragonWarrior, 7, 1200);
        while (!plannerJob.IsDone) plannerJob.StepNode();
        Check(plannerJob.Result != null, "TurnPlannerJob completed cleanly with NeedsActualReplay");

        // Silenced and dead Okani retaining tag 31091 do NOT trigger HasOwnOkaniChoice.
        var gOkSil = gOwnOk.CloneExact();
        gOkSil.Player1.BoardZone.Single(m => m.Card.Id == "TSC_032")[GameTag.SILENCED] = 1;
        var silView = FairBotState.Create(gOkSil, 1, 7, DeckStyle.Tempo, new FairOptions { MaterializeOwnDeckTriggers = true });
        Check(!silView.HasOwnOkaniChoice, "silenced Okani must not set HasOwnOkaniChoice");
        var gOkDead = gOwnOk.CloneExact();
        var deadOkani = gOkDead.Player1.BoardZone.Single(m => m.Card.Id == "TSC_032");
        gOkDead.Player1.BoardZone.Remove(deadOkani);
        gOkDead.Player1.GraveyardZone.Add(deadOkani);
        deadOkani[GameTag.ZONE] = (int)SabberStoneCore.Enums.Zone.GRAVEYARD;
        deadOkani[GameTag.DAMAGE] = deadOkani.Health;
        var deadView = FairBotState.Create(gOkDead, 1, 7, DeckStyle.Tempo, new FairOptions { MaterializeOwnDeckTriggers = true });
        Check(!deadView.HasOwnOkaniChoice, "dead Okani in graveyard must not set HasOwnOkaniChoice");

        // TurnLine caches NeedsActualReplay across Release() when Okani is played from hand.
        var gOkHand = Fixture(CardClass.MAGE);
        gOkHand.Player1.BaseMana = 10; gOkHand.Player1.UsedMana = 0; gOkHand.CurrentPlayer = gOkHand.Player1;
        Entity.FromCard(gOkHand.Player1, Cards.FromId("TSC_032"), zone: gOkHand.Player1.HandZone);
        var okHandRoot = FairBotState.Create(gOkHand, 1, 7, DeckStyle.Tempo, new FairOptions { MaterializeOwnDeckTriggers = true });
        Check(!okHandRoot.NeedsActualReplay, "root with Okani in hand starts NeedsActualReplay=false");
        var playOkAction = okHandRoot.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD);
        var afterPlayOk = okHandRoot.Apply(playOkAction);
        var chooseOkAction = afterPlayOk.Actions.First();
        var afterChooseOk = afterPlayOk.Apply(chooseOkAction);
        var passLine = new TurnLine { State = okHandRoot };
        var pendingOkLine = new TurnLine { State = afterPlayOk, Origin = passLine, Actions = new List<BotAction> { playOkAction } };
        pendingOkLine.Release();
        Check(afterPlayOk.HasPendingChoice && afterPlayOk.MayNeedActualReplay && pendingOkLine.NeedsActualReplay,
            "TurnLine caches NeedsActualReplay=true across Release() while Okani choice is pending");
        var okLine = new TurnLine { State = afterChooseOk, Origin = passLine, Actions = new List<BotAction> { playOkAction, chooseOkAction } };
        okLine.Release();
        Check(!passLine.NeedsActualReplay && okLine.NeedsActualReplay,
            "TurnLine caches NeedsActualReplay=true across Release() after playing Okani");
        var okHandJob = TurnPlanner.Job(okHandRoot, NpcCatalog.All[0], DeckPlans.DragonWarrior, 7, 1200);
        while (!okHandJob.IsDone) okHandJob.StepNode();
        Check(okHandJob.Result != null, "TurnPlannerJob completed cleanly when Okani starts in hand");

        // Master 6,200-node budget with Okani in hand preserves own-beam capacity for expansions and comparisons.
        var baseProfile = NpcCatalog.All[0];
        var masterBudget = new Budget(28000, 7000, 500, 8, 3, 160, 16, true, 45, 55);
        var masterProfile = new NpcProfile(baseProfile.Id, baseProfile.Version, baseProfile.DisplayName, baseProfile.DeckId,
            baseProfile.HeroSkin, baseProfile.CardBack, baseProfile.Personality, masterBudget, baseProfile.PlanId, baseProfile.HeroSkinPower);
        var gMasterOk = Fixture(CardClass.MAGE);
        gMasterOk.Player1.BaseMana = 10; gMasterOk.Player1.UsedMana = 0; gMasterOk.CurrentPlayer = gMasterOk.Player1;
        Entity.FromCard(gMasterOk.Player1, Cards.FromId("TSC_032"), zone: gMasterOk.Player1.HandZone);
        Entity.FromCard(gMasterOk.Player1, Cards.FromId("CS2_182"), zone: gMasterOk.Player1.HandZone);
        Board(gMasterOk, false, "CS2_122");
        var masterOkRoot = FairBotState.Create(gMasterOk, 1, 7, DeckStyle.Tempo, new FairOptions { MaterializeOwnDeckTriggers = true });
        var masterJob = new TurnPlannerJob(masterOkRoot, masterProfile, DeckPlans.DragonWarrior, 7, 6200, null);
        while (!masterJob.IsDone) masterJob.StepNode();
        Check(masterJob.Expansions > 0 && masterJob.DiagnosticFinalists >= 2 && masterJob.Result.Nodes <= 6200,
            $"Master 6200 cap with Okani in hand expands & compares (expansions={masterJob.Expansions}, finalists={masterJob.DiagnosticFinalists}, nodes={masterJob.Result.Nodes})");

        // Shadow Clone (DMF_513) copying opposing Okani leaves unknown provenance -> MUST be redacted.
        FairBotState BuildShadowClonedOkani(string pickCardId)
        {
            var g = Fixture(CardClass.ROGUE);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0; g.CurrentPlayer = g.Player1;
            var sc = Entity.FromCard(g.Player1, Cards.FromId("DMF_513"), zone: g.Player1.HandZone);
            Check(g.Process(PlayCardTask.Spell(g.Player1, sc)), "sc: P1 plays Shadow Clone");
            sc.IsExhausted = false;
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0; g.CurrentPlayer = g.Player2;
            var ok = Entity.FromCard(g.Player2, Cards.FromId("TSC_032"), zone: g.Player2.HandZone);
            Check(g.Process(PlayCardTask.Minion(g.Player2, ok, 0)), "sc: P2 plays Okani");
            var dec = g.GetPendingDecisions().Single(d => d.ControllerId == g.Player2.Id);
            var pick = dec.Options.Single(o => g.IdEntityDic[o.EntityId].Card.Id == pickCardId).OptionId;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(dec.Id, dec.ControllerId, new[] { pick }), out var scErr), "sc: P2 picks " + pickCardId + ": " + scErr);
            ((Minion)ok).IsExhausted = false;
            Check(g.Process(MinionAttackTask.Any(g.Player2, (Minion)ok, g.Player1.Hero)), "sc: P2 Okani attacks P1 hero triggering Shadow Clone");
            Check(g.Player1.BoardZone.Any(m => m.Card.Id == "TSC_032"), "sc: P1 now controls Shadow-Cloned Okani");
            return FairBotState.Create(g, 1, 7, DeckStyle.Tempo, new FairOptions { RemoveOpponentSecrets = true });
        }
        var scMin = BuildShadowClonedOkani("TSC_032t");
        var scSpl = BuildShadowClonedOkani("TSC_032t2");
        Check(FairFingerprint(scMin) == FairFingerprint(scSpl), "Shadow Clone Okani minion vs spell identical FairFingerprint");
        Check(GoldenPublicKey.For(scMin) == GoldenPublicKey.For(scSpl), "Shadow Clone Okani minion vs spell identical GoldenPublicKey");
        Check(scMin.FingerprintGame.Player1.BoardZone.Single(m => m.Card.Id == "TSC_032")[(GameTag)31091] == 0,
            "Shadow Clone Okani tag 31091 redacted");
        Check(!scMin.FingerprintGame.IdEntityDic.Values.OfType<Enchantment>().Any(e => e.Card.Id == "TSC_032e3" && e[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0),
            "Shadow Clone Okani TSC_032e3 payload redacted");
    }

    public static void TestHighMaxManaThreatForecastUsesOpponentCap()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        var g = Fixture(CardClass.MAGE);
        g.Player1[GameTag.MAXRESOURCES] = 20;
        g.Player2[GameTag.MAXRESOURCES] = 20;
        g.Player2.BaseMana = 11; g.Player2.UsedMana = 0; // next turn 12 mana!
        g.Player1.BaseMana = 12; g.Player1.UsedMana = 0; g.CurrentPlayer = g.Player1;
        Board(g, true, "EX1_100"); // Lorewalker Cho shares cast spells publicly with opponent
        var pyro = Entity.FromCard(g.Player1, Cards.FromId("EX1_279"), zone: g.Player1.HandZone); // 10m, 10 dmg
        var frost = Entity.FromCard(g.Player1, Cards.FromId("CS2_024"), zone: g.Player1.HandZone); // 2m, 3 dmg
        var view0 = FairBotState.Create(g, 1, 7, DeckStyle.Tempo);
        var view1 = view0.Apply(view0.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == pyro.Id && a.Target == g.Player2.Hero.Id));
        var view = view1.Apply(view1.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == frost.Id && a.Target == g.Player2.Hero.Id));
        Check(view.Facts.Opponent.Hand.Count(c => !c.Unknown) == 2 && view.Facts.Opponent.MaxMana == 20,
            $"setup: opponent has {view.Facts.Opponent.Hand.Count(c => !c.Unknown)} known spells and MaxMana {view.Facts.Opponent.MaxMana}");
        double incoming = eval.PublicIncomingDamage(view.Facts);
        Check(incoming >= 13, $"PublicIncomingDamage uses opponent MaxMana (12m => Pyroblast+Frostbolt >= 13), got {incoming:F2}");
    }

    public static void TestMutanusDisruptionPriorOnlyCreditsUnconfirmedBattlecryAgainstUnknowns()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);

        // Case A: Mutanus already on board at root (no Battlecry played) gets NO prior even vs 3 unknown enemy cards.
        var gBoard = Fixture(CardClass.SHAMAN);
        Board(gBoard, true, "WC_030");
        for (int i = 0; i < 3; i++) Entity.FromCard(gBoard.Player2, Cards.FromId("CS2_182"), zone: gBoard.Player2.HandZone);
        var vBoard = View(gBoard);
        Check(vBoard.Facts.Own.UnconfirmedMutanusUnknowns.Count == 0, "Case A: non-Battlecry WC_030 gets no Mutanus prior");

        // Case B: Opponent holds ONLY a publicly known spell (0 unknowns) -> no prior.
        var gKnownSpell = Fixture(CardClass.ROGUE);
        gKnownSpell.Player2.BaseMana = 10; gKnownSpell.Player2.UsedMana = 0; gKnownSpell.CurrentPlayer = gKnownSpell.Player2;
        var p2Spell = Entity.FromCard(gKnownSpell.Player2, Cards.FromId("CS2_024"), zone: gKnownSpell.Player2.HandZone);
        gKnownSpell.Player1.BaseMana = 10; gKnownSpell.Player1.UsedMana = 0; gKnownSpell.CurrentPlayer = gKnownSpell.Player1;
        // Put a known card into P2 hand via Lorewalker Cho? Simpler: bounce isn't for spells, use King Mukla Banana (EX1_014t)!
        var mukla = Entity.FromCard(gKnownSpell.Player1, Cards.FromId("EX1_014"), zone: gKnownSpell.Player1.HandZone);
        Check(gKnownSpell.Process(PlayCardTask.Minion(gKnownSpell.Player1, mukla, 0)), "play Mukla to give public Banana spells");
        gKnownSpell.Player1.BaseMana = 10; gKnownSpell.Player1.UsedMana = 0;
        var mutB = Entity.FromCard(gKnownSpell.Player1, Cards.FromId("WC_030"), zone: gKnownSpell.Player1.HandZone);
        gKnownSpell.Player2.HandZone.Remove(p2Spell);
        var vB = View(gKnownSpell);
        Check(vB.Facts.Opponent.Hand.Count == 2 && vB.Facts.Opponent.Hand.All(c => !c.Unknown), "Case B setup: P2 holds 2 publicly known Banana spells");
        var afterB = vB.Apply(vB.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == mutB.Id));
        Check(afterB.Facts.Own.UnconfirmedMutanusUnknowns.Count == 0, "Case B: WC_030 vs only known spells gets no prior");

        // Case C: Opponent hand is empty when WC_030 resolves, then draws unknown cards via Coldlight Oracle (EX1_050) -> no prior.
        var gEmpty = Fixture(CardClass.SHAMAN);
        gEmpty.Player1.BaseMana = 10; gEmpty.Player1.UsedMana = 0;
        var mutC = Entity.FromCard(gEmpty.Player1, Cards.FromId("WC_030"), zone: gEmpty.Player1.HandZone);
        var oraC = Entity.FromCard(gEmpty.Player1, Cards.FromId("EX1_050"), zone: gEmpty.Player1.HandZone);
        for (int i = 0; i < 4; i++)
        {
            Entity.FromCard(gEmpty.Player1, Cards.FromId("CS2_182"), zone: gEmpty.Player1.DeckZone);
            Entity.FromCard(gEmpty.Player2, Cards.FromId("CS2_182"), zone: gEmpty.Player2.DeckZone);
        }
        var vC = View(gEmpty);
        var afterMutC = vC.Apply(vC.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == mutC.Id));
        var afterOraC = afterMutC.Apply(afterMutC.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == oraC.Id));
        Check(afterOraC.Facts.Opponent.Hand.Count == 2 && afterOraC.Facts.Own.UnconfirmedMutanusUnknowns.Count == 0,
            "Case C: cards drawn after WC_030 resolved earn no Mutanus prior");

        // Case D: Publicly known enemy minion hit by WC_030 (WC_030e attached) -> no double-counted prior even with unknown cards in hand.
        var gHit = Fixture(CardClass.SHAMAN);
        gHit.Player2.BaseMana = 10; gHit.Player2.UsedMana = 0; gHit.CurrentPlayer = gHit.Player2;
        var p2Minion = Entity.FromCard(gHit.Player2, Cards.FromId("CS2_182"), zone: gHit.Player2.HandZone);
        Check(gHit.Process(PlayCardTask.Minion(gHit.Player2, p2Minion, 0)), "P2 plays Yeti");
        gHit.Player1.BaseMana = 10; gHit.Player1.UsedMana = 0; gHit.CurrentPlayer = gHit.Player1;
        var sap = Entity.FromCard(gHit.Player1, Cards.FromId("EX1_581"), zone: gHit.Player1.HandZone);
        Check(gHit.Process(PlayCardTask.SpellTarget(gHit.Player1, sap, (ICharacter)p2Minion)), "bounce Yeti so it is publicly known in P2 hand");
        // Add an unknown spell so mutanusPreUnknown == 1 while WC_030 deterministically eats the known Yeti.
        Entity.FromCard(gHit.Player2, Cards.FromId("CS2_024"), zone: gHit.Player2.HandZone);
        var mutD = Entity.FromCard(gHit.Player1, Cards.FromId("WC_030"), zone: gHit.Player1.HandZone);
        gHit.Player1.BaseMana = 10; gHit.Player1.UsedMana = 0;
        var vD = View(gHit);
        Check(vD.Facts.Opponent.Hand.Count == 2 && vD.Facts.Opponent.Hand.Count(c => !c.Unknown) == 1 && vD.Facts.Opponent.Hand.Count(c => c.Unknown) == 1,
            "Case D setup: P2 holds 1 publicly known minion + 1 unknown card");
        var afterD = vD.Apply(vD.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == mutD.Id));
        Check(afterD.FingerprintGame.Player1.BoardZone.Single(m => m.Id == mutD.Id).AppliedEnchantments.Any(e => e.Card.Id == "WC_030e"),
            "Case D: confirmed WC_030e hit attached");
        Check(afterD.Facts.Own.UnconfirmedMutanusUnknowns.Count == 0, "Case D: confirmed WC_030e hit suppresses unconfirmed prior");

        // Case E: 3 unknown enemy cards, no confirmed hit -> records [3], scores strictly higher than non-Battlecry WC_030, distinct public key.
        var gUnk = Fixture(CardClass.SHAMAN);
        gUnk.Player1.BaseMana = 10; gUnk.Player1.UsedMana = 0;
        for (int i = 0; i < 3; i++) Entity.FromCard(gUnk.Player2, Cards.FromId("CS2_182"), zone: gUnk.Player2.HandZone);
        var mutE = Entity.FromCard(gUnk.Player1, Cards.FromId("WC_030"), zone: gUnk.Player1.HandZone);
        var vE = View(gUnk);
        var afterE = vE.Apply(vE.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == mutE.Id));
        Check(afterE.Facts.Own.UnconfirmedMutanusUnknowns.SequenceEqual(new[] { 3 }),
            $"Case E: expected [3] unconfirmed unknowns, got [{string.Join(",", afterE.Facts.Own.UnconfirmedMutanusUnknowns)}]");
        // Compare against identical root state with WC_030 already on board (no Battlecry).
        var gBase = Fixture(CardClass.SHAMAN);
        gBase.Player1.BaseMana = 10; gBase.Player1.UsedMana = 7;
        for (int i = 0; i < 3; i++) Entity.FromCard(gBase.Player2, Cards.FromId("CS2_182"), zone: gBase.Player2.HandZone);
        Board(gBase, true, "WC_030");
        var vBase = View(gBase);
        Check(afterE.Evaluate(eval) > vBase.Evaluate(eval) + 1.0,
            $"Case E: unconfirmed Mutanus Battlecry ({afterE.Evaluate(eval):F2}) scores above non-Battlecry WC_030 ({vBase.Evaluate(eval):F2})");
        Check(GoldenPublicKey.For(afterE) != GoldenPublicKey.For(vBase),
            "Case E: GoldenPublicKey distinguishes unconfirmed Mutanus prior");

        // Case F: Confirmed WC_030e hit followed by lethal Swamp King Dred (UNG_919) counterattack still suppresses prior.
        var gLethal = Fixture(CardClass.SHAMAN);
        gLethal.Player2.BaseMana = 10; gLethal.Player2.UsedMana = 0; gLethal.CurrentPlayer = gLethal.Player2;
        var fMinion = Entity.FromCard(gLethal.Player2, Cards.FromId("CS2_182"), zone: gLethal.Player2.HandZone); // 4/5 Yeti
        Check(gLethal.Process(PlayCardTask.Minion(gLethal.Player2, fMinion, 0)), "Case F: P2 plays Yeti");
        gLethal.Player1.BaseMana = 10; gLethal.Player1.UsedMana = 0; gLethal.CurrentPlayer = gLethal.Player1;
        var sapF = Entity.FromCard(gLethal.Player1, Cards.FromId("EX1_581"), zone: gLethal.Player1.HandZone);
        Check(gLethal.Process(PlayCardTask.SpellTarget(gLethal.Player1, sapF, (ICharacter)fMinion)), "Case F: Sap Yeti to make it known");
        Board(gLethal, false, "UNG_919"); // 9/9 Swamp King Dred kills 8/9 Mutanus after Battlecry
        Entity.FromCard(gLethal.Player2, Cards.FromId("CS2_024"), zone: gLethal.Player2.HandZone); // 1 unknown spell
        var mutF = Entity.FromCard(gLethal.Player1, Cards.FromId("WC_030"), zone: gLethal.Player1.HandZone);
        gLethal.Player1.BaseMana = 10; gLethal.Player1.UsedMana = 0;
        var vF = View(gLethal);
        Check(vF.Facts.Opponent.Hand.Count(c => !c.Unknown) == 1 && vF.Facts.Opponent.Hand.Count(c => c.Unknown) == 1,
            "Case F setup: P2 holds 1 known Yeti + 1 unknown spell");
        var afterF = vF.Apply(vF.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == mutF.Id));
        Check(!afterF.FingerprintGame.Player1.BoardZone.Any(m => m.Id == mutF.Id),
            "Case F: Swamp King Dred killed Mutanus after Battlecry");
        Check(afterF.Facts.Own.UnconfirmedMutanusUnknowns.Count == 0,
            "Case F: stripped WC_030e hit on dead Mutanus still suppresses unconfirmed prior");
    }

    public static void TestBoundedFallbackReplacesWeakerLocationWithBetterLocation()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);
        // Part A: ineffective Great Hall activation on an unchanged 3/3 must NOT beat END_TURN.
        var gNoop = Fixture(CardClass.PALADIN);
        gNoop.Player1.UsedMana = 10;
        Board(gNoop, true, "CS2_125"); // 3/3 Taunt Ironfur Grizzly only
        var noopLoc = Entity.FromCard(gNoop.Player1, Cards.FromId("REV_983"), zone: gNoop.Player1.BoardZone);
        noopLoc[GameTag.DURABILITY] = 2;
        var sNoop = View(gNoop);
        var jNoop = new BoundedFallbackJob(sNoop, sNoop.Actions, evaluator: eval);
        while (!jNoop.IsDone) jNoop.StepNode();
        Check(jNoop.Result.Type == PlayerTaskType.END_TURN,
            $"Great Hall fallback rejects unchanged 3/3 in favor of END_TURN, got: {jNoop.Result}");

        // Part B: weaker beneficial 3/2 (CANT_ATTACK, placed first) is replaced by stronger 3/2 (placed second), both below passValue.
        var g = Fixture(CardClass.PALADIN);
        g.Player1.UsedMana = 10;
        var mWeak = Board(g, true, "CS2_172"); // 3/2 Bloodfen Raptor, passive non-attacker (placed first)
        mWeak[GameTag.CANT_ATTACK] = 1;
        var mStrong = Board(g, true, "CS2_172"); // 3/2 Bloodfen Raptor (placed second)
        var loc = Entity.FromCard(g.Player1, Cards.FromId("REV_983"), zone: g.Player1.BoardZone);
        loc[GameTag.DURABILITY] = 2;
        var s = View(g);
        var job = new BoundedFallbackJob(s, s.Actions, evaluator: eval);
        while (!job.IsDone) job.StepNode();
        double passScore = s.Evaluate(eval);
        double weakScore = job.Compared.First(c => c.Key.Type == PlayerTaskType.ACTIVATE_LOCATION && c.Key.Target == mWeak.Id).Value;
        double strongScore = job.Compared.First(c => c.Key.Type == PlayerTaskType.ACTIVATE_LOCATION && c.Key.Target == mStrong.Id).Value;
        Check(weakScore < passScore && weakScore + 2 > passScore && strongScore < passScore && strongScore > weakScore,
            $"Great Hall setup scores pass={passScore:F2}, weak={weakScore:F2}, strong={strongScore:F2}");
        Check(job.Result.Type == PlayerTaskType.ACTIVATE_LOCATION && job.Result.Target == mStrong.Id,
            $"Great Hall fallback replaces weaker 3/2 ({mWeak.Id}) with stronger 3/2 ({mStrong.Id}), got: {job.Result}");

        // Part C: non-default BrainOptions location scale (0.5 => credit 1.0, not 2.0) rejects unchanged 3/3.
        var halfLocEval = new DeckPlanEvaluator(DeckPlans.DragonWarrior,
            new BrainOptions(new Dictionary<string, double> { ["location"] = 0.5 }));
        var jHalf = new BoundedFallbackJob(sNoop, sNoop.Actions, evaluator: halfLocEval);
        while (!jHalf.IsDone) jHalf.StepNode();
        Check(jHalf.Result.Type == PlayerTaskType.END_TURN,
            $"Great Hall with location scale 0.5 rejects unchanged 3/3, got: {jHalf.Result}");

        // Part D: legacy evaluator == null uses 3.0 durability weight (rejects unchanged 3/3, accepts 3/2).
        var jLegacyNoop = new BoundedFallbackJob(sNoop, sNoop.Actions, evaluator: null);
        while (!jLegacyNoop.IsDone) jLegacyNoop.StepNode();
        Check(jLegacyNoop.Result.Type == PlayerTaskType.END_TURN,
            $"Legacy fallback rejects unchanged 3/3, got: {jLegacyNoop.Result}");
        var gLegacyGood = Fixture(CardClass.PALADIN);
        gLegacyGood.Player1.UsedMana = 10;
        var mGood32 = Board(gLegacyGood, true, "CS2_172");
        var goodLoc = Entity.FromCard(gLegacyGood.Player1, Cards.FromId("REV_983"), zone: gLegacyGood.Player1.BoardZone);
        goodLoc[GameTag.DURABILITY] = 2;
        var sLegacyGood = View(gLegacyGood);
        var jLegacyGood = new BoundedFallbackJob(sLegacyGood, sLegacyGood.Actions, evaluator: null);
        while (!jLegacyGood.IsDone) jLegacyGood.StepNode();
        Check(jLegacyGood.Result.Type == PlayerTaskType.ACTIVATE_LOCATION && jLegacyGood.Result.Target == mGood32.Id,
            $"Legacy fallback accepts beneficial 3/2 Great Hall, got: {jLegacyGood.Result}");

        // Part E: pilot-created view with evaluator == null (live FastFinish.Fallback path) uses pilot's DeckPlanEvaluator credit (2.0, not 3.0).
        var pilot = new GoldenPilot(NpcCatalog.All[0]);
        var pilotView = pilot.Options.FairViewFactory(gNoop, 1, 71, DeckStyle.Tempo);
        var jPilot = new BoundedFallbackJob(pilotView, pilotView.Actions, evaluator: null);
        while (!jPilot.IsDone) jPilot.StepNode();
        Check(jPilot.Result.Type == PlayerTaskType.END_TURN,
            $"Pilot-view fallback with evaluator == null rejects unchanged 3/3 Great Hall, got: {jPilot.Result}");

        // Part F: Underfel Rift (TLC_446t1) uses ACTIVATE_LOCATION without spending durability, so losing discard must NOT beat END_TURN.
        var gRift = Fixture(CardClass.WARLOCK);
        gRift.Player1.UsedMana = 10;
        var rift = Board(gRift, true, "TLC_446t1");
        for (int i = 0; i < 5; i++) Board(gRift, true, "CS2_182");
        var discardable = Entity.FromCard(gRift.Player1, Cards.FromId("EX1_572"), zone: gRift.Player1.HandZone);
        var sRift = View(gRift);
        Check(sRift.Actions.Any(a => a.Type == PlayerTaskType.ACTIVATE_LOCATION && a.Source == rift.Id && a.Target == discardable.Id),
            "Part F setup: Underfel Rift ACTIVATE_LOCATION action is legal");
        // Huge location scale (5.0 => fake credit would be 10.0) + hand scale (1.4 => strictly losing discard) proves zero credit when no durability is spent.
        var highLocEval = new DeckPlanEvaluator(DeckPlans.DragonWarrior,
            new BrainOptions(new Dictionary<string, double> { ["location"] = 5.0, ["hand"] = 1.4 }));
        var jRift = new BoundedFallbackJob(sRift, sRift.Actions, evaluator: highLocEval);
        while (!jRift.IsDone) jRift.StepNode();
        double riftPass = sRift.Evaluate(highLocEval);
        double riftScore = jRift.Compared.First(c => c.Key.Type == PlayerTaskType.ACTIVATE_LOCATION && c.Key.Source == rift.Id).Value;
        Check(riftScore < riftPass && riftScore + 10.0 > riftPass,
            $"Part F setup: riftScore={riftScore:F2} must be below pass={riftPass:F2} and within fake 10.0 credit");
        Check(jRift.Result.Type == PlayerTaskType.END_TURN,
            $"Underfel Rift losing discard must not receive fake durability credit, got: {jRift.Result}");
    }

    public static void TestExhaustedLiveRunnerUsesBoundedFallbackWithoutUnbudgetedSims()
    {
        var baseProfile = NpcCatalog.All[0];
        var tightBudget = new Budget(200, 4, 8, 1, 0, 160, 4, false, 45, 60);
        var profile = new NpcProfile(baseProfile.Id, baseProfile.Version, baseProfile.DisplayName,
            baseProfile.DeckId, baseProfile.HeroSkin, baseProfile.CardBack, baseProfile.Personality,
            tightBudget, baseProfile.PlanId);

        GoldenDecision RunPosition(Game g, out int fallbackCalls, out int fallbackSims)
        {
            var pilot = new GoldenPilot(profile);
            var view = pilot.Options.FairViewFactory(g, 1, 71, DeckStyle.Tempo);
            double now = 0; GoldenDecision result = null;
            int calls = 0, sims = 0;
            NpcTurnRunner runner = null;
            runner = new NpcTurnRunner(profile, "exhausted-live", () => now += 0.01,
                () => result == null, () => new GoldenContext(g.Turn, 1, 71, profile),
                ctx => new TurnNodesFallbackStub(view),
                reason => {
                    calls++;
                    var chosen = BotDriver.BoundedFallback(view, view.Actions, () => {
                        if (!runner.SpendFallbackNode()) return false;
                        sims++; return true;
                    });
                    return new GoldenDecision(chosen, 0, sims, 1, "Nodes", reason, null, "fallback");
                },
                made => result = made, () => true);
            runner.Start();
            runner.RunSynchronously();
            fallbackCalls = calls;
            fallbackSims = sims;
            Check(result != null, "exhausted live runner completed decision");
            Check(calls == 1 && sims > 0 && sims <= 10,
                $"live fallback callback ran once within 10-node reserve (calls={calls}, sims={sims})");
            return result;
        }

        // Beneficial Titan (Aman'Thul vs enemy minion) activates inside bounded fallback.
        var gGood = Fixture(CardClass.PRIEST);
        gGood.Player1.UsedMana = 10;
        Board(gGood, true, "TTN_429");
        Board(gGood, false, "CS2_200");
        var good = RunPosition(gGood, out _, out _);
        Check(good.Action.Type == PlayerTaskType.ACTIVATE_TITAN,
            "exhausted live runner activated beneficial Aman'Thul, got: " + good.Action);

        // Zero-value Titan (Amitus Pacified on empty enemy board) is skipped in favor of END_TURN.
        var gBad = Fixture(CardClass.PALADIN);
        gBad.Player1.UsedMana = 10;
        var amitus = Board(gBad, true, "TTN_858");
        amitus[GameTag.TITAN_ABILITY_USED_1] = 1;
        amitus[GameTag.TITAN_ABILITY_USED_2] = 1;
        var bad = RunPosition(gBad, out _, out _);
        Check(bad.Action.Type == PlayerTaskType.END_TURN,
            "exhausted live runner skipped zero-value Amitus Pacified, got: " + bad.Action);
    }

    private sealed class TurnNodesFallbackStub : IGoldenDecisionJob
    {
        private readonly FairBotState view;
        public bool IsDone { get; private set; }
        public GoldenDecision Result { get; private set; }
        public string LethalResult => "incomplete";
        public bool PlanReused => false;
        public TurnNodesFallbackStub(FairBotState view) { this.view = view; }
        public void StepNode()
        {
            if (IsDone) return;
            IsDone = true;
            Result = new GoldenDecision(view.OrderedActions.First(), 0, 1, 0, "Nodes", "turn-nodes", null, "fallback");
        }
    }
}
