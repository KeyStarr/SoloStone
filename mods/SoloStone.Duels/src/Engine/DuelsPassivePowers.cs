using System;
using System.Collections.Generic;
using HarmonyLib;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    /// <summary>
    /// 0.12: lifecycle of the Duels passive Hero Powers (Connections, Mind Tether, Savage Instincts and any later one).
    ///
    /// Cause of the bug (user session 2026-11-14): a passive power's Trigger is switched on on the power entity
    /// (ContentRegistry.ActivatePassiveHeroPowers at the start of the match). Every engine path that replaces a Hero Power
    /// (ReplaceHeroPower, a played hero card, Choose One swaps, the DebugToolkit) moves the old power to SETASIDE and only
    /// detaches the engine's own two passive powers (BasicHeroPowerRules.DetachPassive), so Connections kept handing out a
    /// minion every turn from set-aside.
    ///
    /// Fix, in one place for every passive power: all those paths end in the engine's Hero.HeroPower setter. A postfix
    /// there removes the trigger of the power that was replaced and switches on the trigger of the power that was put in
    /// (so switching back works, with exactly one trigger). As a second line, every passive trigger first asks IsLive: a
    /// power that is no longer its hero's current power (e.g. the hero itself was replaced) does nothing and removes its
    /// own trigger. Triggers are per game, so nothing can leak into the next match.
    /// </summary>
    public static class DuelsPassivePowers
    {
        /// <summary>Card ids of the Duels passive Hero Powers (filled by ContentRegistry).</summary>
        public static readonly HashSet<string> Ids = new HashSet<string>(StringComparer.Ordinal);
        public static int Removed, Activated, StaleSkipped;
        public static string InstallError;
        private static bool installed;

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var setter = AccessTools.PropertySetter(typeof(Hero), "HeroPower");
                if (setter == null) throw new MissingMethodException("Hero.HeroPower setter");
                harmony.Patch(setter, prefix: new HarmonyMethod(typeof(DuelsPassivePowers), "BeforeSet"), postfix: new HarmonyMethod(typeof(DuelsPassivePowers), "AfterSet"));
                installed = true;
                // 0.14: "You can't be Overloaded" passives (Stormcatcher) share this lifecycle: current Hero Power only.
                if (!DuelsOverload.Install(harmony)) InstallError = "Overload prevention: " + DuelsOverload.InstallError;
                return true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; return false; }
        }

        private static void BeforeSet(Hero __instance, out HeroPower __state)
        {
            __state = null;
            try { __state = __instance == null ? null : __instance.HeroPower; } catch (Exception) { }
        }

        private static void AfterSet(Hero __instance, HeroPower __state)
        {
            try
            {
                var now = __instance == null ? null : __instance.HeroPower;
                if (__state != null && __state != now && Ids.Contains(__state.Card.Id)) Deactivate(__state);
                // Only during a running game: at match setup the start-of-match activation does it (MainBegin), and search
                // clones copy their triggers themselves.
                if (now != null && Ids.Contains(now.Card.Id) && now.Game != null && now.Game.State == State.RUNNING) Activate(now);
            }
            catch (Exception) { }
        }

        /// <summary>Switches on a passive power's trigger once (no duplicate).</summary>
        public static bool Activate(HeroPower power)
        {
            if (power == null || power.ActivatedTrigger != null || power.Power == null || power.Power.Trigger == null) return false;
            power.Power.Trigger.Activate(power);
            Activated++;
            return true;
        }

        public static void Deactivate(HeroPower power)
        {
            if (power == null || power.ActivatedTrigger == null) return;
            power.ActivatedTrigger.Remove();
            Removed++;
        }

        /// <summary>True while 'source' is the current Hero Power of its controller's current hero. A stale one removes its
        /// own trigger (every passive trigger script calls this first).</summary>
        public static bool IsLive(IEntity source)
        {
            var power = source as HeroPower;
            if (power == null) return false;
            var c = power.Controller;
            bool live = c != null && c.Hero != null && c.Hero.HeroPower == power;
            if (!live) { StaleSkipped++; try { Deactivate(power); } catch (Exception) { } }
            return live;
        }
    }
}
