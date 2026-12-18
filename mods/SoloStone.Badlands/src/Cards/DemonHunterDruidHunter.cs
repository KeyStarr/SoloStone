using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Badlands
{
    internal static partial class CardScripts
    {
        private static readonly GameTag DieA = (GameTag)39444, DieB = (GameTag)39445;
        private static readonly System.Reflection.PropertyInfo EventData = typeof(Game).GetProperty("CurrentEventData", Expansion.Any);

        internal static void ForcedAttack(Controller c, ICharacter attacker, ICharacter target)
        {
            if (attacker == null || target == null || attacker.IsDead || target.IsDead || c.Game.State == State.COMPLETE) return;
            // AttackBlock replaces the game's current event data; a forced attack inside a play must give it back.
            var saved = EventData.GetValue(c.Game, null);
            try { Generic.AttackBlock(c, attacker, target, true, false); }
            finally { EventData.SetValue(c.Game, saved, null); }
            c.Game.DeathProcessingAndAuraUpdate();
        }

        private static bool HoldingDragon(Controller c, IPlayable self)
        {
            return c.HandZone.Any(p => p != self && IsA(p.Card, Race.DRAGON));
        }

        private static void RefreshMana(Controller c, int amount)
        {
            int refresh = Math.Min(amount, c.UsedMana);
            c.UsedMana -= refresh;
        }

        private static void DemonHunter()
        {
            // Shadestone Skulker: borrows your weapon, gives it back on death.
            PlayAndDeath("DEEP_012", (g, c, s, t) =>
            {
                var weapon = c.Hero.Weapon;
                var me = s as Minion;
                if (weapon == null || me == null) return;
                int atk = weapon.AttackDamage, dur = weapon.Durability;
                c.Hero.ClearWeapon();
                c.SetasideZone.Add(weapon);
                me[Tags.Borrowed] = weapon.Id;
                Engine.Enchant(s, me, "DEEP_012e");
                Engine.Stats(me, atk, dur);
            }, (g, c, s, t) =>
            {
                IPlayable held;
                if (s[Tags.Borrowed] == 0 || !g.IdEntityDic.TryGetValue(s[Tags.Borrowed], out held)) return;
                var weapon = held as Weapon;
                if (weapon == null || weapon.Zone != weapon.Controller.SetasideZone) return;
                s[Tags.Borrowed] = 0;
                c.SetasideZone.Remove(weapon);
                c.Hero.AddWeapon(weapon);
                if (weapon.Card.Power != null && weapon.Card.Power.Trigger != null) weapon.Card.Power.Trigger.Activate(weapon);
                if (weapon.Card.Power != null && weapon.Card.Power.Aura != null) weapon.Card.Power.Aura.Activate(weapon);
            });
            X.Keyword("DEEP_012e");
            Play("DEEP_013", (g, c, s, t) =>
            {
                foreach (var m in Engine.Board(c).Concat(Engine.Board(c.Opponent)).ToArray()) Engine.Damage(s, m, 2, true);
                c[Tags.FelFissureTurns] = c[Tags.FelFissureTurns] + 1;
            });
            Play("DEEP_013t", (g, c, s, t) => { foreach (var m in Engine.Board(c).Concat(Engine.Board(c.Opponent)).ToArray()) Engine.Damage(s, m, 2, true); });

            X.Script("WW_400", new Power { PowerTask = Chain("WW_400", true,
                Step((g, c, s, t) => { s[DieA] = 1 + Engine.Next(g, 6); s[DieB] = 1 + Engine.Next(g, 6); }),
                Offer((g, c, s) => PoolOffers(g, c, x => x.Cost == s[DieA])), Picked((g, c, s, p) => Take(c, p)),
                Offer((g, c, s) => PoolOffers(g, c, x => x.Cost == s[DieB])), Picked((g, c, s, p) => Take(c, p)),
                Offer((g, c, s) => s[DieA] == s[DieB] ? PoolOffers(g, c, x => x.Cost == s[DieA]) : new Card[0]),
                Picked((g, c, s, p) => Take(c, p))) });
            for (int i = 1; i <= 6; i++)
            {
                int cost = i;
                Discover("WW_400t" + i, (g, c, s) => PoolOffers(g, c, x => x.Cost == cost), (g, c, s, p) => Take(c, p), false);
            }

            Play("WW_401", (g, c, s, t) =>
            {
                if (!Highlander.StartedWithoutDuplicates(c)) return;
                for (int i = 0; i < 6; i++)
                {
                    var target = Engine.Pick(g, c.Opponent.HandZone.OfType<Minion>().Where(m => m.Health > 0));
                    if (target == null) break;
                    Engine.Stats(target, 0, -2);
                    if (target.Health <= 0) Generic.DiscardBlock(c.Opponent, target);
                }
            });

            X.Keyword("WW_402"); // reactions in Hooks.AfterPlay
            Play("WW_403", (g, c, s, t) =>
            {
                Engine.Damage(s, Ch(t), 3, true);
                if (Quickdraw.Played(s)) c.Opponent[Tags.SandNextCard] = c.Opponent[Tags.SandNextCard] + 1;
            }, Target);
            X.Keyword("WW_403e", "WW_403e1", "WW_403e2");
            Discover("WW_404", (g, c, s) => PoolOffers(g, c, x => IsA(x, Race.NAGA)), (g, c, s, p) =>
            {
                bool naga = History.PlayedCardsSince(c, History.EnteredHand(s)).Any(x => IsA(x, Race.NAGA));
                var h = Take(c, p);
                if (h != null && naga) Engine.Cost(h, -1);
            }, false);
            Play("WW_405", (g, c, s, t) =>
            {
                int total = Engine.SpellAmount(s, 6);
                for (int i = 0; i < total && g.State != State.COMPLETE; i++)
                {
                    var enemies = Engine.Characters(c.Opponent);
                    if (enemies.Length == 0) break;
                    int low = enemies.Min(e => e.Health);
                    Engine.Damage(s, Engine.Pick(g, enemies.Where(e => e.Health == low)), 1, false);
                    Engine.Settle(g);
                }
            });
            Play("WW_406", (g, c, s, t) => { if (OutcastRules.PlayedFromEdge(s)) Engine.CopyTo(c, s, s, Zone.PLAY); });
            Play("WW_407", (g, c, s, t) =>
            {
                if (History.SpellsCastSince(c, History.EnteredHand(s)) > 0) Engine.Enchant(s, c.Hero, "WW_407e");
            });
            P("WW_407e").Enchant = new Enchant(Engine.Fx("Attack_N", 3)) { IsOneTurnEffect = true };
            X.Card("WW_407e").Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            Play("WW_408", (g, c, s, t) =>
            {
                var card = Engine.DrawWhere(c, p => p.Card[GameTag.OUTCAST] != 0);
                if (card != null && card.Zone == c.HandZone && card.ZonePosition != 0)
                {
                    c.HandZone.Remove(card);
                    c.HandZone.Add(card, 0);
                }
            });
            Play("WW_409", (g, c, s, t) =>
            {
                Engine.Damage(s, Ch(t), 2, true);
                c[Tags.LoadedNaga]++; c[Tags.LoadedFel]++; c[Tags.LoadedWeapon]++;
            }, Target);
            X.Keyword("WW_409e", "WW_409e1", "WW_409e2", "WW_409e3");
        }

        internal static SabberStoneCore.Tasks.ISimpleTask NestRecipe;

        private static void Druid()
        {
            P("DEEP_027").PowerTask = null;
            X.Keyword("DEEP_027", "DEEP_027t");
            Play("DEEP_027a", (g, c, s, t) =>
            {
                foreach (var p in Engine.Sample(g, c.HandZone.ToArray(), 2)) Generic.DiscardBlock(c, p);
            });
            Play("DEEP_027b", (g, c, s, t) => { if (c.BaseMana > 0) Generic.ChangeManaCrystal(c, -1, false); });
            Play("DEEP_029", (g, c, s, t) =>
            {
                if (c.RemainingMana != 0) return;
                int crystals = c.BaseMana;
                for (int i = 0; i < crystals && g.State != State.COMPLETE; i++) { Engine.Damage(s, RandomEnemy(c), 1); Engine.Settle(g); }
            });
            Play("WW_816", (g, c, s, t) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var d = Engine.DrawWhere(c, p => IsA(p.Card, Race.DRAGON));
                    if (d != null && d.Zone == c.HandZone) Engine.Enchant(s, d, "WW_816e");
                }
            });
            P("WW_816e").Enchant = new Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 1));
            X.Keyword("WW_816t");
            Discover("WW_818", (g, c, s) => PoolOffers(g, c, x => Minion(x) && x.Cost == 2), (g, c, s, p) =>
            {
                var m = Engine.Summon(c, p.Card, s);
                if (m != null) { Engine.Enchant(s, m, "WW_818e"); Engine.SetStats(m, 1, 2); }
            }, false);
            X.Keyword("WW_818e");
            Play("WW_819", (g, c, s, t) => { if (HoldingDragon(c, s)) Generic.ChangeManaCrystal(c, 1, false); });
            Play("WW_820", (g, c, s, t) => { if (t != null && HoldingDragon(c, s)) Engine.Damage(s, Ch(t), 5); },
                PlayReq.REQ_TARGET_IF_AVAILABLE_AND_DRAGON_IN_HAND, MinionTarget, Enemy);
            Play("WW_821t1", (g, c, s, t) => Engine.GiveRandom(c, x => IsA(x, Race.DRAGON) && x.Cost <= 5, 2, s));
            Play("WW_821t2", (g, c, s, t) => Engine.GiveRandom(c, x => IsA(x, Race.DRAGON) && x.Cost > 5, 2, s));
            P("WW_821").PowerTask = null;
            Play("WW_822", (g, c, s, t) =>
            {
                int dragons = c.HandZone.Count(p => IsA(p.Card, Race.DRAGON));
                for (int i = 0; i < dragons && !c.BoardZone.IsFull; i++) Engine.CopyTo(c, s, s, Zone.PLAY);
            });
            Play("WW_823", (g, c, s, t) =>
            {
                Engine.Heal(s, Ch(t), 7);
                if (Quickdraw.Played(s)) RefreshMana(c, 2);
            }, Target);
            Play("WW_824", (g, c, s, t) => { if (Highlander.StartedWithoutDuplicates(c)) Engine.Summon(c, "WW_824t", s); });
            // The recipe is registered (key Deferred.NestRecipe) and started after the draw by Deferred.RunPending, so the
            // player really Discovers; the trigger only queues it.
            NestRecipe = DiscoverTask("WW_824t", (g, c, s) => PoolOffers(g, c, x => IsA(x, Race.DRAGON)), (g, c, s, p) =>
                {
                    var h = Take(c, p);
                    if (h != null) { Engine.Enchant(s, h, "WW_824e"); Engine.Cost(h, -4); }
                }, false);
            X.Script("WW_824t", new Power { Trigger = new Trigger(TriggerType.TURN_START) { TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = T((g, c, s, t) => Deferred.Mark(s)) } });
            X.Keyword("WW_824e");
            Adaptive("WW_825", p => History.DragonsSummoned(p.Controller));
            Play("WW_826", (g, c, s, t) => { if (HoldingDragon(c, s)) RefreshMana(c, 4); });
        }

        private static readonly string[] Chameleons = { "WW_810t1", "WW_810t2", "WW_810t3", "WW_810t4", "WW_810t5", "WW_810t6", "WW_810t7", "WW_810t8" };
        // BonusEffects.Pool order: TAUNT, WINDFURY, DIVINE_SHIELD, POISONOUS, ELUSIVE, RUSH, LIFESTEAL, REBORN.
        private static readonly int[] ChameleonForBonus = { 1, 3, 0, 5, 4, 2, 6, 7 };

        internal static void GrantBonus(Minion m, GameTag keyword)
        {
            if (keyword == BonusEffects.Elusive) { m.CantBeTargetedBySpells = true; m[GameTag.CANT_BE_TARGETED_BY_HERO_POWERS] = 1; }
            else if (keyword == GameTag.RUSH) Engine.Rush(m);
            else if (keyword == GameTag.WINDFURY) m.HasWindfury = true;
            else if (keyword == GameTag.DIVINE_SHIELD) m.HasDivineShield = true;
            else if (keyword == GameTag.REBORN) Engine.Reborn(m);
            else m[keyword] = 1;
        }

        private static void Hunter()
        {
            X.Script("DEEP_001", new Power { PowerTask = Chain("DEEP_001", false,
                Offer((g, c, s) => PoolOffers(g, c, x => IsA(x, Race.BEAST))),
                Picked((g, c, s, p) => { var h = Take(c, p); s[DieA] = h == null ? 0 : h.Id; }),
                Offer((g, c, s) => PoolOffers(g, c, x => IsA(x, Race.UNDEAD))),
                Picked((g, c, s, p) =>
                {
                    var b = Take(c, p);
                    IPlayable a;
                    if (b == null || s[DieA] == 0 || !g.IdEntityDic.TryGetValue(s[DieA], out a)) return;
                    var first = a as Minion; var second = b as Minion;
                    if (first == null || second == null) return;
                    int fa = first.AttackDamage, fh = first.Health, sa = second.AttackDamage, sh = second.Health;
                    Engine.Enchant(s, first, "DEEP_001e"); Engine.SetStats(first, sa, sh);
                    Engine.Enchant(s, second, "DEEP_001e"); Engine.SetStats(second, fa, fh);
                })) });
            X.Keyword("DEEP_001e");
            Play("DEEP_003", (g, c, s, t) =>
            {
                int amount = Engine.SpellAmount(s, 1);
                Engine.Damage(s, Ch(t), amount);
                Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == amount)), s);
            }, Target);
            Death("DEEP_005", (g, c, s, t) =>
            {
                var pool = Engine.Pool(g, x => Minion(x) && x.Cost <= 3 && x[GameTag.DEATHRATTLE] != 0);
                for (int i = 0; i < 2; i++) Engine.Summon(c, Engine.Pick(g, pool), s);
            });
            Play("WW_806", (g, c, s, t) => Engine.Summon(c, "WW_806t", s, 2));
            X.Keyword("WW_806t");
            Death("WW_807", (g, c, s, t) =>
            {
                Engine.DrawWhere(c, p => IsA(p.Card, Race.BEAST));
                foreach (var m in c.HandZone.OfType<Minion>().ToArray()) Engine.Enchant(s, m, "WW_807e");
            });
            P("WW_807e").Enchant = new Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 1));
            Play("WW_808", (g, c, s, t) => { if (Quickdraw.Played(s)) Engine.Enchant(s, s as ICharacter, "WW_808e"); });
            P("WW_808e").Enchant = new Enchant(GameTag.IMMUNE, EffectOperator.SET, 1) { IsOneTurnEffect = true };
            X.Card("WW_808e").Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            Death("WW_809", (g, c, s, t) => { if (s[GameTag.ATK] >= 4 || (s as Minion) != null && ((Minion)s).AttackDamage >= 4) Engine.Summon(c, "WW_809", s); });
            Play("WW_810", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                var eligible = BonusEffects.Eligible(m);
                int index = eligible.Length == 0 ? 0 : ChameleonForBonus[BonusEffects.Pool.ToList().IndexOf(eligible[Engine.Next(g, eligible.Length)])];
                Engine.Enchant(s, m, Chameleons[index] + "e1");
                Engine.Stats(m, 3, 3);
                if (eligible.Length > 0) GrantBonus(m, BonusEffects.Pool[Array.IndexOf(ChameleonForBonus, index)]);
            }, Target, MinionTarget);
            for (int i = 0; i < Chameleons.Length; i++)
            {
                string token = Chameleons[i];
                X.Keyword(token);
                P(token + "e1").DeathrattleTask = T((g, c, s, t) => Engine.Summon(c, token, s));
            }
            Play("WW_811", (g, c, s, t) =>
            {
                var m = Engine.DrawWhere(c, p => p is Minion);
                if (m != null && m.Zone == c.HandZone) { Engine.Enchant(s, m, "WW_811e"); }
            });
            var hat = P("WW_811e");
            hat.Enchant = new Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 1));
            hat.DeathrattleTask = T((g, c, s, t) => Engine.Hand(c, "WW_811", s));
            Play("WW_812", (g, c, s, t) => { foreach (var m in Engine.Board(c)) Engine.Enchant(s, m, "WW_812e"); });
            P("WW_812e").DeathrattleTask = T((g, c, s, t) => Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => IsA(x, Race.BEAST) && x.Cost <= 3)), s));
            X.Script("WW_813", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO,
                SingleTask = T((g, c, s, t) => Engine.Hand(c, ArcaneShot(), s)) } });
            Fx spur = (g, c, s, t) =>
            {
                int atk = s is Minion ? ((Minion)s).AttackDamage : s[GameTag.ATK];
                Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => IsA(x, Race.BEAST) && x.Cost == atk)), s);
            };
            PlayAndDeath("WW_814", spur, spur);
            Play("WW_815", (g, c, s, t) =>
            {
                var me = s as Minion;
                if (me == null || !Highlander.StartedWithoutDuplicates(c)) return;
                Engine.Enchant(s, me, "WW_815e");
                foreach (var enemy in Engine.Board(c.Opponent).Cast<ICharacter>().Concat(new ICharacter[] { c.Opponent.Hero }).ToArray())
                {
                    if (!Engine.Live(me)) break;
                    ForcedAttack(c, me, enemy);
                }
            });
            P("WW_815e").Enchant = new Enchant(GameTag.IMMUNE, EffectOperator.SET, 1) { IsOneTurnEffect = true };
            X.Card("WW_815e").Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
        }

        private static Card ArcaneShot()
        {
            Card card;
            try { card = Cards.FromId("CORE_DS1_185"); if (card != null && card.Implemented) return card; } catch (KeyNotFoundException) { }
            return Cards.FromId("DS1_185");
        }
    }
}
