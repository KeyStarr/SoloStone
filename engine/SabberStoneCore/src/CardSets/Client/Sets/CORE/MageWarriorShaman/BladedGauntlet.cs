using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class BladedGauntlet
    {
        internal const int DbfId = 129222;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.Power = CreatePower();
        }

        internal static Power CreatePower() => new Power {
            Aura = new Aura(AuraType.HERO, new Effect(GameTag.CANNOT_ATTACK_HEROES, EffectOperator.SET, 1))
        };
    }
}
