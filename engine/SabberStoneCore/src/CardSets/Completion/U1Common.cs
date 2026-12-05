using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Completion
{
    internal static class U1Common
    {
        internal static void GiveReborn(IPlayable target)
        {
            if (!(target is Minion minion)) return;
            new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(minion);
            minion[GameTag.HAS_BEEN_REBORN] = 0;
        }

        internal static ISimpleTask DiscoverThen(Func<Controller, Card[]> pool, ChoiceAction action,
            Action<Game, Controller, IEntity, IPlayable> afterChoose)
        {
            ISimpleTask self = null;
            self = new CustomTask((game, controller, source, target, stack) =>
            {
                Choice pending = controller.Choice;
                if (target != null && pending != null && pending.Choices != null && pending.Choices.Contains(target.Id))
                {
                    afterChoose(game, controller, source, target);
                    return;
                }

                Card[] distinct = pool(controller).Distinct(SabberStoneCore.Identity.CardIdentity.Comparer).ToArray();
                if (distinct.Length == 0) return;
                Card[] offers = DiscoverTask.GetChoices(new[] { distinct }, 3, game.Random);
                if (distinct.Length > offers.Length) game.OnRandomHappened(true);
                Generic.CreateChoiceCards.Invoke(controller, source, null, ChoiceType.GENERAL, action, offers, self);
                game.Facts.MarkDiscover(controller);
            });
            return self;
        }
    }
}
