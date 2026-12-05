using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Completion
{
    internal static class HexLordMalacrass
    {
        // [TRL_318] Hex Lord Malacrass - Battlecry: Add a copy of your opening hand to your hand (except this card).
        // The opening hand is what the player held when the first turn began: the cards kept or received in the
        // mulligan, without The Coin. It is read from the game's own record of cards entering and leaving hands, in
        // the order they arrived. The copies are new cards of the same names (of what a card is now, had it been
        // transformed); any Hex Lord Malacrass among them is left out.
        internal static void Configure(Card card)
        {
            card.ConsumesHistory = true;
            card.Power = new Power
            {
                PowerTask = new CustomTask((game, controller, source, target, stack) =>
                {
                    foreach (Card opening in OpeningHand(game, controller))
                        if (!opening.IsSameCardAs(source.Card) && !controller.HandZone.IsFull)
                        {
                            var copy = Entity.FromCard(controller, opening);
                            copy[GameTag.DISPLAYED_CREATOR] = source.Id;
                            Generic.AddHandPhase(controller, copy);
                        }
                })
            };
        }

        /// <summary>The cards of the player's opening hand, in the order they were dealt (The Coin excluded).</summary>
        internal static List<Card> OpeningHand(Game game, Controller controller)
        {
            HistoryQuery history = game.HistoryFacts.Query;
            long firstTurn = history.Events<TurnStartedFact>().FirstOrDefault()?.Sequence ?? long.MaxValue;
            // What entered the hand before the first turn and did not leave it again (a card put back in the mulligan did).
            var held = new List<int>();
            foreach (ResidenceChangedFact move in history.Events<ResidenceChangedFact>())
            {
                if (move.Sequence >= firstTurn) break;
                if (move.Zone != Zone.HAND || move.ControllerId != controller.Id) continue;
                held.Remove(move.EntityId);
                if (move.Entered) held.Add(move.EntityId);
            }
            var cards = new List<Card>();
            foreach (int id in held)
            {
                if (!game.IdEntityDic.TryGetValue(id, out IPlayable dealt) || dealt is Unknown) continue;
                if (dealt.Card.Id == "GAME_005") continue;
                cards.Add(dealt.Card);
            }
            return cards;
        }
    }
}
