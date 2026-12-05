// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror (2019 solo adventure, Saviors of Uldum): the bosses' Hero Powers and cards, the Plague Lords, the four explorers'
// Hero Powers and signature treasures, the treasures and passives, the chapter twists, the anomalies and Bazaar Bob's tavern.
// Written for SoloStone from the cards' own text and data (facts/) and the public wiki (hearthstone.wiki.gg, Tombs of Terror and the
// boss pages); OpenHS Server has no script for this adventure. Built on the Dalaran Heist port: the same card-definition form
// (CardDef, PortKit) and that port's shared helpers (HeistKit.cs). The run itself (save data, decks, bosses, the Plague Lords'
// persistent Health) is the adventure service's (engine/SabberStoneCore/src/Adventure); this folder only gives the cards their effects.
using System;
using System.Collections.Generic;
using SabberStoneCore.Model;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Completion
{
	internal static partial class TombsOfTerrorCards
	{
		internal static Dictionary<string, CardDef> Definitions()
		{
			var cards = new Dictionary<string, CardDef>(StringComparer.Ordinal);
			TombsBossPowers1(cards);  // bosses ULDA_BOSS_01..27
			TombsBossPowers2(cards);  // bosses ULDA_BOSS_28..54 (not the Plague Lords 37..40)
			TombsBossPowers3(cards);  // bosses ULDA_BOSS_55..79 (not Tekahn 67)
			TombsPlagueLords(cards);  // Vesh, K'zrath, Xatma, Icarax, Tekahn
			TombsSanctum(cards);
			TombsHeroes(cards);       // the explorers' Hero Powers and signature treasures
			TombsTreasures(cards);    // treasures and passives
			TombsTwists(cards);       // chapter twists and anomalies
			TombsTavern(cards);       // Bazaar Bob
			return PortKit.Adapt(cards);
		}
	}
}
