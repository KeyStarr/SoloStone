using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static ReplyTests;

public static class MinimumAnswerTests
{
    public static void TestMinimumAnswerCanRationallyPass()
    {
        var game = Fixture(SabberStoneCore.Enums.CardClass.MAGE);
        game.Player1.Hero.HeroPower.IsExhausted = true;
        Entity.FromCard(game.Player1, Cards.FromId("CS2_032"), zone: game.Player1.HandZone);
        var state = View(game); var minimum = new BoundedFallbackJob(state, state.Actions);
        while (!minimum.IsDone) minimum.StepNode();
        Check(minimum.Nodes > 0 && minimum.Result.Type == PlayerTaskType.END_TURN,
            "minimum answer forced a wasteful spell instead of retaining evaluated pass");
    }
    public static void TestFirstPlannerNodeCannotDiscardPreparedAnswer()
    {
        var game = Fixture(); game.Player1.Hero.HeroPower.IsExhausted = true;
        var blocked = Cards.FromId("CS2_200").Clone();
        blocked.Power = new SabberStoneCore.Enchants.Power {
            PowerTask = new SabberStoneCore.Tasks.SimpleTasks.FuncNumberTask((IPlayable source) => {
                throw new NotSupportedException("Private historical controlled-first-planner-node");
            }) };
        var bad = Entity.FromCard(game.Player1, blocked, zone: game.Player1.HandZone); bad.Cost = 0;
        var good = Entity.FromCard(game.Player1, Cards.FromId("CS2_231"), zone: game.Player1.HandZone); good.Cost = 0;
        var view = View(game); var original = NpcCatalog.All[0];
        var profile = new NpcProfile(original.Id, original.Version, original.DisplayName, original.DeckId,
            original.HeroSkin, original.CardBack, original.Personality, new Budget(1000, 1000, 0, 1, 1, 1), original.PlanId);
        var job = new GoldenPilot(profile).Job(view, new GoldenContext(game.Turn, 1, 71, profile));
        while (job.Preparing) job.StepNode();
        job.StepNode(); // First planner expansion reaches the controlled private-history boundary.
        var stopped = job.StopSearch(SearchStop.Clock);
        Check(stopped.Action.Type == PlayerTaskType.PLAY_CARD && view.Facts.Own.Hand.Single(c => c.EntityId == stopped.Action.Source).CardId == "CS2_231",
            "empty planner discarded evaluated minimum: " + stopped.Action);
    }
    public static void TestClockCutKeepsEvaluatedMoveBeforeLethalCompletes()
    {
        try
        {
            foreach (bool parallel in new[] { false, true })
            { GoldenPilot.ParallelLethalEnabled = parallel; ClockCutKeepsEvaluatedMove(); }
        }
        finally { GoldenPilot.ParallelLethalEnabled = false; }
    }

    public static void TestElapsedBossBudgetKeepsCompletedPassAndProvenLethal()
    {
        var original = NpcCatalog.All[0];
        var profile = new NpcProfile(original.Id, original.Version, original.DisplayName, original.DeckId,
            original.HeroSkin, original.CardBack, original.Personality,
            new Budget(28000, 7000, 500, 8, 3, 160, 16, turnSearchSeconds: 10, decisionSearchSeconds: 2.75), original.PlanId);
        GoldenDecisionJob Begin(Game game) => new GoldenPilot(profile).Job(View(game), new GoldenContext(game.Turn, 1, 71, profile));

        var pass = Fixture(CardClass.MAGE);
        pass.Player1.Hero.HeroPower.IsExhausted = true;
        Entity.FromCard(pass.Player1, Cards.FromId("CS2_032"), zone: pass.Player1.HandZone);
        var ready = Begin(pass);
        Run(ready);
        var kept = ready.StopSearch(SearchStop.Clock);
        Check(kept.Action.Type == PlayerTaskType.END_TURN && !kept.SearchInfo.Interrupted,
            "a completed search can deliberately pass with mana and a playable spell");

        var lethal = Fixture();
        Board(lethal, true, "CS2_182", true);
        lethal.Player2.Hero.Damage = lethal.Player2.Hero.BaseHealth - 2;
        var pending = Begin(lethal);
        Run(pending.LethalSearch);
        Check(pending.LethalResult == "found" && !pending.IsDone, "fixture needs a verified witness before the decision completes");
        var attack = pending.StopSearch(SearchStop.Clock);
        Check(attack.Action.Type == PlayerTaskType.MINION_ATTACK && attack.Value == 1000000, "elapsed cutoff discarded a proven lethal");
    }

    public static void TestClockCutKeepsComparedFlamestrikePass()
    {
        var game = Fixture(CardClass.MAGE);
        game.Player1.Hero.HeroPower.IsExhausted = true;
        Entity.FromCard(game.Player1, Cards.FromId("CS2_032"), zone: game.Player1.HandZone);
        var decision = CutAfter(game, (_, planner) => planner?.HasEvaluatedAction == true
            && planner.DiagnosticBeam.Any(line => line.Actions.Count == 0 && !line.Completed));
        double pass = decision.Candidates.Single(p => p.Key.Type == PlayerTaskType.END_TURN).Value;
        double flamestrike = decision.Candidates.Single(p => p.Key.Type == PlayerTaskType.PLAY_CARD).Value;
        Check(pass > flamestrike && decision.Action.Type == PlayerTaskType.END_TURN && decision.SearchInfo.EvaluatedPass,
            $"planner cutoff during root expansion should keep evaluated pass ({pass}) over Flamestrike ({flamestrike})");
    }

    public static void TestClockCutKeepsPartiallyComparedMinimumPass()
    {
        var game = Fixture(CardClass.MAGE);
        game.Player1.Hero.HeroPower.IsExhausted = true;
        for (int i = 0; i < 2; i++)
            Entity.FromCard(game.Player1, Cards.FromId("CS2_032"), zone: game.Player1.HandZone);
        var profile = CutoffProfile();
        var job = new GoldenPilot(profile).Job(View(game), new GoldenContext(game.Turn, 1, 71, profile));
        job.StepNode();
        Check(job.Preparing, "fixture should leave the second Flamestrike unevaluated");
        var decision = job.StopSearch(SearchStop.Clock);
        double pass = decision.Candidates.Single(p => p.Key.Type == PlayerTaskType.END_TURN).Value;
        double flamestrike = decision.Candidates.Single(p => p.Key.Type == PlayerTaskType.PLAY_CARD).Value;
        Check(pass > flamestrike && decision.Action.Type == PlayerTaskType.END_TURN && decision.SearchInfo.EvaluatedPass,
            $"partial minimum should keep evaluated pass ({pass}) over Flamestrike ({flamestrike})");
    }

    public static void TestClockCutKeepsPlannerVerifiedFatigueWin()
    {
        var game = Fixture();
        foreach (var card in game.Player2.DeckZone.ToArray()) {
            game.Player2.DeckZone.Remove(card);
            game.Player2.SetasideZone.Add(card);
        }
        game.Player2.Hero.Damage = game.Player2.Hero.BaseHealth - 1;
        Check(game.Player1.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER),
            "fixture needs a playable hero power");
        var decision = CutAfter(game, (_, planner) => planner?.IsDone == true);
        Check(decision.Action.Type == PlayerTaskType.END_TURN && decision.SearchInfo.VerifiedWin && decision.Value >= 999000,
            "cutoff discarded planner's verified fatigue win: " + decision.Action);
        Check(game.Process(decision.Action.Resolve(game.Player1.Options())) && game.Player2.PlayState == PlayState.LOST,
            "verified pass must win by fatigue on the authoritative board");
    }

    private static NpcProfile CutoffProfile()
    {
        var original = NpcCatalog.All[0];
        return new NpcProfile(original.Id, original.Version, original.DisplayName, original.DeckId,
            original.HeroSkin, original.CardBack, original.Personality,
            new Budget(28000, 7000, 0, 8, 3, 160, 16, turnSearchSeconds: 10, decisionSearchSeconds: 2.75), original.PlanId);
    }

    private static GoldenDecision CutAfter(Game game, Func<GoldenDecisionJob, TurnPlannerJob, bool> ready)
    {
        var profile = CutoffProfile();
        var pilot = new GoldenPilot(profile);
        GoldenDecisionJob job = null;
        TurnPlannerJob planner = null;
        pilot.ObservePlanner = value => planner = value;
        var view = View(game);
        GoldenDecision decision = null;
        double now = 0;
        var runner = new NpcTurnRunner(profile, "cut-after-evaluation",
            () => job != null && ready(job, planner) ? now = 2750 : now, () => decision == null,
            () => new GoldenContext(game.Turn, 1, 71, profile), ctx => job = pilot.Job(view, ctx),
            reason => throw new Exception("evaluated pass reached fallback: " + reason),
            result => decision = result, () => true);
        runner.Start(); runner.RunSynchronously();
        Check(runner.ClockCut && decision.SearchInfo.Interrupted && job.LethalResult != "found",
            "fixture must cut the search without dedicated lethal proof");
        return decision;
    }
    private static void ClockCutKeepsEvaluatedMove()
    {
        var game = Fixture();
        game.Player1.BaseMana = 15;
        for (int i = 0; i < 9; i++) Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.HandZone).Cost = 0;
        for (int i = 0; i < 6; i++) Board(game, false, "CS2_231");
        var view = View(game);
        var original = NpcCatalog.All[0]; var b = original.Budget;
        var profile = new NpcProfile(original.Id, original.Version, original.DisplayName, original.DeckId,
            original.HeroSkin, original.CardBack, original.Personality,
            new Budget(20000, 10000, 10000, b.ReplyK, b.ReplyL, b.ReplyR, b.OwnBeamWidth, b.Dedupe, 45, 1), original.PlanId);
        var pilot = new GoldenPilot(profile);
        double now = 0; GoldenDecision decision = null; int fallbackEvaluations = 0;
        NpcTurnRunner runner = null;
        runner = new NpcTurnRunner(profile, "expired-lethal", () => now += 35, () => decision == null,
            () => new GoldenContext(game.Turn, 1, 71, profile), ctx => pilot.Job(view, ctx),
            reason => {
                var chosen = BotDriver.BoundedFallback(view, view.Actions, () => {
                    if (!runner.SpendFallbackNode()) return false;
                    fallbackEvaluations++; return true;
                });
                return new GoldenDecision(chosen, 0, 0, 0, "Forced", reason, null, "fallback");
            }, result => decision = result, () => true);
        runner.Start(); runner.RunSynchronously();
        Check(runner.ClockCut && pilot.LastLethal == LethalOutcome.Incomplete, "fixture did not cut an incomplete lethal");
        Check(decision.Action.Type == PlayerTaskType.PLAY_CARD,
            "clock cutoff discarded all usable alternatives: " + decision.Action + "; fallback evaluated=" + fallbackEvaluations);
        Check(view.Actions.Contains(decision.Action), "minimum answer is illegal");
        Check(runner.SearchMilliseconds < 2000, "minimum answer added unbounded overtime");
    }
}
