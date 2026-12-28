using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static ReplyTests;

// Phase 1 Wild AI foundations: Uldum Quests, Stormwind Questlines, Forge, Tradeable, and ready Titan / Starship guards.
public static class WildAiFoundationsTests
{
    private static readonly string[] UldumQuests = {
        "ULD_131", "ULD_155", "ULD_433", "ULD_431", "ULD_724", "ULD_326", "ULD_291", "ULD_140", "ULD_711"
    };

    private static readonly string[][] StormwindChains = {
        new[] { "SW_028", "SW_028t", "SW_028t2", "SW_028t5" },
        new[] { "SW_031", "SW_031t", "SW_031t2", "SW_031t7" },
        new[] { "SW_039", "SW_039t", "SW_039t3", "SW_039t3_t" },
        new[] { "SW_052", "SW_052t", "SW_052t2", "SW_052t3" },
        new[] { "SW_091", "SW_091t", "SW_091t3", "SW_091t4" },
        new[] { "SW_313", "SW_313t", "SW_313t2", "SW_313t4" },
        new[] { "SW_322", "SW_322t", "SW_322t2", "SW_322t4" },
        new[] { "SW_428", "SW_428t", "SW_428t2", "SW_428t4" },
        new[] { "SW_433", "SW_433t", "SW_433t2", "SW_433t3" },
        new[] { "SW_450", "SW_450t", "SW_450t2", "SW_450t4" }
    };

    private static DeckPlanEvaluator Eval() => new DeckPlanEvaluator(DeckPlans.DragonWarrior);

    public static void TestAllUldumAndStormwindRecipesRegisteredAndMonotonic()
    {
        var g = Fixture();
        var player = View(g).Facts.Own;
        var eval = Eval();

        foreach (string id in UldumQuests)
        {
            var recipe = QuestValue.For(id);
            Check(recipe != null, "missing Uldum quest recipe: " + id);
            Check(QuestValue.IsQuest(id), "Uldum card recognized as quest: " + id);
            Check(eval.RewardPotential(recipe.Reward, player) >= 14, id + " hero power reward potential");
        }

        foreach (var chain in StormwindChains)
        {
            for (int i = 0; i < 3; i++)
            {
                var recipe = QuestValue.For(chain[i]);
                Check(recipe != null, "missing Stormwind stage recipe: " + chain[i]);
                Check(recipe.Reward == chain[i + 1], chain[i] + " points to " + chain[i + 1]);
                Check(QuestValue.IsQuest(chain[i]), "Stormwind stage recognized as quest: " + chain[i]);
                Check(!QuestValue.IsReward(chain[i]), "intermediate stage not marked as hand reward: " + chain[i]);
            }
            Check(QuestValue.IsReward(chain[3]), "final reward marked: " + chain[3]);
            double r1 = eval.RewardPotential(chain[1], player);
            double r2 = eval.RewardPotential(chain[2], player);
            double r3 = eval.RewardPotential(chain[3], player);
            Check(r1 < r2 && r2 < r3, chain[0] + " reward potential strictly increases: " + r1 + "/" + r2 + "/" + r3);
        }
    }

    public static void TestWildQuestsKeptInMulliganAndPlayedTurnOne()
    {
        foreach (string id in new[] { "ULD_291", "ULD_433", "ULD_131", "SW_028", "SW_091", "SW_322", "SW_450" })
        {
            var view = new MulliganView(new[] { new MulliganCard(1, id, 1), new MulliganCard(2, "CS2_200", 6) }, false,
                new[] { id, "CS2_200" }, CardClass.WARLOCK);
            Check(new DeckPlanMulligan(DeckPlans.DragonWarrior).Keep(view).Contains(1), id + " kept in mulligan");

            var g = Fixture();
            g.Turn = 1;
            g.Player1.BaseMana = 1;
            g.Player1.UsedMana = 0;
            var quest = Entity.FromCard(g.Player1, Cards.FromId(id), zone: g.Player1.HandZone);
            var job = TurnPlanner.Job(View(g), NpcCatalog.All[0], DeckPlans.DragonWarrior, 71, 1926);
            Run(job);
            Check(job.Result.Line.Any(a => a.Source == quest.Id), id + " played on turn 1");
        }
    }

    public static void TestStormwindEffectsAndJuggernautPriced()
    {
        var eval = Eval();
        var plain = Fixture();
        double baseVal = eval.QuestAssets(View(plain).Facts.Own, View(plain).Facts.Own.Hand, true);

        foreach (string effectId in new[] { "SW_031t7e", "SW_039t2e", "SW_091t5", "SW_313t4e", "SW_322e2", "SW_322e3", "SW_450t4e" })
        {
            Check(QuestValue.IsPlayerEffect(effectId), "player effect tracked: " + effectId);
            var g = Fixture();
            Generic.AddEnchantmentBlock(g, Cards.FromId(effectId), g.Player1.Hero, g.Player1);
            var f = View(g).Facts;
            Check(eval.QuestAssets(f.Own, f.Own.Hand, true) > baseVal, effectId + " adds quest asset value");
        }

        var jugg = Fixture(CardClass.WARRIOR);
        Board(jugg, true, "SW_028t6");
        var jf = View(jugg).Facts;
        Check(eval.QuestAssets(jf.Own, jf.Own.Hand, true) > baseVal, "The Juggernaut adds permanent value");
    }

    public static void TestForgeBeatsPassingWithTwoMana()
    {
        var g = Fixture(CardClass.WARRIOR);
        g.Player1.BaseMana = 2;
        g.Player1.UsedMana = 0;
        g.Player1.Hero.HeroPower.IsExhausted = true;
        var card = Entity.FromCard(g.Player1, Cards.FromId("TTN_042"), zone: g.Player1.HandZone);
        var state = View(g);
        var forge = state.Actions.FirstOrDefault(a => a.Type == PlayerTaskType.FORGE_CARD && a.Source == card.Id);
        Check(forge != null, "FORGE_CARD action offered");
        Check(LocalBot.Score(g.Player1.Options().Single(t => t is ForgeCardTask && t.Source == card)) > -1000,
            "FORGE_CARD ordered above fallback/END_TURN");
        var eval = Eval();
        var after = state.Apply(forge);
        Check(after.Evaluate(eval) > state.ForReplyEndTurn().Evaluate(eval),
            "Forging with 2 spare mana beats passing: " + after.Evaluate(eval) + " vs " + state.ForReplyEndTurn().Evaluate(eval));
        var job = TurnPlanner.Job(state, NpcCatalog.All[0], DeckPlans.DragonWarrior, 71, 2500);
        Run(job);
        Check(job.Result.Line.Any(a => a.Type == PlayerTaskType.FORGE_CARD && a.Source == card.Id),
            "TurnPlanner chooses FORGE_CARD with 2 spare mana: " + PlannerTests.Describe(job.Result));
    }

    public static void TestTradeableActionOrderingAndNoCrash()
    {
        var g = Fixture(CardClass.WARRIOR);
        g.Player1.BaseMana = 1;
        g.Player1.UsedMana = 0;
        g.Player1.Hero.HeroPower.IsExhausted = true;
        var tradeable = Entity.FromCard(g.Player1, Cards.FromId("CORE_EX1_002"), zone: g.Player1.HandZone);
        var raw = g.Player1.Options().Single(t => t is TradeCardTask && t.Source == tradeable);
        Check(LocalBot.Score(raw) > LocalBot.Score(g.Player1.Options().Single(t => t.PlayerTaskType == PlayerTaskType.END_TURN)),
            "TRADE_CARD ordered above END_TURN");
        var state = View(g);
        var action = state.Actions.FirstOrDefault(a => a.Type == PlayerTaskType.TRADE_CARD && a.Source == tradeable.Id);
        Check(action != null, "TRADE_CARD exposed to FairBotState");
        var after = state.Apply(action);
        Check(after.Facts.Own.Mana == 0, "TRADE_CARD spends 1 mana cleanly");
    }

    public static void TestFallbackActivatesReadyTitanBeforeEndingTurn()
    {
        var g = Fixture(CardClass.PRIEST);
        g.Player1.BaseMana = 0;
        g.Player1.UsedMana = 0;
        g.Player1.Hero.HeroPower.IsExhausted = true;
        var titan = Board(g, true, "TTN_429", true);
        Board(g, false, "CS2_200");
        var state = View(g);
        Check(state.Actions.Any(a => a.Type == PlayerTaskType.ACTIVATE_TITAN && a.Source == titan.Id),
            "ready Titan exposes ACTIVATE_TITAN");
        var job = new BoundedFallbackJob(state, state.Actions, evaluator: Eval());
        while (!job.IsDone) job.StepNode();
        Check(job.Result.Type == PlayerTaskType.ACTIVATE_TITAN, "BoundedFallbackJob activates Titan instead of END_TURN: " + job.Result);
    }
}
