using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    /// <summary>Counts hand plays while the experimental Kael'thas is on the board.</summary>
    public static class RepentantPrinceRules
    {
        public const string CardId = "SOLO_KAELTHAS";
        private const GameTag PlayCount = GameTag.TAG_SCRIPT_DATA_NUM_1;
        private static readonly int PrinceIdentity = Cards.FromId(CardId).Identity;

        internal static bool IsPrince(IPlayable card) => card.Card.Identity == PrinceIdentity;

        private static bool Active(Minion minion) =>
            IsPrince(minion) && !minion.IsSilenced && !minion.ToBeDestroyed;

        public static int ActivePlayCount(Entity entity) =>
            entity is Minion minion && minion.Controller != null && Active(minion)
            && minion.Controller.BoardZone.AnyInteractable(m => m == minion)
                ? minion[PlayCount] : 0;

        internal static bool ChangesPayment(Controller owner) => owner.Game.EnableCorpses
            && owner.BoardZone.AnyInteractable(minion => Active(minion) && minion[PlayCount] == 2);

        internal static void HandCardPlayed(Controller owner)
        {
            if (!owner.BoardZone.AnyInteractable(Active)) return;
            foreach (var minion in owner.BoardZone.Interactable)
                if (Active(minion)) minion[PlayCount] = (minion[PlayCount] + 1) % 3;
        }

        internal static void Reset(Minion minion)
        {
            if (IsPrince(minion)) minion[PlayCount] = 0;
        }
    }
}
