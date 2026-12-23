using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    /// <summary>
    /// Duels (Wizard Duels, <c>PVPDR_*</c>) card modules.
    /// None are collectible, and all stay out of Standard/Wild/legacy random pools.
    /// </summary>
    public static class DuelsCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            Duels.DuelsHeroesBatch1.Apply(register);
            Duels.DuelsHeroesBatch2.Apply(register);
            Duels.DuelsPassives.Apply(register);
            Duels.DuelsActives.Apply(register);
            Duels.DuelsSeason1Heroes.Apply(register);
            Duels.DuelsSeason1Treasures.Apply(register);
        }

        internal static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }

        internal static void Enchant(Card card, params IEffect[] effects)
        {
            card.Power = new Power { Enchant = new Enchant(effects) };
            Plain(card);
        }

        internal static void OneTurnEnchant(Card card, params IEffect[] effects)
        {
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } };
            Plain(card);
        }

        internal static int Pick(Game game, int count)
        {
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }

        internal static T PickOne<T>(Game game, IList<T> items) where T : class =>
            items == null || items.Count == 0 ? null : items.Count == 1 ? items[0] : items[Pick(game, items.Count)];

        internal static IPlayable AddToHand(Controller c, Card card, IEntity source)
        {
            if (card == null || c.HandZone.IsFull) return null;
            var entity = Entity.FromCard(c, card, new EntityData {
                { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
            });
            Generic.AddHandPhase(c, entity);
            return entity;
        }

        internal static Minion Summon(Controller c, Card card, IEntity source, int position = -1)
        {
            if (card == null || c.BoardZone.IsFull) return null;
            var minion = Entity.FromCard(c, card, new EntityData {
                { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
            }) as Minion;
            if (minion == null) return null;
            Generic.SummonBlock(c.Game, minion, position < 0 ? c.BoardZone.SlotCount : position, source);
            return minion;
        }

        internal static List<Card> RandomPool(Game game, Func<Card, bool> predicate) =>
            Cards.All.Where(c => c != null && c.Collectible && c.Implemented && !c.HideStat
                && !c.Id.StartsWith("CORE_", StringComparison.Ordinal)
                && predicate(c)).ToList();

        internal static void ApplyEnchant(Game g, string enchantId, IEntity source, IEntity target)
        {
            if (target == null) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), source as IPlayable, target);
        }

        internal static int ScriptCount(IEntity source, int fallback = 1)
        {
            int n = source is IPlayable p ? p[GameTag.TAG_SCRIPT_DATA_NUM_1] : 0;
            return n > 0 ? n : fallback;
        }
    }
}
