// SPDX-License-Identifier: AGPL-3.0-only
// Save subkeys and 1-based slots follow OpenHS Server, Lobby/HeistTavern.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.Adventure
{
    /// <summary>The deck portion of settlement. The run store commits these replacements
    /// together with the match id and progression, then uses Read to prepare the next battle.</summary>
    public static class HeistDeckSave
    {
        private const long Deck = 14, Health = 130, EnchantSlots = 368, EnchantIds = 369, GoodFood = 370;
        private static long[] Values(IReadOnlyDictionary<long, long[]> save, long key) =>
            save.TryGetValue(key, out var values) ? values : Array.Empty<long>();

        public static void Read(IReadOnlyDictionary<long, long[]> save, MatchSetup setup)
        {
            var deck = Values(save, Deck);
            var cards = new List<string>();
            var slots = new List<int>();
            var passives = new List<string>();
            var passiveSlots = new List<int>();
            for (int i = 0; i < deck.Length; i++)
            {
                var card = deck[i] > 0 ? Cards.FromAssetId(checked((int)deck[i])) : null;
                if (card == null) continue;
                if (card[GameTag.DUNGEON_PASSIVE_BUFF] != 0) { passives.Add(card.Id); passiveSlots.Add(i + 1); }
                else { cards.Add(card.Id); slots.Add(i + 1); }
            }
            setup.PlayerDeck = cards;
            setup.PlayerDeckSlots = slots;
            setup.PlayerDeckSlotCount = deck.Length;
            setup.PlayerPassives = passives;
            setup.PlayerPassiveSlots = passiveSlots;
            setup.DeckEnchantments = Values(save, EnchantSlots).Zip(Values(save, EnchantIds),
                (slot, id) => (Slot: checked((int)slot), Card: Cards.FromAssetId(checked((int)id))))
                .Where(e => (slots.Contains(e.Slot) || passiveSlots.Contains(e.Slot)) && e.Card?.Type == CardType.ENCHANTMENT)
                .Select(e => (e.Slot, e.Card.Id)).ToArray();
            var health = Values(save, Health);
            if (health.Length > 0) setup.PlayerStartHealth = checked((int)health[0]);
        }

        /// <summary>Returns changed subkeys only. Source arrays remain valid if validation or persistence fails.</summary>
        public static IReadOnlyDictionary<long, long[]> Settle(IReadOnlyDictionary<long, long[]> save, MatchResult result)
        {
            var changes = new Dictionary<long, long[]>();
            if (result.Outcome != MatchOutcomeKind.Won || result.DeckEdits == null || result.DeckEdits.Count == 0) return changes;
            var deck = Values(save, Deck).ToList();
            var slots = Values(save, EnchantSlots).ToList();
            var ids = Values(save, EnchantIds).ToList();
            if (slots.Count != ids.Count) throw new ArgumentException("Run enchantment save arrays differ in length.");
            long healthDelta = 0;
            bool deckChanged = false, enchantsChanged = false;
            foreach (var edit in result.DeckEdits)
            {
                switch (edit.Kind)
                {
                    case DeckEditKind.AddCard when edit.Slot == deck.Count + 1:
                        deck.Add(Cards.FromId(edit.CardId).AssetId);
                        deckChanged = true;
                        break;
                    case DeckEditKind.RemoveCard when edit.Slot > 0 && edit.Slot <= deck.Count:
                        deck[edit.Slot - 1] = 0;
                        deckChanged = true;
                        for (int i = slots.Count - 1; i >= 0; i--)
                            if (slots[i] == edit.Slot) { slots.RemoveAt(i); ids.RemoveAt(i); enchantsChanged = true; }
                        break;
                    case DeckEditKind.AddEnchantment when edit.Slot > 0 && edit.Slot <= deck.Count && deck[edit.Slot - 1] != 0:
                        slots.Add(edit.Slot);
                        ids.Add(Cards.FromId(edit.CardId).AssetId);
                        enchantsChanged = true;
                        break;
                    case DeckEditKind.AddStartingHealth:
                        healthDelta += edit.Amount;
                        break;
                    default:
                        throw new ArgumentException($"Invalid run deck edit {edit.Kind} at slot {edit.Slot}.");
                }
            }
            if (deckChanged) changes[Deck] = deck.ToArray();
            if (enchantsChanged) { changes[EnchantSlots] = slots.ToArray(); changes[EnchantIds] = ids.ToArray(); }
            if (healthDelta != 0)
            {
                changes[Health] = new[] { checked(Values(save, Health).FirstOrDefault() + healthDelta) };
                changes[GoodFood] = new long[] { 1 };
            }
            return changes;
        }
    }
}
