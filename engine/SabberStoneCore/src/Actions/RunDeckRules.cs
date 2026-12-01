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
        private static readonly ConditionalWeakTable<Game, Dictionary<int, List<string>>> PassiveRemovals =
            new ConditionalWeakTable<Game, Dictionary<int, List<string>>>();

        internal static void Add(Controller owner, Card card)
        {
            var byPlayer = Additions.GetOrCreateValue(owner.Game);
            if (!byPlayer.TryGetValue(owner.PlayerId, out var cards)) byPlayer[owner.PlayerId] = cards = new List<string>();
            cards.Add(card.Id);
        }

        public static IReadOnlyList<string> Of(Controller owner) =>
            Additions.TryGetValue(owner.Game, out var byPlayer) && byPlayer.TryGetValue(owner.PlayerId, out var cards)
                ? cards.ToArray() : new string[0];

        internal static void RemovePassive(Controller owner, string cardId)
        {
            if (owner == null || string.IsNullOrEmpty(cardId)) return;
            var byPlayer = PassiveRemovals.GetOrCreateValue(owner.Game);
            if (!byPlayer.TryGetValue(owner.PlayerId, out var cards)) byPlayer[owner.PlayerId] = cards = new List<string>();
            cards.Add(cardId);
        }

        public static IReadOnlyList<string> RemovedPassives(Controller owner) =>
            PassiveRemovals.TryGetValue(owner.Game, out var byPlayer) && byPlayer.TryGetValue(owner.PlayerId, out var cards)
                ? cards.ToArray() : new string[0];

        internal static Dictionary<int, List<string>> SnapshotAdditions(Game game)
        {
            if (game == null || !Additions.TryGetValue(game, out var byPlayer) || byPlayer.Count == 0) return null;
            var copy = new Dictionary<int, List<string>>(byPlayer.Count);
            foreach (var pair in byPlayer) copy[pair.Key] = new List<string>(pair.Value);
            return copy;
        }

        internal static void RestoreAdditions(Game game, Dictionary<int, List<string>> saved)
        {
            if (game == null) return;
            Additions.Remove(game);
            if (saved == null || saved.Count == 0) return;
            var copy = new Dictionary<int, List<string>>(saved.Count);
            foreach (var pair in saved) copy[pair.Key] = new List<string>(pair.Value);
            Additions.Add(game, copy);
        }
    }
}
