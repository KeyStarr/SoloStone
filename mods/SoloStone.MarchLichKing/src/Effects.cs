using System;
using Type = System.Type;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    internal delegate void CardEffect(Game game, Controller owner, IPlayable source, IPlayable target);

    internal static class Effects
    {
        private static readonly MethodInfo RunTask = typeof(ISimpleTask).GetMethod("Process");
        private static readonly PropertyInfo GameRandom = typeof(Game).GetProperty("Random", Expansion.Any);
        private static readonly MethodInfo NoteRandom = typeof(Game).GetMethod("OnRandomHappened", Expansion.Any);
        private static readonly PropertyInfo EventData = typeof(Game).GetProperty("CurrentEventData", Expansion.Any);
        private static readonly Type PresetTags = typeof(Entity).Assembly.GetType("SabberStoneCore.Model.Entities.EntityData", true);
        private static readonly Type StatEffects = typeof(Enchant).Assembly.GetType("SabberStoneCore.Enchants.Effects", true);
        private static readonly MethodInfo AddEnchantment = typeof(Generic).GetMethod("AddEnchantmentBlock", Expansion.Any);
        private static readonly MethodInfo GetRandomTarget = typeof(Playable).GetMethod("GetRandomValidTarget", Expansion.Any, null, Type.EmptyTypes, null);


        internal const int Arcane = 1, Fire = 2, Frost = 3, Nature = 4, Holy = 5, Shadow = 6, Fel = 7;
        internal static readonly GameTag ManathirstThreshold = (GameTag)2498;

        internal static CustomTask Task(CardEffect action)
        {
            return new CustomTask((g, c, s, t, stack) => action(g, c, s as IPlayable, t));
        }

        internal static void Run(ISimpleTask task, Controller owner, IEntity source, IPlayable target = null, TaskStack stack = null)
        {
            if (task == null) return;
            var simple = task as SimpleTask;
            if (simple != null) simple.ResetState();
            RunTask.Invoke(task, new object[] { owner.Game, owner, source, target, stack });
        }

        internal static int Next(Game game, int count)
        {
            if (count <= 1) return 0;
            var random = GameRandom.GetValue(game, null);
            if (NoteRandom != null) NoteRandom.Invoke(game, new object[] { true });
            return (int)random.GetType().GetMethod("Next", new[] { typeof(int) }).Invoke(random, new object[] { count });
        }

        internal static T Pick<T>(Game game, IEnumerable<T> choices) where T : class
        {
            var candidates = choices.ToArray();
            return candidates.Length == 0 ? null : candidates[Next(game, candidates.Length)];
        }

        internal static T[] Sample<T>(Game game, IEnumerable<T> input, int count)
        {
            var candidates = input.ToList();
            for (int i = 0; i < Math.Min(count, candidates.Count); i++)
            {
                int index = i + Next(game, candidates.Count - i);
                T picked = candidates[index];
                candidates[index] = candidates[i];
                candidates[i] = picked;
            }
            return candidates.Take(count).ToArray();
        }

        internal static IPlayable Create(Controller owner, Card card, IZone zone = null, IPlayable source = null)
        {
            if (card == null) return null;
            int id = -1, position = -1;
            IEntity creator = source;
            IDictionary<GameTag, int> data = null;
            if (source != null)
            {
                data = (IDictionary<GameTag, int>)Activator.CreateInstance(PresetTags, true);
                data[GameTag.CREATOR] = source.Id;
                data[GameTag.DISPLAYED_CREATOR] = source.Id;
                int premium = source[GameTag.PREMIUM];
                if (premium == 1) data[GameTag.PREMIUM] = premium;
            }
            return Entity.FromCard(ref owner, ref card, data, ref zone, ref id, ref position, ref creator);
        }

        internal static IPlayable Give(Controller owner, Card card, IPlayable source)
        {
            if (card == null || owner.HandZone.IsFull || owner.Game.State == State.COMPLETE) return null;
            var item = Create(owner, card, null, source);
            return Generic.AddHandPhase(owner, item) ? item : null;
        }

        internal static IPlayable Give(Controller owner, string id, IPlayable source) { return Give(owner, Cards.FromId(id), source); }

        internal static IPlayable Receive(Controller owner, IPlayable offer)
        {
            if (offer == null || owner.HandZone.IsFull || owner.Game.State == State.COMPLETE) return null;
            return Generic.AddHandPhase(owner, offer.Zone.Remove(offer)) ? offer : null;
        }

        internal static Minion Summon(Controller owner, Card card, IPlayable source, Action<Minion> setup = null, int position = -1)
        {
            if (card == null || owner.BoardZone.IsFull || owner.Game.State == State.COMPLETE) return null;
            var minion = Create(owner, card, null, source) as Minion;
            if (minion == null) return null;
            if (setup != null) setup(minion);
            Generic.SummonBlock(owner.Game, minion, position, source);
            return minion;
        }

        internal static Minion Summon(Controller owner, string id, IPlayable source, Action<Minion> setup = null)
        {
            return Summon(owner, Cards.FromId(id), source, setup);
        }

        internal static void Summon(Controller owner, string id, IPlayable source, int count)
        {
            for (int i = 0; i < count && !owner.BoardZone.IsFull; i++) Summon(owner, id, source);
        }

        internal static IPlayable CopyTo(Controller owner, IPlayable source, IPlayable original, Zone destination, Action<IPlayable> setup = null)
        {
            if (original == null || destination == Zone.PLAY && owner.BoardZone.IsFull || destination == Zone.HAND && owner.HandZone.IsFull) return null;
            IEntity creator = source;
            return Generic.Copy(ref owner, ref creator, ref original, destination, false, setup, -1,
                destination == Zone.PLAY && original.Zone == original.Controller.BoardZone);
        }

        internal static Minion Resurrect(Controller owner, MinionDiedFact death, IPlayable source, Action<Minion> setup = null)
        {
            if (death == null || !death.DefinitionKnown) return null;
            return Summon(owner, death.Definition.Materialize(), source, setup);
        }

        /// <param name="known">The effect's text names the card: it flies face up (the opponent's stay hidden in NativeMatch).</param>
        internal static bool Shuffle(Controller owner, Card card, IPlayable source, bool known = false)
        {
            return card != null && !owner.DeckZone.IsFull && Generic.ShuffleIntoDeck(owner, source, Create(owner, card, null, source), known);
        }

        internal static IPlayable Draw(Controller owner, IPlayable chosen = null)
        {
            return owner.Game.State == State.COMPLETE ? null : Generic.Draw(owner, chosen);
        }

        internal static IPlayable Draw(Controller owner, Func<IPlayable, bool> predicate)
        {
            var chosen = Pick(owner.Game, owner.DeckZone.Where(predicate));
            return chosen == null ? null : Draw(owner, chosen);
        }

        internal static void Draw(Controller owner, int count)
        {
            for (int i = 0; i < count && owner.Game.State != State.COMPLETE; i++) Draw(owner);
        }

        internal static void RemoveFromDeck(IPlayable card)
        {
            if (card == null || card.Zone != card.Controller.DeckZone) return;
            card.Controller.GraveyardZone.Add(card.Controller.DeckZone.Remove(card));
        }

        internal static bool Minion(Card card) { return card.Type == CardType.MINION; }
        internal static bool Spell(Card card) { return card.Type == CardType.SPELL; }
        internal static bool Is(Card card, Race race) { return Minion(card) && card.IsRace(race); }
        internal static bool School(Card card, int school) { return Spell(card) && card[GameTag.SPELL_SCHOOL] == school; }

        internal static bool Live(Minion minion)
        {
            return minion != null && minion.Zone == minion.Controller.BoardZone && !minion.IsDead && !minion.Untouchable && !minion.IsDormant;
        }

        internal static Minion[] Board(Controller owner) { return owner.BoardZone.Where(Live).ToArray(); }
        internal static ICharacter[] Characters(Controller owner) { return Board(owner).Cast<ICharacter>().Concat(new[] { owner.Hero }).Where(c => !c.IsDead).ToArray(); }
        internal static Minion EnemyMinion(Controller owner) { return Pick(owner.Game, Board(owner.Opponent)); }
        internal static ICharacter Enemy(Controller owner) { return Pick(owner.Game, Characters(owner.Opponent)); }
        internal static ICharacter Character(IPlayable target) { return target as ICharacter; }

        internal static Card[] Pool(Controller owner, Func<Card, bool> filter, IPlayable source, bool ownClass = false, bool past = false)
        {
            var game = owner.Game;
            IEnumerable<Card> candidates = Cards.RandomPool(game).All;
            var expansion = Expansion.Active;
            if (expansion != null && DuelsBridge.UsesExpandedPool(game))
                candidates = candidates.Concat(expansion.Collectibles.Select(c => expansion.Definition(c.Id)));
            if (past)
            {
                var current = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
                candidates = Cards.All.Where(c => !current.Contains(c.Id));
            }
            return candidates.Where(c => c != null && c.Collectible && c.Implemented && !c.HideStat && !c.IsQuest
                    && c[(GameTag)1725] == 0 && c[(GameTag)1993] == 0 && c[(GameTag)4754] == 0
                    && c.Type != CardType.HERO && (source == null || c.Id != source.Card.Id)
                    && (!ownClass || c.Class == CardClass.NEUTRAL || CardClassRules.IsAllowedInDeck(c, owner.HeroClass))
                    && filter(c))
                .GroupBy(c => c.Id, StringComparer.Ordinal)
                .Select(g => g.First())
                .OrderBy(c => c.Id, StringComparer.Ordinal)
                .ToArray();
        }

        internal static Card[] Offers(Controller owner, Func<Card, bool> filter, IPlayable source, bool ownClass = true)
        {
            var pool = Pool(owner, filter, source, ownClass);
            // Like SoloStone's own Discover pools: when the hero's class has no such card, the source card's class provides them.
            if (pool.Length == 0 && ownClass && source != null)
            {
                int classes = OfflineCardPools.PrintedClassMask(source.Card);
                if (classes != 0) pool = Pool(owner, card => (OfflineCardPools.PrintedClassMask(card) & classes) != 0 && filter(card), source);
            }
            return Sample(owner.Game, pool, 3);
        }

        internal static Card[] DeckOffers(Controller owner, Func<IPlayable, bool> filter)
        {
            return Sample(owner.Game, owner.DeckZone.Where(filter).Select(c => c.Card).GroupBy(c => c.Id).Select(g => g.First()), 3);
        }

        internal static IPlayable DeckChoice(Controller owner, IPlayable offer, Func<IPlayable, bool> filter)
        {
            return offer == null ? null : Pick(owner.Game, owner.DeckZone.Where(c => c.Card.Id == offer.Card.Id && filter(c)));
        }

        internal static bool Manathirst(Controller owner, int threshold) { return owner.BaseMana >= threshold; }
        internal static bool Manathirst(IPlayable source) { return Manathirst(source.Controller, source.Card[ManathirstThreshold]); }

        internal static IEffect Stat(string method, int amount)
        {
            return (IEffect)StatEffects.GetMethod(method, Expansion.Any, null, new[] { typeof(int) }, null).Invoke(null, new object[] { amount });
        }

        internal static Enchantment Attach(IPlayable source, IEntity target, string id, int number = -1, int number2 = -1)
        {
            if (source == null || target == null) return null;
            var definition = Cards.FromId(id);
            int previous = target.AppliedEnchantments == null ? 0 : target.AppliedEnchantments.Count;
            AddEnchantment.Invoke(null, new object[] { source.Game, definition, source, target, number, number2, 0 });
            if (target.AppliedEnchantments != null && target.AppliedEnchantments.Count > previous)
                return target.AppliedEnchantments.Last();
            var owner = source.Controller;
            return Enchantment.GetInstance(ref owner, ref source, ref target, ref definition, number, number2, 0);
        }

        internal static void Stats(IPlayable target, int attack, int health)
        {
            if (target == null) return;
            if (attack != 0) Stat("Attack_N", attack).ApplyTo(target);
            if (health != 0) Stat("Health_N", health).ApplyTo(target);
        }

        internal static void SetStats(IPlayable target, int attack, int health)
        {
            if (target == null) return;
            Stat("SetAttack", attack).ApplyTo(target);
            Stat("SetMaxHealth", health).ApplyTo(target);
        }

        internal static void ChangeCost(IPlayable item, int value, bool set = false)
        {
            var card = item as Playable;
            if (card != null) CostRules.AddModifier(card, set ? EffectOperator.SET : EffectOperator.ADD, value, null);
        }

        internal static void Rush(Minion target)
        {
            if (target == null) return;
            target.IsRush = true;
            if (target.NumAttacksThisTurn == 0 && target.Game.CurrentPlayer == target.Controller)
            {
                target.AttackableByRush = true;
                if (!target.Game.RushMinions.Contains(target.Id)) target.Game.RushMinions.Add(target.Id);
                target.IsExhausted = false;
            }
        }

        internal static void Reborn(IPlayable target)
        {
            if (target == null) return;
            target[GameTag.REBORN] = 1;
            target[GameTag.HAS_BEEN_REBORN] = 0;
        }

        internal static int Deal(IPlayable source, ICharacter target, int amount, bool applySpellpower = false)
        {
            if (target == null || target.IsDead || amount <= 0 || source.Game.State == State.COMPLETE) return 0;
            return Generic.DamageCharFunc(source, target, amount, applySpellpower);
        }

        internal static void DealTo(IPlayable source, IEnumerable<ICharacter> targets, int amount, bool spell = false)
        {
            foreach (var target in targets.ToArray()) Deal(source, target, amount, spell);
        }

        internal static void Split(IPlayable source, int amount, Controller opponent)
        {
            for (int i = 0; i < amount && source.Game.State != State.COMPLETE; i++)
            {
                var target = Enemy(opponent.Opponent);
                if (target == null) return;
                Deal(source, target, 1);
                // Do not apply Spell Damage to each separate point.
                source.Game.DeathProcessingAndAuraUpdate();
            }
        }

        internal static void Heal(IPlayable source, ICharacter target, int amount)
        {
            if (target != null && amount > 0 && !target.IsDead) HealingRules.Heal(source, new[] { target }, amount);
        }

        internal static void Freeze(ICharacter target)
        {
            if (target != null && !target.IsDead) target.IsFrozen = true;
        }

        internal static IPlayable Event(Game game, string field)
        {
            object data = EventData.GetValue(game, null);
            return data == null ? null : data.GetType().GetProperty(field, Expansion.Any).GetValue(data, null) as IPlayable;
        }

        internal static int EventNumber(Game game)
        {
            object data = EventData.GetValue(game, null);
            return data == null ? 0 : (int)data.GetType().GetProperty("EventNumber", Expansion.Any).GetValue(data, null);
        }

        internal static void ForceAttack(ICharacter attacker, ICharacter target)
        {
            if (attacker != null && target != null && !attacker.IsDead && !target.IsDead && attacker.Game.State != State.COMPLETE)
                Generic.AttackBlock(attacker.Controller, attacker, target, true, false);
        }

        internal static void Cast(Controller owner, Card definition, IPlayable source, ICharacter target = null, bool chooseRandomTarget = true)
        {
            var game = owner.Game;
            if (definition == null || game.State == State.COMPLETE || game.Resolution.HasSuspendedEffect) return;
            var spell = Create(owner, definition, owner.SetasideZone, source) as Spell;
            if (spell == null) return;
            if (target == null && chooseRandomTarget) target = (ICharacter)GetRandomTarget.Invoke(spell, null);
            if (target == null && definition.MustHaveTargetToPlay) return;
            int choice = definition.ChooseOne ? Next(game, 2) + 1 : 0;
            Generic.CastSpell(owner, game, spell, target, choice);
            if (!game.Resolution.HasSuspendedEffect) game.DeathProcessingAndAuraUpdate();
        }

        internal static MinionDiedFact[] FriendlyDeaths(Controller owner, Func<MinionDiedFact, bool> filter, bool recent = false)
        {
            var history = owner.Game.HistoryFacts.Query;
            return history.Deaths(recent ? (HistoryWindow?)history.SincePreviousTurnEnded(owner.Id) : null)
                .Where(fact => fact.ControllerId == owner.Id && fact.DefinitionKnown && filter(fact)).ToArray();
        }

        internal static bool UndeadDied(Controller owner) { return FriendlyDeaths(owner, d => d.Races.Contains(Race.UNDEAD) || d.Races.Contains(Race.ALL), true).Length != 0; }
    }
}
