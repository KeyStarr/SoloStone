using System;
using HarmonyLib;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// Small client fixes Duels depends on, each behind a config switch.
    ///
    /// Demon Hunter: the base DH hero card HERO_10 carries gameplay event 10000316 (the 2020 Demon Hunter launch event),
    /// unlike every other base hero (event 203 or none). Offline that event is never active, so
    /// GameUtils.IsCardGameplayEventActive("HERO_10") is false and the client treats Demon Hunter decks as an upcoming
    /// class ("Not Yet Available", DeckTrayDeckListContent.OnDeckBoxVisualRelease / DeckPickerTrayDisplay.BlockOnInvalidDeckHero).
    /// Only that one card id is answered as active; event timing for everything else is unchanged.
    ///
    /// Mulligan tutorial: MulliganManager.DealStartingCards plays the Innkeeper line "Throw back expensive cards…"
    /// (VO_INNKEEPER_MULLIGAN_13) whenever Options.GetBool(HAS_SEEN_MULLIGAN) is false, then sets the option — but
    /// SoloStone's own Options.GetBoolImpl prefix answers the onboarding flags with "!CasualPlayMode", so every Casual
    /// launch (the slot Duels matches run on) reads "never seen" again and the guide repeats every match. This fix answers
    /// HAS_SEEN_MULLIGAN = true ONLY while a Duels match is starting or running. Mulligan itself is untouched; other modes
    /// and other tutorials keep SoloStone's behaviour.
    /// </summary>
    internal static class ClientFixes
    {
        private static DuelsPlugin plugin;
        private static bool loggedMulligan;
        internal static int MulliganGuideSuppressed;

        internal static void Install(DuelsPlugin owner, Harmony harmony)
        {
            plugin = owner;
            harmony.Patch(DuelsPlugin.Method(typeof(GameUtils), "IsCardGameplayEventActive", typeof(string)),
                postfix: DuelsPlugin.Patch(typeof(ClientFixes), "DemonHunterAvailable"));
            // Same method SoloStone hooks (GetBool(option, default) and GetBool(option) both read through it); Priority.Last
            // so this answer is final after SoloStone's prefix, whichever order the plugins load in.
            var mulligan = DuelsPlugin.Patch(typeof(ClientFixes), "DuelsMulliganSeen");
            mulligan.priority = Priority.Last;
            harmony.Patch(DuelsPlugin.Method(typeof(Options), "GetBoolImpl", typeof(Option), typeof(bool).MakeByRefType()), postfix: mulligan);
        }

        private static void DemonHunterAvailable(string __0, ref bool __result)
        {
            if (__result || __0 != "HERO_10" || plugin == null || !plugin.FixDemonHunter.Value) return;
            __result = true;
        }

        internal static bool DuelsMatchActive
        {
            get { return plugin != null && plugin.Match != null && plugin.Match.MatchStartingOrActive; }
        }

        private static void DuelsMulliganSeen(Option __0, ref bool __1, ref bool __result)
        {
            if (__0 != Option.HAS_SEEN_MULLIGAN || plugin == null || !plugin.FixMulliganTutorial.Value || !DuelsMatchActive) return;
            __1 = true;
            __result = true;
            MulliganGuideSuppressed++;
            if (!loggedMulligan) { loggedMulligan = true; DuelsPlugin.Log("mulligan tutorial suppressed for the Duels match (HAS_SEEN_MULLIGAN answered true; Duels only)"); }
        }
    }
}
