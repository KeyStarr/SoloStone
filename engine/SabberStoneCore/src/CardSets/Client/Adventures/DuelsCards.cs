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
            if (cardDef == null || g.State == State.COMPLETE || g.Resolution.HasSuspendedEffect) return;
            if (cardDef.Type == CardType.MINION && c.BoardZone.IsFull) return;
            var copy = Entity.FromCard(c, cardDef, new EntityData {
                { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
            });
            if (copy is IPlayable playable)
            {
                c.SetasideZone.Add(playable);
                AutoPlayRules.Play(playable, source, battlecry: true);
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

        // Duels Season 1 (patch 19.4, early 2021) legal sets and post-Season-1 LEGACY exclusions,
        // kept in lockstep with data/runs/duels/duels-s1-v1.json by tests/runs/DuelsPoolLeakChecks.cs.
        // Note: SCH_*, DMF_*, YOP_*, BT_*, and EX1_195..198 all set ExcludeFromLegacyRandomPools=true
        // to stay out of Standard legacy pools, so RandomPool scopes by Season 1 sets + denylist +
        // OfflinePoolPolicy instead of rejecting ExcludeFromLegacyRandomPools directly.
        internal static readonly HashSet<int> Season1LegalSets = new HashSet<int> {
            2, 3, 12, 21, 23, 1443, 1463, 1466, 1635
        };

        internal static readonly HashSet<string> Season1Denylist = new HashSet<string>(StringComparer.Ordinal) {
            "BG31_BOB",
            "CORE_EDR_004",
            "CS3_002", "CS3_003", "CS3_005", "CS3_008", "CS3_009", "CS3_012", "CS3_014", "CS3_016",
            "CS3_019", "CS3_021", "CS3_027", "CS3_029", "CS3_030",
            "GIFT_01", "GIFT_02", "GIFT_03", "GIFT_04", "GIFT_05", "GIFT_06",
            "GIFT_07", "GIFT_08", "GIFT_09", "GIFT_10", "GIFT_11", "GIFT_12",
            "LEG_CS3_001", "LEG_CS3_013", "LEG_CS3_015", "LEG_CS3_017", "LEG_CS3_028",
            "LEG_CS3_031", "LEG_CS3_032", "LEG_CS3_033", "LEG_CS3_034", "LEG_CS3_036", "LEG_CS3_037",
            "LEG_RLK_034", "LEG_RLK_039", "LEG_RLK_071", "LEG_RLK_077", "LEG_RLK_079", "LEG_RLK_082",
            "LEG_RLK_085", "LEG_RLK_101", "LEG_RLK_115", "LEG_RLK_125", "LEG_RLK_224", "LEG_RLK_226",
            "LEG_RLK_705", "LEG_RLK_710", "LEG_RLK_715", "LEG_RLK_744", "LEG_RLK_752", "LEG_RLK_753",
            "LEG_TTN_908",
            "TOY_100", "TOY_101", "TOY_102", "TOY_103",
            "WON_113", "WON_145"
        };

        internal static List<Card> RandomPool(Game game, Func<Card, bool> predicate, Controller controller = null)
        {
            var policy = OfflinePoolPolicy.Load();
            var unlocked = GenerationBans.Unlocked(controller);
            return Cards.All.Where(c => c != null && c.Collectible && c.Implemented && !c.HideStat
                && c.Type != CardType.HERO
                && !c.Id.StartsWith("CORE_", StringComparison.Ordinal)
                && policy.AllowsCard(c)
                && !GenerationBans.Banned(c, unlocked)
                && Season1LegalSets.Contains((int)c.Set)
                && !Season1Denylist.Contains(c.Id)
                && predicate(c)).ToList();
        }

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

        internal static int PlayedCost(IPlayable p) =>
            p == null ? 0 : p.Game.HistoryFacts.Query.LatestPlay(p.Id)?.PaidCost ?? p.Cost;
    }
}
