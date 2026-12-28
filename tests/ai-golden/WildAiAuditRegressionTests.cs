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

        // Owner's fair view receives the chosen card when simulating CHOOSE.
        var ownerView = FairBotState.Create(g, 1, 7, DeckStyle.Tempo);
        var pickAction = ownerView.Actions.First(a => a.Type == PlayerTaskType.CHOOSE);
        int beforeHand = ownerView.Facts.Own.Hand.Count;
        var after = ownerView.Apply(pickAction);
        Check(after.Facts.Own.Hand.Count == beforeHand + 1, "owner fair view received ETC band pick");

        // Opponent's fair view still masks owner's sideboard payloads.
        var oppView = FairBotState.Create(g, 2, 7, DeckStyle.Tempo);
        var p1Remaining = DeckbuildingRules.Remaining(oppView.FingerprintGame.Player1, DeckbuildingRules.EtcBandManager);
        Check(p1Remaining.All(c => c.Card.Id == "EngineUnknown" || c.GetType().Name == "EngineUnknown"),
            "opponent fair view masks player1 sideboard");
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
        double i0 = View(gImb).Evaluate(eval);
        gImb.Player1[GameTag.IMBUE] = 2;
        double i2 = View(gImb).Evaluate(eval);
        Check(i2 > i0, "ImbueCount increases score: " + i0 + " vs " + i2);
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
        gReno.Player1.Hero[GameTag.HEALTH] = 40;
        gReno.Player1.Hero.Damage = 10; // 30 HP / 40 max
        Entity.FromCard(gReno.Player1, Cards.FromId("LOE_011"), zone: gReno.Player1.HandZone);
        var healthy = View(gReno);
        gReno.Player1.Hero.Damage = 28; // 12 HP / 40 max
        var low = View(gReno);
        Check(healthy.Facts.Own.Hero.Health == 30 && low.Facts.Own.Hero.Health == 12, "setup Reno HP");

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
        Check(GoldenDecisionJob.FallbackAction(sBad, eval).Type == PlayerTaskType.END_TURN,
            "FallbackAction skips zero-value Amitus Pacified on empty board even when ordered first");

        var gGood = Fixture(CardClass.PRIEST);
        gGood.Player1.UsedMana = 10;
        Board(gGood, true, "TTN_429"); // Aman'Thul vs enemy minion
        Board(gGood, false, "CS2_200");
        var sGood = View(gGood);
        Check(GoldenDecisionJob.FallbackAction(sGood, eval).Type == PlayerTaskType.ACTIVATE_TITAN,
            "FallbackAction still activates beneficial ready Titan");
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
        var picked = GoldenDecisionJob.FallbackAction(s, eval);
        Check(picked.Type == PlayerTaskType.END_TURN,
            "FallbackAction stopped at END_TURN instead of penalized enemy heal, got: " + picked);
    }
}
