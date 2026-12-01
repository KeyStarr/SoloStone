using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SabberStoneCore.Model.Rewind
{
    /// <summary>
    /// Turn-start snapshot reset runtime for Monster Hunt's Temporal Loop (<c>GILA_900p</c>),
    /// and match-restart foundations for Rewind (<c>GILA_911</c>) and Alternate Timeline (<c>GILA_BOSS_48t</c>).
    /// </summary>
    internal static class TimeResetRules
    {
        private sealed class TurnStartState
        {
            internal int Turn;
            internal int ControllerId;
            internal byte[] Snapshot;
            internal Dictionary<int, List<string>> RunDeckAdditions;
        }

        private static readonly ConditionalWeakTable<Game, TurnStartState> TurnStarts =
            new ConditionalWeakTable<Game, TurnStartState>();

        internal static void CopyState(Game source, Game target)
        {
            if (source == null || target == null || target.RewindDisabled) return;
            if (!TurnStarts.TryGetValue(source, out TurnStartState state) || state.Snapshot == null) return;
            Dictionary<int, List<string>> additions = null;
            if (state.RunDeckAdditions != null)
            {
                additions = new Dictionary<int, List<string>>(state.RunDeckAdditions.Count);
                foreach (var pair in state.RunDeckAdditions)
                    additions[pair.Key] = new List<string>(pair.Value);
            }
            TurnStarts.Remove(target);
            TurnStarts.Add(target, new TurnStartState
            {
                Turn = state.Turn,
                ControllerId = state.ControllerId,
                Snapshot = (byte[])state.Snapshot.Clone(),
                RunDeckAdditions = additions
            });
        }

        internal static void MaybeCaptureTurnStart(Game game)
        {
            if (game == null || game.RewindDisabled || game.State != State.RUNNING || game.Step != Step.MAIN_ACTION
                || game.CurrentPlayer == null || game.Player1.Choice != null || game.Player2.Choice != null
                || !game.IsSnapshotBoundary)
                return;

            Controller current = game.CurrentPlayer;
            bool needsSnapshot = current.HeroPowers.Any(p => p.Card.Id == "GILA_900p")
                || current.HandZone.Any(c => c.Card.Id == "GILA_900h2");
            if (!needsSnapshot) return;

            if (TurnStarts.TryGetValue(game, out TurnStartState existing)
                && existing.Turn == game.Turn && existing.ControllerId == current.Id)
                return;

            byte[] snapshot = game.SaveSnapshot();
            var additions = Actions.RunDeckRules.SnapshotAdditions(game);
            TurnStarts.Remove(game);
            TurnStarts.Add(game, new TurnStartState
            {
                Turn = game.Turn,
                ControllerId = current.Id,
                Snapshot = snapshot,
                RunDeckAdditions = additions
            });
        }

        internal static bool TryExecuteTemporalLoop(Game game, PlayerTask task)
        {
            if (game == null || game.RewindDisabled || game.Rewind != null
                || game.State != State.RUNNING || game.Step != Step.MAIN_ACTION
                || game.Player1.Choice != null || game.Player2.Choice != null
                || game.Resolution.HasSuspendedEffect || game.SpellCompletion != null
                || !(task is HeroPowerTask hpTask) || hpTask.Controller?.Id != game.CurrentPlayer?.Id)
                return false;

            HeroPower power = hpTask.Source as HeroPower ?? game.CurrentPlayer.Hero?.HeroPower;
            if (power == null || power.Card.Id != "GILA_900p"
                || !game.CurrentPlayer.HeroPowers.Contains(power) || !power.IsPlayable)
                return false;

            if (!TurnStarts.TryGetValue(game, out TurnStartState state)
                || state.Turn != game.Turn || state.ControllerId != game.CurrentPlayer.Id || state.Snapshot == null)
                return false;

            Game baseline = Game.LoadRewindBaseline(state.Snapshot, game.OfflinePools, strictEvidence: false);
            int controllerId = game.CurrentPlayer.Id;
            int powerId = power.Id;
            int nextActivations = game.CurrentPlayer.HeroPowerActivationsThisTurn + 1;
            int nextGameUses = game.CurrentPlayer.NumTimesHeroPowerUsedThisGame + 1;

            if (!baseline.HistoryFacts.EvidenceValid)
                game.InvalidateHistoryEvidence(baseline.HistoryFacts.EvidenceFailure);
            game.BeginRewindAnswer();
            game.RestoreRewindBaseline(state.Snapshot, baseline);
            // Advance RNG so replayed turns re-roll random outcomes even if the rewound turn consumed no RNG.
            _ = game.Random.Next();
            Actions.RunDeckRules.RestoreAdditions(game, state.RunDeckAdditions);

            if (game.History)
            {
                game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.GAME_RESET, powerId, "", -1, 0));
                game.PowerHistory.Add(PowerHistoryBuilder.ResetGame(game));
                foreach (var entity in game.IdEntityDic.Select(p => p.Value).OrderBy(e => e.Id))
                    game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(entity, reset: true));
                game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            }

            Controller restoredController = game.ControllerById(controllerId);
            HeroPower restoredPower = game.IdEntityDic.TryGetValue(powerId, out IPlayable entityPower) && entityPower is HeroPower hp
                ? hp : restoredController.Hero?.HeroPower;
            if (restoredPower != null) restoredPower.IsExhausted = true;
            restoredController.HeroPowerActivationsThisTurn = nextActivations;
            restoredController.NumTimesHeroPowerUsedThisGame = Math.Max(restoredController.NumTimesHeroPowerUsedThisGame + 1, nextGameUses);

            game.AuraUpdate();
            game.RefreshHistoryDisplays();
            game.SettleTerminalState();
            return true;
        }
    }
}
