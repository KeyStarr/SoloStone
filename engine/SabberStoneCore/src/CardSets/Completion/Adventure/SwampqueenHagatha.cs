using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Completion
{
    internal static class SwampqueenHagatha
    {
        private const string Horror = "DAL_431t";

        // [DAL_431] Swampqueen Hagatha - Battlecry: Add a 5/5 Horror to your hand. Teach it two Shaman spells.
        // Two Discovers among the (scripted) Shaman spells of the game's format, three offers each. When the first pick needs a
        // target, the second offer holds only spells without one, so the Horror never needs two targets. The Horror
        // keeps both spells in its two "part" tags, which is also what the client reads to print its text. With a
        // full hand there is no Horror to teach and nothing is offered.
        // A registered decision recipe: each pick suspends the Battlecry, and the first pick is kept in the recipe's
        // saved stack number, so a save or a clone between the two choices continues correctly.
        internal static void Configure(Card card)
        {
            card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("completion/DAL_431/v1",
                    new DiscoverThenContinueTask(FirstOffers),
                    new CustomTask((game, controller, source, target, stack) =>
                    {
                        stack.Number1 = stack.Playables?.LastOrDefault()?.Card.AssetId ?? 0;
                        stack.Playables?.Clear();
                    }),
                    new DiscoverThenContinueTask(SecondOffers),
                    new CustomTask(Teach))
            };
        }

        // [DAL_431t] Drustvar Horror - Battlecry: Cast {0} and {1}.
        // The two spells are cast as new cards, in order. The taught spell that needs a target makes the Horror ask
        // for one (when a legal target exists) and is cast on it. The Horror's targets are the characters that spell
        // could be cast on, so not a minion that spells cannot target. Without a target, or when the target is no
        // longer a legal one by the time the spell's turn comes (the first spell killed it), that spell is not cast.
        // A Horror that was never taught (summoned or generated some other way) has no Battlecry effect.
        internal static void ConfigureHorror(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
            card.SourceTargetingPredicate = (horror, target) => !target.CantBeTargetedBySpells
                && Taught(horror).Any(spell => NeedsTarget(spell)
                    && spell.GetValidPlayTargets(horror.Controller).Any(legal => legal.Id == target.Id));
            card.Power = new Power
            {
                PowerTask = new CustomTask((game, controller, source, target, stack) =>
                {
                    foreach (Card taught in Taught(source))
                    {
                        if (game.State == State.COMPLETE) return;
                        bool aimed = NeedsTarget(taught);
                        if (aimed && target == null) continue;
                        var spell = (Spell)Entity.FromCard(controller, taught,
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id }, controller.SetasideZone);
                        if (aimed && !(target is ICharacter aim && spell.ValidPlayTargets.Any(legal => legal.Id == aim.Id)
                                && spell.IsValidPlayTarget(aim)))
                        {
                            controller.GraveyardZone.Add(controller.SetasideZone.Remove(spell));
                            continue;
                        }
                        new PlayTask(PlayType.SPELL, aimed ? EntityType.TARGET : EntityType.INVALID)
                            .Process(game, controller, source, target, new TaskStack { Playables = new List<IPlayable> { spell } });
                        game.DeathProcessingAndAuraUpdate();
                    }
                })
            };
        }

        private static bool NeedsTarget(Card spell) => spell.TargetingType != TargetingType.None;

        private static IEnumerable<Card> Taught(IEntity horror)
        {
            foreach (GameTag part in new[] { GameTag.MODULAR_ENTITY_PART_1, GameTag.MODULAR_ENTITY_PART_2 })
            {
                int dbfId = horror[part];
                Card spell = dbfId > 0 ? Cards.FromAssetId(dbfId) : null;
                if (spell != null && spell.Type == CardType.SPELL) yield return spell;
            }
        }

        private static Card[] ShamanSpells(Game game)
        {
            if (!Cards.FormatTypeClassCards(game.FormatType).TryGetValue(CardClass.SHAMAN, out IReadOnlyList<Card> cards))
                return Array.Empty<Card>();
            return cards.Where(card => card.Class == CardClass.SHAMAN && card.Type == CardType.SPELL && !card.IsQuest
                && card.Implemented).ToArray();
        }

        private static Card[] ThreeOf(Game game, IEnumerable<Card> pool)
        {
            Card[] distinct = pool.Where(card => card != null).Distinct(SabberStoneCore.Identity.CardIdentity.Comparer).ToArray();
            if (distinct.Length == 0) return Array.Empty<Card>();
            Card[] offers = DiscoverTask.GetChoices(new[] { distinct }, 3, game.Random);
            if (distinct.Length > offers.Length) game.OnRandomHappened(true);
            return offers;
        }

        private static Card[] FirstOffers(Game game, Controller controller, IEntity source, TaskStack stack) =>
            controller.HandZone.IsFull ? Array.Empty<Card>() : ThreeOf(game, ShamanSpells(game));

        private static Card[] SecondOffers(Game game, Controller controller, IEntity source, TaskStack stack)
        {
            if (stack.Number1 <= 0) return Array.Empty<Card>();
            bool firstAimed = NeedsTarget(Cards.FromAssetId(stack.Number1));
            return ThreeOf(game, ShamanSpells(game).Where(spell => !firstAimed || !NeedsTarget(spell)));
        }

        private static void Teach(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            int first = stack.Number1;
            int second = stack.Playables?.LastOrDefault()?.Card.AssetId ?? 0;
            stack.Playables?.Clear();
            if (first <= 0 || second <= 0 || controller.HandZone.IsFull) return;
            IPlayable horror = Entity.FromCard(controller, Cards.FromId(Horror), new EntityData
            {
                [GameTag.ZONE] = (int)Zone.HAND,
                [GameTag.CREATOR] = source.Id,
                [GameTag.DISPLAYED_CREATOR] = source.Id,
                [GameTag.MODULAR_ENTITY_PART_1] = first,
                [GameTag.MODULAR_ENTITY_PART_2] = second
            });
            Generic.AddHandPhase(controller, horror);
        }
    }
}
