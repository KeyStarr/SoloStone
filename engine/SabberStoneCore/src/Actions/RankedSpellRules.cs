using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Forged in the Barrens Ranked spells: while in the owner's hand or deck, a Ranked spell upgrades to its next
    /// printed rank as soon as the owner reaches 5 and then 10 maximum Mana Crystals. Once upgraded it never downgrades.
    /// </summary>
    public static class RankedSpellRules
    {
        private const int Rank2Mana = 5;
        private const int Rank3Mana = 10;

        private sealed class RankInfo
        {
            internal readonly string[] Ranks;
            internal readonly int Rank;

            internal RankInfo(string[] ranks, int rank)
            {
                Ranks = ranks;
                Rank = rank;
            }
        }

        private static readonly Dictionary<string, RankInfo> ByCardId =
            new Dictionary<string, RankInfo>();

        public static void Register(string rank1Id, string rank2Id, string rank3Id)
        {
            var ranks = new[] { rank1Id, rank2Id, rank3Id };
            for (int rank = 0; rank < ranks.Length; rank++)
                ByCardId[ranks[rank]] = new RankInfo(ranks, rank);
        }

        public static bool IsRankedSpell(Card card) => card != null && ByCardId.ContainsKey(card.Id);

        /// <summary>
        /// Upgrades a Ranked spell in its owner's hand or deck to the highest rank the owner's maximum Mana has
        /// reached. Non-ranked cards, other zones and already-current ranks are left untouched.
        /// </summary>
        public static IPlayable UpgradeForMana(IPlayable card)
        {
            if (card == null || !(card.Zone is HandZone || card.Zone is DeckZone)) return card;
            if (!ByCardId.TryGetValue(card.Card.Id, out var info)) return card;

            int target = card.Controller.BaseMana >= Rank3Mana ? 2
                : card.Controller.BaseMana >= Rank2Mana ? 1 : 0;
            if (target <= info.Rank) return card;
            return Generic.ChangeEntity(card.Controller, card, Cards.FromId(info.Ranks[target]), false);
        }

        public static IPlayable OnZoneEntered(IPlayable card) => UpgradeForMana(card);

        public static void OnMaxManaChanged(Controller controller)
        {
            if (controller == null) return;
            UpgradeZone(controller, controller.HandZone.ToArray());
            UpgradeZone(controller, controller.DeckZone.ToArray());
        }

        private static void UpgradeZone(Controller controller, IPlayable[] snapshot)
        {
            for (int i = 0; i < snapshot.Length; i++)
            {
                var card = snapshot[i];
                if (card.Zone == null || card.Controller != controller) continue;
                UpgradeForMana(card);
            }
        }
    }
}
