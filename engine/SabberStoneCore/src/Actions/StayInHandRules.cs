using System;
using System.Collections.Generic;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Cards that stay in hand when played (e.g. Infinite Banana, Vision of Darkness).
    /// Returns one fresh card via Generic.AddHandPhaseAt into the exact vacated slot,
    /// preserving Temporary and Ghostly flags. Internal tag 33345 never reaches the client wire.
    /// </summary>
    public static class StayInHandRules
    {
        internal const GameTag Left = (GameTag)33345;
        private const int SlotMask = 63, WasTemporary = 64, WasGhostly = 128, IdShift = 8;

        public static bool IsInternalTag(GameTag tag) => tag == Left;

        private static readonly List<Card> Staying = new List<Card>();
        public static void Declare(Card card)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            // Card identity settles only after all cards load; compare with IsSameCardAs at play time.
            Staying.Add(card);
        }

        internal static IDisposable DeclareScopedForTest(Card card)
        {
            int idx = Staying.Count;
            Staying.Add(card);
            return new RestoreScope(() => Staying.RemoveAt(idx));
        }

        private sealed class RestoreScope : IDisposable
        {
            private Action _restore;
            internal RestoreScope(Action restore) => _restore = restore;
            public void Dispose() { _restore?.Invoke(); _restore = null; }
        }

        private static bool Stays(Card card)
        {
            foreach (var staying in Staying)
                if (card.IsSameCardAs(staying)) return true;
            return false;
        }

        internal static void Capture(IPlayable played)
        {
            if (played?.Card == null || !Stays(played.Card)) return;
            played[Left] = (played.Id << IdShift)
                | (TemporaryRules.IsTemporary(played) ? WasTemporary : 0)
                | (played[GameTag.GHOSTLY] == 1 ? WasGhostly : 0)
                | ((played.ZonePosition + 1) & SlotMask);
        }

        /// <summary>Returns a fresh copy into the vacated hand slot if the played card left the hand.</summary>
        public static IPlayable Return(Controller c, IPlayable played)
        {
            if (c == null || played == null) return null;
            int left = played[Left];
            if (left == 0 || (left >> IdShift) != played.Id) return null;
            Finish(played);
            int slot = Math.Min((left & SlotMask) - 1, c.HandZone.Count);
            if (slot < 0) slot = -1;
            var tags = new EntityData { [GameTag.DISPLAYED_CREATOR] = played.Id };
            bool ghostly = (left & WasGhostly) != 0;
            if (ghostly) tags[GameTag.GHOSTLY] = 1;
            var card = Entity.FromCard(c, played.Card, tags);
            if (!Generic.AddHandPhaseAt(c, card, slot)) return null;
            if (ghostly) c.Game.GhostlyCards.Add(card.Id);
            if ((left & WasTemporary) != 0) TemporaryRules.Make(card);
            return card;
        }

        /// <summary>Returns the hand slot (0-based) vacated by the played card, or -1 if not played from hand.</summary>
        internal static int TakeSlot(IPlayable played)
        {
            int left = played[Left];
            Finish(played);
            return left != 0 && (left >> IdShift) == played.Id
                ? Math.Min((left & SlotMask) - 1, played.Controller.HandZone.Count)
                : -1;
        }

        internal static void Finish(IPlayable played)
        {
            if (played != null && played[Left] != 0) played.NativeTags.Remove(Left);
        }
    }
}
