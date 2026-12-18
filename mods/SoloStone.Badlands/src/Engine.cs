using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.Badlands
{
    /// <summary>Narrow adapters over the installed engine (internal members through reflection, C# 5 only).</summary>
    internal static class Engine
    {
        private static readonly MethodInfo Process = typeof(ISimpleTask).GetMethod("Process");
        private static readonly PropertyInfo RandomProperty = typeof(Game).GetProperty("Random", Expansion.Any);
        private static readonly MethodInfo RecordRandom = typeof(Game).GetMethod("OnRandomHappened", Expansion.Any);
        private static readonly PropertyInfo EventData = typeof(Game).GetProperty("CurrentEventData", Expansion.Any);
        private static readonly System.Type Effects = typeof(Enchant).Assembly.GetType("SabberStoneCore.Enchants.Effects", true);
        private static readonly MethodInfo AddEnchantment = typeof(Generic).GetMethod("AddEnchantmentBlock", Expansion.Any);

        internal static CustomTask Do(Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            return new CustomTask((game, owner, source, target, stack) => effect(game, owner, source as IPlayable, target));
        }

        internal static void Run(ISimpleTask task, Game game, Controller owner, IEntity source, IPlayable target = null, TaskStack stack = null)
        {
            var simple = task as SimpleTask;
            if (simple != null) simple.ResetState();
            Process.Invoke(task, new object[] { game, owner, source, target, stack });
        }

        // ---------- randomness (recorded, so AI/search copies and replays stay deterministic) ----------
        internal static int Next(Game game, int size)
        {
            if (size <= 1) return 0;
            object random = RandomProperty.GetValue(game, null);
            if (RecordRandom != null) RecordRandom.Invoke(game, new object[] { true });
            return (int)random.GetType().GetMethod("Next", new[] { typeof(int) }).Invoke(random, new object[] { size });
        }

        internal static bool Chance(Game game) { return Next(game, 2) == 0; }

        internal static T Pick<T>(Game game, IEnumerable<T> input) where T : class
        {
            var choices = input.ToArray();
            return choices.Length == 0 ? null : choices[Next(game, choices.Length)];
        }

        internal static List<T> Sample<T>(Game game, IEnumerable<T> input, int count) where T : class
        {
            var pool = input.ToList();
            var result = new List<T>();
            while (pool.Count > 0 && result.Count < count)
            {
                int i = Next(game, pool.Count);
                result.Add(pool[i]);
                pool.RemoveAt(i);
            }
            return result;
        }

        // ---------- entity creation and movement ----------
        internal static IPlayable Create(Controller owner, Card card, IZone zone = null, IDictionary<GameTag, int> data = null)
        {
            int id = -1, position = -1;
            IEntity creator = null;
            return Entity.FromCard(ref owner, ref card, data, ref zone, ref id, ref position, ref creator);
        }

        private static readonly System.Type EntityDataType = typeof(Entity).Assembly.GetType("SabberStoneCore.Model.Entities.EntityData", true);

        /// <summary>The engine's own preset-tag container (a plain Dictionary loses CONTROLLER, see the Duels 0.30 lesson).</summary>
        internal static IDictionary<GameTag, int> Data(GameTag tag, int value)
        {
            var data = (IDictionary<GameTag, int>)Activator.CreateInstance(EntityDataType, true);
            data[tag] = value;
            return data;
        }

        internal static IPlayable Hand(Controller owner, Card card, IPlayable source = null, bool golden = false)
        {
            if (card == null || owner.HandZone.IsFull) return null;
            // Golden: PREMIUM is part of the creation tags (EntityData, never a plain Dictionary), so the client's FULL_ENTITY
            // row already describes a golden card.
            var created = Create(owner, card, null, golden ? Data(GameTag.PREMIUM, 1) : null);
            if (source != null) created[GameTag.CREATOR] = source.Id;
            Generic.AddHandPhase(owner, created);
            return created;
        }

        internal static IPlayable Hand(Controller owner, string id, IPlayable source = null) { return Hand(owner, Cards.FromId(id), source); }

        internal static Minion Summon(Controller owner, Card card, IPlayable source, Action<Minion> initialize = null, int position = -1)
        {
            if (card == null || owner.BoardZone.IsFull || owner.Game.State == State.COMPLETE) return null;
            var minion = Create(owner, card) as Minion;
            if (minion == null) return null;
            if (initialize != null) initialize(minion);
            Generic.SummonBlock(owner.Game, minion, position, source);
            return minion;
        }

        internal static Minion Summon(Controller owner, string id, IPlayable source, Action<Minion> initialize = null)
        {
            return Summon(owner, Cards.FromId(id), source, initialize);
        }

        internal static int Summon(Controller owner, string id, IPlayable source, int count)
        {
            int made = 0;
            for (int i = 0; i < count && !owner.BoardZone.IsFull; i++) if (Summon(owner, id, source) != null) made++;
            return made;
        }

        /// <summary>A hand/deck/board entity becomes its own board copy (Generic.Copy keeps enchantments).</summary>
        internal static IPlayable CopyTo(Controller owner, IPlayable creator, IPlayable original, Zone zone, Action<IPlayable> initialize = null)
        {
            if (original == null) return null;
            if (zone == Zone.PLAY && owner.BoardZone.IsFull) return null;
            if (zone == Zone.HAND && owner.HandZone.IsFull) return null;
            IEntity source = creator;
            return Generic.Copy(ref owner, ref source, ref original, zone, false, initialize, -1,
                zone == Zone.PLAY && original.Zone == original.Controller.BoardZone);
        }

        internal static bool Shuffle(Controller owner, IPlayable source, Card card)
        {
            return Generic.ShuffleIntoDeck(owner, source, Create(owner, card));
        }

        /// <summary>Puts a new card at the bottom of the deck (index 0 is the bottom; draws take the top).</summary>
        internal static IPlayable Bottom(Controller owner, Card card, IPlayable source)
        {
            if (owner.DeckZone.IsFull) return null;
            var created = Create(owner, card);
            if (source != null) created[GameTag.CREATOR] = source.Id;
            owner.DeckZone.Add(created, 0);
            return created;
        }

        internal static IPlayable[] BottomCards(Controller owner, int count)
        {
            var deck = owner.DeckZone;
            var list = new List<IPlayable>();
            for (int i = 0; i < deck.Count && list.Count < count; i++) list.Add(deck[i]);
            return list.ToArray();
        }

        internal static void Draw(Controller owner, int count = 1)
        {
            for (int i = 0; i < count && owner.Game.State != State.COMPLETE; i++) Generic.Draw(owner);
        }

        internal static IPlayable DrawWhere(Controller owner, Func<IPlayable, bool> filter)
        {
            var card = Pick(owner.Game, owner.DeckZone.Where(filter));
            if (card != null) return Generic.Draw(owner, card);
            return null;
        }

        internal static void Destroy(IPlayable card)
        {
            if (card == null) return;
            var minion = card as Minion;
            if (minion != null && minion.Zone == minion.Controller.BoardZone) { minion.Destroy(); return; }
            var weapon = card as Weapon;
            if (weapon != null && weapon.Zone != null && weapon.Zone.Type == Zone.PLAY) { weapon.Destroy(); return; }
            var owner = card.Controller;
            if (card.Zone == owner.HandZone) { Generic.DiscardBlock(owner, card); return; }
            if (card.Zone == owner.DeckZone)
            {
                owner.DeckZone.Remove(card);
                owner.GraveyardZone.Add(card);
                Hooks.OnDestroyedInDeck(card);
            }
        }

        // ---------- board queries ----------
        internal static bool Live(Minion minion)
        {
            return minion != null && !minion.IsDead && !minion.ToBeDestroyed && !minion.Untouchable && minion.Zone == minion.Controller.BoardZone;
        }

        internal static Minion[] Board(Controller owner) { return owner.BoardZone.Where(Live).ToArray(); }

        internal static ICharacter[] Characters(Controller owner)
        {
            return Board(owner).Cast<ICharacter>().Concat(new[] { (ICharacter)owner.Hero }).Where(c => !c.IsDead).ToArray();
        }

        internal static Minion[] Neighbors(Minion minion)
        {
            var board = minion.Controller.BoardZone;
            var result = new List<Minion>();
            int pos = minion.ZonePosition;
            for (int i = 0; i < board.Count; i++)
            {
                var m = board[i];
                if ((m.ZonePosition == pos - 1 || m.ZonePosition == pos + 1) && Live(m)) result.Add(m);
            }
            return result.ToArray();
        }

        // ---------- pools ----------
        /// <summary>The match's own random pool. Badlands collectibles are added only for Badlands effects (spec: they
        /// never enter other cards' pools). Non-collectible cards and Excavate treasures are never added.</summary>
        internal static Card[] Pool(Game game, Func<Card, bool> filter, bool includeBadlands = true)
        {
            IEnumerable<Card> baseline = Cards.RandomPool(game).All.Where(c => c.Implemented && c.Collectible);
            if (includeBadlands && Expansion.Active != null)
                baseline = baseline.Concat(Expansion.Active.Collectible.Select(r => Cards.FromId(r.Id))
                    .Where(c => c.Implemented && c.Type != CardType.HERO));
            return baseline.Where(c => c[Excavate.TreasureTag] == 0 && filter(c))
                .GroupBy(c => c.Id).Select(g => g.First()).ToArray();
        }

        internal static bool OtherClass(Card card, Controller owner)
        {
            if (card.Class == CardClass.NEUTRAL || card.Class == CardClass.INVALID) return false;
            return !CardClassRules.IsAllowedInDeck(card, owner.HeroClass);
        }

        internal static bool OwnClass(Card card, Controller owner)
        {
            return card.Class == CardClass.NEUTRAL || CardClassRules.IsAllowedInDeck(card, owner.HeroClass);
        }

        internal static Card[] Offer(Game game, IEnumerable<Card> candidates, int count = 3)
        {
            return Sample(game, candidates.GroupBy(c => c.Id).Select(g => g.First()), count).ToArray();
        }

        internal static void GiveRandom(Controller owner, Func<Card, bool> filter, int count, IPlayable source)
        {
            var pool = Pool(owner.Game, filter);
            for (int i = 0; i < count && !owner.HandZone.IsFull; i++) Hand(owner, Pick(owner.Game, pool), source);
        }

        // ---------- stats, keywords, cost ----------
        internal static IEffect Fx(string name, int value)
        {
            return (IEffect)Effects.GetMethod(name, Expansion.Any, null, new[] { typeof(int) }, null).Invoke(null, new object[] { value });
        }

        internal static void Stats(IPlayable target, int attack, int health)
        {
            if (target == null) return;
            if (attack != 0) Fx("Attack_N", attack).ApplyTo(target);
            if (health != 0) Fx("Health_N", health).ApplyTo(target);
        }

        internal static void SetStats(IPlayable target, int attack, int health)
        {
            if (target == null) return;
            Fx("SetAttack", attack).ApplyTo(target);
            Fx("SetMaxHealth", health).ApplyTo(target);
            var character = target as ICharacter;
            if (character != null) character.Damage = 0;
        }

        /// <summary>Attaches an exported enchantment (visible on the wire) whose definition carries fixed effects.</summary>
        internal static void Enchant(IPlayable source, IEntity target, string enchantmentId)
        {
            if (target == null) return;
            var card = Cards.FromId(enchantmentId);
            AddEnchantment.Invoke(null, new object[] { source.Game, card, source, target, -1, -1, 0 });
        }

        internal static void Cost(IPlayable target, int amount, bool set = false)
        {
            var playable = target as Playable;
            if (playable != null) CostRules.AddModifier(playable, set ? EffectOperator.SET : EffectOperator.ADD, amount, null);
        }

        internal static void Taunt(Minion m) { if (m != null) m[GameTag.TAUNT] = 1; }
        internal static void DivineShield(Minion m) { if (m != null) m.HasDivineShield = true; }
        internal static void Lifesteal(IPlayable m) { if (m != null) m[GameTag.LIFESTEAL] = 1; }
        internal static void Reborn(Minion m) { if (m != null) { m[GameTag.REBORN] = 1; m[GameTag.HAS_BEEN_REBORN] = 0; } }

        internal static void Rush(Minion m)
        {
            if (m == null) return;
            m.IsRush = true;
            if (m.NumAttacksThisTurn == 0 && m.Game.CurrentPlayer == m.Controller)
            {
                m.AttackableByRush = true;
                if (!m.Game.RushMinions.Contains(m.Id)) m.Game.RushMinions.Add(m.Id);
                m.IsExhausted = false;
            }
        }

        internal static void ImmuneThisTurn(IPlayable source, ICharacter target, string enchantmentId)
        {
            if (target == null) return;
            Enchant(source, target, enchantmentId);
        }

        // ---------- damage / healing ----------
        internal static void Damage(IPlayable source, ICharacter target, int amount, bool spell = false)
        {
            if (target == null || target.IsDead || amount <= 0) return;
            Generic.DamageCharFunc(source, target, spell ? SpellDamageRules.Amount(source, amount) : amount, false);
        }

        internal static int SpellAmount(IPlayable source, int amount) { return SpellDamageRules.Amount(source, amount); }

        internal static void Settle(Game game) { game.DeathProcessingAndAuraUpdate(); }

        internal static void Heal(IPlayable source, ICharacter target, int amount)
        {
            if (target != null && amount > 0) HealingRules.Heal(source, new[] { target }, amount);
        }

        internal static int HealAmount(IPlayable source, int amount) { return HealingRules.Amount(source, amount); }

        internal static void Armor(IPlayable source, Controller owner, int amount) { owner.Hero.GainArmor(source, amount); }

        internal static void Freeze(ICharacter target) { if (target != null && !target.IsDead) target.IsFrozen = true; }

        // ---------- events ----------
        internal static IPlayable EventSource(Game game)
        {
            object data = EventData.GetValue(game, null);
            return data == null ? null : data.GetType().GetProperty("EventSource", Expansion.Any).GetValue(data, null) as IPlayable;
        }

        internal static IPlayable EventTarget(Game game)
        {
            object data = EventData.GetValue(game, null);
            return data == null ? null : data.GetType().GetProperty("EventTarget", Expansion.Any).GetValue(data, null) as IPlayable;
        }

        internal static int EventAmount(Game game)
        {
            object data = EventData.GetValue(game, null);
            return data == null ? 0 : (int)data.GetType().GetProperty("EventNumber", Expansion.Any).GetValue(data, null);
        }

        internal static void ReplaceIdentity(IPlayable source, Card definition)
        {
            source.Card = definition;
            if (source.Game.History)
            {
                var snapshot = PowerHistoryBuilder.ShowEntity(source).Entity;
                source.Game.PowerHistory.Add(new PowerHistoryChangeEntity { CardId = definition.Id, Entity = snapshot });
            }
        }

        internal static void SetOverload(Card card, int amount)
        {
            typeof(Card).GetProperty("Overload", Expansion.Any).SetValue(card, amount, null);
            typeof(Card).GetProperty("HasOverload", Expansion.Any).SetValue(card, true, null);
            card.Tags[GameTag.OVERLOAD] = amount;
        }

        internal static Card FirstCard(params string[] ids)
        {
            foreach (var id in ids) { try { var c = Cards.FromId(id); if (c != null) return c; } catch (KeyNotFoundException) { } }
            throw new KeyNotFoundException(string.Join("/", ids));
        }

        /// <summary>Collectible, implemented Titans (tag 2772), whichever plugin registered them.</summary>
        internal static Card[] Titans()
        {
            return Cards.All.Where(x => x.Collectible && x.Implemented && x[(GameTag)2772] != 0 && x.Type == CardType.MINION)
                .GroupBy(x => x.Id).Select(x => x.First()).OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        }

        internal static bool OnBoard(IPlayable p) { return p != null && p.Zone == p.Controller.BoardZone; }
        internal static bool InHand(IPlayable p) { return p != null && p.Zone == p.Controller.HandZone; }
        internal static bool IsRace(Card card, Race race) { return card.IsRace(race); }
        internal static bool IsRace(IPlayable p, Race race) { return p != null && p.Card.IsRace(race); }
        internal static bool HasRace(Card card) { return card.Type == CardType.MINION && card.Races.Any(r => r != Race.INVALID && r != Race.BLANK); }
    }
}
