using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Badlands
{
    internal delegate void Fx(Game g, Controller c, IPlayable s, IPlayable t);

    /// <summary>Card scripts. Every lambda here is part of a card definition (never stored in game state).</summary>
    internal static partial class CardScripts
    {
        private static Expansion X;
        internal const PlayReq Target = PlayReq.REQ_TARGET_TO_PLAY;
        internal const PlayReq IfAvailable = PlayReq.REQ_TARGET_IF_AVAILABLE;
        internal const PlayReq MinionTarget = PlayReq.REQ_MINION_TARGET;
        internal const PlayReq Friendly = PlayReq.REQ_FRIENDLY_TARGET;
        internal const PlayReq Enemy = PlayReq.REQ_ENEMY_TARGET;
        internal const PlayReq Damaged = PlayReq.REQ_DAMAGED_TARGET;

        internal static void Install(Expansion expansion)
        {
            X = expansion;
            Treasures();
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
            Reno();
        }

        // ---------- registration helpers ----------
        private static CustomTask T(Fx fx) { return new CustomTask((g, c, s, t, stack) => fx(g, c, s as IPlayable, t)); }

        private static Card Play(string id, Fx fx, params PlayReq[] reqs)
        {
            return X.Script(id, new Power { PowerTask = T(fx) }, reqs);
        }

        private static Card Death(string id, Fx fx)
        {
            return X.Script(id, new Power { DeathrattleTask = T(fx) });
        }

        private static Card PlayAndDeath(string id, Fx play, Fx death, params PlayReq[] reqs)
        {
            return X.Script(id, new Power { PowerTask = T(play), DeathrattleTask = T(death) }, reqs);
        }

        private static Trigger On(TriggerType type, TriggerSource source, Fx fx)
        {
            return new Trigger(type) { TriggerSource = source, SingleTask = T(fx) };
        }

        private static Card Watch(string id, Trigger trigger)
        {
            return X.Script(id, new Power { Trigger = trigger });
        }

        private static Power P(string id)
        {
            var card = X.Card(id);
            if (card.Power == null) card.Power = new Power();
            card.Implemented = true;
            return card.Power;
        }

        private static void Adaptive(string id, Func<IPlayable, int> reduction)
        {
            P(id).Aura = new AdaptiveCostEffect(reduction);
        }

        /// <summary>Discover from offers; onPick gets the offered set-aside entity (Take moves it to hand).</summary>
        private static ISimpleTask DiscoverTask(string key, Func<Game, Controller, IPlayable, Card[]> offers, Fx onPick, bool battlecry)
        {
            var offer = new DiscoverThenContinueTask((g, c, s, stack) => offers(g, c, s as IPlayable));
            var take = new CustomTask((g, c, s, t, stack) =>
            {
                var pick = stack.Playables.LastOrDefault();
                if (pick != null) onPick(g, c, s as IPlayable, pick);
            });
            return battlecry ? (ISimpleTask)new DecisionBattlecryTask("badlands/" + key, offer, take)
                : new DecisionSpellTask("badlands/" + key, offer, take);
        }

        private static ISimpleTask Chain(string key, bool battlecry, params ISimpleTask[] steps)
        {
            return battlecry ? (ISimpleTask)new DecisionBattlecryTask("badlands/" + key, steps) : new DecisionSpellTask("badlands/" + key, steps);
        }

        private static ISimpleTask Offer(Func<Game, Controller, IPlayable, Card[]> offers)
        {
            return new DiscoverThenContinueTask((g, c, s, stack) => offers(g, c, s as IPlayable));
        }

        private static ISimpleTask Picked(Fx onPick)
        {
            return new CustomTask((g, c, s, t, stack) =>
            {
                var pick = stack.Playables.LastOrDefault();
                if (pick != null) onPick(g, c, s as IPlayable, pick);
            });
        }

        private static ISimpleTask Step(Fx fx) { return T(fx); }

        private static Card Discover(string id, Func<Game, Controller, IPlayable, Card[]> offers, Fx onPick, bool battlecry, params PlayReq[] reqs)
        {
            return X.Script(id, new Power { PowerTask = DiscoverTask(id, offers, onPick, battlecry) }, reqs);
        }

        /// <summary>Moves a discovered set-aside offer into the hand.</summary>
        internal static IPlayable Take(Controller owner, IPlayable pick)
        {
            if (pick == null) return null;
            if (owner.HandZone.IsFull) return null;
            Generic.AddHandPhase(owner, owner.SetasideZone.Remove(pick));
            return pick;
        }

        internal static Minion SummonPick(Controller owner, IPlayable pick, IPlayable source)
        {
            if (pick == null || owner.BoardZone.IsFull) return null;
            var card = pick.Card;
            return Engine.Summon(owner, card, source);
        }

        /// <summary>Deck "Discover": offers distinct definitions from the deck, then draws a matching entity.</summary>
        private static Card[] DeckOffers(Controller owner, Func<IPlayable, bool> filter)
        {
            return Engine.Offer(owner.Game, owner.DeckZone.Where(filter).Select(p => p.Card));
        }

        private static IPlayable DeckMatch(Controller owner, IPlayable pick, Func<IPlayable, bool> filter)
        {
            if (pick == null) return null;
            return Engine.Pick(owner.Game, owner.DeckZone.Where(p => p.Card.Id == pick.Card.Id && filter(p)));
        }

        /// <summary>Discover offers: your class (dual-class aware) or neutral, like retail Discover.</summary>
        private static Card[] PoolOffers(Game g, Controller c, Func<Card, bool> filter)
        {
            return Engine.Offer(g, Engine.Pool(g, x => Engine.OwnClass(x, c) && filter(x)));
        }

        /// <summary>Discover offers that explicitly ignore the class rule ("from another class", "any").</summary>
        private static Card[] AnyClassOffers(Game g, Func<Card, bool> filter) { return Engine.Offer(g, Engine.Pool(g, filter)); }

        // ---------- common predicates ----------
        internal static bool Minion(Card c) { return c.Type == CardType.MINION; }
        internal static bool Spell(Card c) { return c.Type == CardType.SPELL; }
        internal static bool IsA(Card c, Race r) { return c.Type == CardType.MINION && (c.IsRace(r) || c.IsRace(SabberStoneCore.Enums.Race.ALL)); }
        internal static bool School(Card c, int school) { return c.Type == CardType.SPELL && c[GameTag.SPELL_SCHOOL] == school; }
        internal const int Arcane = 1, Fire = 2, Frost = 3, Nature = 4, Holy = 5, Shadow = 6, Fel = 7;

        internal static ICharacter Ch(IPlayable p) { return p as ICharacter; }
        internal static Minion M(IPlayable p) { return p as Minion; }

        private static Minion RandomEnemyMinion(Controller c) { return Engine.Pick(c.Game, Engine.Board(c.Opponent)); }
        private static ICharacter RandomEnemy(Controller c) { return Engine.Pick(c.Game, Engine.Characters(c.Opponent)); }

        private static int Overdraw(Controller c, int count) { int n = 0; for (int i = 0; i < count; i++) { Engine.Draw(c); n++; } return n; }
    }
}
