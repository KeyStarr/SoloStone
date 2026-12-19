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
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Badlands
{
    internal static partial class CardScripts
    {
        internal static readonly string[] OgreGang = { "WW_418", "WW_419", "WW_420" };
        internal static readonly string[] Bullets = { "WW_0700p1", "WW_0700p2", "WW_0700p3", "WW_0700p4", "WW_0700p5", "WW_0700p6", "WW_0700p7" };

        private static bool HoldingOtherOfCost(Controller c, IPlayable self, int cost)
        {
            return c.HandZone.Any(p => p != self && p.Cost == cost);
        }

        private static void Neutral()
        {
            X.Keyword("DEEP_006", "WW_376");
            Play("DEEP_034", (g, c, s, t) => { if (History.PlayedElementalLastTurn(c)) Engine.Draw(c); });
            Death("DEEP_035", (g, c, s, t) => { foreach (var m in Engine.Board(c)) BonusEffects.GiveRandom(m, s, 1); });
            // Retail presentation from Therazane's own CardDef sub-spells: the deathrattle burst, then the hand-buff spell that
            // targets the doubled hand Elementals (the stat rows sit inside it, so the client shows them with the effect).
            Death("DEEP_036", (g, c, s, t) =>
            {
                Action<IPlayable> twice = p => { int atk = p is Minion ? ((Minion)p).AttackDamage : 0, hp = p is Minion ? ((Minion)p).Health : 0;
                    Engine.Enchant(s, p, "DEEP_036e"); Engine.Stats(p, atk, hp); };
                var hand = c.HandZone.OfType<Minion>().Where(m => IsA(m.Card, Race.ELEMENTAL)).Cast<IPlayable>().ToArray();
                var deck = c.DeckZone.OfType<Minion>().Where(m => IsA(m.Card, Race.ELEMENTAL)).Cast<IPlayable>().ToArray();
                Visuals.SubSpell(g, s, Visuals.TherazaneDeathrattle, new IEntity[0], () => { });
                Visuals.SubSpell(g, s, Visuals.TherazaneHandBuff, hand, () => { foreach (var p in hand) twice(p); });
                foreach (var p in deck) twice(p);
                Diag.Log("Therazane #" + s.Id + " P" + c.PlayerId + ": doubled " + hand.Length + " hand and " + deck.Length + " deck Elementals");
            });
            X.Keyword("DEEP_036e");
            X.Script("DEEP_037", new Power { PowerTask = Chain("DEEP_037", true,
                Step((g, c, s, t) => { s[Tags.Repeat] = Highlander.StartedWithoutDuplicates(c) ? 1 : 0; }),
                new DiscoverThenContinueTask((g, c, s, stack) => s[Tags.Repeat] == 1
                    ? Remember(s, PoolOffers(g, c, x => IsA(x, Race.ELEMENTAL))) : new Card[0]),
                new CustomTask((g, c, s, t, stack) =>
                {
                    var pick = stack.Playables.LastOrDefault();
                    if (pick == null) return;
                    var others = Others(s, pick);
                    SummonPick(c, pick, s as IPlayable);
                    foreach (var other in others) Engine.Hand(c, other, s as IPlayable);
                })) });

            Play("WW_001", (g, c, s, t) => Excavate.Dig(c, s));
            Play("WW_002", (g, c, s, t) => Excavate.Dig(c, s));
            X.Keyword("WW_003", "WW_003e"); // Hooks.Cost
            Adaptive("WW_025", p => History.ElementalStreak(p.Controller));
            X.Keyword("WW_300"); // Hooks.AfterPlay (enemy minion)
            Death("WW_331", (g, c, s, t) => Engine.Hand(c, "WW_331t", s));
            Play("WW_331t", (g, c, s, t) => Engine.Damage(s, Ch(t), Engine.SpellAmount(s, 0)), Target);
            Death("WW_332", (g, c, s, t) => { for (int i = 0; i < 2; i++) Engine.Shuffle(c.Opponent, s, Cards.FromId("WW_331t")); });
            X.Keyword("WW_333"); // Hooks.Howdyfin
            Play("WW_351", (g, c, s, t) =>
            {
                var beast = Engine.DrawWhere(c, p => IsA(p.Card, Race.BEAST));
                if (beast != null && beast.Zone == c.HandZone) { Engine.Enchant(s, beast, "WW_351e"); Engine.Cost(beast, -3); }
            });
            X.Keyword("WW_351e");
            Play("WW_359", (g, c, s, t) =>
            {
                if (c.Hero.Health > 20 || c.BoardZone.IsFull) return;
                var jail = Engine.Create(c, Cards.FromId("WW_359t")) as BoardObject;
                if (jail != null) Generic.PlayLocation(c, g, jail, -1, true);
            });
            Location("WW_359t", LocationTargetKind.Minion, null, (g, c, s, t) =>
            {
                var m = M(t);
                if (m != null && Engine.OnBoard(m)) DormantRules.Make(m, 3, "DEEP_019e", s);
            });
            Play("WW_360", (g, c, s, t) =>
            {
                Engine.CopyTo(c, s, s, Zone.PLAY);
                if (Quickdraw.Played(s)) Engine.CopyTo(c, s, s, Zone.PLAY);
            });
            Play("WW_379", (g, c, s, t) => FlintGive(c, s));
            X.Keyword("WW_379e");
            Play("WW_383", (g, c, s, t) => Engine.Enchant(s, c, "WW_383e"));
            X.Card("WW_383e").Power = new Power { Trigger = new Trigger(TriggerType.DRAW) { TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = T((g, c, s, t) =>
                {
                    var drawn = Engine.EventSource(g) ?? t;
                    if (drawn == null || !Spell(drawn.Card)) return;
                    var ench = s as Enchantment;
                    if (ench != null) ench.Remove();
                    Engine.CopyTo(c, s, drawn, Zone.HAND);
                }) } };
            X.Card("WW_383e").Implemented = true;
            Watch("WW_391", On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => Engine.Draw(c)));
            Death("WW_397", (g, c, s, t) =>
            {
                foreach (var m in Engine.Board(c).Where(m => !IsA(m.Card, Race.ELEMENTAL)).Concat(Engine.Board(c.Opponent)).ToArray())
                    Engine.Damage(s, m, 2);
            });
            Play("WW_398", (g, c, s, t) =>
            {
                var hand = c.HandZone.Where(p => p != s).ToArray();
                foreach (var p in hand)
                {
                    c.HandZone.Remove(p);
                    Generic.ShuffleIntoDeck(c, s, p);
                }
                Engine.Draw(c, hand.Length);
            });
            Death("WW_399", (g, c, s, t) =>
            {
                var mine = Generic.Draw(c);
                var theirs = Generic.Draw(c.Opponent);
                if (mine == null || theirs == null) return;
                if (mine.Cost < theirs.Cost) Engine.Destroy(mine);
                else if (theirs.Cost < mine.Cost) Engine.Destroy(theirs);
            });
            X.Keyword("WW_418", "WW_419"); // Hooks.Attack (50% effects)
            X.Card("WW_419e").Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            P("WW_419e").Enchant = new Enchant(Engine.Fx("Attack_N", 3)) { IsOneTurnEffect = true };
            Watch("WW_420", new Trigger(TriggerType.ATTACK) { TriggerSource = TriggerSource.SELF, SingleTask = T((g, c, s, t) =>
            {
                var me = s as Minion;
                if (me == null) return;
                if (Engine.Chance(g)) me.HasDivineShield = true; else Engine.Lifesteal(me);
            }) });
            Play("WW_421", (g, c, s, t) =>
            {
                foreach (var card in History.DeadFriendly(c, x => OgreGang.Contains(x.Id)).GroupBy(x => x.Id).Select(x => x.First()).ToArray())
                {
                    var m = Engine.Summon(c, card, s);
                    if (m != null) m.HasWindfury = true;
                }
            });
            Play("WW_423", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null || !Engine.Live(m) || c.HandZone.IsFull) return;
                Generic.ReturnToHandBlock(c, m);
                if (m.Zone == c.HandZone) Engine.Enchant(s, m, "WW_423e");
            }, IfAvailable, MinionTarget, Friendly);
            P("WW_423e").Enchant = new Enchant(Engine.Fx("Attack_N", 2), Engine.Fx("Health_N", 2));
            Discover("WW_428", (g, c, s) => History.PlayedElementalLastTurn(c)
                ? Engine.Offer(g, Cards.All.Where(x => x.Collectible && x.Implemented && IsA(x, Race.ELEMENTAL) && x[Excavate.TreasureTag] == 0
                    && !X.Owns(x.Id) && x.Type != CardType.HERO)) : new Card[0], (g, c, s, p) => Take(c, p), true);
            X.Script("WW_431", new Power
            {
                Trigger = On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    s[Tags.Bullets] = s[Tags.Bullets] + 2;
                    s[GameTag.TAG_SCRIPT_DATA_NUM_1] = s[Tags.Bullets];
                    Engine.Enchant(s, s, "WW_431e");
                }),
                DeathrattleTask = T((g, c, s, t) =>
                {
                    int shots = s[Tags.Bullets];
                    for (int i = 0; i < shots && g.State != State.COMPLETE; i++) { Engine.Damage(s, RandomEnemy(c), 1); Engine.Settle(g); }
                })
            });
            X.Keyword("WW_431e");
            Play("WW_433", (g, c, s, t) =>
            {
                if (HoldingOtherOfCost(c, s, 3)) Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == 3)), s);
            });
            Play("WW_434", (g, c, s, t) => { if (t != null && Quickdraw.Played(s)) Engine.Damage(s, Ch(t), 6); }, IfAvailable);
            X.Script("WW_435", new Power { Aura = new Aura(AuraType.BOARD, new Effect(GameTag.RUSH, EffectOperator.SET, 1))
                { Condition = new SelfCondition(p => IsA(p.Card, Race.BEAST)) } });
            X.Keyword("WW_435e");
            Death("WW_440", (g, c, s, t) =>
            {
                var elemental = Engine.Pick(g, c.DeckZone.Where(p => IsA(p.Card, Race.ELEMENTAL)));
                if (elemental != null && !c.BoardZone.IsFull) SummonFromDeck(c, elemental);
                var beast = Engine.Pick(g, c.DeckZone.Where(p => IsA(p.Card, Race.BEAST)));
                if (beast != null && !c.BoardZone.IsFull) SummonFromDeck(c, beast);
            });
            Watch("WW_827", On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => Engine.Hand(c, "WW_816t", s)));
            Play("WW_900", (g, c, s, t) =>
            {
                var m = RandomEnemyMinion(c);
                if (m == null) return;
                var neighbor = Quickdraw.Played(s) ? Engine.Pick(g, Engine.Neighbors(m)) : null;
                Engine.Damage(s, m, 2);
                if (neighbor != null) Engine.Damage(s, neighbor, 2);
            });
            Play("WW_901", (g, c, s, t) => { if (HoldingOtherOfCost(c, s, 2)) Engine.Hand(c, "GAME_005", s); });
            Play("WW_906", (g, c, s, t) => { if (t != null && HoldingOtherOfCost(c, s, 4)) Engine.Damage(s, Ch(t), 4); }, IfAvailable);
        }

        internal static void SummonFromDeck(Controller c, IPlayable card)
        {
            var minion = card as Minion;
            if (minion == null || c.BoardZone.IsFull) return;
            c.DeckZone.Remove(minion);
            Generic.SummonBlock(c.Game, minion, -1, null);
        }

        internal static void FlintGive(Controller c, IPlayable s)
        {
            var card = Engine.Pick(c.Game, Engine.Pool(c.Game, x => x[Quickdraw.Keyword] != 0 && x.Id != "WW_379"));
            var given = Engine.Hand(c, card, s);
            if (given == null) return;
            given[FlintMark] = c.Game.Turn + 1;
            Engine.Enchant(s, given, "WW_379e");
        }

        private static void Reno()
        {
            Play("WW_0700", (g, c, s, t) =>
            {
                SwapBullet(c);
                if (!Highlander.StartedWithoutDuplicates(c)) return;
                foreach (var m in c.Opponent.BoardZone.ToArray())
                {
                    Generic.RemoveFromZone(c.Opponent, m);
                    c.Opponent.SetasideZone.Add(m);
                    m[GameTag.ZONE] = (int)Zone.REMOVEDFROMGAME;
                }
            });
            X.Keyword("WW_0700e1", "WW_0700p4e1");
            // Reno's Handcannon becomes this turn's bullet; bullets swap each turn (Hooks.TurnStart).
            Play("WW_0700p", (g, c, s, t) => { });
            Play("WW_0700p1", (g, c, s, t) => { Engine.Damage(s, Ch(t), 2, true); RefreshMana(c, 2); }, Target);
            Play("WW_0700p2", (g, c, s, t) => { Engine.Damage(s, Ch(t), 2, true); Engine.Armor(s, c, 4); }, Target);
            Play("WW_0700p3", (g, c, s, t) =>
            {
                Engine.Damage(s, Ch(t), 2, true);
                Engine.Settle(g);
                foreach (var m in Engine.Board(c.Opponent).ToArray()) Engine.Damage(s, m, 1, true);
            }, Target);
            Play("WW_0700p4", (g, c, s, t) =>
            {
                Engine.Damage(s, Ch(t), 2, true);
                var m = Engine.Pick(g, Engine.Board(c));
                if (m != null) { Engine.Enchant(s, m, "WW_0700p4e1"); Engine.Stats(m, 2, 2); }
            }, Target);
            X.Script("WW_0700p5", new Power { PowerTask = Chain("WW_0700p5", false,
                Step((g, c, s, t) => Engine.Damage(s, Ch(t), 2, true)),
                Offer((g, c, s) => PoolOffers(g, c, Spell)), Picked((g, c, s, p) => Take(c, p))) }, Target);
            Play("WW_0700p6", (g, c, s, t) =>
            {
                Engine.Damage(s, Ch(t), 2, true);
                Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == 3)), s);
            }, Target);
            Play("WW_0700p7", (g, c, s, t) => { Engine.Damage(s, Ch(t), 2, true); Engine.Draw(c); }, Target);
        }

        internal static void SwapBullet(Controller c)
        {
            var power = c.Hero.HeroPower;
            if (power == null) return;
            string id = power.Card.Id;
            if (id != "WW_0700p" && Array.IndexOf(Bullets, id) < 0) return;
            var next = Engine.Pick(c.Game, Bullets.Where(b => b != id).ToArray());
            bool exhausted = power.IsExhausted;
            Engine.Run(new ReplaceHeroPower(Cards.FromId(next)), c.Game, c, c.Hero);
            if (exhausted && c.Hero.HeroPower != null) c.Hero.HeroPower.IsExhausted = true;
        }
    }
}
