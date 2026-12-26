using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace SoloStoneMods.Duels.Engine.Ai
{
    /// <summary>
    /// 0.33: SoloStone's AI view of a player copies Controller.RemainingMana, which the engine lets fall below zero when a player
    /// owes more Overload than it has Mana Crystals (Disguised Detective played on the opponent's side: "Overload that player for
    /// (2)" early in the game). DeckPlanEvaluator.PublicIncomingDamage sizes an array by that number and the pilot died with
    /// IndexOutOfRange on every decision of the turn (the two old failures "Disguised minion" and "Violet Hold Master Key" of the
    /// Duels suite). A player cannot spend less than zero mana: the AI's view of it is 0. The game itself is not changed.
    /// </summary>
    public static class AiManaGuard
    {
        private static FieldInfo mana;
        public static string Error;
        public static int Corrected;

        public static bool Install(Harmony harmony)
        {
            try
            {
                var type = typeof(FairPlayer);
                mana = type.GetField("Mana");
                var ctor = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
                if (mana == null) throw new MissingFieldException("FairPlayer.Mana");
                harmony.Patch(ctor, postfix: new HarmonyMethod(typeof(AiManaGuard), "AfterCreate"));
                return true;
            }
            catch (Exception e) { Error = e.GetBaseException().Message; return false; }
        }

        private static void AfterCreate(FairPlayer __instance)
        {
            if (__instance.Mana >= 0) return;
            mana.SetValue(__instance, 0);
            Corrected++;
        }
    }
}
