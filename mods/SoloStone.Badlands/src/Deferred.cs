using System;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.Badlands
{
    /// <summary>
    /// Start-of-turn Discover with a real player choice. The engine's DecisionSpellTask resolves its choice automatically
    /// (randomly) whenever it does not run as a spell body, and turn-start triggers are not spell bodies: Purified Dragon Nest
    /// picked for the player. The trigger now only marks the Nest; after the draw (Game.MainStart) and after each answered
    /// choice, a marked Nest's recipe is started with ResolutionScheduler.RunEffect, the engine's suspending path (the same one
    /// battlecry/spell Discover uses), so the human gets the Discover screen and the AI answers through its normal choice path.
    /// </summary>
    internal static class Deferred
    {
        internal const string NestRecipe = "badlands/WW_824t";
        private static readonly MethodInfo RunEffect = typeof(Game).Assembly.GetType("SabberStoneCore.Model.Events.ResolutionScheduler", true)
            .GetMethod("RunEffect", Expansion.Any);
        private static readonly PropertyInfo Suspended = typeof(Game).Assembly.GetType("SabberStoneCore.Model.Events.ResolutionScheduler", true)
            .GetProperty("HasSuspendedEffect", Expansion.Any);

        internal static void Mark(IPlayable nest)
        {
            nest[Tags.Prepared] = nest.Game.Turn + 1;
            Diag.Log("Purified Dragon Nest #" + nest.Id + " start-of-turn Discover queued (P" + nest.Controller.PlayerId + ", turn " + nest.Game.Turn + ")");
        }

        internal static bool RunPending(Game game)
        {
            if (game == null || game.State != State.RUNNING || game.Player1.Choice != null || game.Player2.Choice != null) return false;
            var resolution = game.Resolution;
            if ((bool)Suspended.GetValue(resolution, null)) return false;
            var c = game.CurrentPlayer;
            var nest = c.BoardZone.FirstOrDefault(m => m.Card.Id == "WW_824t" && m[Tags.Prepared] == game.Turn + 1);
            if (nest == null) return false;
            nest[Tags.Prepared] = 0;
            if (c.HandZone.IsFull) { Diag.Log("Purified Dragon Nest #" + nest.Id + ": hand full, Discover skipped"); return true; }
            Diag.Log("Purified Dragon Nest #" + nest.Id + ": Discover opened for " + (c == game.Player1 ? "player 1 (human in a native match)" : "player 2 (AI in a native match)"));
            RunEffect.Invoke(resolution, new object[] { game, NestRecipe, c, nest, null, new SabberStoneCore.Model.TaskStack() });
            return true;
        }
    }
}
