using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Tasks.PlayerTasks
{
    /// <summary>A paid, non-play hand action. The original hand entity is retained.</summary>
    public sealed class ForgeCardTask : PlayerTask
    {
        private readonly Card expectedCard;
        internal long DecisionId { get; }

        private ForgeCardTask(Controller controller, IPlayable source)
        {
            PlayerTaskType = PlayerTaskType.FORGE_CARD;
            Game = controller.Game;
            Controller = controller;
            Source = source;
            expectedCard = source.Card;
            DecisionId = Game.OptionsDecisionId;
        }

        public static ForgeCardTask Any(Controller controller, IPlayable source) => new ForgeCardTask(controller, source);

        // Rewind restores the typed payment ledger together with the hand; no extra mutable controller tag.
        public static bool HasForged(Controller owner) => owner.Game.HistoryFacts.Query.Payments()
            .Any(f => f.ControllerId == owner.Id && f.ActionKind == HistoryPaymentKind.Forge);

        public static Card ForgedForm(Card card)
        {
            if (card == null || !card.Implemented || card[GameTag.FORGE] != 1 || card[GameTag.FORGES_INTO] <= 0) return null;
            var target = Cards.FromAssetId(card[GameTag.FORGES_INTO]);
            return target != null && (target.Id != card.Id || card.Id == "TTN_724t") && target.Implemented && target[GameTag.FORGED] == 1 && target.Type == card.Type ? target : null;
        }

        public static bool IsValid(Controller controller, IPlayable source) => controller != null && source != null
            && controller.Game.State == State.RUNNING && controller.Game.Step == Step.MAIN_ACTION
            && controller.Choice == null && controller.Opponent.Choice == null && !controller.Game.Resolution.HasSuspendedEffect
            && controller.Game.CurrentPlayer == controller && source.Game == controller.Game
            && source.Controller == controller && source.Zone == controller.HandZone && controller.HandZone.Contains(source)
            && !PlayLockRules.BlocksTurnActions(controller) && controller.RemainingMana >= 2 && ForgedForm(source.Card) != null;

        public override bool Process()
        {
            if (!ReferenceEquals(Source.Card, expectedCard) || !IsValid(Controller, Source)) return false;
            var previous = Source.Card;
            var target = ForgedForm(previous);
            if (Game.History) Game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, Source.Id, "", -1, 0));

            Generic.SpendManaResources(Controller, 2, preserveZeroWrites: true);

            // CHANGE_ENTITY preserves existing attachments; rebase the cached printed values without applying the hand aura twice.
            var body = Source as Minion;
            int attack = body == null ? 0 : body.AttackDamage - (body.AuraEffects?.ATK ?? 0);
            int health = body == null ? 0 : body.BaseHealth - (body.AuraEffects?.Health ?? 0);
            if (target.Id == previous.Id)
                Generic.AddEnchantmentBlock(Game, Cards.FromId("TTN_724e"), Source, Source);
            else Generic.ChangeEntityBlock(Controller, Source, target, false);
            if (body != null && target.Id != previous.Id)
            {
                body.AttackDamage = DamageArithmetic.Cap((long)attack + target.ATK - previous.ATK);
                body.BaseHealth = AttributeArithmetic.Clamp((long)health + target.Health - previous.Health);
            }
            Game.Facts.Paid(Controller, Source, 2, action: HistoryPaymentKind.Forge);
            ForgeRules.AfterForge(Controller,Source);
            Game.DeathProcessingAndAuraUpdate();
            if (Game.History) Game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            return true;
        }

        public override string FullPrint() => $"ForgeCardTask => [{Controller.Name}] forge {Source}";
    }
}
