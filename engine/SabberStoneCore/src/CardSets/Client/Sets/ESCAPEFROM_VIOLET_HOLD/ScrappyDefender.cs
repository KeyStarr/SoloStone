using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class ScrappyDefender
    {
        internal const int DbfId = 126104;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                p => p.Controller.DeckZone.Count >= p.Card.EffectValue("deck:25", 25)
                    ? p.Card.EffectValue("buff:5", 5) : 0) };
        }

    }
}
