using System;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;

internal static class TitanPipsSmoke
{
    internal static void Run()
    {
        var harmony = new Harmony("test.native-titan-pips");
        var log = new ManualLogSource();
        bool prevLive = ClientBridge.OwnsLiveMatch;
        try
        {
            NativeTitanPips.Initialize(harmony, log);
            Check(log.Messages.Count == 0, "NativeTitanPips hooks install under HarmonyX");
            ClientBridge.OwnsLiveMatch = true;

            TitanActivationDuringBirthSyncsOnIdle();
            CopiedPartiallySpentTitanSyncsOnSpawnAndIgnoresFourthUnavailable();
            OldGodFourthPipSyncsOnBirthToIdle();
            UldirRunesSyncOnBirthToIdle();
            ConsecutiveFamilyRefreshesNeverDuplicateFsmEvents();
            OutsideLiveMatchDoesNotMutate();
        }
        finally
        {
            ClientBridge.OwnsLiveMatch = prevLive;
            harmony.UnpatchSelf();
        }
        Console.WriteLine("PASS native Titan / Old God / Uldir pip BIRTH->IDLE and copy sync under HarmonyX");
    }

    private static (Actor Actor, Entity Entity, Spell PipSpell) NewBoardPipFixture(SpellType pipType, params (GAME_TAG Tag, int Value)[] tags)
    {
        var entity = new Entity { Zone = TAG_ZONE.PLAY };
        entity.Tags[(int)GAME_TAG.ZONE] = (int)TAG_ZONE.PLAY;
        foreach (var (tag, value) in tags)
            entity.Tags[(int)tag] = value;
        var actor = new Actor { Entity = entity };
        var card = new Card { Actor = actor, Entity = entity };
        actor.Card = card;
        entity.Card = card;
        var spell = new Spell();
        actor.Spells[pipType] = spell;
        return (actor, entity, spell);
    }

    private static void TitanActivationDuringBirthSyncsOnIdle()
    {
        // 3-ability Titans always carry 4790=1 (FourthUnavailable) at summon.
        var (actor, entity, pips) = NewBoardPipFixture(SpellType.TITAN_PIPS,
            (GAME_TAG.TITAN, 1),
            (GAME_TAG.ACTIVATABLE_MINION, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_4, 1));

        pips.ChangeStateImpl(FixtureState.Birth);
        // Actor.UpdateAllComponents() on summon loads TITAN_PIPS while in BIRTH.
        actor.UpdateActivatableMinionPips();
        Check(actor.FsmEvents.Count == 0, "no pip deactivated on fresh summon during BIRTH");

        // Same-turn ability #2 used while TITAN_PIPS is still in BIRTH: native UpdateActivatableMinionPips drops it.
        entity.Tags[(int)GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_2] = 1;
        actor.UpdateActivatableMinionPips(GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_2, 1);
        Check(actor.FsmEvents.Count == 0, "native BIRTH guard drops pip event while BIRTH is active");

        // Once BIRTH finishes and transitions to IDLE, NativeTitanPips replays spent ability #2 (and never 4790).
        pips.ChangeStateImpl(FixtureState.Idle);
        Check(actor.FsmEvents.SequenceEqual(new[] { "DeactivateCenterPip" }),
            "BIRTH->IDLE transition deactivates spent center pip without firing DeactivateFourthPip on 3-pip Titan");
    }

    private static void CopiedPartiallySpentTitanSyncsOnSpawnAndIgnoresFourthUnavailable()
    {
        // A copied Titan whose pip spell is already IDLE when UpdateAllComponents runs UpdateActivatableMinionPips(TAG_NOT_SET).
        var (actor, _, pips) = NewBoardPipFixture(SpellType.TITAN_PIPS,
            (GAME_TAG.TITAN, 1),
            (GAME_TAG.ACTIVATABLE_MINION, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_1, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_3, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_4, 1));

        pips.ChangeStateImpl(FixtureState.Idle);
        actor.UpdateActivatableMinionPips();
        Check(actor.FsmEvents.SequenceEqual(new[] { "DeactivateLeftPip", "DeactivateRightPip" }),
            "copied/resummoned Titan syncs already-spent left+right pips from TAG_NOT_SET refresh");
    }

    private static void OldGodFourthPipSyncsOnBirthToIdle()
    {
        var (actor, entity, pips) = NewBoardPipFixture(SpellType.OLD_GOD_PIPS,
            (GAME_TAG.OLD_GOD, 1),
            (GAME_TAG.ACTIVATABLE_MINION, 1));

        pips.ChangeStateImpl(FixtureState.Birth);
        actor.UpdateActivatableMinionPips();
        entity.Tags[(int)GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_4] = 1;
        actor.UpdateActivatableMinionPips(GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_4, 1);
        Check(actor.FsmEvents.Count == 0, "Old God pip dropped during BIRTH");

        pips.ChangeStateImpl(FixtureState.Idle);
        Check(actor.FsmEvents.SequenceEqual(new[] { "DeactivateFourthPip" }),
            "Old God 4th pip deactivates on BIRTH->IDLE");
    }

    private static void UldirRunesSyncOnBirthToIdle()
    {
        var (actor, entity, pips) = NewBoardPipFixture(SpellType.ULDIR_QUARANTINE_TRACKER,
            (GAME_TAG.ULDIR_QUARANTINE_TRACKER, 1));

        pips.ChangeStateImpl(FixtureState.Birth);
        actor.UpdateUldirQuarantinePips();
        entity.Tags[(int)GAME_TAG.ULDIR_QUARANTINE_PIP_BLOOD] = 1;
        entity.Tags[(int)GAME_TAG.ULDIR_QUARANTINE_PIP_UNHOLY] = 1;
        actor.UpdateUldirQuarantinePips(GAME_TAG.ULDIR_QUARANTINE_PIP_BLOOD, 1);
        actor.UpdateUldirQuarantinePips(GAME_TAG.ULDIR_QUARANTINE_PIP_UNHOLY, 1);
        Check(actor.FsmEvents.Count == 0, "Uldir rune events dropped during BIRTH");

        pips.ChangeStateImpl(FixtureState.Idle);
        Check(actor.FsmEvents.SequenceEqual(new[] { "ActivateBloodRune", "ActivateUnholyRune" }),
            "Uldir runes sync on BIRTH->IDLE");
    }

    // Pass 1 Finding #9: Client EXHAUSTED / UpdateAllComponents invokes UpdateActivatableMinionPips(TAG_NOT_SET) and
    // UpdateUldirQuarantinePips(TAG_NOT_SET) back-to-back. Each postfix and BIRTH->IDLE hook must replay only its own pip family.
    private static void ConsecutiveFamilyRefreshesNeverDuplicateFsmEvents()
    {
        var (actor, _, titanPips) = NewBoardPipFixture(SpellType.TITAN_PIPS,
            (GAME_TAG.TITAN, 1),
            (GAME_TAG.ACTIVATABLE_MINION, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_1, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_4, 1),
            (GAME_TAG.ULDIR_QUARANTINE_TRACKER, 1),
            (GAME_TAG.ULDIR_QUARANTINE_PIP_FROST, 1));
        var uldirPips = new Spell();
        actor.Spells[SpellType.ULDIR_QUARANTINE_TRACKER] = uldirPips;

        titanPips.ChangeStateImpl(FixtureState.Idle);
        uldirPips.ChangeStateImpl(FixtureState.Idle);

        actor.UpdateActivatableMinionPips();
        actor.UpdateUldirQuarantinePips();
        Check(actor.FsmEvents.SequenceEqual(new[] { "DeactivateLeftPip", "ActivateFrostRune" }),
            "consecutive TAG_NOT_SET refreshes emit each family's FSM event once with zero cross-family duplicates");

        // Also verify BIRTH->IDLE on one spell does not replay the other spell family.
        actor.FsmEvents.Clear();
        titanPips.ChangeStateImpl(FixtureState.Birth);
        uldirPips.ChangeStateImpl(FixtureState.Birth);
        actor.UpdateActivatableMinionPips();
        actor.UpdateUldirQuarantinePips();
        Check(actor.FsmEvents.Count == 0, "both families suppressed while in BIRTH");

        titanPips.ChangeStateImpl(FixtureState.Idle);
        Check(actor.FsmEvents.SequenceEqual(new[] { "DeactivateLeftPip" }),
            "TITAN_PIPS BIRTH->IDLE replays only activatable pips");
        uldirPips.ChangeStateImpl(FixtureState.Idle);
        Check(actor.FsmEvents.SequenceEqual(new[] { "DeactivateLeftPip", "ActivateFrostRune" }),
            "ULDIR_QUARANTINE_TRACKER BIRTH->IDLE replays only Uldir pips");
    }

    private static void OutsideLiveMatchDoesNotMutate()
    {
        ClientBridge.OwnsLiveMatch = false;
        var (actor, _, pips) = NewBoardPipFixture(SpellType.TITAN_PIPS,
            (GAME_TAG.TITAN, 1),
            (GAME_TAG.ACTIVATABLE_MINION_ABILITY_USED_1, 1));
        pips.ChangeStateImpl(FixtureState.Idle);
        actor.UpdateActivatableMinionPips();
        Check(actor.FsmEvents.Count == 0, "hook is inert when ClientBridge.OwnsLiveMatch is false");
        ClientBridge.OwnsLiveMatch = true;
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
