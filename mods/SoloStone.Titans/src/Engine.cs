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

namespace SoloStone.Titans
{
    internal static class Engine
    {
        private static readonly MethodInfo Process = typeof(ISimpleTask).GetMethod("Process");
        private static readonly PropertyInfo Random = typeof(Game).GetProperty("Random", Expansion.Any);
        private static readonly MethodInfo RecordRandom = typeof(Game).GetMethod("OnRandomHappened", Expansion.Any);
        private static readonly PropertyInfo EventData = typeof(Game).GetProperty("CurrentEventData", Expansion.Any);
        private static readonly System.Type Effects = typeof(Enchant).Assembly.GetType("SabberStoneCore.Enchants.Effects", true);

        internal static CustomTask Do(Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            return new CustomTask((game, owner, source, target, stack) => effect(game, owner, (IPlayable)source, target));
        }

        internal static void Run(ISimpleTask task, Game game, Controller owner, IEntity source, IPlayable target = null, TaskStack stack = null)
        {
            var simple = task as SimpleTask;
            if (simple != null) simple.ResetState();
            Process.Invoke(task, new object[] { game, owner, source, target, stack });
        }

        internal static int Next(Game game, int size)
        {
            if (size <= 1) return 0;
            object random = Random.GetValue(game, null);
            RecordRandom.Invoke(game, new object[] { true });
            return (int)random.GetType().GetMethod("Next", new[] { typeof(int) }).Invoke(random, new object[] { size });
        }

        internal static T Pick<T>(Game game, IEnumerable<T> input) where T : class
        {
            var choices = input.ToArray();
            return choices.Length == 0 ? null : choices[Next(game, choices.Length)];
        }

        internal static IPlayable Create(Controller owner, Card card, IZone zone = null, IDictionary<GameTag, int> tags = null)
        {
            int id = -1, position = -1;
            IEntity creator = null;
            return Entity.FromCard(ref owner, ref card, tags, ref zone, ref id, ref position, ref creator);
        }

        internal static IPlayable Hand(Controller owner, Card card)
        {
            if (card == null || owner.HandZone.IsFull) return null;
            var created = Create(owner, card);
            Generic.AddHandPhase(owner, created);
            return created;
        }

        internal static IPlayable Hand(Controller owner, string id)
        {
            return Hand(owner, Cards.FromId(id));
        }

        internal static Minion Summon(Controller owner, string id, IPlayable source, Action<Minion> initialize = null, int position = -1)
        {
            if (owner.BoardZone.IsFull) return null;
            var minion = (Minion)Create(owner, Cards.FromId(id));
            if (source != null) minion[GameTag.DISPLAYED_CREATOR] = source.Id;
            if (initialize != null) initialize(minion);
            // Without a position the shared placement rule (SoloStone.EngineFixes) puts it next to its summoner.
            Generic.SummonBlock(owner.Game, minion, position, source);
            return minion;
        }

        /// <summary>The entity picked by the last choice step; null when the step had nothing to offer.</summary>
        internal static IPlayable Picked(TaskStack stack)
        {
            return stack == null || stack.Playables == null ? null : stack.Playables.LastOrDefault();
        }

        /// <summary>A picked offer that still waits in SETASIDE (never a minion an earlier step of the effect selected).</summary>
        internal static IPlayable PickedOffer(Controller owner, TaskStack stack)
        {
            var pick = Picked(stack);
            return pick != null && pick.Zone == owner.SetasideZone && pick[GameTag.ZONE] == (int)SabberStoneCore.Enums.Zone.SETASIDE ? pick : null;
        }

        private static readonly MethodInfo AddEnchantment = typeof(Generic).GetMethod("AddEnchantmentBlock", Expansion.Any);

        /// <summary>Attaches an exported enchantment, so its rows reach the client with the event and it shows on the card.</summary>
        internal static void Enchant(IPlayable source, IEntity target, string enchantmentId, int first = -1, int second = -1)
        {
            if (target == null) return;
            AddEnchantment.Invoke(null, new object[] { source.Game, Cards.FromId(enchantmentId), source, target, first, second, 0 });
        }

        /// <summary>The engine's Immune setter keeps the tag out of the history; the client needs the row for the visual.</summary>
        internal static void Immune(ICharacter character, bool on)
        {
            var target = character as Character;
            if (target == null || target.IsImmune == on) return;
            target.IsImmune = on;
            if (target.Game.History)
                target.Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(target.Id, GameTag.IMMUNE, on ? 1 : 0));
        }

        private static readonly MethodInfo RemoveMinion = typeof(Generic).GetMethod("RemoveMinionFromGame", Expansion.Any);

        internal static void RemoveFromGame(Minion minion)
        {
            RemoveMinion.Invoke(null, new object[] { minion });
        }

        /// <summary>All implemented collectible cards of any set (effects that name a keyword, not a pool).</summary>
        internal static Card[] AllCards(Predicate<Card> filter)
        {
            return Cards.All.Where(card => card.Implemented && card.Collectible && card[Expansion.Titan] == 0 && filter(card))
                .GroupBy(card => card.Id).Select(group => group.First()).OrderBy(card => card.Id, StringComparer.Ordinal).ToArray();
        }

        /// <summary>
        /// Several bodies from one effect. A living friendly minion places them on both sides (right, left, right, left);
        /// everything else uses the engine's side for that kind of source.
        /// </summary>
        internal static void Summon(Controller owner, string id, IPlayable source, int count, Action<Minion> initialize = null)
        {
            var body = source as Minion;
            var right = new HashSet<int>();
            for (int i = 0; i < count && !owner.BoardZone.IsFull; i++)
            {
                int position = -1;
                if (body != null && body.Controller == owner && body.Zone == owner.BoardZone)
                {
                    position = body.ZonePosition;
                    if (i % 2 == 0)
                        for (position++; position < owner.BoardZone.SlotCount && owner.BoardZone.GetSlot(position) != null &&
                            right.Contains(owner.BoardZone.GetSlot(position).Id);) position++;
                }
                var made = Summon(owner, id, source, initialize, position);
                if (made != null && i % 2 == 0) right.Add(made.Id);
            }
        }

        internal static bool Live(Minion minion)
        {
            return minion != null && !minion.IsDead && !minion.Untouchable && minion.Zone == minion.Controller.BoardZone;
        }

        internal static Minion[] Board(Controller owner)
        {
            return owner.BoardZone.Interactable.Where(Live).ToArray();
        }

        internal static ICharacter[] Characters(Controller owner)
        {
            return Board(owner).Cast<ICharacter>().Concat(new[] { owner.Hero }).Where(c => !c.IsDead).ToArray();
        }

        internal static Card[] Pool(Game game, Predicate<Card> filter)
        {
            var baseline = Cards.RandomPool(game).All;
            return baseline.Where(card => card.Implemented && card.Collectible && card[Expansion.Titan] == 0 && filter(card)).ToArray();
        }

        internal static void GiveRandom(Controller owner, Predicate<Card> filter, int count = 1)
        {
            var candidates = Pool(owner.Game, filter);
            for (int i = 0; i < count && !owner.HandZone.IsFull; i++)
                Hand(owner, Pick(owner.Game, candidates));
        }

        internal static void Draw(Controller owner, int count = 1)
        {
            for (int i = 0; i < count && owner.Game.State != State.COMPLETE; i++) Generic.Draw(owner);
        }

        internal static IPlayable DrawWhere(Controller owner, Predicate<IPlayable> filter)
        {
            var card = Pick(owner.Game, owner.DeckZone.Where(candidate => filter(candidate)));
            if (card != null) Generic.Draw(owner, card);
            return card;
        }

        internal static IEffect Fx(string name, int value)
        {
            return (IEffect)Effects.GetMethod(name, Expansion.Any, null, new[] { typeof(int) }, null).Invoke(null, new object[] { value });
        }

        internal static void Stats(IPlayable target, int attack, int health)
        {
            if (attack != 0) Fx("Attack_N", attack).ApplyTo(target);
            if (health != 0) Fx("Health_N", health).ApplyTo(target);
        }

        internal static void SetStats(IPlayable target, int attack, int health)
        {
            Fx("SetAttack", attack).ApplyTo(target);
            Fx("SetMaxHealth", health).ApplyTo(target);
        }

        internal static void Cost(IPlayable target, int amount, bool set = false, int? expiry = null)
        {
            var playable = target as Playable;
            if (playable != null) CostRules.AddModifier(playable, set ? EffectOperator.SET : EffectOperator.ADD, amount, expiry);
        }

        internal static void Damage(IPlayable source, IPlayable target, int amount, bool spellDamage = false)
        {
            var character = target as ICharacter;
            if (character != null && !character.IsDead)
                Generic.DamageCharFunc(source, character, spellDamage ? SpellDamageRules.Amount(source, amount) : amount, false);
        }

        internal static void Split(IPlayable source, Controller opponent, int amount, bool face)
        {
            while (amount-- > 0 && source.Game.State != State.COMPLETE)
            {
                var targets = face ? Characters(opponent) : Board(opponent).Cast<ICharacter>().ToArray();
                var target = Pick(source.Game, targets);
                if (target == null) return;
                Damage(source, target, 1);
                source.Game.DeathProcessingAndAuraUpdate();
            }
        }

        internal static void Heal(IPlayable source, ICharacter target, int amount)
        {
            if (target != null) HealingRules.Heal(source, new[] { target }, amount);
        }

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

        /// <summary>Forge and Blossom: the same entity becomes another definition and keeps what was already given to it.</summary>
        internal static void ReplaceHandIdentity(IPlayable source, Card definition)
        {
            var before = source.Card;
            source.Card = definition;
            // Minions and weapons cache their printed stats: move them by the difference between both prints.
            if (source is Minion) Stats(source, definition.ATK - before.ATK, definition.Health - before.Health);
            if (source.Game.History)
            {
                var snapshot = PowerHistoryBuilder.ShowEntity(source).Entity;
                source.Game.PowerHistory.Add(new PowerHistoryChangeEntity { CardId = definition.Id, Entity = snapshot });
            }
        }

        internal static void CopyToBoard(Controller owner, IPlayable creator, IPlayable original, Action<IPlayable> initialize = null)
        {
            if (original == null || owner.BoardZone.IsFull) return;
            IEntity source = creator;
            // A copy of one of your minions stands right of it; any other copy stands right of the minion that makes it.
            int position = -1;
            var body = original.Zone == owner.BoardZone ? original as Minion : creator as Minion;
            if (body != null && body.Zone == owner.BoardZone) position = body.ZonePosition + 1;
            Generic.Copy(ref owner, ref source, ref original, Zone.PLAY, false, initialize, position, original.Zone == original.Controller.BoardZone);
        }

        internal static IPlayable CopyToHand(Controller owner, IPlayable creator, IPlayable original, Action<IPlayable> initialize = null)
        {
            if (original == null || owner.HandZone.IsFull) return null;
            IEntity source = creator;
            return Generic.Copy(ref owner, ref source, ref original, Zone.HAND, false, initialize);
        }
    }
}
