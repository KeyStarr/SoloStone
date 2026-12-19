using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// Plays the player's seat of a Duels match through the CLIENT, the way a person does (auto-test only): confirms the
    /// mulligan, answers single-pick choices, submits options (play, attack, hero power) and presses End Turn. The calls
    /// are the ones SoloStone's own test control uses (NativeTestControl: OnMulliganButtonReleased, DoNetworkResponse,
    /// SetSelectedOption…SendOption, DoEndTurnButton). The NPC seat is SoloStone's real AI, untouched.
    /// Policy: simple and legal (random valid option, attacks prefer the enemy hero), paced so animations settle.
    /// </summary>
    internal sealed class ClientAutopilot
    {
        private static readonly MethodInfo MulliganRelease = AccessTools.Method(typeof(MulliganManager), "OnMulliganButtonReleased", new[] { typeof(UIEvent) });
        private static readonly FieldInfo MulliganWaiting = AccessTools.Field(typeof(MulliganManager), "m_waitingForUserInput");
        private readonly System.Random rng = new System.Random(20261112);
        private float nextAt;
        private int lastOptionsId = -1, actionsThisTurn, lastTurn = -1;
        internal int Mulligans, Choices, Actions, EndTurns, Errors;
        internal string LastError = "";

        internal void Reset() { nextAt = 0; lastOptionsId = -1; actionsThisTurn = 0; lastTurn = -1; }

        internal void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextAt) return;
            nextAt = now + 0.7f;
            var front = GameState.Get();
            if (front == null || front.IsGameOverNowOrPending()) return;
            try
            {
                if (TryMulligan(front)) { nextAt = now + 3f; return; }
                if (TryChoice(front)) { nextAt = now + 2f; return; }
                TryOption(front, now);
            }
            catch (Exception error)
            {
                Errors++;
                LastError = error.GetBaseException().Message;
                DuelsPlugin.Warn("autopilot: " + error.GetBaseException().GetType().Name + ": " + LastError);
                nextAt = now + 2f;
            }
        }

        private bool TryMulligan(GameState front)
        {
            var manager = MulliganManager.Get();
            var input = InputManager.Get();
            if (manager == null || input == null || MulliganRelease == null) return false;
            var choices = front.GetFriendlyEntityChoices();
            if (!front.IsInChoiceMode() || choices == null || choices.ChoiceType != CHOICE_TYPE.MULLIGAN) return false;
            if (!manager.IsMulliganActive() || manager.IsMulliganIntroActive() || manager.IsMulliganIntroRunning()) return false;
            if (MulliganWaiting == null || !(bool)MulliganWaiting.GetValue(manager) || front.IsMulliganBusy() || front.IsBusy()) return false;
            var button = manager.GetMulliganButton();
            if (button == null || !button.activeInHierarchy || !input.IsInputEnabled()) return false;
            MulliganRelease.Invoke(manager, new object[] { null });   // keep the starting hand
            Mulligans++;
            DuelsPlugin.Log("autopilot: mulligan confirmed (kept hand)");
            return true;
        }

        private bool TryChoice(GameState front)
        {
            var choices = front.GetFriendlyEntityChoices();
            var input = InputManager.Get();
            if (choices == null || input == null) return false;
            if (choices.ChoiceType != CHOICE_TYPE.GENERAL && choices.ChoiceType != CHOICE_TYPE.TARGET) return false;
            if (front.GetResponseMode() != GameState.ResponseMode.CHOICE || front.IsResponsePacketBlocked()) return false;
            if (!input.IsInputEnabled() || !input.PermitDecisionMakingInput() || front.GetChosenEntities().Count != 0) return false;
            var processor = front.GetPowerProcessor();
            if (processor == null || processor.GetCurrentTaskList() != null) return false;
            if (choices.ChoiceType == CHOICE_TYPE.GENERAL && ChoiceCardMgr.Get() != null && ChoiceCardMgr.Get().GetFriendlyChoiceState() == null) return false;
            var pickable = choices.Entities.Where(id => choices.UnchoosableEntities == null || !choices.UnchoosableEntities.Contains(id)).ToList();
            if (pickable.Count == 0) return false;
            int pick = pickable[rng.Next(pickable.Count)];
            var entity = front.GetEntity(pick);
            if (entity == null) return false;
            input.DoNetworkResponse(entity);
            Choices++;
            DuelsPlugin.Log("autopilot: choice " + choices.ChoiceType + " -> " + entity.GetCardId());
            return true;
        }

        private void TryOption(GameState front, float now)
        {
            if (!front.IsInMainOptionMode() || !front.IsLocalSidePlayerTurn() || front.IsBusy()) return;
            var input = InputManager.Get();
            if (input == null || !input.IsInputEnabled() || !input.PermitDecisionMakingInput()) return;
            var processor = front.GetPowerProcessor();
            if (processor == null || processor.GetCurrentTaskList() != null) return;
            var options = front.GetOptionsPacket();
            if (options == null || options.ID == lastOptionsId) return;
            int turn = front.GetTurn();
            if (turn != lastTurn) { lastTurn = turn; actionsThisTurn = 0; }

            var candidates = new List<KeyValuePair<int, int>>();   // option index, target
            for (int i = 0; i < options.List.Count; i++)
            {
                var row = options.List[i];
                if (row.Type != Network.Options.Option.OptionType.POWER || row.Main == null) continue;
                if (row.Subs != null && row.Subs.Count > 0) continue;                       // choose-one: skipped
                if ((int)row.Main.PowerKeyword != 0) continue;                               // trade/forge/etc: skipped
                if (row.Main.PlayErrorInfo == null || !row.Main.PlayErrorInfo.IsValid()) continue;
                var entity = front.GetEntity(row.Main.ID);
                if (entity == null) continue;
                var targets = row.Main.Targets == null ? new List<int>() : row.Main.Targets
                    .Where(t => t.PlayErrorInfo == null || t.PlayErrorInfo.IsValid()).Select(t => t.ID).ToList();
                bool fromHand = entity.GetZone() == TAG_ZONE.HAND;
                if (targets.Count == 0) { candidates.Add(new KeyValuePair<int, int>(i, 0)); continue; }
                if (fromHand && entity.IsMinion()) continue;                                 // targeted battlecry needs a drag
                var enemyHero = front.GetOpposingSidePlayer() == null ? null : front.GetOpposingSidePlayer().GetHero();
                int target = enemyHero != null && targets.Contains(enemyHero.GetEntityId()) && (entity.IsMinion() || entity.IsHero())
                    ? enemyHero.GetEntityId() : targets[rng.Next(targets.Count)];
                candidates.Add(new KeyValuePair<int, int>(i, target));
            }
            if (candidates.Count == 0 || actionsThisTurn >= 14)
            {
                var end = EndTurnButton.Get();
                if (end == null || end.IsDisabled || end.IsInputBlocked()) return;
                if (!options.List.Any(r => r.Type == Network.Options.Option.OptionType.END_TURN)) return;
                lastOptionsId = options.ID;
                input.DoEndTurnButton();
                EndTurns++;
                nextAt = now + 2.5f;
                return;
            }
            var pick = candidates[rng.Next(candidates.Count)];
            var main = front.GetEntity(options.List[pick.Key].Main.ID);
            int position = 0;
            // Every board card played from hand needs a slot (minions, locations, cards whose type the client sees differently);
            // a missing position made SoloStone reject the play (AutoTest 2026-11-13: "Minion play requires a board position").
            if (main.GetZone() == TAG_ZONE.HAND && !main.IsSpell() && !main.IsWeapon() && !main.IsHero())
                position = front.GetFriendlySidePlayer().GetBattlefieldZone().GetCardCount() + 1;
            front.SetSelectedOption(pick.Key);
            front.SetSelectedSubOption(-1);
            front.SetSelectedOptionTarget(pick.Value);
            front.SetSelectedOptionPosition(position);
            lastOptionsId = options.ID;
            front.SendOption();
            Actions++;
            actionsThisTurn++;
            nextAt = now + 1.6f;
        }
    }
}
