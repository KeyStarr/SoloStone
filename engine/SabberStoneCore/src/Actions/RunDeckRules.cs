using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    // "Add it to your Dungeon Deck": cards a run fight adds to its player's run deck (Dungeon Run's Magic Mirror, Amulet of
    // Domination, Treasure Coffer). The game only records them; the run mode reads them when the fight is settled. Kept beside
    // the game, not in it, so a clone (AI search) starts with an empty journal. If a run admits Rewind or resumes a fight
    // from an engine snapshot, move the journal into snapshot state so it follows the timeline.
    public static class RunDeckRules
    {
        private static readonly ConditionalWeakTable<Game, Dictionary<int, List<string>>> Additions =
            new ConditionalWeakTable<Game, Dictionary<int, List<string>>>();

        // A local adventure fight (Dalaran Heist, Tombs of Terror, the Endless Dungeon) keeps its own run deck: the card is
        // recorded there as a deck edit, with the copy in play holding its new slot when there is one.
        internal static void Add(Controller owner, IPlayable played)
        {
            if (played == null) return;
            // Only a card that is now its owner's and has no slot yet (Amulet of Domination's minion) takes the new slot;
            // a Magic Mirror target keeps its own identity, and the run deck gets the card alone.
            if (Adventure.AdventureRunDeck.HasRunDeck(owner))
            {
                if (played.Controller == owner && Adventure.AdventureRunDeck.Slot(played) == 0) Adventure.AdventureRunDeck.Add(owner, played);
                else Adventure.AdventureRunDeck.AddCard(owner, played.Card);
            }
            else Add(owner, played.Card);
        }

        internal static void Add(Controller owner, Card card)
        {
            if (Adventure.AdventureRunDeck.HasRunDeck(owner)) { Adventure.AdventureRunDeck.AddCard(owner, card); return; }
            var byPlayer = Additions.GetOrCreateValue(owner.Game);
            if (!byPlayer.TryGetValue(owner.PlayerId, out var cards)) byPlayer[owner.PlayerId] = cards = new List<string>();
            cards.Add(card.Id);
        }

        public static IReadOnlyList<string> Of(Controller owner) =>
            Additions.TryGetValue(owner.Game, out var byPlayer) && byPlayer.TryGetValue(owner.PlayerId, out var cards)
                ? cards.ToArray() : new string[0];
    }
}
