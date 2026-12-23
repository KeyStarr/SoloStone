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

        internal static List<T> PickDistinct<T>(Game game, IList<T> items, int count) where T : class
        {
            var result = new List<T>();
            if (items == null || items.Count == 0 || count <= 0) return result;
            var pool = new List<T>(items);
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int idx = pool.Count == 1 ? 0 : Pick(game, pool.Count);
                result.Add(pool[idx]);
                pool.RemoveAt(idx);
            }
            return result;
        }

        internal static Triggers.Trigger OneTurnTrigger(Triggers.Trigger activeTrigger) =>
            new Triggers.MultiTrigger(
                activeTrigger,
                new Triggers.Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new Tasks.SimpleTasks.CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment ench) ench.Remove();
                    })
                });

        internal static void ReplayCard(Game g, Controller c, IEntity source, Card cardDef)
        {
            if (cardDef == null || g.State == State.COMPLETE) return;
            int prevAuto = c[Generic.AutomaticDecisionTag];
            c[Generic.AutomaticDecisionTag] = 1;
            try
            {
                if (cardDef.Type == CardType.SPELL)
                {
                    var spell = (Spell)Entity.FromCard(c, cardDef, new EntityData {
                        { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
                    });
                    var target = spell.GetRandomValidTarget();
                    Generic.CastAutomaticSpell(c, g, spell, target, 0);
                }
                else if (cardDef.Type == CardType.MINION && !c.BoardZone.IsFull)
                {
                    var minion = (Minion)Entity.FromCard(c, cardDef, new EntityData {
                        { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
                    });
                    var target = minion.GetRandomValidTarget();
                    Generic.PlayMinion.Invoke(c, g, minion, target, c.BoardZone.SlotCount, 0);
                }
                else if (cardDef.Type == CardType.WEAPON)
                {
                    var weapon = (Weapon)Entity.FromCard(c, cardDef, new EntityData {
                        { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
                    });
                    var target = weapon.GetRandomValidTarget();
                    Generic.PlayWeapon.Invoke(c, g, weapon, target, 0);
                }
            }
            finally
            {
                c[Generic.AutomaticDecisionTag] = prevAuto;
            }
        }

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
