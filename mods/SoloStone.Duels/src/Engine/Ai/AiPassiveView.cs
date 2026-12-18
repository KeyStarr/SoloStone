using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine.Ai
{
    /// <summary>
    /// 0.33: SoloStone's AI sees the match through FairBotState, which masks every set-aside card that was never shown. The source of a
    /// Duels Passive Treasure is such a card (it is created set aside and revealed by the Start of Game block), so the AI's view lost it
    /// while its aura stayed: every later copy of that view failed (Game copy: "The given key was not present in the dictionary",
    /// Dragon Affinity) or disagreed with the real options ("Sequence contains no matching element"), and the pilot fell back to the
    /// simple bot for the turn. A passive is public to both players and can never be unknown, so it is not masked. Nothing hidden (hand,
    /// deck, Secrets) becomes visible, and the game itself is not changed.
    /// </summary>
    public static class AiPassiveView
    {
        /// <summary>Passive Treasure card ids (filled when their sources are created).</summary>
        public static readonly HashSet<string> Passives = new HashSet<string>(StringComparer.Ordinal);
        public static string Error;
        public static int Kept;

        public static bool Install(Harmony harmony)
        {
            try
            {
                var mask = typeof(FairBotState).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Single(m => m.Name == "Mask" && m.GetParameters().Length == 3);
                harmony.Patch(mask, prefix: new HarmonyMethod(typeof(AiPassiveView), "BeforeMask"));
                var play = AccessTools.Method(typeof(SabberStoneCore.Actions.AutoPlayRules), "Play");
                if (play == null) throw new MissingMethodException("AutoPlayRules.Play");
                harmony.Patch(play, prefix: new HarmonyMethod(typeof(AiPassiveView), "BeforeAutoPlay"));
                return true;
            }
            catch (Exception e) { Error = e.GetBaseException().Message; return false; }
        }

        /// <summary>"Play the top cards of your deck" (Ohnahra): in the AI's view these cards are unknown and the engine refuses to play
        /// them, which ended the whole search. Unknown cards exist only in that view; there they simply stay where they are.</summary>
        private static bool BeforeAutoPlay(IPlayable __0, ref bool __result)
        {
            if (!(__0 is Unknown)) return true;
            __result = false;
            return false;
        }

        private static bool BeforeMask(IPlayable __2)
        {
            if (__2 == null || __2.Card == null || Passives.Count == 0 || !Passives.Contains(__2.Card.Id)) return true;
            if (__2.Zone == null || __2.Zone.Type != SabberStoneCore.Enums.Zone.SETASIDE) return true;
            Kept++;
            return false;
        }
    }
}
