using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class DeathAndCombatLivenessProof
{
    [GroupProof("death-and-combat-liveness")]
    internal static void Run()
    {
        ReconcileDeaths();
        UntouchableMinionsStayInPlay();
        ExpiringHealth();
        DeferredSummon();
        DeadTaunt();
        foreach (bool attackerDies in new[] { false, true })
        {
            foreach (bool skipPrePhase in new[] { false, true })
                foreach (string invalidation in new[] { "zero Health", "hard destroy", "off board" })
                    StaleAttack(attackerDies, skipPrePhase, invalidation);
            foreach (bool onTarget in new[] { false, true })
                TriggerInvalidatesAttack(attackerDies, onTarget);
        }
    }

    private static void ReconcileDeaths()
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        var zero = Summon(p.Opponent, "CS2_182");
        var flaggedZero = Summon(p, "CS2_182");
        var flaggedAlive = Summon(p, "FP1_007");
        var restored = Summon(p, "CS2_182");
        var offBoard = (Minion)Add(p, "CS2_182");
        zero.BaseHealth = flaggedZero.BaseHealth = 0;
        flaggedZero.ToBeDestroyed = flaggedAlive.ToBeDestroyed = true;
        g.DeadMinions.Clear();
        offBoard.ToBeDestroyed = true;
        g.DeadMinions.Add(offBoard); // stale queue from before the entity left play
        restored.BaseHealth = 0;
        restored.BaseHealth = 5;

        Core2026Proof.Check(zero.Damage == 0 && !zero.ToBeDestroyed && flaggedZero.ToBeDestroyed
            && flaggedAlive.ToBeDestroyed && flaggedAlive.Health > 0, "three distinct lethal states before cleanup");
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(g.DeadMinions.Count == 0 && offBoard.Zone == p.HandZone && restored.Zone == p.BoardZone,
            "cleanup prunes off-board entries and evaluates final Health after the effect");
        Core2026Proof.Check(g.HistoryFacts.Query.Deaths().Select(d => d.EntityId).SequenceEqual(new[] { zero.Id, flaggedZero.Id, flaggedAlive.Id }),
            "raw lethal Health and both orphaned flags die once in play order");
        Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == "FP1_007t") == 1, "hard-destroyed egg hatches once");
    }

    private static void UntouchableMinionsStayInPlay()
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        var dormant = Summon(p, "CS2_182");
        dormant[GameTag.DORMANT] = 1;
        dormant.BaseHealth = 0;
        var portal = Summon(p, "UNG_829t2");
        portal.Health = 0;
        Core2026Proof.Check(dormant.Untouchable && portal.Untouchable, "Dormant minion and Nether Portal occupy board slots");
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(dormant.Zone == p.BoardZone && portal.Zone == p.BoardZone && !g.HistoryFacts.Query.Deaths().Any(),
            "zero Health does not kill a Dormant minion or a permanent");
        dormant[GameTag.DORMANT] = 0;
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(dormant.Zone == p.GraveyardZone && portal.Zone == p.BoardZone, "the zero-Health minion dies once awake");
        portal.ToBeDestroyed = true;
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(portal.Zone == p.GraveyardZone, "an explicit destruction mark can remove a permanent");
    }

    private static void ExpiringHealth()
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        var minion = Summon(p, "CS2_182");
        minion.BaseHealth = 0;
        IEffect temporaryHealth = Health.Effect(EffectOperator.ADD, 2);
        temporaryHealth.ApplyTo(minion, isOneTurnEffect: true);
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(minion.Zone == p.BoardZone && minion.Health == 2, "one-turn Health keeps the minion alive");
        g.MainCleanUp();
        Core2026Proof.Check(minion.Zone == p.GraveyardZone && minion.Damage == 0
            && g.HistoryFacts.Query.Deaths().Count(d => d.EntityId == minion.Id) == 1,
            "expiry reconciles undamaged lethal Health during turn cleanup");
    }

    private static void DeferredSummon()
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        Summon(p, "CS2_182");
        var minion = (Minion)Add(p, "CS2_182");
        g.TriggerManager.AfterSummonTrigger += source =>
        {
            if (source == minion) minion.BaseHealth = 0;
        };
        SwapRules.DeferSummon(minion);
        Core2026Proof.Check(minion.Zone == p.HandZone && minion[SwapRules.PendingSummon] > 0, "the summon is deferred from hand");
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(minion.Zone == p.GraveyardZone && g.HistoryFacts.Query.Deaths().Count(d => d.EntityId == minion.Id) == 1,
            $"deferred arrival dies before cleanup returns (zone={minion.Zone?.Type}, health={minion.Health})");
    }

    private static void DeadTaunt()
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        var attacker = Summon(p, "CS2_182");
        attacker.IsExhausted = false;
        var deadAttacker = Summon(p, "CS2_171");
        var taunt = Summon(p.Opponent, "CS2_182");
        taunt.HasTaunt = true;
        var liveDefender = Summon(p.Opponent, "CS2_182");
        deadAttacker.BaseHealth = 0;
        taunt.ToBeDestroyed = true;
        var options = p.Options().OfType<MinionAttackTask>().ToArray();
        Core2026Proof.Check(!deadAttacker.CanAttack && options.All(t => t.Source != deadAttacker && t.Target != taunt)
            && options.Any(t => t.Source == attacker && t.Target == liveDefender)
            && options.Any(t => t.Source == attacker && t.Target == p.Opponent.Hero)
            && !attacker.ValidAttackTargets.Contains(taunt) && attacker.ValidAttackTargets.Contains(liveDefender),
            "dead attackers and dead Taunts are filtered before building attack options");
        Core2026Proof.Check(g.Process(MinionAttackTask.Any(p, attacker, liveDefender)), "dead Taunt does not block validated combat");
    }

    private static void StaleAttack(bool attackerInvalid, bool skipPrePhase, string invalidation)
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        var attacker = Summon(p, "CS2_171");
        var defender = Summon(p.Opponent, "CS2_182");
        var cached = p.Options(skipPrePhase).OfType<MinionAttackTask>().Single(t => t.Source == attacker && t.Target == defender);
        var invalid = attackerInvalid ? attacker : defender;
        switch (invalidation)
        {
            case "zero Health": invalid.BaseHealth = 0; break;
            case "hard destroy": invalid.ToBeDestroyed = true; break;
            case "off board": invalid.Controller.HandZone.MoveTo(invalid); break;
        }

        int triggers = 0, played = p.NumOptionsPlayedThisTurn;
        g.TriggerManager.AttackTrigger += _ => triggers++;
        Core2026Proof.Check(!g.Process(cached), $"cached attack rejects {invalidation} (attacker={attackerInvalid}, skipPrePhase={skipPrePhase})");
        Core2026Proof.Check(new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, p, attacker, defender) == TaskState.STOP,
            "forced attack task also rejects the invalid participant");
        Core2026Proof.Check(triggers == 0 && p.NumOptionsPlayedThisTurn == played && attacker.NumAttacksThisTurn == 0
            && !g.HistoryFacts.Query.AttacksStarted().Any() && !g.HistoryFacts.Query.PlayerActions().Any()
            && !g.CycleBudgetExhausted && attacker.Damage == 0 && defender.Damage == 0,
            "rejection leaves no attack fact, acceptance, trigger, damage or spent option");
    }

    private static void TriggerInvalidatesAttack(bool attackerDies, bool onTarget)
    {
        var g = HistoryFactsProof.Fixture();
        var p = g.Player1;
        var attacker = Summon(p, "CS2_171");
        var defender = Summon(p.Opponent, "CS2_182");
        var victim = attackerDies ? attacker : defender;
        int afterAttacks = 0;
        void SetZeroHealth(IEntity source)
        {
            if (source == attacker) victim.BaseHealth = 0;
        }
        if (onTarget) g.TriggerManager.TargetTrigger += SetZeroHealth;
        else g.TriggerManager.AttackTrigger += SetZeroHealth;
        g.TriggerManager.AfterAttackTrigger += _ => afterAttacks++;

        Core2026Proof.Check(g.Process(MinionAttackTask.Any(p, attacker, defender)), "the attack was legal at declaration");
        Core2026Proof.Check(g.HistoryFacts.Query.PlayerActions().Count() == 1
            && !g.HistoryFacts.Query.AttacksFinished().Single().ReachedCombat
            && attacker.Damage == 0 && defender.Damage == 0 && afterAttacks == 0
            && !attacker.IsAttacking && !defender.IsDefending && victim.Zone == victim.Controller.GraveyardZone,
            "attack or target trigger cancels combat damage when a participant reaches zero Health");
    }
}
