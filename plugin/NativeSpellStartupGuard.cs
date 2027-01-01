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
    private static readonly Dictionary<int, KeyValuePair<int, int>> pendingChoiceScreenCleanup = new Dictionary<int, KeyValuePair<int, int>>();
    private static MethodInfo finishController, isCardBusy, moveNext, spellForceDeactivate;
    private static MethodInfo attackStartBirthFallback, choiceDeactivateEffects;
    private static FieldInfo cardEffectSpell, spellTaskList, spellActiveStateType, cardActorReady;
    private static FieldInfo choiceStateMap, choiceStateSourceEntityId, choiceStateChoiceId, choiceStateEffectSpells;
    private static FieldInfo gameStateQueuedChoices, queuedChoicePacket;
    private static FieldInfo attackSourceSpell, attackBirthFallbackCoroutine, actorAttackWaitingToAct;
    private static int actionSpellState, birthSpellState, noneSpellState, deathSpellState;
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

        try
        {
            var validTarget = AccessTools.DeclaredMethod(typeof(Spell), "IsValidSpellTarget", new[] { typeof(Entity) });
            if (validTarget == null) throw new MissingMethodException(typeof(Spell).Name, "IsValidSpellTarget");
            harmony.Patch(validTarget, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterIsValidSpellTarget)));
        }
        catch (Exception error) { log?.LogWarning("SPELL_PET_TARGET_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var handSpawnIn = AccessTools.DeclaredMethod(typeof(Card), "OnSpellFinished_HandToPlay_SummonIn",
                new[] { typeof(Spell), typeof(object) });
            var standardSpawn = AccessTools.DeclaredMethod(typeof(Card), "OnSpellFinished_StandardSpawnCharacter",
                new[] { typeof(Spell), typeof(object) });
            cardActorReady = AccessTools.Field(typeof(Card), "m_actorReady");
            if (handSpawnIn == null) throw new MissingMethodException(typeof(Card).Name, "OnSpellFinished_HandToPlay_SummonIn");
            if (standardSpawn == null) throw new MissingMethodException(typeof(Card).Name, "OnSpellFinished_StandardSpawnCharacter");
            if (cardActorReady == null) throw new MissingFieldException(typeof(Card).Name, "m_actorReady");
            harmony.Patch(handSpawnIn, prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeDeadSpawnFinished)));
            harmony.Patch(standardSpawn, prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeDeadSpawnFinished)));
        }
        catch (Exception error) { log?.LogWarning("DEAD_SPAWN_CALLBACK_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var waitStart = AccessTools.DeclaredMethod(typeof(ChoiceCardMgr), "WaitThenStartChoices",
                new[] { typeof(Network.EntityChoices), typeof(PowerTaskList) });
            var finishConceal = AccessTools.DeclaredMethod(typeof(ChoiceCardMgr), "OnFinishedConcealChoices",
                new[] { typeof(int) });
            var chosenProcessed = AccessTools.DeclaredMethod(typeof(GameState), "OnEntitiesChosenProcessed",
                new[] { typeof(Network.EntitiesChosen) });
            var deactivateChoiceEffects = AccessTools.DeclaredMethod(typeof(ChoiceCardMgr), "DeactivateChoiceEffects",
                new[] { typeof(ChoiceCardMgr.ChoiceState) });
            choiceDeactivateEffects = deactivateChoiceEffects;
            choiceStateMap = AccessTools.Field(typeof(ChoiceCardMgr), "m_choiceStateMap");
            choiceStateSourceEntityId = AccessTools.Field(typeof(ChoiceCardMgr.ChoiceState), "m_sourceEntityId");
            choiceStateChoiceId = AccessTools.Field(typeof(ChoiceCardMgr.ChoiceState), "m_choiceID");
            choiceStateEffectSpells = AccessTools.Field(typeof(ChoiceCardMgr.ChoiceState), "m_choiceEffectSpells");
            gameStateQueuedChoices = AccessTools.Field(typeof(GameState), "m_queuedChoices");
            var queuedChoiceType = typeof(GameState).GetNestedType("QueuedChoice", BindingFlags.NonPublic | BindingFlags.Public);
            queuedChoicePacket = queuedChoiceType?.GetField("m_packet", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            spellTaskList ??= AccessTools.Field(typeof(Spell), "m_taskList");
            spellActiveStateType ??= AccessTools.Field(typeof(Spell), "m_activeStateType");
            spellForceDeactivate ??= AccessTools.Method(typeof(Spell), "ForceDeactivate", Type.EmptyTypes);
            if (waitStart == null) throw new MissingMethodException(typeof(ChoiceCardMgr).Name, "WaitThenStartChoices");
            if (finishConceal == null) throw new MissingMethodException(typeof(ChoiceCardMgr).Name, "OnFinishedConcealChoices");
            if (chosenProcessed == null) throw new MissingMethodException(typeof(GameState).Name, "OnEntitiesChosenProcessed");
            if (choiceDeactivateEffects == null) throw new MissingMethodException(typeof(ChoiceCardMgr).Name, "DeactivateChoiceEffects");
            if (choiceStateMap == null) throw new MissingFieldException(typeof(ChoiceCardMgr).Name, "m_choiceStateMap");
            if (choiceStateSourceEntityId == null) throw new MissingFieldException(typeof(ChoiceCardMgr.ChoiceState).Name, "m_sourceEntityId");
            if (choiceStateChoiceId == null) throw new MissingFieldException(typeof(ChoiceCardMgr.ChoiceState).Name, "m_choiceID");
            if (choiceStateEffectSpells == null) throw new MissingFieldException(typeof(ChoiceCardMgr.ChoiceState).Name, "m_choiceEffectSpells");
            if (gameStateQueuedChoices == null) throw new MissingFieldException(typeof(GameState).Name, "m_queuedChoices");
            if (queuedChoicePacket == null) throw new MissingFieldException("GameState+QueuedChoice", "m_packet");
            if (spellActiveStateType == null || !spellActiveStateType.FieldType.IsEnum)
                throw new InvalidOperationException("Spell.m_activeStateType is not an enum.");
            noneSpellState = Convert.ToInt32(Enum.Parse(spellActiveStateType.FieldType, "NONE", ignoreCase: true), CultureInfo.InvariantCulture);
            deathSpellState = Convert.ToInt32(Enum.Parse(spellActiveStateType.FieldType, "DEATH", ignoreCase: true), CultureInfo.InvariantCulture);
            harmony.Patch(waitStart, prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeWaitThenStartChoices)));
            harmony.Patch(deactivateChoiceEffects,
                prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeDeactivateChoiceEffects)),
                postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterDeactivateChoiceEffects)));
            harmony.Patch(finishConceal,
                prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeFinishedConcealChoices)),
                postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterFinishedConcealChoices)));
            harmony.Patch(chosenProcessed,
                prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeEntitiesChosenProcessed)),
                postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterEntitiesChosenProcessed)));
        }
        catch (Exception error) { log?.LogWarning("CHOICE_SCREEN_VFX_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var formatted = AccessTools.Method(typeof(ModularEntityCardTextBuilder), "BuildFormattedText", new[] { typeof(Entity) });
            var history = AccessTools.Method(typeof(ModularEntityCardTextBuilder), "BuildCardTextInHistory", new[] { typeof(Entity) });
            if (formatted == null) throw new MissingMethodException(typeof(ModularEntityCardTextBuilder).Name, "BuildFormattedText");
            if (history == null) throw new MissingMethodException(typeof(ModularEntityCardTextBuilder).Name, "BuildCardTextInHistory");
            harmony.Patch(formatted, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterModularCardText)));
            harmony.Patch(history, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterModularCardText)));
        }
        catch (Exception error) { log?.LogWarning("MODULAR_CARD_TEXT_DEDUP_INSTALL_FAILED " + error); }
    }

    // Client bug (#969): Spell.IsValidSpellTarget only filters out enchantments, so a cosmetic PET_EVENT_ID tag change
    // inside a TRIGGER/POWER block adds the PET entity (CARDTYPE=45, ZONE=9 COSMETIC) to m_targets. PlayMaker's
    // SpellCardTypeAction has no case for PET, logs AddDevFatal, fires no transition event, and stalls the controller forever.
    private static void AfterIsValidSpellTarget(Entity __0, ref bool __result)
    {
        if (!ClientBridge.OwnsLiveMatch || !__result || __0 == null) return;
        if (__0.IsPet() || (int)__0.GetZone() == 9) __result = false;
    }

    // Client bug (#814): if a minion is destroyed during its own play (e.g. Explosive Runes) before its spawn-in
    // callback fires, skipping the callback once the card is in ZoneGraveyard prevents re-showing the dead actor or
    // re-activating play state spells (Poisonous, Elusive, etc.) on a dead card.
    private static bool BeforeDeadSpawnFinished(Card __instance)
    {
        if (!ClientBridge.OwnsLiveMatch || __instance == null) return true;
        if (!(__instance.GetZone() is ZoneGraveyard)) return true;
        cardActorReady.SetValue(__instance, true);
        return false;
    }

    // Client bug (#814): ChoiceCardMgr.WaitThenStartChoices overwrites m_choiceStateMap[playerId] without deactivating
    // the previous ChoiceState's m_choiceEffectSpells on rapid consecutive choices (e.g. Build-A-Beast / Kazakus).
    private static void BeforeWaitThenStartChoices(ChoiceCardMgr __instance, Network.EntityChoices __0)
    {
        if (!ClientBridge.OwnsLiveMatch || __instance == null || __0 == null || choiceStateMap == null) return;
        pendingChoiceScreenCleanup.Remove(__0.PlayerId);
        var map = choiceStateMap.GetValue(__instance) as IDictionary;
        if (map == null || !map.Contains(__0.PlayerId)) return;
        var existing = map[__0.PlayerId] as ChoiceCardMgr.ChoiceState;
        if (existing == null) return;
        choiceDeactivateEffects.Invoke(__instance, new object[] { existing });
    }

    // Client bug (#814): native ChoiceCardMgr.DeactivateChoiceEffects clears m_choiceEffectSpells even when an effect
    // spell lacks a usable DEATH state, leaving it active forever. Snapshot active spells before Clear and force-retire survivors.
    private static void BeforeDeactivateChoiceEffects(ChoiceCardMgr.ChoiceState __0, out List<object> __state)
    {
        __state = null;
        if (!ClientBridge.OwnsLiveMatch || __0 == null || choiceStateEffectSpells == null) return;
        var spells = choiceStateEffectSpells.GetValue(__0) as IList;
        if (spells == null || spells.Count == 0) return;
        var snapshot = new List<object>(spells.Count);
        foreach (object spell in spells)
            if (spell != null && !spell.Equals(null)) snapshot.Add(spell);
        if (snapshot.Count > 0) __state = snapshot;
    }

    private static void AfterDeactivateChoiceEffects(List<object> __state)
    {
        if (!ClientBridge.OwnsLiveMatch || __state == null) return;
        for (int i = 0; i < __state.Count; i++)
            ForceDeactivateIfStillActive(__state[i]);
    }

    private static void BeforeFinishedConcealChoices(ChoiceCardMgr __instance, int __0, out KeyValuePair<int, int> __state)
    {
        __state = default;
        if (!ClientBridge.OwnsLiveMatch || __instance == null || choiceStateMap == null) return;
        var map = choiceStateMap.GetValue(__instance) as IDictionary;
        if (map == null || !map.Contains(__0)) return;
        var state = map[__0] as ChoiceCardMgr.ChoiceState;
        if (state == null) return;
        object rawSource = choiceStateSourceEntityId.GetValue(state);
        object rawChoiceId = choiceStateChoiceId.GetValue(state);
        int sourceId = rawSource != null ? Convert.ToInt32(rawSource, CultureInfo.InvariantCulture) : 0;
        int choiceId = rawChoiceId != null ? Convert.ToInt32(rawChoiceId, CultureInfo.InvariantCulture) : 0;
        if (sourceId <= 0) return;
        __state = new KeyValuePair<int, int>(sourceId, choiceId);
        pendingChoiceScreenCleanup[__0] = __state;
    }

    // Choice screen overlays authored on a card's play/trigger effect (DKRexxar_HeroPower_Choice_FX_Screen on ICC_828p /
    // TLC_EVENT_400, Kazakus_Discover_FX_Screen on CFM_621 / JAIL_504t3p) can remain active over the board after the
    // choice ends if their FSM never transitions back to NONE (#814).
    // Note: DefaultConcealChoicesFromPacket calls OnFinishedConcealChoices BEFORE GameState.OnEntitiesChosenProcessed
    // clears m_choicesMap, so if the finishing choice is still current we defer retirement to AfterEntitiesChosenProcessed.
    private static void AfterFinishedConcealChoices(int __0, KeyValuePair<int, int> __state)
    {
        if (!ClientBridge.OwnsLiveMatch || __state.Key <= 0) return;
        var state = GameState.Get();
        if (state == null) return;
        var current = state.GetEntityChoices(__0);
        if (current != null)
        {
            // Different follow-up choice is already active; drop pending cleanup so the overlay stays up for it.
            if (__state.Value != 0 && current.ID != __state.Value)
                pendingChoiceScreenCleanup.Remove(__0);
            return;
        }
        pendingChoiceScreenCleanup.Remove(__0);
        if (HasQueuedChoiceForPlayer(state, __0)) return;
        RetireChoiceScreenForEntity(state, __state.Key);
    }

    private static void BeforeEntitiesChosenProcessed(GameState __instance, Network.EntitiesChosen __0, out bool __state)
    {
        __state = ClientBridge.OwnsLiveMatch && __instance != null && __0 != null
            && HasQueuedChoiceForPlayer(__instance, __0.PlayerId);
    }

    private static void AfterEntitiesChosenProcessed(GameState __instance, Network.EntitiesChosen __0, bool __state)
    {
        if (!ClientBridge.OwnsLiveMatch || __instance == null || __0 == null) return;
        if (!pendingChoiceScreenCleanup.TryGetValue(__0.PlayerId, out var pending)) return;
        if (pending.Value != 0 && pending.Value != __0.ID) return;
        pendingChoiceScreenCleanup.Remove(__0.PlayerId);
        if (__state || __instance.GetEntityChoices(__0.PlayerId) != null) return;
        RetireChoiceScreenForEntity(__instance, pending.Key);
    }

    private static bool HasQueuedChoiceForPlayer(GameState state, int playerId)
    {
        if (state == null || gameStateQueuedChoices == null || queuedChoicePacket == null) return false;
        var queue = gameStateQueuedChoices.GetValue(state) as IEnumerable;
        if (queue == null) return false;
        foreach (object item in queue)
        {
            if (item == null) continue;
            var packet = queuedChoicePacket.GetValue(item) as Network.EntityChoices;
            if (packet != null && packet.PlayerId == playerId) return true;
        }
        return false;
    }

    private static void RetireChoiceScreenForEntity(GameState state, int sourceEntityId)
    {
        var card = state.GetEntity(sourceEntityId)?.GetCard();
        if (card == null) return;
        RetireLingeringChoiceScreenSpell(card.GetPlaySpell(0, false));
        RetireLingeringChoiceScreenSpell(card.GetTriggerSpell(0, false));
    }

    private static void RetireLingeringChoiceScreenSpell(object spell)
    {
        if (spell == null || spell.Equals(null) || spellActiveStateType == null || spellForceDeactivate == null) return;
        string label = spell.ToString() ?? "";
        if (label.IndexOf("Choice_FX_Screen", StringComparison.OrdinalIgnoreCase) < 0
            && label.IndexOf("Discover_FX_Screen", StringComparison.OrdinalIgnoreCase) < 0) return;
        object current = spellActiveStateType.GetValue(spell);
        if (current == null || Convert.ToInt32(current, CultureInfo.InvariantCulture) == noneSpellState) return;
        var prevTask = spellTaskList?.GetValue(spell) as PowerTaskList;
        if (prevTask != null && !prevTask.IsComplete()) return;
        spellForceDeactivate.Invoke(spell, null);
        log?.LogWarning("CHOICE_SCREEN_VFX_RETIRED spell=" + label);
    }

    private static void ForceDeactivateIfStillActive(object spell)
    {
        if (spell == null || spell.Equals(null) || spellActiveStateType == null || spellForceDeactivate == null) return;
        object current = spellActiveStateType.GetValue(spell);
        if (current == null) return;
        int value = Convert.ToInt32(current, CultureInfo.InvariantCulture);
        if (value != noneSpellState && value != deathSpellState)
            spellForceDeactivate.Invoke(spell, null);
    }

    // Zombeast combinations whose parts share a standalone bold keyword line (e.g. DRG_066 + ICC_419 both printing
    // <b>Elusive</b> / localized equivalent) otherwise display that keyword twice in hand and history (#814).
    private static void AfterModularCardText(ref string __result)
    {
        if (!ClientBridge.OwnsLiveMatch || string.IsNullOrEmpty(__result) || __result.IndexOf("<b>", StringComparison.Ordinal) < 0) return;
        string normalized = __result.Replace("\r\n", "\n");
        string[] lines = normalized.Split('\n');
        if (lines.Length < 2) return;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<string>(lines.Length);
        bool dropped = false;
        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            bool standaloneKeyword = trimmed.StartsWith("<b>", StringComparison.Ordinal)
                && trimmed.EndsWith("</b>", StringComparison.Ordinal)
                && trimmed.IndexOf("<b>", 3, StringComparison.Ordinal) < 0
                && trimmed.IndexOf("</b>", StringComparison.Ordinal) == trimmed.Length - 4;
            if (standaloneKeyword && !seen.Add(trimmed))
            {
                dropped = true;
                continue;
            }
            kept.Add(line);
        }
        if (dropped) __result = string.Join("\n", kept);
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
