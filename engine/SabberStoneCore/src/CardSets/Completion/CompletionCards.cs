// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Model;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Completion
{
    public static class CompletionCards
    {
        private static readonly List<string> Registered = new List<string>();
        public static IReadOnlyList<string> AdventureIds { get { _ = Cards.Count; return Registered.AsReadOnly(); } }

        internal static void Apply(Dictionary<string, Card> cards)
        {
            foreach (var entry in DalaranHeistCards.Definitions().Concat(HeistDeckCards.Definitions())
                .Concat(TombsOfTerrorCards.Definitions()))
            {
                if (!cards.TryGetValue(entry.Key, out var card))
                    throw new InvalidOperationException("Missing adventure card definition: " + entry.Key);
                if (card.Implemented) continue;
                CardDef rule = entry.Value;
                if (rule.PlayReqs != null) card.SetPlayRequirements(rule.PlayReqs);
                if (rule.Entourage != null) card.Entourage = rule.Entourage;
                if (rule.Power != null)
                {
                    rule.Power.InfoCardId ??= card.Power?.InfoCardId;
                    card.Power = rule.Power;
                }
                rule.Configure?.Invoke(card);
                if (card.Power?.DeathrattleTask != null && !card.Deathrattle) card.SetPrintedDeathrattle();
                if (card.Dormant != null) Actions.DormantRules.Validate(card, cards);
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                Registered.Add(entry.Key);
            }
            Registered.Sort(StringComparer.Ordinal);
        }
    }
}
