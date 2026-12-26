using System;
using System.Collections.Generic;
using HarmonyLib;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    /// <summary>
    /// 0.14: "You can't be Overloaded." (Instructor Fireheart's Stormcatcher) and a scoped "this cast does not Overload".
    ///
    /// How the engine Overloads (SabberStoneCore): a played or cast card with Overload goes through Generic.OverloadBlock,
    /// which adds its amount to the controller's OVERLOAD_OWED (Controller.OverloadOwed) and OVERLOAD_THIS_GAME and fires the
    /// Overload trigger; a few scripts add to OverloadOwed directly (Winged Aberration). At the start of that player's next
    /// turn Game.MainRessources moves OVERLOAD_OWED into OVERLOAD_LOCKED (Controller.OverloadLocked), which RemainingMana
    /// subtracts. Both properties end in their own setter, so this class prefixes exactly those two setters:
    ///  - OverloadOwed may not INCREASE while the controller's current Hero Power prevents Overload (or a suppressed cast
    ///    runs); lowering it (Lava Shock, Stormbinder) is untouched;
    ///  - OverloadLocked may not become positive while the current Hero Power prevents Overload.
    /// The card keeps its Overload keyword and OverloadBlock still runs, so OVERLOAD_THIS_GAME and every "after you play a card
    /// with Overload / whenever you Overload" trigger still happen (only the mana lock is prevented).
    ///
    /// Lifecycle = the shared passive Hero Power rule (DuelsPassivePowers): the check is "is this power the controller's
    /// current Hero Power", read at each change, so it stops at once when the power is replaced, works again when switched
    /// back, can never apply twice, and holds for AI search clones (they copy the hero and its power).
    /// </summary>
    public static class DuelsOverload
    {
        /// <summary>Hero Power card ids that prevent their owner's Overload (filled by the content).</summary>
        public static readonly HashSet<string> PreventingPowers = new HashSet<string>(StringComparer.Ordinal);
        public static int Prevented;
        public static string InstallError;
        private static bool installed;
        [ThreadStatic] private static int suppress;

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var owed = AccessTools.PropertySetter(typeof(Controller), "OverloadOwed");
                var locked = AccessTools.PropertySetter(typeof(Controller), "OverloadLocked");
                if (owed == null || locked == null) throw new MissingMethodException("Controller.OverloadOwed/OverloadLocked setter");
                harmony.Patch(owed, prefix: new HarmonyMethod(typeof(DuelsOverload), "BeforeOwed"));
                harmony.Patch(locked, prefix: new HarmonyMethod(typeof(DuelsOverload), "BeforeLocked"));
                installed = true;
                return true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; return false; }
        }

        public static bool Installed { get { return installed; } }

        /// <summary>True while this controller's current Hero Power is one that prevents Overload.</summary>
        public static bool Prevents(Controller c)
        {
            try
            {
                var power = c == null || c.Hero == null ? null : c.Hero.HeroPower;
                return power != null && PreventingPowers.Contains(power.Card.Id);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Overload gained between SuppressBegin and SuppressEnd is not owed (scoped, nestable, per thread).</summary>
        public static void SuppressBegin() { suppress++; }
        public static void SuppressEnd() { if (suppress > 0) suppress--; }

        private static void BeforeOwed(Controller __instance, ref int value)
        {
            try
            {
                if (__instance == null) return;
                int current = __instance.OverloadOwed;
                if (value > current && (suppress > 0 || Prevents(__instance))) { value = current; Prevented++; }
            }
            catch (Exception) { }
        }

        private static void BeforeLocked(Controller __instance, ref int value)
        {
            try
            {
                if (__instance != null && value > 0 && Prevents(__instance)) { value = 0; Prevented++; }
            }
            catch (Exception) { }
        }
    }
}
