using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static Expansion expansion;
        private const PlayReq Target = PlayReq.REQ_TARGET_TO_PLAY;
        private const PlayReq Optional = PlayReq.REQ_TARGET_IF_AVAILABLE;
        private const PlayReq MinionTarget = PlayReq.REQ_MINION_TARGET;
        private const PlayReq Friendly = PlayReq.REQ_FRIENDLY_TARGET;
        private const PlayReq Enemy = PlayReq.REQ_ENEMY_TARGET;
        private const PlayReq UndeadTarget = PlayReq.REQ_TARGET_WITH_RACE;

        internal static void Install(Expansion owner)
        {
            expansion = owner;
            DeathKnight();
            DemonHunter();
            Druid();
            Hunter();
            Mage();
            Paladin();
            Priest();
            Rogue();
            Shaman();
            Warlock();
            Warrior();
            Neutral();
            Conditions.Install(owner);
            Displays.Install(owner);
        }

        private static Power Power(string id)
        {
            var card = expansion.Edit(id);
            if (card.Power == null) card.Power = new Power();
            card.Implemented = true;
            return card.Power;
        }

        private static Card Play(string id, CardEffect action, params PlayReq[] requirements)
        {
            return expansion.SetPower(id, new Power { PowerTask = Effects.Task(action) }, requirements);
        }

        private static Card Play(string id, ISimpleTask task, params PlayReq[] requirements)
        {
            return expansion.SetPower(id, new Power { PowerTask = task }, requirements);
        }

        private static void Death(string id, CardEffect action) { Power(id).DeathrattleTask = Effects.Task(action); }
        private static void Combo(string id, CardEffect action) { Power(id).ComboTask = Effects.Task(action); }

        private static Trigger On(TriggerType type, TriggerSource filter, CardEffect action)
        {
            return new Trigger(type) { TriggerSource = filter, SingleTask = Effects.Task(action) };
        }

        private static void Trigger(string id, TriggerType type, TriggerSource filter, CardEffect action)
        {
            Power(id).Trigger = On(type, filter, action);
        }

        private static void Adaptive(string id, Func<IPlayable, int> amount)
        {
            Power(id).Aura = new AdaptiveCostEffect(amount);
        }

        private static void Printed(params string[] ids)
        {
            foreach (string id in ids) Power(id);
        }

        private static void RequirementArgument(Card card, PlayReq requirement, int argument)
        {
            var all = card.PlayRequirements.ToDictionary(pair => pair.Key, pair => pair.Value);
            all[requirement] = argument;
            typeof(Card).GetMethod("SetPlayRequirements", Expansion.Any).Invoke(card, new object[] { all });
        }

        private static Card Discover(string id, bool battlecry, Func<Controller, IPlayable, Card[]> offers,
            CardEffect resolve, params PlayReq[] requirements)
        {
            return Play(id, Decision(id, battlecry, Offer(offers), Chosen(resolve)), requirements);
        }

        private static ISimpleTask Decision(string key, bool battlecry, params ISimpleTask[] tasks)
        {
            key = "march-lich-king/" + key;
            return battlecry ? (ISimpleTask)new DecisionBattlecryTask(key, tasks) : new DecisionSpellTask(key, tasks);
        }

        private static ISimpleTask Offer(Func<Controller, IPlayable, Card[]> candidates)
        {
            return new DiscoverThenContinueTask((g, c, s, stack) => candidates(c, s as IPlayable));
        }

        private static ISimpleTask Chosen(CardEffect resolve)
        {
            return new CustomTask((g, c, s, t, stack) =>
            {
                var selected = stack.Playables.LastOrDefault();
                if (selected != null) resolve(g, c, s as IPlayable, selected);
            });
        }

        private static void IntoHand(Game game, Controller owner, IPlayable source, IPlayable choice) { Effects.Receive(owner, choice); }

        private static void BuffDefinition(string id, int attack, int health)
        {
            Power(id).Enchant = new Enchant(Effects.Stat("Attack_N", attack), Effects.Stat("Health_N", health));
        }

        private static void KeywordDefinition(string id, string effect)
        {
            Power(id).Enchant = new Enchant(Effects.Stat(effect, 1));
        }

        private static void Buff(IPlayable source, IPlayable target, string id) { Effects.Attach(source, target, id); }

        private static void Deal(IPlayable source, IPlayable target, int amount) { Effects.Deal(source, Effects.Character(target), amount, source is Spell); }
        private static void RandomEnemyDamage(IPlayable source, int amount) { Effects.Deal(source, Effects.Enemy(source.Controller), amount, source is Spell); }
        private static void RandomSummon(Controller owner, IPlayable source, Func<Card, bool> match)
        {
            var pool = Effects.Pool(owner, c => Effects.Minion(c) && c[(GameTag)2247] == 0 && match(c), source);
            Effects.Summon(owner, Effects.Pick(owner.Game, pool), source);
        }

        private static void DeathSummon(string id, string token, int quantity = 1)
        {
            Death(id, (g, c, s, t) => Effects.Summon(c, token, s, quantity));
            Printed(token);
        }

        private static void PlaySummon(string id, string token, int quantity = 1)
        {
            Play(id, (g, c, s, t) => Effects.Summon(c, token, s, quantity));
            Printed(token);
        }

        private static void CopyNative(string id, string existing)
        {
            var original = Cards.FromId(existing);
            if (original == null || !original.Implemented) throw new InvalidOperationException("Missing native rules for " + existing);
            var card = expansion.SetPower(id, original.Power);
            typeof(Card).GetMethod("SetPlayRequirements", Expansion.Any).Invoke(card,
                new object[] { original.PlayRequirements.ToDictionary(r => r.Key, r => r.Value) });
        }
    }
}
