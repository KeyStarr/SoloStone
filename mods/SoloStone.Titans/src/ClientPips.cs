using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SoloStone.Titans
{
    /// <summary>
    /// The three lights under a Titan (client prefab TTNFX_Titan_Pips). A spent ability sends "DeactivateXPip", which plays a timed
    /// animation; the client drops that event while the effect is still in its BIRTH state, and any "Idle" or "Birth" event inside
    /// the animation skips the step that turns the glow off. The light then stayed lit for a spent ability (V-07-TR-0N Prime,
    /// Sargeras). The effect's own "Birth" event reads the real ACTIVATABLE_MINION_ABILITY_USED tags, so once the animation has had
    /// its time this sends it again: the lights always end up as the tags say.
    /// </summary>
    internal static class ClientPips
    {
        private const int FirstUsed = 3140, LastUsed = 3142;
        private const int TitanPips = 242;
        private const int None = 0, Birth = 1, Idle = 2;
        private const float SettleSeconds = 2.2f;

        private static MonoBehaviour host;
        private static ManualLogSource log;
        private static MethodInfo getSpell, getEntity, getTag, getState, sendEvent;
        private static System.Type machineType;
        private static readonly HashSet<int> waiting = new HashSet<int>();

        internal static bool Install(Harmony harmony, MonoBehaviour owner, ManualLogSource logger)
        {
            host = owner;
            log = logger;
            var actor = AccessTools.TypeByName("Actor");
            var entity = AccessTools.TypeByName("EntityBase");
            var tag = AccessTools.TypeByName("GAME_TAG");
            machineType = AccessTools.TypeByName("PlayMakerFSM");
            var spellType = AccessTools.TypeByName("SpellType") ?? AccessTools.TypeByName("Blizzard.T5.Game.Spells.SpellType");
            if (actor == null || entity == null || tag == null || machineType == null || spellType == null) return false;
            var update = AccessTools.Method(actor, "UpdateActivatableMinionPips", new[] { tag, typeof(int) });
            getSpell = AccessTools.Method(actor, "GetSpellIfLoaded", new[] { spellType }) ?? AccessTools.Method(actor, "GetSpell", new[] { spellType });
            getEntity = AccessTools.Method(actor, "GetEntity", System.Type.EmptyTypes);
            getTag = AccessTools.Method(entity, "GetTag", new[] { tag });
            sendEvent = AccessTools.Method(machineType, "SendEvent", new[] { typeof(string) });
            if (update == null || getSpell == null || getEntity == null || getTag == null || sendEvent == null) return false;
            getState = AccessTools.Method(getSpell.ReturnType, "GetActiveState");
            if (getState == null) return false;
            harmony.Patch(update, postfix: new HarmonyMethod(typeof(ClientPips), "AfterUpdate"));
            return true;
        }

        private static void AfterUpdate(object __instance, object __0, int __1)
        {
            try
            {
                int tag = Convert.ToInt32(__0);
                var actor = __instance as Component;
                if (__1 == 0 || tag < FirstUsed || tag > LastUsed || actor == null || host == null) return;
                int id = actor.GetInstanceID();
                if (!waiting.Add(id)) return;
                host.StartCoroutine(Settle(actor, id));
            }
            catch (Exception error) { if (log != null) log.LogWarning("Titan lights: " + error.GetBaseException().Message); }
        }

        private static IEnumerator Settle(Component actor, int id)
        {
            yield return new WaitForSeconds(SettleSeconds);
            // A few retries: the effect can still be in BIRTH when the Titan was used the moment it landed.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (actor == null) break;
                bool done;
                try { done = Sync(actor); }
                catch (Exception error)
                {
                    if (log != null) log.LogWarning("Titan lights: " + error.GetBaseException().Message);
                    break;
                }
                if (done) break;
                yield return new WaitForSeconds(0.5f);
            }
            waiting.Remove(id);
        }

        private static bool Sync(Component actor)
        {
            var spell = getSpell.Invoke(actor, new[] { Enum.ToObject(getSpell.GetParameters()[0].ParameterType, TitanPips) }) as Component;
            var entity = getEntity.Invoke(actor, null);
            if (spell == null || entity == null) return true;
            int state = Convert.ToInt32(getState.Invoke(spell, null));
            if (state == Birth) return false;
            // NONE after the last ability means the lights already broke apart.
            if (state == None || state != Idle && Used(entity) == 3) return true;
            var machine = spell.GetComponent(machineType);
            if (machine != null) sendEvent.Invoke(machine, new object[] { "Birth" });
            return true;
        }

        private static int Used(object entity)
        {
            int count = 0;
            var tagType = getTag.GetParameters()[0].ParameterType;
            for (int tag = FirstUsed; tag <= LastUsed; tag++)
                if (Convert.ToInt32(getTag.Invoke(entity, new[] { Enum.ToObject(tagType, tag) })) != 0) count++;
            return count;
        }
    }
}
