using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;

internal static class NativeTitanPips
{
    private const int ZoneTag = 49, PlayZone = 1;
    private const int TitanTag = 2772, ActivatableMinionTag = 4786, OldGodTag = 4754;
    private const int AbilityUsed1 = 3140, AbilityUsed2 = 3141, AbilityUsed3 = 3142, AbilityUsed4 = 4790;
    private const int UldirTrackerTag = 4947, UldirPipBlood = 4948, UldirPipFrost = 4949, UldirPipUnholy = 4950;

    private sealed class TrackedPipSpell
    {
        internal readonly WeakReference Actor;
        internal readonly bool IsUldir;

        internal TrackedPipSpell(Actor actor, bool isUldir)
        {
            Actor = new WeakReference(actor);
            IsUldir = isUldir;
        }
    }

    private static readonly ConditionalWeakTable<object, TrackedPipSpell> pipSpellActors = new ConditionalWeakTable<object, TrackedPipSpell>();
    private static MethodInfo updateActivatablePips, updateUldirPips, actorGetEntity, entityGetTag;
    private static Type gameTagType;
    private static int titanPipsSpellType, oldGodPipsSpellType, uldirTrackerSpellType;
    private static int idleSpellState;
    [ThreadStatic] private static bool syncing;
    private static ManualLogSource log;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            var getSpell = AccessTools.DeclaredMethod(typeof(Actor), "GetSpell");
            var updateActivatable = AccessTools.DeclaredMethod(typeof(Actor), "UpdateActivatableMinionPips");
            var updateUldir = AccessTools.DeclaredMethod(typeof(Actor), "UpdateUldirQuarantinePips");
            actorGetEntity = AccessTools.DeclaredMethod(typeof(Actor), "GetEntity", Type.EmptyTypes);
            entityGetTag = AccessTools.Method(typeof(Entity), "GetTag", new[] { typeof(int) });
            var changeStateImpl = AccessTools.DeclaredMethod(typeof(Spell), "ChangeStateImpl");
            updateActivatablePips = updateActivatable;
            updateUldirPips = updateUldir;

            if (getSpell == null || getSpell.GetParameters().Length != 1)
                throw new MissingMethodException(typeof(Actor).Name, "GetSpell");
            if (updateActivatable == null || updateActivatable.GetParameters().Length != 2)
                throw new MissingMethodException(typeof(Actor).Name, "UpdateActivatableMinionPips");
            if (updateUldir == null || updateUldir.GetParameters().Length != 2)
                throw new MissingMethodException(typeof(Actor).Name, "UpdateUldirQuarantinePips");
            if (actorGetEntity == null)
                throw new MissingMethodException(typeof(Actor).Name, "GetEntity");
            if (entityGetTag == null)
                throw new MissingMethodException(typeof(Entity).Name, "GetTag(int)");
            if (changeStateImpl == null || changeStateImpl.GetParameters().Length != 1)
                throw new MissingMethodException(typeof(Spell).Name, "ChangeStateImpl");

            var spellTypeEnum = getSpell.GetParameters()[0].ParameterType;
            gameTagType = updateActivatable.GetParameters()[0].ParameterType;
            var spellStateEnum = changeStateImpl.GetParameters()[0].ParameterType;
            if (!spellTypeEnum.IsEnum || Enum.GetUnderlyingType(spellTypeEnum) != typeof(int))
                throw new InvalidOperationException("Actor.GetSpell parameter is not an int-backed enum.");
            if (!gameTagType.IsEnum || Enum.GetUnderlyingType(gameTagType) != typeof(int))
                throw new InvalidOperationException("Actor.UpdateActivatableMinionPips tag parameter is not an int-backed enum.");
            if (!spellStateEnum.IsEnum || Enum.GetUnderlyingType(spellStateEnum) != typeof(int))
                throw new InvalidOperationException("Spell.ChangeStateImpl parameter is not an int-backed enum.");

            titanPipsSpellType = Convert.ToInt32(Enum.Parse(spellTypeEnum, "TITAN_PIPS", ignoreCase: true), CultureInfo.InvariantCulture);
            oldGodPipsSpellType = Convert.ToInt32(Enum.Parse(spellTypeEnum, "OLD_GOD_PIPS", ignoreCase: true), CultureInfo.InvariantCulture);
            uldirTrackerSpellType = Convert.ToInt32(Enum.Parse(spellTypeEnum, "ULDIR_QUARANTINE_TRACKER", ignoreCase: true), CultureInfo.InvariantCulture);
            idleSpellState = Convert.ToInt32(Enum.Parse(spellStateEnum, "IDLE", ignoreCase: true), CultureInfo.InvariantCulture);

            harmony.Patch(getSpell, postfix: new HarmonyMethod(typeof(NativeTitanPips), nameof(AfterActorGetSpell)));
            harmony.Patch(updateActivatable, postfix: new HarmonyMethod(typeof(NativeTitanPips), nameof(AfterUpdateActivatablePips)));
            harmony.Patch(updateUldir, postfix: new HarmonyMethod(typeof(NativeTitanPips), nameof(AfterUpdateUldirPips)));
            harmony.Patch(changeStateImpl, postfix: new HarmonyMethod(typeof(NativeTitanPips), nameof(AfterSpellChangeStateImpl)));
        }
        catch (Exception error)
        {
            log?.LogWarning("TITAN_PIPS_SYNC_INSTALL_FAILED " + error);
        }
    }

    private static bool IsTrackedPipSpellType(int spellType) =>
        spellType == titanPipsSpellType || spellType == oldGodPipsSpellType || spellType == uldirTrackerSpellType;

    private static void AfterActorGetSpell(Actor __instance, int __0, object __result)
    {
        if (!ClientBridge.OwnsLiveMatch || __instance == null || __result == null || __result.Equals(null)) return;
        if (!IsTrackedPipSpellType(__0)) return;
        pipSpellActors.Remove(__result);
        pipSpellActors.Add(__result, new TrackedPipSpell(__instance, __0 == uldirTrackerSpellType));
    }

    // Actor.UpdateAllComponents (and client EXHAUSTED refresh) calls UpdateActivatableMinionPips(TAG_NOT_SET, 1) and
    // UpdateUldirQuarantinePips(TAG_NOT_SET, 1), which load the pip spell via GetSpell(...) but switch on TAG_NOT_SET (0)
    // and never replay already-spent pip tags on copied, resummoned, or reconnected actors. Each postfix replays only its
    // own pip family so consecutive refreshes never emit duplicate FSM events.
    private static void AfterUpdateActivatablePips(Actor __instance, int __0)
    {
        if (!ClientBridge.OwnsLiveMatch || syncing || __0 != 0 || __instance == null) return;
        SyncActivatablePips(__instance);
    }

    private static void AfterUpdateUldirPips(Actor __instance, int __0)
    {
        if (!ClientBridge.OwnsLiveMatch || syncing || __0 != 0 || __instance == null) return;
        SyncUldirPips(__instance);
    }

    // Client bug (#986): UpdateActivatableMinionPips and UpdateUldirQuarantinePips return early while the pip spell is in
    // BIRTH and never re-sync spent pips once BIRTH transitions to IDLE.
    private static void AfterSpellChangeStateImpl(object __instance, int __0)
    {
        if (!ClientBridge.OwnsLiveMatch || syncing || __0 != idleSpellState || __instance == null) return;
        if (!pipSpellActors.TryGetValue(__instance, out var tracked) || tracked == null) return;
        var actor = tracked.Actor?.Target as Actor;
        if (actor == null || actor.Equals(null)) return;
        if (tracked.IsUldir) SyncUldirPips(actor);
        else SyncActivatablePips(actor);
    }

    private static int GetTag(object entity, int tag) =>
        (int)entityGetTag.Invoke(entity, new object[] { tag });

    private static void SyncActivatablePips(Actor actor)
    {
        object entity = actorGetEntity.Invoke(actor, null);
        if (entity == null || GetTag(entity, ZoneTag) != PlayZone) return;

        syncing = true;
        try
        {
            bool isOldGod = GetTag(entity, OldGodTag) != 0;
            bool isActivatable = isOldGod || GetTag(entity, TitanTag) != 0 || GetTag(entity, ActivatableMinionTag) != 0;
            if (!isActivatable) return;
            if (GetTag(entity, AbilityUsed1) != 0) InvokeUpdate(updateActivatablePips, actor, AbilityUsed1);
            if (GetTag(entity, AbilityUsed2) != 0) InvokeUpdate(updateActivatablePips, actor, AbilityUsed2);
            if (GetTag(entity, AbilityUsed3) != 0) InvokeUpdate(updateActivatablePips, actor, AbilityUsed3);
            // 3-ability Titans set 4790=1 (FourthUnavailable) at creation; only 4-pip Old Gods deactivate a fourth pip.
            if (isOldGod && GetTag(entity, AbilityUsed4) != 0) InvokeUpdate(updateActivatablePips, actor, AbilityUsed4);
        }
        finally
        {
            syncing = false;
        }
    }

    private static void SyncUldirPips(Actor actor)
    {
        object entity = actorGetEntity.Invoke(actor, null);
        if (entity == null || GetTag(entity, ZoneTag) != PlayZone || GetTag(entity, UldirTrackerTag) == 0) return;

        syncing = true;
        try
        {
            if (GetTag(entity, UldirPipBlood) != 0) InvokeUpdate(updateUldirPips, actor, UldirPipBlood);
            if (GetTag(entity, UldirPipFrost) != 0) InvokeUpdate(updateUldirPips, actor, UldirPipFrost);
            if (GetTag(entity, UldirPipUnholy) != 0) InvokeUpdate(updateUldirPips, actor, UldirPipUnholy);
        }
        finally
        {
            syncing = false;
        }
    }

    private static void InvokeUpdate(MethodInfo method, Actor actor, int tag) =>
        method.Invoke(actor, new[] { Enum.ToObject(gameTagType, tag), (object)1 });
}
