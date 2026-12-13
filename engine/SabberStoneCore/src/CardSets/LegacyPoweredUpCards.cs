using System.Collections.Generic;
using SabberStoneCore.Model;
using static SabberStoneCore.Model.LegacyPoweredUpRules;

namespace SabberStoneCore.CardSets
{
    internal static class LegacyPoweredUpCards
    {
        internal static void Apply(Dictionary<string, Card> cards)
        {
            cards["CORE_KAR_062"].PoweredUpWhen(HoldingDragon);
            cards["KAR_062"].PoweredUpWhen(HoldingDragon);
            cards["CORE_LOE_039"].PoweredUpWhen(AnotherMech);
            cards["LOE_039"].PoweredUpWhen(AnotherMech);
            cards["CORE_TRL_111"].PoweredUpWhen(ControlsBeast);
            cards["TRL_111"].PoweredUpWhen(ControlsBeast);
            cards["CORE_BRM_013"].PoweredUpWhen(EmptyHand);
            cards["BRM_013"].PoweredUpWhen(EmptyHand);
            cards["EX1_085"].PoweredUpWhen(FourEnemyMinions);
            cards["EX1_408"].PoweredUpWhen(MortalStrike);
            cards["EX1_409"].PoweredUpWhen(WeaponEquipped);
            cards["EX1_625"].PoweredUpWhen(InShadowform);
            // #366: card powers and hand glows share the same friendly Beast condition.
            cards["EX1_539"].PoweredUpWhen(ControlsBeast);
            cards["GVG_080"].PoweredUpWhen(ControlsBeast);
            cards["AT_010"].PoweredUpWhen(ControlsBeast);
            cards["LOE_073"].PoweredUpWhen(ControlsBeast);
            foreach (string id in new[] { "OG_096", "OG_131", "OG_188", "OG_301" })
                cards[id].PoweredUpWhen(CthunEmpowered);
            foreach (string id in new[] { "UNG_021", "UNG_070", "UNG_082", "UNG_208", "UNG_211", "UNG_816", "UNG_847",
                "GIL_645", "BOT_093", "TRL_311", "TRL_313" })
                cards[id].PoweredUpWhen(PlayedElementalLastTurn);
        }
    }
}
