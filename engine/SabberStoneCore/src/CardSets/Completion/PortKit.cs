// SPDX-License-Identifier: AGPL-3.0-only
// Shared card effect helpers adapted from OpenHS Server (Renovice).
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Tasks;
using SabberStoneCore.Triggers;
using SabberStoneCore.src.Loader;
using System.Collections.Generic;
using System.Linq;
using System;

namespace SabberStoneCore.CardSets.Completion
{
    internal static class PortKit
    {
        internal static int V(string card, string name, int value) => value;

        internal static void AddToHand(Controller c, Card card)
        {
            if (!c.HandZone.IsFull) Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, card));
        }

        internal static IPlayable DrawOne(Game g, Controller c, Func<IPlayable, bool> where) =>
            new EffectContext(g, c.Id, 0).DrawWhere(where);

        internal static void EffectAttack(Game g, ICharacter attacker, ICharacter defender)
        {
            if (attacker == null || defender == null || attacker.Zone?.Type != SabberStoneCore.Enums.Zone.PLAY) return;
            new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, attacker.Controller, attacker, (IPlayable)defender);
        }

        internal static CardDef EngineOnly => new CardDef(new Power());

        internal static void Give(Game g, IEntity source, IPlayable target, string enchantment, int num1 = 0) =>
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantment), (IPlayable)source, target, num1, 0, 0);

        internal static void GiveAll(Game g, IEntity source, IEnumerable<IPlayable> targets, string enchantment)
        {
            foreach (IPlayable p in targets.ToList())
                Generic.AddEnchantmentBlock(g, Cards.FromId(enchantment), (IPlayable)source, p, 0, 0, 0);
        }

        internal static bool IsRaceCard(IPlayable p, Race race) => p is Minion m ? m.IsRace(race) : p?.Card.IsRace(race) == true;

        internal static CardDef OneTurn(params IEffect[] effects) => new CardDef(new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } });

        internal static List<Card> Pick(Game g, IEnumerable<Card> pool, int n)
        {
            var list = pool.ToList();
            var picks = new List<Card>();
            while (picks.Count < n && list.Count > 0)
            {
                Card c = list[g.Random.Next(list.Count)];
                list.Remove(c);
                picks.Add(c);
            }
            return picks;
        }

        internal static Card RandomBoardMinion(Game g, int cost, Func<Card, bool> where)
        {
            if (!MatchRandomPool.For(g, PoolDestination.Summon).TryMinionsOfCost(cost, out var all)) return null;
            Card self = GeneratingCard(g);
            var pool = all.Where(card => (self == null || !card.IsSameCardAs(self)) && where(card)).ToList();
            return pool.Count > 0 ? pool[g.Random.Next(pool.Count)] : null;
        }

        internal static Card RandomCard(Game g, Func<Card, bool> where)
        {
            Card self = GeneratingCard(g);
            return Pick(g, MatchRandomPool.For(g, PoolDestination.Hand, g.CurrentEventData?.EventSource).All.Where(card => (self == null || !card.IsSameCardAs(self)) && where(card)), 1).FirstOrDefault();
        }

        internal static void Summon(Game g, Controller c, Card card, IEntity source, int position = -1)
        {
            if (card != null && !c.BoardZone.IsFull)
                Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(c, card), position, source);
        }

        internal static readonly Dictionary<PlayReq, int> TargetAny =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } };

        internal static readonly Dictionary<PlayReq, int> TargetMinion =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };

        internal static void TriggerDeathrattleOf(Game g, Controller c, IPlayable card)
        {
            if (card is Minion minion && !minion.IsSilenced && card.Card.Power?.DeathrattleTask != null)
            {
                // (queued: the running effect's queue resolves it; processing the queue here re-enters the running task)
                minion.ActivateTask(PowerActivation.DEATHRATTLE, fromDeath: false);
            }
        }

        internal static Card GeneratingCard(Game g) => g.CurrentEventData?.EventSource?.Card;

        internal static Dictionary<string, CardDef> Adapt(Dictionary<string, CardDef> cards)
        {
            foreach (CardDef def in cards.Values)
            {
                Trigger trigger = def.Power?.Trigger;
                if (trigger != null && trigger.Type == TriggerType.DRAW && trigger.TriggerActivation == TriggerActivation.DECK
                    && trigger.TriggerSource == TriggerSource.SELF)
                    trigger.TriggerActivation = TriggerActivation.HAND;
            }
            return cards;
        }

        internal static readonly Dictionary<PlayReq, int> BattlecryMinion =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };

        internal static List<Minion> PickMinions(Game g, IEnumerable<Minion> from, int n)
        {
            var pool = from.Where(m => !m.Untouchable).ToList();
            var picked = new List<Minion>();
            while (picked.Count < n && pool.Count > 0)
            {
                Minion m = pool[g.Random.Next(pool.Count)];
                pool.Remove(m);
                picked.Add(m);
            }
            return picked;
        }

        internal static IEnumerable<PlayHistoryEntry> SpellsCast(Controller c) => c.PlayHistory.Where(h => h.SourceCard?.Type == CardType.SPELL);

        internal static void LoseDurability(IEntity source)
        {
            if (source is Weapon w && w.Controller?.Hero?.Weapon?.Id == w.Id) w.Damage += 1; // equipped (the hero holds it: no zone)
        }

        internal static bool IsMinionCard(IPlayable p) => p is Minion;

        internal static List<IPlayable> DiedThisGame(Controller c)
        {
            var dead = new List<IPlayable>();
            foreach (var death in c.Game.HistoryFacts.Query.Deaths())
                if (death.ControllerId == c.Id && c.Game.IdEntityDic.TryGetValue(death.EntityId, out IPlayable p))
                    dead.Add(p);
            return dead;
        }

        internal static int PlayedCost(IPlayable p) => p == null ? 0 : p.Game.HistoryFacts.Query.LatestPlay(p.Id)?.PaidCost ?? p.Cost;

        internal static bool StartedInDeck(IPlayable p) => p.Game.HistoryFacts.Query.StartedInDeck(p.Id, p.Controller.Id);

        internal static void CastAsEffect(Game g, Controller c, IEntity source, Spell spell, bool enemiesIfPossible = false,
            TaskStack stack = null)
        {
            var ctx = new EffectContext(g, c.Id, source.Id, stack: stack);
            int? target = null;
            if (spell.Card.TargetingType != TargetingType.None)
            {
                if (enemiesIfPossible)
                {
                    var enemies = c.Opponent.BoardZone.Cast<ICharacter>().Append(c.Opponent.Hero).Select(x => x.Id).ToList();
                    target = ctx.RandomLegalTarget(spell.Id, enemies);
                }
                target ??= ctx.RandomLegalTarget(spell.Id);
                if (!target.HasValue)
                {
                    if (spell.Zone == null || spell.Zone.Type != Zone.GRAVEYARD) c.GraveyardZone.Add(spell.Zone != null ? spell.Zone.Remove(spell) : spell);
                    return;
                }
            }
            ctx.CastSpell(spell.Id, HistoryCastKind.Effect, target);
        }

        internal static void CastCopy(Game g, Controller c, IEntity source, Card card, bool enemiesIfPossible = false, TaskStack stack = null)
        {
            var spell = (Spell)Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id });
            CastAsEffect(g, c, source, spell, enemiesIfPossible, stack);
        }
    }
}
