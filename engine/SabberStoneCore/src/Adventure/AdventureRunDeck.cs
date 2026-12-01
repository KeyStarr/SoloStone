// SPDX-License-Identifier: AGPL-3.0-only
// Run deck semantics from OpenHS Server, Actions/DalaranHeistGroup5.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Adventure
{
    public static class AdventureRunDeck
    {
        internal const GameTag RunSlot = (GameTag)1286;
        // Payload keys on the player, not GameTag numbers. Payload entries are private SETASIDE entities,
        // ordered by entity id and already covered by exact clones and snapshots.
        private const int HeaderKey = 19001, SavedEnchantKey = 19002, EditKey = 19003, InfoKey = 19004;
        internal const int PhaseKey = 19005, PhaseCardKey = 19006;
        private static IPlayable Header(Controller c) => c != null && c == c.Game.Player1
            ? PayloadRules.Entries(c, HeaderKey).FirstOrDefault() : null;
        public static bool HasRunDeck(Controller c) => Header(c) != null;
        public static int Slot(IPlayable card) => card?[RunSlot] ?? 0;

        // A neutral spell definition carries integers only. It is never played or placed in a playable zone.
        private static IPlayable Record(Controller c, int key) =>
            PayloadRules.StoreCard(c, key, Cards.FromId("GAME_005"), 0);

        internal static void Initialize(Controller c, IReadOnlyList<IPlayable> deck, IReadOnlyList<IPlayable> passives, MatchSetup setup)
        {
            var slots = setup.PlayerDeckSlots ?? Enumerable.Range(1, deck.Count).ToArray();
            var passiveSlots = setup.PlayerPassiveSlots ?? Enumerable.Range(slots.DefaultIfEmpty().Max() + 1, passives.Count).ToArray();
            var allSlots = slots.Concat(passiveSlots).ToArray();
            if (slots.Count != deck.Count || passiveSlots.Count != passives.Count ||
                allSlots.Any(s => s <= 0) || allSlots.Distinct().Count() != allSlots.Length)
                throw new ArgumentException("Expected one positive, unique run slot per deck card and passive.");
            var bySlot = new Dictionary<int, IPlayable>();
            foreach (var pair in deck.Concat(passives).Zip(allSlots, (card, slot) => (card, slot)))
            {
                pair.card[RunSlot] = pair.slot;
                bySlot.Add(pair.slot, pair.card);
            }
            var header = Record(c, HeaderKey);
            header[PayloadRules.Value] = Math.Max(setup.PlayerDeckSlotCount, allSlots.DefaultIfEmpty().Max());
            header[PayloadRules.Generation] = setup.BossGetsCoin ? 1 : 0;
            // What the run tells the cards of this game (Tombs of Terror): bosses beaten so far, the chapter, flags, the extra draws.
            var info = Record(c, InfoKey);
            info[PayloadRules.Value] = Math.Max(0, setup.BossesDefeated);
            info[PayloadRules.Link] = Math.Max(0, setup.Chapter);
            info[PayloadRules.Generation] = (setup.TavernUpgraded ? InfoTavernUpgraded : 0) | (setup.CountStats ? InfoCountStats : 0) |
                (Math.Max(0, Math.Min(setup.PlayerExtraDraws, 15)) << InfoExtraDrawsShift);
            foreach (var pair in setup.DeckEnchantments ?? Array.Empty<(int Slot, string EnchantmentCardId)>())
            {
                if (!bySlot.TryGetValue(pair.Slot, out var card) ||
                    !TryEnchantment(pair.EnchantmentCardId, out var enchantment)) continue;
                var row = Record(c, SavedEnchantKey);
                row[PayloadRules.Link] = pair.Slot;
                row[PayloadRules.Value] = enchantment.AssetId;
                if (enchantment.Power != null)
                    Generic.AddEnchantmentBlock(c.Game, enchantment, card, card);
            }
        }

        internal static bool BossGetsCoin(Controller c) => Header(c)?[PayloadRules.Generation] != 0;

        private const int InfoTavernUpgraded = 1, InfoCountStats = 2, InfoStartDrawsDone = 4, InfoExtraDrawsShift = 4;
        private static IPlayable Info(Game game) => game?.Player1 == null ? null : PayloadRules.Entries(game.Player1, InfoKey).FirstOrDefault();
        /// <summary>Bosses the player has beaten this run before this game (0 outside a run).</summary>
        public static int BossesDefeated(Game game) => Info(game)?[PayloadRules.Value] ?? 0;
        /// <summary>The run's chapter, 1-based (0 when the run has none or outside a run).</summary>
        public static int Chapter(Game game) => Info(game)?[PayloadRules.Link] ?? 0;
        /// <summary>VIP Membership: this tavern is the upgraded one.</summary>
        public static bool TavernUpgraded(Game game) => ((Info(game)?[PayloadRules.Generation] ?? 0) & InfoTavernUpgraded) != 0;
        internal static bool CountsStats(Game game) => ((Info(game)?[PayloadRules.Generation] ?? 0) & InfoCountStats) != 0;
        internal static int ExtraDraws(Game game) => (Info(game)?[PayloadRules.Generation] ?? 0) >> InfoExtraDrawsShift;
        /// <summary>True once per game: the start-of-game draws have not been made yet.</summary>
        internal static bool TakeStartDraws(Game game)
        {
            var info = Info(game);
            if (info == null || (info[PayloadRules.Generation] & InfoStartDrawsDone) != 0) return false;
            info[PayloadRules.Generation] = info[PayloadRules.Generation] | InfoStartDrawsDone;
            return true;
        }

        internal static HashSet<int> StartingHandSlots(Controller c)
        {
            int enchantment = Cards.FromId("DALA_905e").AssetId;
            return new HashSet<int>(PayloadRules.Entries(c, SavedEnchantKey)
                .Where(row => row[PayloadRules.Value] == enchantment).Select(row => row[PayloadRules.Link]));
        }

        private static void Append(Controller c, DeckEditKind kind, int slot, int value)
        {
            var row = Record(c, EditKey);
            row[PayloadRules.Generation] = (int)kind;
            row[PayloadRules.Link] = slot;
            row.NativeTags[PayloadRules.Value] = value; // A health delta may be negative.
        }

        // Recruit can be called on Bob's minion before its controller changes.
        public static int Add(Controller c, IPlayable card)
        {
            if (card == null || card.Game != c.Game) return 0;
            int slot = AddCard(c, card.Card);
            if (slot > 0) card[RunSlot] = slot;
            return slot;
        }

        internal static int AddCard(Controller c, Card card)
        {
            var header = Header(c);
            if (header == null || card == null) return 0;
            int slot = checked(header[PayloadRules.Value] + 1);
            Append(c, DeckEditKind.AddCard, slot, card.AssetId);
            header[PayloadRules.Value] = slot;
            return slot;
        }

        public static bool Remove(Controller c, IPlayable card)
        {
            int slot = Slot(card);
            if (slot <= 0 || !HasRunDeck(c) || card.Game != c.Game) return false;
            Append(c, DeckEditKind.RemoveCard, slot, card.Card.AssetId);
            card[RunSlot] = 0;
            return true;
        }

        private static bool TryEnchantment(string id, out Card card) =>
            Cards.TryGetById(id, out card) && card.Type == CardType.ENCHANTMENT;

        /// <summary>Records the permanent enchantment. The card script applies its current-battle effect.</summary>
        public static bool AddEnchantment(Controller c, IPlayable card, string enchantmentId)
        {
            int slot = Slot(card);
            if (slot <= 0 || !HasRunDeck(c) || card.Game != c.Game || !TryEnchantment(enchantmentId, out var enchantment))
                return false;
            Append(c, DeckEditKind.AddEnchantment, slot, enchantment.AssetId);
            return true;
        }

        /// <summary>Saved enchantments followed by this battle's additions, including repeated stacks.</summary>
        public static IReadOnlyList<string> EnchantmentsOf(Controller c, IPlayable card)
        {
            int slot = Slot(card);
            if (slot <= 0 || !HasRunDeck(c) || card.Game != c.Game) return Array.Empty<string>();
            return PayloadRules.Entries(c, SavedEnchantKey)
                .Concat(PayloadRules.Entries(c, EditKey).Where(e => e[PayloadRules.Generation] == (int)DeckEditKind.AddEnchantment))
                .Where(e => e[PayloadRules.Link] == slot).Select(e => Cards.FromAssetId(e[PayloadRules.Value]).Id).ToArray();
        }

        public static void AddStartingHealth(Controller c, int amount)
        {
            if (amount != 0 && HasRunDeck(c)) Append(c, DeckEditKind.AddStartingHealth, 0, amount);
        }

        /// <summary>The run's Hero Power from the next game on (Stolen Titan Secrets, Explorer Retraining).</summary>
        public static bool SetHeroPower(Controller c, Card heroPower)
        {
            if (heroPower?.Type != CardType.HERO_POWER || !HasRunDeck(c)) return false;
            Append(c, DeckEditKind.SetHeroPower, 0, heroPower.AssetId);
            return true;
        }

        /// <summary>Damage the chapter's Plague Lord takes when it is fought ("Gnomebliterator"); whoever cast it, the run is the
        /// first player's.</summary>
        public static void AddPlagueLordDamage(Game game, int amount)
        {
            if (amount > 0 && HasRunDeck(game.Player1)) Append(game.Player1, DeckEditKind.PlagueLordDamage, 0, amount);
        }

        /// <summary>A bonus for the next boss fight only, named by the card that grants it (Tea Time).</summary>
        public static bool AddNextBossBonus(Controller c, Card card)
        {
            if (card == null || !HasRunDeck(c)) return false;
            Append(c, DeckEditKind.NextBossBonus, 0, card.AssetId);
            return true;
        }

        /// <summary>The player leaves this fight for a tavern (the Hearthstone treasure): the opponent's Health now is kept for the run.</summary>
        public static bool EscapeToTavern(Controller c)
        {
            if (!HasRunDeck(c) || PayloadRules.Entries(c, EditKey).Any(e => e[PayloadRules.Generation] == (int)DeckEditKind.EscapeToTavern)) return false;
            Append(c, DeckEditKind.EscapeToTavern, 0, c.Opponent.Hero.Health);
            return true;
        }

        internal static IReadOnlyList<DeckEdit> Collect(Controller c) =>
            PayloadRules.Entries(c, EditKey).Select(row =>
            {
                var kind = (DeckEditKind)row[PayloadRules.Generation];
                int value = row.NativeTags[PayloadRules.Value];
                bool amount = kind == DeckEditKind.AddStartingHealth || kind == DeckEditKind.PlagueLordDamage || kind == DeckEditKind.EscapeToTavern;
                return new DeckEdit { Kind = kind, Slot = row[PayloadRules.Link],
                    CardId = amount ? null : Cards.FromAssetId(value).Id,
                    Amount = amount ? value : 0 };
            }).ToArray();
    }
}
