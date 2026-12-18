using System;
using System.Collections.Generic;
using HarmonyLib;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// 0.25: Rewind cards (Across the Timeways) in Duels matches.
    ///
    /// ROOT CAUSE (found by the 0.25 headless AI tournament). Starting a Rewind, RewindRules.TryBegin stores a snapshot of the
    /// game (Game.SaveSnapshot). A snapshot may only contain callbacks that belong to card definitions (the engine's
    /// ContinuationRegistry). Several Duels Passive Treasures build their auras or triggers when the match starts
    /// (FinalTreasures2.AuraPassive: Dragon Affinity, Sticky Fingers, All Together Now, Endurance Training, Emerald Goggles,
    /// Meek Mastery ...; Passive triggers without a player enchantment), so their callbacks are not in any definition. In such
    /// a match, playing a Rewind card (Portal Vanguard, Stadium Announcer, Shadows of Yesterday, Blessing of the Bronze ...)
    /// threw NotSupportedException "Unsupported snapshot continuation" out of Game.Process - for the AI and for the player.
    ///
    /// GUARD. In Duels games only, that exception from TryBegin is turned into "no Rewind this time": TryBegin returns false
    /// before any transaction is stored (the snapshot is taken inside the transaction's initializer, so game.Rewind is still
    /// unset), and the card resolves normally without its Rewind offer. Other games are untouched. Each case is logged once
    /// per source card. Documented approximation: in such a match those cards cannot be rewound.
    /// </summary>
    public static class DuelsRewindGuard
    {
        public static string InstallError;
        public static bool Installed;
        public static int Skipped;
        /// <summary>Parameter count of the patched TryBegin overload (3 on SoloStone 0.3.0+).</summary>
        public static int Target;
        public static Action<string> Log;
        private static readonly HashSet<string> logged = new HashSet<string>(StringComparer.Ordinal);

        public static bool Install(Harmony harmony)
        {
            try
            {
                var type = AccessTools.TypeByName("SabberStoneCore.Model.Rewind.RewindRules") ?? typeof(Game).Assembly.GetType("SabberStoneCore.Model.Rewind.RewindRules", true);
                // SoloStone 0.3.0: Game.Process calls the internal TryBegin(Game, PlayerTask, out bool settled); the public
                // two-argument TryBegin is only a wrapper around it. Patch the overload the engine really calls.
                var tryBegin = AccessTools.Method(type, "TryBegin", new[] { typeof(Game), typeof(PlayerTask), typeof(bool).MakeByRefType() })
                    ?? AccessTools.Method(type, "TryBegin", new[] { typeof(Game), typeof(PlayerTask) });
                if (tryBegin == null) throw new MissingMethodException("RewindRules.TryBegin(Game, PlayerTask[, out bool])");
                Target = tryBegin.GetParameters().Length;
                harmony.Patch(tryBegin, finalizer: new HarmonyMethod(typeof(DuelsRewindGuard), "AfterTryBegin"));
                Installed = true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; }
            return Installed;
        }

        private static Exception AfterTryBegin(Exception __exception, Game game, PlayerTask task, ref bool __result)
        {
            if (__exception == null) return null;
            var e = __exception.GetBaseException();
            // 0.30: any snapshot refusal (continuation, state type, task recipe); Duels closures no longer reach here (DuelsSnapshotContinuations)
            if (!(e is NotSupportedException) || !(e.Message.StartsWith("Unsupported snapshot", StringComparison.Ordinal) || e.Message.StartsWith("Unregistered snapshot", StringComparison.Ordinal))
                || game == null || !DuelsTemporary.IsDuels(game) || game.Rewind != null) return __exception;
            __result = false;
            Skipped++;
            string card = task == null || task.Source == null ? (task is HeroPowerTask ? "hero power" : "?") : task.Source.Card.Id;
            if (logged.Add(card) && Log != null)
                try { Log("Rewind of " + card + " skipped in this Duels match (a treasure's effect cannot be snapshotted: " + e.Message + "); the card resolves without Rewind"); } catch (Exception) { }
            return null;
        }
    }
}
