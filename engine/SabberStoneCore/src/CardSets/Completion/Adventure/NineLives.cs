using System.Linq;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.CardSets.Completion
{
    internal static class NineLives
    {
        private static bool DiedWithDeathrattle(IPlayable card) =>
            card is Minion minion && minion.ToBeDestroyed && card.Card.Deathrattle;

        // [DAL_377] Nine Lives - Discover a friendly Deathrattle minion that died this game. Also trigger its Deathrattle.
        // Up to three different such minions are offered. The pick goes to the hand as a new card, and its Deathrattle
        // happens at once for the caster (minions it summons arrive on the right). With a full hand the card is lost
        // but the Deathrattle still happens. The spell cannot be played before such a minion has died: the legacy
        // engine did not know that play requirement.
        internal static void Configure(Card card)
        {
            card.PlayAvailabilityPredicate += (controller, played) => controller.GraveyardZone.Any(DiedWithDeathrattle);
            card.Power = new Power
            {
                PowerTask = U1Common.DiscoverThen(
                    controller => controller.GraveyardZone.Where(DiedWithDeathrattle).Select(dead => dead.Card).ToArray(),
                    ChoiceAction.HAND,
                    (game, controller, source, chosen) =>
                    {
                        if (!(chosen is Minion minion)) return;
                        minion.LastBoardPosition = controller.BoardZone.SlotCount;
                        minion.ActivateTask(PowerActivation.DEATHRATTLE, fromDeath: false);
                    })
            };
        }
    }
}
