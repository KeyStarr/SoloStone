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
        internal static void CastFree(Controller c, Card spell, ICharacter target, IPlayable source)
        {
            if (spell == null || c.Game.State == State.COMPLETE) return;
            var entity = Engine.Create(c, spell, c.SetasideZone) as Spell;
            if (entity == null) return;
            if (source != null) entity[GameTag.CREATOR] = source.Id;
            Generic.CastSpell(c, c.Game, entity, target, 0);
            c.Game.DeathProcessingAndAuraUpdate();
        }

        private static void Mage()
        {
            X.Keyword("DEEP_000"); // Summoning Ward resolves in Hooks.TurnStart
            Play("DEEP_002", (g, c, s, t) => Engine.Summon(c, Engine.Pick(g, new[] { "DEEP_002t", "DEEP_002t2", "DEEP_002t3" }), s));
            X.Script("DEEP_002t", new Power { Aura = new Aura(AuraType.HAND, Engine.Fx("ReduceCost", 1)) { Condition = SelfCondition.IsSpell } });
            X.Keyword("DEEP_002t2", "DEEP_002t3", "DEEP_002te");
            Adaptive("DEEP_004", p => p.Zone == p.Controller.HandZone ? History.SpellsCastSince(p.Controller, History.EnteredHand(p)) : 0);
            Play("WW_009", (g, c, s, t) => { Engine.Freeze(Ch(t)); Excavate.Dig(c, s); }, Target, Enemy);
            Play("WW_377", (g, c, s, t) =>
            {
                if (Quickdraw.Played(s)) { foreach (var e in Engine.Characters(c.Opponent)) Engine.Damage(s, e, 2, true); return; }
                var m = M(t);
                if (m == null) return;
                foreach (var x in new[] { m }.Concat(Engine.Neighbors(m)).ToArray()) Engine.Damage(s, x, 2, true);
            }, Target, MinionTarget, Enemy);
            X.Keyword("WW_422", "WW_422e", "WW_422e2"); // Azerite Vein resolves in Hooks.AfterPlay
            Play("WW_424", (g, c, s, t) =>
            {
                int copies = History.ElementalStreak(c, s.Id);
                Diag.Log("Overflow Surger #" + s.Id + " P" + c.PlayerId + " turn " + g.Turn + ": streak " + copies + ", copies " + Math.Min(copies, 7 - c.BoardZone.Count));
                for (int i = 0; i < copies && !c.BoardZone.IsFull; i++) Engine.CopyTo(c, s, s, Zone.PLAY);
            });
            Play("WW_425", (g, c, s, t) =>
            {
                var drawn = Engine.DrawWhere(c, p => School(p.Card, Arcane) && p.Card.Id != "WW_425");
                if (drawn != null && drawn.Zone == c.HandZone) { drawn[Tags.Repeat] = g.Turn + 1; Engine.Enchant(s, drawn, "WW_425e"); }
            });
            X.Keyword("WW_425e");
            Play("WW_426", (g, c, s, t) =>
            {
                Excavate.Dig(c, s);
                int shots = c.HandZone.Count;
                for (int i = 0; i < shots && g.State != State.COMPLETE; i++) { Engine.Damage(s, RandomEnemy(c), 1); Engine.Settle(g); }
            });
            Play("WW_427", (g, c, s, t) =>
            {
                int total = Engine.SpellAmount(s, 10);
                for (int i = 0; i < total && g.State != State.COMPLETE; i++) { Engine.Damage(s, RandomEnemy(c), 1); Engine.Settle(g); }
                Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == 10)), s);
            });
            Play("WW_429", (g, c, s, t) =>
            {
                var drawn = Engine.DrawWhere(c, p => IsA(p.Card, Race.ELEMENTAL)) as Minion;
                if (drawn == null || drawn.Zone != c.HandZone) return;
                int cost = (drawn.Cost + 1) / 2, atk = (drawn.AttackDamage + 1) / 2, hp = (drawn.Health + 1) / 2;
                Engine.Enchant(s, drawn, "WW_422e"); Engine.Enchant(s, drawn, "WW_422e2");
                Engine.Cost(drawn, cost, true); Engine.SetStats(drawn, atk, Math.Max(1, hp));
                var half = Engine.Hand(c, drawn.Card, s) as Minion;
                if (half != null) { Engine.Enchant(s, half, "WW_422e"); Engine.Enchant(s, half, "WW_422e2"); Engine.Cost(half, cost, true); Engine.SetStats(half, atk, Math.Max(1, hp)); }
            });
            X.Keyword("WW_430", "WW_430e"); // cost rule in Hooks.Cost
            Play("WW_432", (g, c, s, t) =>
            {
                if (!Excavate.Twice(c)) return;
                for (int i = 0; i < 2; i++)
                {
                    var active = new HashSet<string>(c.SecretZone.Select(p => p.Card.Id));
                    var secret = Engine.Pick(g, Engine.Pool(g, x => x.Class == CardClass.MAGE && x.IsSecret && !active.Contains(x.Id)));
                    if (secret == null || c.SecretZone.IsFull) break;
                    CastFree(c, secret, null, s);
                }
            });
        }

        private static readonly string[] Bandits = { "WW_345t1", "WW_345t2", "WW_345t3", "WW_345t4", "WW_345t5", "WW_345t6", "WW_345t7", "WW_345t8" };

        private static void Paladin()
        {
            Play("DEEP_007", (g, c, s, t) =>
            {
                if (!Excavate.Twice(c)) return;
                foreach (var m in Engine.Board(c.Opponent).ToArray()) Generic.TransformBlock(c.Opponent, Engine.FirstCard("CORE_LOEA10_3", "LOEA10_3", "PRO_001at"), m);
            });
            Play("DEEP_018", (g, c, s, t) => { Engine.DivineShield(M(t)); Excavate.Dig(c, s); }, Target, MinionTarget);
            Play("DEEP_033", (g, c, s, t) => { var me = s as Minion; if (me != null && Engine.OnBoard(me)) BonusEffects.GiveRandom(me, s, 2); Excavate.Dig(c, s); });
            Play("WW_051", (g, c, s, t) =>
            {
                for (int i = 0; i < 3; i++) Engine.Rush(Engine.Summon(c, "WW_051t", s));
                Engine.Summon(c.Opponent, "WW_051t", s, 3);
            });
            X.Keyword("WW_051t");
            Play("WW_335", (g, c, s, t) => { c[Tags.NextHoly] = c[Tags.NextHoly] + 1; });
            X.Keyword("WW_335e");
            Play("WW_336", (g, c, s, t) => { foreach (var e in Engine.Characters(c.Opponent)) Engine.Damage(s, e, 3, true); });
            Adaptive("WW_336", p => p.Controller.Opponent.BoardZone.Count(m => !m.Untouchable));
            Play("WW_337", (g, c, s, t) => { if (Highlander.StartedWithoutDuplicates(c)) { var m = Engine.Hand(c, "WW_337t", s); if (m != null) m[Tags.Revealed] = 1; } });
            X.Keyword("WW_337e");
            // Mirage itself is never playable (it only transforms at the start of your turn).
            var mirageCard = X.Script("WW_337t", new Power());
            SabberStoneCore.Loader.AvailabilityPredicate never = (c, card) => false;
            typeof(Card).GetProperty("PlayAvailabilityPredicate", Expansion.Any).SetValue(mirageCard, never, null);

            var deputy = X.Card("WW_341");
            var aura = new Aura(AuraType.BOARD, Engine.Fx("Attack_N", 2), new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1))
            {
                Condition = new SelfCondition(p => p is Minion && Engine.Live((Minion)p)
                    && p.Controller.BoardZone.Where(m => Engine.Live(m)).OrderBy(m => m.ZonePosition).FirstOrDefault() == p),
                Restless = true
            };
            AuraSpellRules.Declare(deputy, 3, AuraSpellClock.OwnerEnd, null, aura);
            var definitions = (System.Collections.IDictionary)typeof(AuraSpellRules).GetField("Definitions", Expansion.Any).GetValue(null);
            int asset = deputy.AssetId;
            X.OnDispose(() => definitions.Remove(asset));
            X.Keyword("WW_341e");

            Play("WW_342", (g, c, s, t) => { Engine.Enchant(s, s, "WW_342e"); Engine.Stats(s, c.HandZone.Count, 0); });
            X.Keyword("WW_342e");
            Death("WW_344", (g, c, s, t) => Engine.DrawWhere(c, p => School(p.Card, Holy)));
            Play("WW_345", (g, c, s, t) =>
            {
                foreach (var id in Bandits)
                {
                    if (!c.HandZone.IsFull) Engine.Hand(c, id, s);
                    else Engine.Summon(c, id, s);
                }
            });
            X.Keyword(Bandits);
            Play("WW_365", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                Engine.Enchant(s, m, "WW_365e");
                Engine.SetStats(m, 1, 1);
                if (Quickdraw.Played(s)) Engine.Damage(s, m, 1, true);
            }, Target, MinionTarget);
            X.Keyword("WW_365e");
            Adaptive("WW_366", p => p.Zone == p.Controller.HandZone ? p.Controller.HandZone.Count - 1 : 0);
        }

        private static void Priest()
        {
            Play("DEEP_021", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null || !Engine.Live(m) || m.Controller == c) return;
                var card = m.Card;
                Generic.RemoveFromZone(m.Controller, m);
                m.Controller.SetasideZone.Add(m);
                m[GameTag.ZONE] = (int)Zone.REMOVEDFROMGAME;
                Engine.Hand(c, card, s);
            }, Target, MinionTarget, Enemy);
            Watch("DEEP_023", On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                foreach (var x in Engine.Characters(c)) Engine.Heal(s, x, 2);
            }));
            Play("DEEP_024", (g, c, s, t) => { if (t != null && Quickdraw.Played(s)) Engine.Damage(s, Ch(t), 5); }, IfAvailable);
            Play("DEEP_024t", (g, c, s, t) => Engine.Damage(s, Ch(t), 5), IfAvailable);
            Play("DEEP_025", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                Engine.CopyTo(c, s, m, Zone.HAND);
                Engine.Shuffle(c, s, m.Card);
                Engine.CopyTo(c, s, m, Zone.PLAY);
            }, Target, MinionTarget);
            Discover("DEEP_026", (g, c, s) => DeckOffers(c, p => p is Minion), (g, c, s, p) =>
            {
                var drawn = DeckMatch(c, p, x => x is Minion);
                if (drawn == null) return;
                int cost = drawn.Cost;
                Generic.Draw(c, drawn);
                Engine.Heal(s, c.Hero, cost);
            }, false);
            Play("WW_052", (g, c, s, t) =>
            {
                int made = Engine.Summon(c, "WW_052t", s, 10);
                int excess = 10 - made;
                if (excess <= 0) return;
                var bottle = Engine.Hand(c, "WW_052t2", s);
                if (bottle != null) { bottle[Tags.Bottled] = excess; bottle[GameTag.TAG_SCRIPT_DATA_NUM_1] = excess; }
            });
            X.Keyword("WW_052t");
            Play("WW_052t2", (g, c, s, t) => Engine.Summon(c, "WW_052t", s, Math.Max(1, s[Tags.Bottled])));
            Play("WW_053", (g, c, s, t) =>
            {
                foreach (var card in History.OpponentPlayedLastTurnCards(c)) Engine.Hand(c, card, s);
            });
            Play("WW_381", (g, c, s, t) => Engine.Damage(s, s as ICharacter, 4));
            DiscoverDeckOrEnemy();
            Adaptive("WW_387", p => History.OneCostPlayed(p.Controller));
            Play("WW_392", (g, c, s, t) =>
            {
                if (!Highlander.StartedWithoutDuplicates(c)) return;
                var picks = Engine.Sample(g, c.DeckZone.Where(p => p is Minion).GroupBy(p => p.Card.Id).Select(x => x.First()).ToArray(), 4);
                foreach (var p in picks)
                {
                    var m = Engine.Summon(c, p.Card, s);
                    if (m != null) { Engine.Enchant(s, m, "WW_392e"); Engine.SetStats(m, 5, 5); }
                }
            });
            X.Keyword("WW_392e");
            Play("WW_393", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                int amount = Engine.SpellAmount(s, 10);
                int excess = Math.Max(0, amount - m.Health);
                Engine.Damage(s, m, amount);
                if (excess <= 0) return;
                var bottle = Engine.Hand(c, "WW_393t", s);
                if (bottle != null) { bottle[Tags.Bottled] = excess; bottle[GameTag.TAG_SCRIPT_DATA_NUM_1] = excess; }
            }, Target, MinionTarget, Enemy);
            Play("WW_393t", (g, c, s, t) => Engine.Damage(s, Ch(t), Math.Max(1, s[Tags.Bottled])), Target, MinionTarget, Enemy);
            Play("WW_394", (g, c, s, t) =>
            {
                foreach (var p in c.HandZone.Where(p => p != s && p.Cost == 1).ToArray()) Engine.CopyTo(c, s, p, Zone.HAND);
            });
            Play("WW_395", (g, c, s, t) =>
            {
                var x = Ch(t);
                if (x == null) return;
                int amount = Engine.HealAmount(s, 8);
                int excess = Math.Max(0, amount - x.Damage);
                Engine.Heal(s, x, 8);
                if (excess <= 0) return;
                var bottle = Engine.Hand(c, "WW_395t", s);
                if (bottle != null) { bottle[Tags.Bottled] = excess; bottle[GameTag.TAG_SCRIPT_DATA_NUM_1] = excess; }
            }, Target, Damaged);
            Play("WW_395t", (g, c, s, t) => Engine.Heal(s, Ch(t), Math.Max(1, s[Tags.Bottled])), Target);
            Play("WW_600", (g, c, s, t) =>
            {
                var pick = Engine.Pick(g, c.Opponent.HandZone.Where(p => p is Minion));
                if (pick == null) return;
                var m = Engine.Summon(c, pick.Card, s);
                if (m != null) { Engine.Enchant(s, m, "WW_600e"); Engine.SetStats(m, 4, 4); }
            });
            X.Keyword("WW_600e");
        }

        private static void DiscoverDeckOrEnemy()
        {
            Discover("WW_384", (g, c, s) =>
            {
                bool enemy = Quickdraw.Played(s);
                s[Tags.Repeat] = enemy ? 1 : 0;
                return Engine.Offer(g, (enemy ? c.Opponent.DeckZone : c.DeckZone).Where(p => Spell(p.Card)).Select(p => p.Card));
            }, (g, c, s, p) =>
            {
                if (s[Tags.Repeat] == 1) { Engine.Hand(c, p.Card, s); return; }
                var drawn = DeckMatch(c, p, x => Spell(x.Card));
                if (drawn != null) Generic.Draw(c, drawn);
            }, true);
        }
    }
}
