using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Regressions from Steam Deck Duels playtest (2026-12-28):
// 1. SCH_427 (Lightning Bloom) cast at 5/5 full mana (0 mana gained, Overload 2 owed).
// 2. SCH_514 (Raise Dead) cast on Turn 2 with 0 friendly minions dead (3 self-damage for nothing).
// Also checks Duels 0-cost untargeted treasures (PVPDR_SCH_Active44, PVPDR_SCH_Active60, LOOTA_839).
internal static class ZeroCostBlunderSuite
{
    internal static void Run()
    {
        var novice = SkillCatalog.Parse(Program.Data("skills-v1.json")).Find("novice");
        LightningBloomFullMana(novice);
        LightningBloomFollowUp();
        LightningBloomLandslideLethal();
        LightningBloomUnboundElemental();
        EmptyBoardLandslide(novice);
        RaiseDeadZeroDeaths(novice);
        RaiseDeadPreservesPayoff();
        DuelsZeroCostUntargeted();
        Console.WriteLine("PASS zero-cost blunder guards: Lightning Bloom, Raise Dead, Duels 0-cost untargeted spells");
    }

    private static void LightningBloomFullMana(SkillProfile novice)
    {
        foreach (string id in new[] { "SCH_427", "YOP_019t" })
            Program.Require(TurnManaSetup.IsSetup(new FairCard(Entity.FromCard(PassivitySuite.Fixture(5).Player1, Cards.FromId(id)))),
                id + " must be recognized as mana setup");

        var game = PassivitySuite.Fixture(5, "SCH_427", "CS2_182");
        game.Player1.Hero.HeroPower.IsExhausted = true;
        int bloomId = game.Player1.HandZone[0].Id;
        var view = PassivitySuite.View(game);
        var bloomCard = view.Facts.Own.Hand.Single(c => c.EntityId == bloomId);
        var castBloom = view.Actions.Single(a => a.Source == bloomId);
        var afterBloom = view.Apply(castBloom);

        Program.Require(!TurnManaSetup.ImmediatePayoff(view.Facts, afterBloom.Facts, bloomCard),
            "OverloadOwed from SCH_427 at full mana must not count as an immediate payoff");
        var setup = default(TurnManaSetup).After(view.Facts, afterBloom.Facts, bloomCard);
        Program.Require(setup.Pending, "SCH_427 at full mana must remain pending (noManaGain)");
        Program.Require(TurnManaSetup.IsNoPayoffUntargetedSpell(view, castBloom),
            "SCH_427 at full mana must be flagged as no-payoff untargeted spell");

        var plan = PassivitySuite.Plan();
        var profile = RoundTwoSuite.Profile(cap: 1926);
        var planned = RoundTwoSuite.Search(view, plan, profile);
        Program.Require(planned.Line.All(a => a.Source != bloomId) && planned.Candidates.All(c => c.Key.Source != bloomId),
            "TurnPlanner must exclude SCH_427 at full mana: " + string.Join(", ", planned.Line));

        for (int seed = 0; seed < 100; seed++)
        {
            var pilot = SkilledPilot.Wrap(profile, novice, seed, plan);
            var ctx = new GoldenContext(5, 0, seed, pilot.Profile, null);
            var decision = pilot.Decide(view, ctx);
            Program.Require(decision.Action.Source != bloomId,
                "novice must never cast SCH_427 at 5/5 full mana (seed " + seed + "): " + decision.Action);
        }
    }

    private static void LightningBloomFollowUp()
    {
        // At 5/5 mana holding a 3-cost and a 4-cost minion: play 3-cost (2/5), Lightning Bloom (4/5), play 4-cost (0/5).
        var game = PassivitySuite.Fixture(5, "SCH_427", "CS2_125", "CS2_182");
        game.Player1.Hero.HeroPower.IsExhausted = true;
        int bloomId = game.Player1.HandZone[0].Id;
        int threeId = game.Player1.HandZone[1].Id;
        int fourId = game.Player1.HandZone[2].Id;
        var view = PassivitySuite.View(game);
        var afterThree = view.Apply(view.Actions.First(a => a.Source == threeId));
        var bloomCard = afterThree.Facts.Own.Hand.Single(c => c.EntityId == bloomId);
        var castBloom = afterThree.Actions.Single(a => a.Source == bloomId);
        var afterBloom = afterThree.Apply(castBloom);
        var setup = default(TurnManaSetup).After(afterThree.Facts, afterBloom.Facts, bloomCard);
        Program.Require(setup.Pending, "SCH_427 after spending mana waits for follow-up");
        Program.Require(!TurnManaSetup.IsNoPayoffUntargetedSpell(afterThree, castBloom),
            "SCH_427 after spending mana must NOT be blocked as no-payoff");
        var afterFour = afterBloom.Apply(afterBloom.Actions.First(a => a.Source == fourId));
        var afterFollowUp = setup.After(afterBloom.Facts, afterFour.Facts, afterBloom.Facts.Own.Hand.Single(c => c.EntityId == fourId));
        Program.Require(!afterFollowUp.Pending, "SCH_427 followed by 4-cost play clears pending setup");

        var line = RoundTwoSuite.Search(view, PassivitySuite.Plan(), RoundTwoSuite.Profile(cap: 1926)).Line.ToList();
        int usedBloom = line.FindIndex(a => a.Source == bloomId);
        Program.Require(usedBloom >= 0 && line.FindIndex(a => a.Source == fourId) > usedBloom,
            "SCH_427 must still enable follow-up play: " + string.Join(", ", line));
    }

    private static void LightningBloomLandslideLethal()
    {
        // At 2/2 mana holding SCH_427 (0) + YOP_023 Landslide (2), a ready 5/5 attacker faces a 5-HP enemy hero behind a 2-HP Taunt (EX1_008? No, CS1_042 Goldshire Footman 1/2).
        var game = PassivitySuite.Fixture(2, "SCH_427", "YOP_023");
        game.Player1.Hero.HeroPower.IsExhausted = true;
        game.Player2.Hero.Damage = game.Player2.Hero.Health - 5;
        var attacker = (Minion)Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.BoardZone);
        attacker.AttackDamage = 5;
        attacker.IsExhausted = false;
        Entity.FromCard(game.Player2, Cards.FromId("CS1_042"), zone: game.Player2.BoardZone);
        int bloomId = game.Player1.HandZone[0].Id;
        int landslideId = game.Player1.HandZone[1].Id;
        var view = PassivitySuite.View(game);
        var bloomCard = view.Facts.Own.Hand.Single(c => c.EntityId == bloomId);
        var castBloom = view.Actions.Single(a => a.Source == bloomId);
        var afterBloom = view.Apply(castBloom);

        Program.Require(!TurnManaSetup.IsNoPayoffUntargetedSpell(view, castBloom),
            "SCH_427 at 2/2 mana with YOP_023 Landslide in hand must NOT be blocked as no-payoff");
        var setup = default(TurnManaSetup).After(view.Facts, afterBloom.Facts, bloomCard);
        Program.Require(setup.Pending, "SCH_427 at 2/2 mana waits for Overload payoff");
        var castLandslide = afterBloom.Actions.Single(a => a.Source == landslideId);
        var afterLandslide = afterBloom.Apply(castLandslide);
        var landslideCard = afterBloom.Facts.Own.Hand.Single(c => c.EntityId == landslideId);
        var cleared = setup.After(afterBloom.Facts, afterLandslide.Facts, landslideCard);
        Program.Require(!cleared.Pending, "SCH_427 followed by YOP_023 Landslide clears pending Overload setup");
        Program.Require(afterLandslide.Facts.Opponent.Board.Count == 0,
            "Overloaded Landslide must clear the 2-HP Taunt");

        var lethalJob = new LethalJob(view, 4000);
        while (!lethalJob.IsDone) lethalJob.StepNode();
        Program.Require(lethalJob.Result.Outcome == LethalOutcome.Found
            && lethalJob.Result.Line.Any(a => a.Source == bloomId)
            && lethalJob.Result.Line.Any(a => a.Source == landslideId),
            "LethalSolver must find SCH_427 -> YOP_023 -> face lethal (got " + lethalJob.Result.Outcome + ": "
                + string.Join(", ", lethalJob.Result.Line ?? Array.Empty<BotAction>()) + ")");

        var planned = RoundTwoSuite.Search(view, PassivitySuite.Plan(), RoundTwoSuite.Profile(cap: 1926));
        int bloomAt = planned.Line.ToList().FindIndex(a => a.Source == bloomId);
        int landAt = planned.Line.ToList().FindIndex(a => a.Source == landslideId);
        Program.Require(bloomAt >= 0 && landAt > bloomAt && planned.Value >= 999000,
            "TurnPlanner must find SCH_427 -> YOP_023 lethal line: " + string.Join(", ", planned.Line));
    }

    private static void LightningBloomUnboundElemental()
    {
        // EX1_258 (Unbound Elemental) only buffs on future Overload plays; playing it after SCH_427 at full mana gives no buff.
        var game = PassivitySuite.Fixture(3, "SCH_427", "EX1_258");
        game.Player1.Hero.HeroPower.IsExhausted = true;
        int bloomId = game.Player1.HandZone[0].Id;
        int unboundId = game.Player1.HandZone[1].Id;
        var view = PassivitySuite.View(game);
        var bloomCard = view.Facts.Own.Hand.Single(c => c.EntityId == bloomId);
        var castBloom = view.Actions.Single(a => a.Source == bloomId);
        var afterBloom = view.Apply(castBloom);

        Program.Require(TurnManaSetup.IsNoPayoffUntargetedSpell(view, castBloom),
            "SCH_427 at 3/3 mana with only EX1_258 (future Overload trigger) in hand must be flagged as no-payoff");
        var setup = default(TurnManaSetup).After(view.Facts, afterBloom.Facts, bloomCard);
        var castUnbound = afterBloom.Actions.First(a => a.Source == unboundId);
        var afterUnbound = afterBloom.Apply(castUnbound);
        var unboundCard = afterBloom.Facts.Own.Hand.Single(c => c.EntityId == unboundId);
        var afterBoth = setup.After(afterBloom.Facts, afterUnbound.Facts, unboundCard);
        Program.Require(afterBoth.Pending,
            "SCH_427 at 3/3 mana followed by EX1_258 must remain pending (no existing-debt payoff)");
    }

    private static void EmptyBoardLandslide(SkillProfile novice)
    {
        // Paid untargeted spell YOP_023 (Landslide) on an empty enemy board has zero payoff and must not be rolled as a mistake.
        var game = PassivitySuite.Fixture(2, "YOP_023", "CS2_172");
        game.Player1.Hero.HeroPower.IsExhausted = true;
        int landslideId = game.Player1.HandZone[0].Id;
        var view = PassivitySuite.View(game);
        var castLandslide = view.Actions.Single(a => a.Source == landslideId);
        Program.Require(TurnManaSetup.IsNoPayoffUntargetedSpell(view, castLandslide),
            "YOP_023 on an empty enemy board must be flagged as no-payoff untargeted spell");

        var plan = PassivitySuite.Plan();
        var profile = RoundTwoSuite.Profile(cap: 1926);
        for (int seed = 0; seed < 100; seed++)
        {
            var pilot = SkilledPilot.Wrap(profile, novice, seed, plan);
            var ctx = new GoldenContext(2, 0, seed, pilot.Profile, null);
            var decision = pilot.Decide(view, ctx);
            Program.Require(decision.Action.Source != landslideId,
                "novice must never cast empty-board YOP_023 (seed " + seed + "): " + decision.Action);
        }
    }

    private static void RaiseDeadZeroDeaths(SkillProfile novice)
    {
        // Turn 2 with Raise Dead (0) and a 2-cost minion (CS2_172 Bloodfen Raptor), 0 friendly minions dead.
        var game = PassivitySuite.Fixture(2, "SCH_514", "CS2_172");
        game.Player1.Hero.HeroPower.IsExhausted = true;
        int raiseId = game.Player1.HandZone[0].Id;
        var view = PassivitySuite.View(game);
        var castRaise = view.Actions.Single(a => a.Source == raiseId);

        Program.Require(TurnManaSetup.IsNoPayoffUntargetedSpell(view, castRaise),
            "SCH_514 with 0 dead minions must be flagged as no-payoff untargeted spell");

        var plan = PassivitySuite.Plan();
        var profile = RoundTwoSuite.Profile(cap: 1926);
        var planned = RoundTwoSuite.Search(view, plan, profile);
        Program.Require(planned.Line.All(a => a.Source != raiseId),
            "TurnPlanner must not play SCH_514 with 0 dead minions: " + string.Join(", ", planned.Line));

        // Direct Select check across 100 seeds with a small gap well inside novice softmaxMaxValueLoss (6).
        var best = planned.Line[0];
        var facts = view.Facts;
        var pairs = new[] { new KeyValuePair<BotAction, double>(best, 10.0), new KeyValuePair<BotAction, double>(castRaise, 9.5) };
        var blocked = new HashSet<BotAction> { castRaise };
        var ctxSelect = new MistakeContext(2, false, 0, false, facts.Opponent.Hero.EntityId,
            facts.Opponent.Board.Select(c => c.EntityId), null, null, false, false, facts).WithBlockedAlternatives(blocked);
        for (int seed = 0; seed < 100; seed++)
            Program.Require(SkilledPilot.Select(pairs, novice, seed, ctxSelect).Index == 0,
                "SkilledPilot.Select must block flagged no-payoff SCH_514 (seed " + seed + ")");

        // Full SkilledPilot.Decide check across 100 seeds at novice tier.
        for (int seed = 0; seed < 100; seed++)
        {
            var pilot = SkilledPilot.Wrap(profile, novice, seed, plan);
            var ctx = new GoldenContext(2, 0, seed, pilot.Profile, null);
            var decision = pilot.Decide(view, ctx);
            Program.Require(decision.Action.Source != raiseId,
                "novice must never cast SCH_514 with 0 dead minions (seed " + seed + "): " + decision.Action);
        }
    }

    private static void RaiseDeadPreservesPayoff()
    {
        // With 1 dead friendly minion, Raise Dead returns a card -> NOT zero-payoff.
        var game = PassivitySuite.Fixture(2, "SCH_514");
        var minion = (Minion)Entity.FromCard(game.Player1, Cards.FromId("CS2_172"), zone: game.Player1.BoardZone);
        minion.Destroy();
        game.DeathProcessingAndAuraUpdate();
        var view = PassivitySuite.View(game);
        int raiseId = game.Player1.HandZone[0].Id;
        var castRaise = view.Actions.Single(a => a.Source == raiseId);
        Program.Require(!TurnManaSetup.IsNoPayoffUntargetedSpell(view, castRaise),
            "SCH_514 with 1 dead friendly minion must remain allowed");

        // With 0 dead friendly minions but a Mana Wyrm (spell trigger) on board -> NOT zero-payoff.
        var trigGame = PassivitySuite.Fixture(2, "SCH_514");
        Entity.FromCard(trigGame.Player1, Cards.FromId("NEW1_012"), zone: trigGame.Player1.BoardZone);
        var trigView = PassivitySuite.View(trigGame);
        var trigRaise = trigView.Actions.Single(a => a.Source == trigGame.Player1.HandZone[0].Id);
        Program.Require(!TurnManaSetup.IsNoPayoffUntargetedSpell(trigView, trigRaise),
            "SCH_514 with friendly spell trigger must remain allowed");

        // With 0 dead friendly minions but an opponent Secret -> NOT zero-payoff.
        var secGame = PassivitySuite.Fixture(2, "SCH_514");
        Entity.FromCard(secGame.Player2, Cards.FromId("EX1_287"), zone: secGame.Player2.SecretZone);
        var secView = PassivitySuite.View(secGame);
        var secRaise = secView.Actions.Single(a => a.Source == secGame.Player1.HandZone[0].Id);
        Program.Require(!TurnManaSetup.IsNoPayoffUntargetedSpell(secView, secRaise),
            "SCH_514 with opponent secret must remain allowed");
    }

    private static void DuelsZeroCostUntargeted()
    {
        // Amalgamate (PVPDR_SCH_Active44) and Supercharge (PVPDR_SCH_Active60) on empty friendly board are deterministic no-ops.
        foreach (string id in new[] { "PVPDR_SCH_Active44", "PVPDR_SCH_Active60" })
        {
            var game = PassivitySuite.Fixture(2, id);
            var view = PassivitySuite.View(game);
            var cast = view.Actions.Single(a => a.Source == game.Player1.HandZone[0].Id);
            Program.Require(TurnManaSetup.IsNoPayoffUntargetedSpell(view, cast),
                id + " on empty board must be flagged as no-payoff");
        }

        // Scroll of Confusion (LOOTA_839) against a single enemy 2/2 is random -> must NOT be flagged as deterministic no-payoff.
        var scrollGame = PassivitySuite.Fixture(2, "LOOTA_839");
        Entity.FromCard(scrollGame.Player2, Cards.FromId("CS2_182"), zone: scrollGame.Player2.BoardZone);
        var scrollView = PassivitySuite.View(scrollGame);
        var castScroll = scrollView.Actions.Single(a => a.Source == scrollGame.Player1.HandZone[0].Id);
        Program.Require(!TurnManaSetup.IsNoPayoffUntargetedSpell(scrollView, castScroll),
            "LOOTA_839 (random) against an enemy minion must NOT be blocked as deterministic no-payoff");
    }
}
