// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Shared rules for Rumble Run Shrines (<c>GameTag.SHRINE == 1</c>): death-to-dormant respawn,
    /// turn-start countdown and revival, active Shrine Upgrade attachment, and bounce/silence/control/transform protection.
    /// </summary>
    public static class ShrineRules
    {
        private static readonly Dictionary<string, string> ShrineToDormantMap =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private static readonly Dictionary<string, string> DormantToShrineMap =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private static readonly List<(string PlayerEnchant, string ShrineEnchant)> UpgradeAttachments =
            new List<(string PlayerEnchant, string ShrineEnchant)>();

        private static readonly List<string> FastReviveIds = new List<string>();
        private static readonly List<string> EnemyHealConversionIds = new List<string>();
        private static readonly List<string> DoubleArmorIds = new List<string>();
        private static readonly List<string> TripleBattlecryIds = new List<string>();
        private static readonly Dictionary<string, int> DormantEffectIndexIds = new Dictionary<string, int>(StringComparer.Ordinal);
        private static HashSet<int> fastReviveIdentities;
        private static HashSet<int> enemyHealConversionIdentities;
        private static HashSet<int> doubleArmorIdentities;
        private static HashSet<int> tripleBattlecryIdentities;
        private static Dictionary<int, int> dormantEffectIndices;

        private static void EnsureRegistered()
        {
            if (ShrineToDormantMap.Count == 0)
                _ = Cards.All;
        }

        private static bool MatchesRegistered(List<string> ids, ref HashSet<int> cache, Card card)
        {
            if (card == null) return false;
            EnsureRegistered();
            if (cache == null)
            {
                var set = new HashSet<int>();
                foreach (string id in ids)
                    if (Cards.TryFromId(id, out var resolved))
                        set.Add(resolved.Identity);
                cache = set;
            }
            return cache.Contains(card.Identity);
        }

        public static void RegisterShrinePairs(IEnumerable<(string Shrine, string Dormant)> pairs)
        {
            foreach (var (shrine, dormant) in pairs)
            {
                ShrineToDormantMap[shrine] = dormant;
                DormantToShrineMap[dormant] = shrine;
            }
        }

        public static void RegisterUpgradeAttachments(IEnumerable<(string PlayerEnchant, string ShrineEnchant)> attachments)
        {
            foreach (var pair in attachments)
                if (!UpgradeAttachments.Contains(pair))
                    UpgradeAttachments.Add(pair);
        }

        public static void RegisterFastReviveEnchant(string enchantId) { FastReviveIds.Add(enchantId); fastReviveIdentities = null; }
        public static void RegisterEnemyHealConversionEnchant(string enchantId) { EnemyHealConversionIds.Add(enchantId); enemyHealConversionIdentities = null; }
        public static void RegisterDoubleArmorCard(string cardId) { DoubleArmorIds.Add(cardId); doubleArmorIdentities = null; }
        public static void RegisterTripleBattlecryCard(string cardId) { TripleBattlecryIds.Add(cardId); tripleBattlecryIdentities = null; }
        public static void RegisterDormantEffectIndex(string shrineId, int effectIndex) { DormantEffectIndexIds[shrineId] = effectIndex; dormantEffectIndices = null; }

        private static int DormantEffectIndex(Card card)
        {
            if (card == null) return 0;
            EnsureRegistered();
            if (dormantEffectIndices == null)
            {
                var map = new Dictionary<int, int>();
                foreach (var pair in DormantEffectIndexIds)
                    if (Cards.TryFromId(pair.Key, out var resolved))
                        map[resolved.Identity] = pair.Value;
                dormantEffectIndices = map;
            }
            return dormantEffectIndices.TryGetValue(card.Identity, out int index) ? index : 0;
        }

        public static IReadOnlyDictionary<string, string> ShrineToDormant { get { EnsureRegistered(); return ShrineToDormantMap; } }
        public static IReadOnlyDictionary<string, string> DormantToShrine { get { EnsureRegistered(); return DormantToShrineMap; } }

        public static bool IsShrine(IEntity entity)
        {
            if (!(entity is Minion m)) return false;
            if (m.Card[GameTag.SHRINE] == 1) return true;
            EnsureRegistered();
            return ShrineToDormantMap.ContainsKey(m.Card.Id);
        }

        public static bool IsShrineCard(Card card)
        {
            if (card == null) return false;
            if (card[GameTag.SHRINE] == 1) return true;
            EnsureRegistered();
            return ShrineToDormantMap.ContainsKey(card.Id);
        }

        public static bool IsDormantShrine(IEntity entity)
        {
            if (!(entity is Minion m)) return false;
            EnsureRegistered();
            return DormantToShrineMap.ContainsKey(m.Card.Id);
        }

        public static string DormantIdFor(string shrineId)
        {
            if (shrineId == null) return null;
            EnsureRegistered();
            return ShrineToDormantMap.TryGetValue(shrineId, out var dormant) ? dormant : null;
        }

        public static string ShrineIdFor(string dormantId)
        {
            if (dormantId == null) return null;
            EnsureRegistered();
            return DormantToShrineMap.TryGetValue(dormantId, out var shrine) ? shrine : null;
        }

        public static int ReviveTurns(Controller owner) =>
            owner?.AppliedEnchantments?.Any(e => MatchesRegistered(FastReviveIds, ref fastReviveIdentities, e.Card)) == true ? 2 : 3;

        public static bool HasEnemyHealConversion(Controller owner) =>
            owner?.AppliedEnchantments?.Any(e => MatchesRegistered(EnemyHealConversionIds, ref enemyHealConversionIdentities, e.Card)) == true;

        public static int DoubleArmorMinionCount(Controller owner)
        {
            if (owner == null) return 0;
            int count = 0;
            foreach (var m in owner.BoardZone.Interactable)
                if (MatchesRegistered(DoubleArmorIds, ref doubleArmorIdentities, m.Card) && !m.IsSilenced && !m.IsDead && !m.ToBeDestroyed)
                    count++;
            return count;
        }

        public static bool HasTripleBattlecryMinion(Controller owner)
        {
            if (owner == null) return false;
            return owner.BoardZone.AnyInteractable(m =>
                MatchesRegistered(TripleBattlecryIds, ref tripleBattlecryIdentities, m.Card) && !m.IsSilenced && !m.IsDead && !m.ToBeDestroyed);
        }

        /// <summary>
        /// Spawns the dormant Shrine token (<c>TRLA_XXXt</c>) for each Shrine that died in the current Death Phase,
        /// after all Deathrattles have resolved.
        /// </summary>
        internal static void ResolveRespawns(Game game, Minion[] deadShrines)
        {
            if (deadShrines == null || deadShrines.Length == 0) return;
            foreach (Minion source in deadShrines)
            {
                Controller controller = source.Controller;
                string dormantId = DormantIdFor(source.Card.Id);
                if (dormantId == null || controller.BoardZone.IsFull) continue;
                if (!Cards.TryFromId(dormantId, out var dormantCard)) continue;

                int turns = ReviveTurns(controller);
                int position = Math.Min(source.LastBoardPosition, controller.BoardZone.SlotCount);

                if (game.History)
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, source.Id, "", -1, 0,
                        effectIndex: DormantEffectIndex(source.Card)));
                try
                {
                    var historyFrom = game.History ? (game.PowerHistory.Full.Count, game.PowerHistory.Last.Count) : default;
                    var dormant = (Minion)Entity.FromCard(in controller, dormantCard, new EntityData
                    {
                        [GameTag.DISPLAYED_CREATOR] = source.Id,
                        [GameTag.UNTOUCHABLE] = 1,
                        [GameTag.DORMANT_VISUAL] = 1,
                        [GameTag.HIDE_STATS] = 1,
                        [GameTag.SCORE_VALUE_1] = turns,
                        [GameTag.SCORE_VALUE_2] = turns,
                    });
                    controller.BoardZone.Add(dormant, position, applyEntrySetters: false);
                    if (game.History && !game.PowerHistory.PublishCreatedInPlay(dormant, historyFrom, source.Id))
                        game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(dormant, summonerId: source.Id));
                }
                finally
                {
                    if (game.History)
                        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
                }
            }
        }

        /// <summary>
        /// Called at the start of <paramref name="controller"/>'s turn alongside <see cref="DormantRules.TickControllerStart"/>.
        /// Decrements dormant Shrine countdowns and revives any reaching 0 back into their full-Health Shrine.
        /// </summary>
        internal static void TickControllerStart(Controller controller)
        {
            if (controller == null) return;
            var tokens = controller.BoardZone.Slots.OfType<Minion>().Where(IsDormantShrine).ToArray();
            if (tokens.Length == 0) return;

            var game = controller.Game;
            foreach (var token in tokens)
            {
                if (token.Zone != controller.BoardZone || token.Controller != controller) continue;
                int current = token[GameTag.SCORE_VALUE_1];
                int next = Math.Max(0, current - 1);
                token[GameTag.SCORE_VALUE_1] = next;
                if (next > 0) continue;

                string shrineId = ShrineIdFor(token.Card.Id);
                if (shrineId == null || !Cards.TryFromId(shrineId, out var shrineCard)) continue;

                if (game.History)
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, token.Id, "", -1, 0,
                        effectIndex: 1));
                try
                {
                    var revived = (Minion)Entity.FromCard(in controller, shrineCard, new EntityData
                    {
                        [GameTag.DISPLAYED_CREATOR] = token.Id,
                    });
                    controller.BoardZone.Replace(token, revived);
                    ApplyActiveUpgrades(revived);
                    game.AuraUpdate();
                }
                finally
                {
                    if (game.History)
                        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
                }
            }
        }

        /// <summary>
        /// Ensures any active player-level Shrine Upgrades (Sacred Ritual, Favor of the Gods, Fortified Spirit,
        /// Wrath of the Loas, Boon Reaper, Roaring Edifice, Windfall Blessing) are attached to <paramref name="shrine"/>.
        /// Safe to call repeatedly (idempotent per upgrade enchantment).
        /// </summary>
        public static void ApplyActiveUpgrades(Minion shrine)
        {
            if (shrine == null || !IsShrine(shrine) || shrine.Zone != shrine.Controller.BoardZone) return;
            EnsureRegistered();
            var owner = shrine.Controller;
            var playerEnchants = owner.AppliedEnchantments;
            if (playerEnchants == null || playerEnchants.Count == 0) return;

            foreach (var (playerEnchantId, shrineEnchantId) in UpgradeAttachments)
            {
                if (!Cards.TryFromId(playerEnchantId, out var playerEnchantCard)) continue;
                var grant = playerEnchants.FirstOrDefault(e => e.Card.IsSameCardAs(playerEnchantCard));
                if (grant == null) continue;
                if (!Cards.TryFromId(shrineEnchantId, out var enchantCard)) continue;
                if (shrine.AppliedEnchantments?.Any(e => e.Card.IsSameCardAs(enchantCard)) == true) continue;
                Generic.AddEnchantmentBlock(shrine.Game, enchantCard, grant.Creator ?? grant, shrine);
            }
        }

        /// <summary>Applies all active Shrine Upgrades to every active friendly Shrine currently on board.</summary>
        public static void ApplyActiveUpgradesToBoard(Controller owner)
        {
            if (owner == null) return;
            foreach (var minion in owner.BoardZone.ToArray())
                if (IsShrine(minion))
                    ApplyActiveUpgrades(minion);
        }

        /// <summary>
        /// Destroys a Shrine instead of letting Silence, Bounce, Deck-Shuffle, or Control-Transfer apply to it.
        /// Returns true if intercepted.
        /// </summary>
        internal static bool InterceptRemovalOrControl(IEntity entity)
        {
            if (!IsShrine(entity)) return false;
            var shrine = (Minion)entity;
            if (shrine.Zone == shrine.Controller.BoardZone)
                shrine.Destroy();
            return true;
        }
    }
}
