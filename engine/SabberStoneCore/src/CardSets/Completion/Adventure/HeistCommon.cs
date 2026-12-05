// SPDX-License-Identifier: AGPL-3.0-only
// The Dalaran Heist (2019 solo adventure): the bosses' Hero Powers and cards, the treasures and passives, the player heroes'
// Hero Powers, the chapter twists and Bob's Tavern. Adapted from OpenHS Server (Renovice), DalaranHeistCardsGenHs.cs and
// DalaranHeistCardsGenHs1-5.cs. The run itself (save data, decks, bosses, passives set aside) is the adventure service's
// (engine/SabberStoneCore/src/Adventure); this folder only gives the cards their effects.
using System;
using System.Collections.Generic;
using SabberStoneCore.Model;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Completion
{
    internal static partial class DalaranHeistCards
    {
        internal static Dictionary<string, CardDef> Definitions()
        {
            var cards = new Dictionary<string, CardDef>(StringComparer.Ordinal);
            HeistBossPowers1(cards); // bosses DALA_BOSS_01..25
            HeistBossPowers2(cards); // bosses DALA_BOSS_26..50
            HeistBossPowers3(cards); // bosses DALA_BOSS_51..75 and boss-only deck cards of other sets
            HeistTreasures(cards);   // treasures, passives, player Hero Powers, chapter twists
            // The client's generic cost enchantments the treasures give (no other card here defines them).
            cards.Add("GBL_001e", new CardDef(new Enchants.Power { Enchant = new Enchants.Enchant(Enchants.Effects.SetCost(1)) }));
            cards.Add("GBL_009e", new CardDef(new Enchants.Power { Enchant = new Enchants.Enchant(Enchants.Effects.SetCost(0)) }));
            // These two bosses can generate cards outside the adventure set.
            cards.Add("PRO_001", new CardDef { Configure = EliteTaurenChieftain.Configure });
            cards.Add("PRO_001a", new CardDef { Configure = EliteTaurenChieftain.ConfigureIAmMurloc });
            cards.Add("PRO_001at", new CardDef(new Enchants.Power()));
            cards.Add("PRO_001b", new CardDef { Configure = EliteTaurenChieftain.ConfigureRoguesDoIt });
            cards.Add("PRO_001c", new CardDef { Configure = EliteTaurenChieftain.ConfigurePowerOfTheHorde });
            cards.Add("DAL_431", new CardDef { Configure = SwampqueenHagatha.Configure });
            cards.Add("DAL_431t", new CardDef { Configure = SwampqueenHagatha.ConfigureHorror });
            HeistTavern(cards);      // Bob's Tavern
            return PortKit.Adapt(cards);
        }
    }
}
