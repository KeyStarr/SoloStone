using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

internal static class NativeSpellStartupGuard
{
    private static readonly HashSet<PowerTaskList> recovering = new HashSet<PowerTaskList>();
    private static MethodInfo finishController, isCardBusy, moveNext, spellForceDeactivate;
    private static MethodInfo attackStartBirthFallback;
    private static FieldInfo cardEffectSpell, spellTaskList, spellActiveStateType;
    private static FieldInfo attackSourceSpell, attackBirthFallbackCoroutine, actorAttackWaitingToAct;
    private static int actionSpellState, birthSpellState;
    private static ManualLogSource log;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            var deathVisual = AccessTools.DeclaredMethod(typeof(AttackSpellController), "ActivateSpellDeathState", new[] { typeof(Card) });
            harmony.Patch(deathVisual, prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeAttackDeathVisual)));
        }
        catch (Exception error) { log?.LogWarning("ATTACK_DEATH_VISUAL_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var wait = AccessTools.DeclaredMethod(typeof(SpellController), "WaitForCardsThenDoTaskList", Type.EmptyTypes);
            finishController = AccessTools.DeclaredMethod(typeof(SpellController), "OnFinished", Type.EmptyTypes);
            isCardBusy = AccessTools.DeclaredMethod(typeof(SpellController), "IsCardBusy", new[] { typeof(Card) });
            moveNext = AccessTools.EnumeratorMoveNext(wait);
            if (isCardBusy?.ReturnType != typeof(bool) || moveNext == null)
                throw new MissingMethodException("Spell startup readiness check");
            if (finishController == null) throw new MissingMethodException(typeof(SpellController).Name, "OnFinished");
            harmony.Patch(wait, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterCreateTaskIterator)));
        }
        catch (Exception error) { log?.LogWarning("SPELL_STARTUP_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var initTrigger = AccessTools.DeclaredMethod(typeof(TriggerSpellController), "InitTriggerSpell",
                new[] { typeof(CardEffect), typeof(Card) });
            cardEffectSpell = AccessTools.Field(typeof(CardEffect), "m_spell");
            spellTaskList = AccessTools.Field(typeof(Spell), "m_taskList");
            spellActiveStateType = AccessTools.Field(typeof(Spell), "m_activeStateType");
            spellForceDeactivate = AccessTools.Method(typeof(Spell), "ForceDeactivate", Type.EmptyTypes);
            if (initTrigger == null) throw new MissingMethodException(typeof(TriggerSpellController).Name, "InitTriggerSpell");
            if (cardEffectSpell == null) throw new MissingFieldException(typeof(CardEffect).Name, "m_spell");
            if (spellTaskList == null) throw new MissingFieldException(typeof(Spell).Name, "m_taskList");
            if (spellActiveStateType == null) throw new MissingFieldException(typeof(Spell).Name, "m_activeStateType");
            if (!spellActiveStateType.FieldType.IsEnum)
                throw new InvalidOperationException("Spell.m_activeStateType is not an enum.");
            actionSpellState = Convert.ToInt32(Enum.Parse(spellActiveStateType.FieldType, "ACTION", ignoreCase: true),
                CultureInfo.InvariantCulture);
            if (spellForceDeactivate == null) throw new MissingMethodException(typeof(Spell).Name, "ForceDeactivate");
            harmony.Patch(initTrigger, prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeInitTriggerSpell)));
        }
        catch (Exception error) { log?.LogWarning("TRIGGER_SPELL_REUSE_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var attackProcess = AccessTools.DeclaredMethod(typeof(AttackSpellController), "OnProcessTaskList", Type.EmptyTypes);
            attackStartBirthFallback = AccessTools.DeclaredMethod(typeof(AttackSpellController), "StartBirthFallback", Type.EmptyTypes);
            var waitBirthFallback = AccessTools.DeclaredMethod(typeof(AttackSpellController), "WaitToForceBirthToIdle", Type.EmptyTypes);
            attackSourceSpell = AccessTools.Field(typeof(AttackSpellController), "m_sourceAttackSpell");
            attackBirthFallbackCoroutine = AccessTools.Field(typeof(AttackSpellController), "m_birthFallbackCoroutine");
            spellActiveStateType ??= AccessTools.Field(typeof(Spell), "m_activeStateType");
            actorAttackWaitingToAct = AccessTools.Field(typeof(ActorAttackSpell), "m_waitingToAct");
            if (attackProcess == null) throw new MissingMethodException(typeof(AttackSpellController).Name, "OnProcessTaskList");
            if (attackStartBirthFallback == null) throw new MissingMethodException(typeof(AttackSpellController).Name, "StartBirthFallback");
            if (waitBirthFallback == null) throw new MissingMethodException(typeof(AttackSpellController).Name, "WaitToForceBirthToIdle");
            if (attackSourceSpell == null) throw new MissingFieldException(typeof(AttackSpellController).Name, "m_sourceAttackSpell");
            if (attackBirthFallbackCoroutine == null) throw new MissingFieldException(typeof(AttackSpellController).Name, "m_birthFallbackCoroutine");
            if (spellActiveStateType == null) throw new MissingFieldException(typeof(Spell).Name, "m_activeStateType");
            if (!spellActiveStateType.FieldType.IsEnum)
                throw new InvalidOperationException("Spell.m_activeStateType is not an enum.");
            birthSpellState = Convert.ToInt32(Enum.Parse(spellActiveStateType.FieldType, "BIRTH", ignoreCase: true),
                CultureInfo.InvariantCulture);
            if (actorAttackWaitingToAct == null) throw new MissingFieldException(typeof(ActorAttackSpell).Name, "m_waitingToAct");
            harmony.Patch(attackProcess, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterAttackProcessTaskList)));
            harmony.Patch(waitBirthFallback, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterAttackWaitBirthFallback)));
        }
        catch (Exception error) { log?.LogWarning("ATTACK_BIRTH_FALLBACK_GUARD_INSTALL_FAILED " + error); }
    }

    // Client bug (#742): for a friendly attacker whose FRIENDLY_ATTACK spell already entered BIRTH on pickup,
    // AttackSpellController.OnProcessTaskList skips both ActivateState(BIRTH) and StartBirthFallback().
    // If the BIRTH animation's end event is lost, the controller waits forever in BIRTH.
    // Arm the native 1s StartBirthFallback() on that path too; normal attacks leave BIRTH in ~0.5s and cancel it.
    private static void AfterAttackProcessTaskList(AttackSpellController __instance)
    {
        if (!ClientBridge.OwnsLiveMatch || __instance == null || !__instance.IsProcessingTaskList()) return;
        if (attackBirthFallbackCoroutine.GetValue(__instance) != null) return;
        var spell = attackSourceSpell.GetValue(__instance);
        if (spell == null || spell.Equals(null)) return;
        object state = spellActiveStateType.GetValue(spell);
        if (state == null || Convert.ToInt32(state, CultureInfo.InvariantCulture) != birthSpellState) return;
        attackStartBirthFallback.Invoke(__instance, null);
    }

    // When WaitToForceBirthToIdle wakes after 1s and the spell is still stuck in BIRTH, the lost BIRTH
    // animation never called ActorAttackSpell.StopWaitingToAct(). Clear m_waitingToAct right before the
    // native fallback forces IDLE -> ACTION so WaitThenDoAction does not stall forever in ACTION.
    private static void AfterAttackWaitBirthFallback(AttackSpellController __instance, ref IEnumerator __result)
    {
        if (!ClientBridge.OwnsLiveMatch || __result == null || __instance == null) return;
        __result = RunAttackBirthFallback(__result, __instance);
    }

    private static IEnumerator RunAttackBirthFallback(IEnumerator native, AttackSpellController controller)
    {
        try
        {
            while (native.MoveNext())
            {
                yield return native.Current;
                if (!ClientBridge.OwnsLiveMatch || controller == null) continue;
                var spell = attackSourceSpell.GetValue(controller);
                if (spell == null || spell.Equals(null)) continue;
                object state = spellActiveStateType.GetValue(spell);
                if (state == null || Convert.ToInt32(state, CultureInfo.InvariantCulture) != birthSpellState) continue;
                bool clearedWaiting = false;
                if (spell is ActorAttackSpell && Equals(actorAttackWaitingToAct.GetValue(spell), true))
                {
                    actorAttackWaitingToAct.SetValue(spell, false);
                    clearedWaiting = true;
                }
                log?.LogWarning("ATTACK_BIRTH_FALLBACK_FIRED card=" + (controller.GetSource()?.GetEntity()?.GetName() ?? "?")
                    + " task=" + (controller.GetPowerTaskList()?.GetId().ToString() ?? "?")
                    + " clearedWaitingToAct=" + clearedWaiting);
            }
        }
        finally { (native as IDisposable)?.Dispose(); }
    }

    // A cached CardEffect.m_spell left in ACTION (e.g. rapid triggers firing on the same hand card)
    // can fail to re-run completion callbacks for the next TriggerSpellController and deadlock it.
    // Restrict reset strictly to stale ACTION so BIRTH/IDLE/CANCEL/DEATH animations are untouched.
    private static void BeforeInitTriggerSpell(TriggerSpellController __instance, CardEffect __0, Card __1)
    {
        if (!ClientBridge.OwnsLiveMatch || __0 == null) return;
        var spell = cardEffectSpell.GetValue(__0);
        if (spell == null || spell.Equals(null)) return;
        object state = spellActiveStateType.GetValue(spell);
        if (state == null || Convert.ToInt32(state, CultureInfo.InvariantCulture) != actionSpellState) return;
        var prevTask = spellTaskList.GetValue(spell) as PowerTaskList;
        if (prevTask != null && !prevTask.IsComplete()) return;
        spellForceDeactivate.Invoke(spell, null);
        log?.LogWarning("TRIGGER_SPELL_RESET_ACTIVE card=" + (__1?.GetEntity()?.GetName() ?? "?")
            + " task=" + (__instance?.GetPowerTaskList()?.GetId().ToString() ?? "?")
            + " prevTask=" + (prevTask?.GetId().ToString() ?? "none"));
    }

    private static bool BeforeAttackDeathVisual(AttackSpellController __instance, Card __0)
    {
        if (!ClientBridge.OwnsLiveMatch) return true;
        var source = __0 == null ? __instance.GetSource() : __0;
        // A card can outlive its actor. Leave task-list completion to the controller.
        return source == null || source.GetActor() != null;
    }

    private static void AfterCreateTaskIterator(SpellController __instance, ref IEnumerator __result)
    {
        // Banner controllers already own spells whose destruction callbacks are installed at dispatch.
        if (!ClientBridge.OwnsLiveMatch || __result == null || __instance is SecretSpellController
            || __instance is SigilSpellController || __instance is SideQuestSpellController) return;
        var processor = GameState.Get()?.GetPowerProcessor();
        var task = __instance.GetPowerTaskList();
        if (task != null && ReferenceEquals(processor?.GetCurrentTaskList(), task))
            __result = RunTaskIterator(__result, __instance, processor, task, ClientBridge.DiagnosticMatchId);
    }

    private static IEnumerator RunTaskIterator(IEnumerator native, SpellController controller, PowerProcessor processor,
        PowerTaskList task, string matchId)
    {
        try
        {
            while (true)
            {
                object step;
                try
                {
                    if (!native.MoveNext()) break;
                    step = native.Current;
                }
                catch (Exception error)
                {
                    if (!FaultInReadinessCheck(error) || !TryResume(controller, processor, task, matchId, error)) throw;
                    break;
                }
                yield return step;
            }
        }
        finally { (native as IDisposable)?.Dispose(); }
    }

    // Only the iterator's direct IsCardBusy calls precede dispatch. Dispatch may already own attack flags and listeners.
    private static bool FaultInReadinessCheck(Exception error)
    {
        var frames = new StackTrace(error).GetFrames();
        if (frames == null) return false;
        bool found = false;
        for (int i = 1; i < frames.Length; i++)
        {
            if (!Equals(frames[i].GetMethod(), moveNext)) continue;
            if (found || !Equals(frames[i - 1].GetMethod(), isCardBusy)) return false;
            found = true;
        }
        return found;
    }

    private static bool TryResume(SpellController controller, PowerProcessor processor, PowerTaskList task, string matchId, Exception fault)
    {
        bool claimed = false;
        string context = " match=" + matchId;
        try
        {
            if (!ClientBridge.OwnsLiveMatch || ClientBridge.DiagnosticMatchId != matchId || controller == null
                || !ReferenceEquals(GameState.Get()?.GetPowerProcessor(), processor)
                || !ReferenceEquals(processor.GetCurrentTaskList(), task) || !ReferenceEquals(controller.GetPowerTaskList(), task)
                || !controller.IsProcessingTaskList()) return false;

            // Reset/Rewind may edit history during startup, sub-spells share a controller across blocks,
            // and cutscenes can finish the controller before releasing its task list.
            if (task.GetBlockType() == PegasusGame.HistoryBlock.Type.GAME_RESET || task.IsSubSpellTaskList()
                || controller is CutsceneAttackSpellController || !recovering.Add(task)) return false;
            claimed = true;
            context += " task=" + task.GetId() + " controller=" + controller.GetType().Name;
            // While processing, OnFinished requests cleanup after ForceKill's native task-list callback drains pending history.
            finishController.Invoke(controller, null);
            // The proposal leaves the attacker locked until its regular or canceled attack completes.
            if (controller is AttackSpellController && task.GetAttackType() is AttackType.REGULAR or AttackType.CANCELED)
            {
                var attacker = controller.GetSource();
                if (attacker != null) attacker.EnableAttacking(false);
            }
            controller.ForceKill();
            if (controller.IsProcessingTaskList() || ReferenceEquals(controller.GetPowerTaskList(), task)) return false;
            string status = ReferenceEquals(processor.GetCurrentTaskList(), task)
                ? "SPELL_STARTUP_RELEASED status=released-awaiting-tasks" : "SPELL_STARTUP_RECOVERED";
            log?.LogWarning(status + context + " fault=" + fault);
            return true;
        }
        catch (Exception error)
        {
            log?.LogWarning("SPELL_STARTUP_RECOVERY_FAILED" + context + " error=" + (error.InnerException ?? error));
            return false;
        }
        finally { if (claimed) recovering.Remove(task); }
    }
}
