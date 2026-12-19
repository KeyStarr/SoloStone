using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Titans
{
    internal static partial class CardEffects
    {
        internal static void Install(Expansion sets)
        {
            DeathKnight(sets);
            Druid(sets);
            Hunter(sets);
            Mage(sets);
            Paladin(sets);
            Priest(sets);
            Rogue(sets);
            Shaman(sets);
            Warlock(sets);
            Warrior(sets);
            DemonHunter(sets);
            Neutral(sets);
            InstallAdditional(sets);
            MagneticRules.Register(sets);
            TitanAbilities.Install(sets);
        }

        private const PlayReq Target = PlayReq.REQ_TARGET_TO_PLAY;
        private const PlayReq MinionTarget = PlayReq.REQ_MINION_TARGET;
        private const PlayReq Friendly = PlayReq.REQ_FRIENDLY_TARGET;
        private const PlayReq Enemy = PlayReq.REQ_ENEMY_TARGET;

        private static Card Play(Expansion sets, string id, Action<Game, Controller, IPlayable, IPlayable> effect, params PlayReq[] requirements)
        {
            return sets.Script(id, new Power { PowerTask = Engine.Do(effect) }, requirements);
        }

        private static void Death(Expansion sets, string id, Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            sets.Script(id, new Power { DeathrattleTask = Engine.Do(effect) });
        }

        private static Trigger Trigger(TriggerType type, TriggerSource source, Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            return new Trigger(type) { TriggerSource = source, SingleTask = Engine.Do(effect) };
        }

        private static void Watch(Expansion sets, string id, TriggerType type, TriggerSource source,
            Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            sets.Script(id, new Power { Trigger = Trigger(type, source, effect) });
        }

        private static void Discover(Expansion sets, string id, Func<Game, Controller, Card[]> pool,
            Action<Game, Controller, IPlayable, IPlayable> onPick, bool minion = false)
        {
            var offer = new DiscoverThenContinueTask((game, owner, source, stack) => Offer(game, pool(game, owner)));
            var take = new CustomTask((game, owner, source, target, stack) =>
            {
                var pick = Engine.Picked(stack);
                if (pick != null) onPick(game, owner, (IPlayable)source, pick);
            });
            var recipe = minion
                ? (ISimpleTask)new DecisionBattlecryTask("titans/" + id + "/discover", offer, take)
                : new DecisionSpellTask("titans/" + id + "/discover", offer, take);
            sets.Script(id, new Power { PowerTask = recipe });
        }

        private static IPlayable Take(Controller owner, IPlayable pick)
        {
            if (pick == null || owner.HandZone.IsFull) return null;
            Generic.AddHandPhase(owner, owner.SetasideZone.Remove(pick));
            return pick;
        }

        internal static int CastCount(Controller owner)
        {
            return owner.Game.HistoryFacts.Query.Casts().Count(cast => cast.ControllerId == owner.Id && cast.Outcome != HistoryCastOutcome.Started);
        }

        internal static int SchoolCount(Controller owner)
        {
            return CastSchools(owner).Count;
        }

        internal static HashSet<int> CastSchools(Controller owner)
        {
            return new HashSet<int>(owner.Game.HistoryFacts.Query.Casts()
                .Where(cast => cast.ControllerId == owner.Id && cast.SpellSchool != 0 && cast.Outcome != HistoryCastOutcome.Started)
                .Select(cast => cast.SpellSchool));
        }

        internal static int PlayedSchoolThisTurn(Controller owner, int school)
        {
            return owner.Game.HistoryFacts.Query.Casts().Count(cast => cast.Turn == owner.Game.Turn && cast.ControllerId == owner.Id
                && cast.SpellSchool == school && cast.Outcome != HistoryCastOutcome.Started);
        }

        private static void CostOfHand(Controller owner, Predicate<IPlayable> filter, int change)
        {
            foreach (var card in owner.HandZone.Where(card => filter(card))) Engine.Cost(card, change);
        }

        private static void SummonCopy(Controller owner, IPlayable creator, IPlayable source)
        {
            Engine.CopyToBoard(owner, creator, source);
        }

        private static void DeathKnight(Expansion sets)
        {
            for (int i = 0; i < Plagues.Ids.Length; i++)
            {
                int plague = i;
                sets.Script(Plagues.Ids[plague], new Power { TopdeckTask = Engine.Do((g, c, s, t) =>
                {
                    Plagues.Resolve(c, s, plague);
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove(s));
                    Engine.Draw(c);
                    if (!c.Hero.IsDead) Plagues.Flush(c, s);
                }) });
            }
            Plagues.Install(sets);
            Death(sets, "TTN_450", (g, c, s, t) => Plagues.Shuffle(c, s, 2));
            Play(sets, "TTN_454", (g, c, s, t) =>
            {
                Engine.Damage(s, t, 3, true);
                Plagues.Shuffle(c, s, 2);
            }, Target);
            Play(sets, "TTN_455", (g, c, s, t) =>
            {
                var plague = Engine.Pick(g, c.Opponent.DeckZone.Where(card => Plagues.IsPlague(card.Card.Id)));
                if (plague == null) return;
                c.Opponent.GraveyardZone.Add(c.Opponent.DeckZone.Remove(plague));
                foreach (var enemy in Engine.Board(c.Opponent)) Engine.Damage(s, enemy, 3);
            });
            Play(sets, "TTN_457", (g, c, s, t) =>
            {
                if (t != null && CorpseRules.TrySpend(c, 3, s)) Engine.Damage(s, t, 3);
            }, PlayReq.REQ_TARGET_IF_AVAILABLE);
            Play(sets, "TTN_457t", (g, c, s, t) =>
            {
                CorpseRules.Gain(c, 3);
                Engine.Damage(s, t, 3);
            }, PlayReq.REQ_TARGET_IF_AVAILABLE);
            sets.Keyword("TTN_459");
            Watch(sets, "TTN_736", TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t) => Plagues.Shuffle(c, s, 1));
            Play(sets, "TTN_850", (g, c, s, t) =>
            {
                c.Opponent[Plagues.Unending] = 1;
                foreach (string id in Plagues.Ids) Plagues.ShuffleOne(c, s, id);
            });
            Watch(sets, "YOG_512", TriggerType.AFTER_SUMMON, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                var summoned = t as Minion;
                if (summoned != null && summoned.Controller == c && summoned.Card.IsRace(Race.UNDEAD))
                    summoned[GameTag.POISONOUS] = 1;
            });
            Expansion.Targeting(Play(sets, "YOG_513", (g, c, s, t) =>
            {
                if (t == null) return;
                Engine.Stats(t, 2, 2);
                if (CorpseRules.TrySpend(c, 5, s)) SummonCopy(c, s, t);
            }, Target, MinionTarget, Friendly), t => t.Card.IsRace(Race.UNDEAD));
        }

        private static void Druid(Expansion sets)
        {
            Play(sets, "TTN_926a", (g, c, s, t) => Engine.Summon(c, "TTN_950t2", s, 3));
            Play(sets, "TTN_926b", (g, c, s, t) =>
            {
                foreach (var treant in Engine.Board(c).Where(m => m.Card.Name == "Treant"))
                    Generic.ChangeEntityBlock(c, treant, Cards.FromId("TTN_903t4"), true);
            });
            Expansion.Entourage(sets.Script("TTN_926", new Power()), new[] { "TTN_926a", "TTN_926b" });
            Expansion.Targeting(Play(sets, "TTN_927", (g, c, s, t) =>
            {
                if (t != null) Generic.ChangeEntityBlock(c, t, Cards.FromId("TTN_903t4"), true);
            }, PlayReq.REQ_TARGET_IF_AVAILABLE, MinionTarget, Friendly), t => t.Card.Name == "Treant");
            Play(sets, "TTN_930", (g, c, s, t) => { Engine.Draw(c); c.Hero.Armor += 5; });
            Play(sets, "TTN_930t", (g, c, s, t) => { Engine.Draw(c, 2); c.Hero.Armor += 10; });
            Play(sets, "TTN_950", (g, c, s, t) => Engine.Summon(c, "TTN_950t", s, 2));
            Play(sets, "TTN_950t3", (g, c, s, t) => Engine.Summon(c, "TTN_950t2", s, 2));
            Play(sets, "TTN_951", (g, c, s, t) => Engine.DrawWhere(c, x => x.Card.ChooseOne));
            Play(sets, "TTN_951t", (g, c, s, t) =>
            {
                var draw = Engine.DrawWhere(c, x => x.Card.ChooseOne);
                if (draw != null && draw.Zone == c.HandZone) draw[GameTag.CHOOSE_BOTH] = 1;
            });
            Play(sets, "TTN_954", (g, c, s, t) =>
            {
                foreach (var ally in Engine.Board(c)) Engine.Stats(ally, 2, 2);
            });
            sets.Script("YOG_403", new Power
            {
                PowerTask = new SummonTask("TTN_950t2"),
                DeathrattleTask = new SummonTask("TTN_950t2")
            });
            Play(sets, "YOG_528", (g, c, s, t) =>
            {
                if (CastCount(c) >= 5) c.UsedMana = Math.Max(0, c.UsedMana - 4);
            });
        }

        private static void Hunter(Expansion sets)
        {
            Play(sets, "TTN_080", (g, c, s, t) =>
            {
                if (!Conditions.StrongAlly(s)) return;
                Engine.Enchant(s, s, "TTN_080e1");
            });
            sets.Script("TTN_080e1", new Power { Enchant = new Enchant(Engine.Fx("Attack_N", 2), Engine.Fx("Health_N", 2)) });
            Play(sets, "TTN_081", (g, c, s, t) =>
            {
                for (int i = 0; i < 3 && !c.HandZone.IsFull; i++)
                    Engine.Cost(Engine.Hand(c, "TTN_081t"), 1, set: true);
            });
            Play(sets, "YOG_505", (g, c, s, t) =>
            {
                foreach (var minion in c.HandZone.Concat(c.DeckZone).Concat(Engine.Board(c)).OfType<Minion>().ToArray())
                    Engine.Stats(minion, 1, 0);
            });
            Death(sets, "YOG_506", (g, c, s, t) =>
            {
                int attack = DeathContextRules.AttackAtDeath(s);
                Engine.Summon(c, "YOG_506t", s, m => Engine.SetStats(m, attack, attack));
            });
        }

        private static void Mage(Expansion sets)
        {
            Play(sets, "TTN_085", (g, c, s, t) => Engine.Draw(c, 2));
            Play(sets, "TTN_478", (g, c, s, t) =>
            {
                int damage = Displays.Inquisitive(s);
                foreach (var minion in Engine.Board(c.Opponent)) Engine.Damage(s, minion, damage);
            });
            Play(sets, "TTN_480", (g, c, s, t) =>
            {
                for (int i = 0, count = SchoolCount(c); i < count && !c.BoardZone.IsFull; i++)
                {
                    int index = Engine.Next(g, 8);
                    Engine.Summon(c, "TTN_480t" + (index == 0 ? "" : index.ToString()), s);
                }
            });
            Play(sets, "YOG_518", (g, c, s, t) => { if (CastCount(c) >= 5) Engine.Draw(c, 2); });
        }

        private static void Paladin(Expansion sets)
        {
            Play(sets, "TTN_853", (g, c, s, t) =>
            {
                if (t == null) return;
                var minion = (Minion)t;
                minion.Damage = 0;
                Engine.Fx("SetMaxHealth", 1).ApplyTo(minion);
                foreach (var target in Engine.Characters(c.Opponent)) Engine.Damage(s, target, 1, true);
            }, Target, MinionTarget, Enemy);
            Play(sets, "YOG_509", (g, c, s, t) =>
            {
                var chosen = (Minion)t;
                Engine.Stats(chosen, 2, 2);
                foreach (var minion in Engine.Board(c).Concat(Engine.Board(c.Opponent)).Where(m => m.Id != chosen.Id))
                    Engine.Damage(s, minion, chosen.AttackDamage);
            }, Target, MinionTarget, Friendly);
            Death(sets, "YOG_510", (g, c, s, t) =>
            {
                var minion = Engine.DrawWhere(c, card => card.Card.Type == CardType.MINION);
                if (minion == null || minion.Zone != c.HandZone) return;
                Engine.Enchant(s, minion, "YOG_510e");
                Engine.Cost(minion, 5, set: true);
            });
            sets.Script("YOG_510e", new Power { Enchant = new Enchant(Engine.Fx("SetAttack", 5), Engine.Fx("SetMaxHealth", 5)) });
            sets.Keyword("YOG_510e2");
            Play(sets, "YOG_525", (g, c, s, t) =>
            {
                foreach (var minion in c.HandZone.OfType<Minion>()) Engine.Stats(minion, 1, 1);
            });
            Play(sets, "YOG_525t", (g, c, s, t) =>
            {
                foreach (var minion in c.HandZone.OfType<Minion>()) Engine.Stats(minion, 2, 2);
            });
        }

        private static void Priest(Expansion sets)
        {
            Play(sets, "TTN_483", (g, c, s, t) =>
            {
                foreach (var minion in Engine.Board(c.Opponent))
                {
                    Engine.Stats(minion, -2, 0);
                    if (minion.AttackDamage == 0) minion.ToBeDestroyed = true;
                }
            });
            Play(sets, "YOG_508", (g, c, s, t) =>
            {
                if (t.Controller == c) Engine.Heal(s, (ICharacter)t, 6);
                else Engine.Damage(s, t, 3, true);
            }, Target);
        }

        private static void Rogue(Expansion sets)
        {
            Play(sets, "TTN_719", (g, c, s, t) => Sparkbots(c, 3));
            Play(sets, "TTN_922", (g, c, s, t) =>
            {
                foreach (var card in c.HandZone.Take(2).ToArray())
                    Generic.ShuffleIntoDeck(c, s, c.HandZone.Remove(card));
                Engine.Draw(c, 3);
            });
            sets.Script("YOG_526", new Power
            {
                PowerTask = Engine.Do((g, c, s, t) => Engine.Damage(s, t, 3, true)),
                ComboTask = Engine.Do((g, c, s, t) => { Engine.Damage(s, t, 3, true); Engine.Hand(c, "YOG_514"); })
            }, Target);
            Expansion.TargetWhile(Play(sets, "YOG_527", (g, c, s, t) =>
            {
                if (Conditions.OtherMech(s)) Engine.Damage(s, t, 4);
            }, PlayReq.REQ_TARGET_IF_AVAILABLE), Conditions.OtherMech);
        }

        private static void Shaman(Expansion sets)
        {
            Play(sets, "TTN_722", (g, c, s, t) =>
            {
                Engine.Fx("Attack_N", 3).ApplyTo(c.Hero, true);
                Engine.Summon(c, "TTN_833t", s);
            });
            Watch(sets, "TTN_725", TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t) =>
            {
                var targets = Engine.Characters(c.Opponent);
                if (targets.Length != 0)
                {
                    int health = targets.Min(x => x.Health);
                    Engine.Damage(s, Engine.Pick(g, targets.Where(x => x.Health == health)), 3);
                }
            });
            Play(sets, "TTN_831", (g, c, s, t) =>
            {
                foreach (var enemy in Engine.Characters(c.Opponent)) Engine.Damage(s, enemy, 3, true);
            });
            Watch(sets, "TTN_833", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
                Engine.Cost(Engine.Pick(g, c.HandZone.Where(card => card.Card.HasOverload)), -1));
            Play(sets, "TTN_835", (g, c, s, t) =>
            {
                int locked = c.OverloadLocked;
                c.OverloadLocked = 0;
                Engine.Draw(c, locked);
            });
            Death(sets, "YOG_523", (g, c, s, t) => { Engine.Hand(c, "YOG_514"); Engine.Hand(c, "YOG_514"); });
            Play(sets, "YOG_524", (g, c, s, t) => Engine.GiveRandom(c, card => card.HasOverload));
        }

        private static void Warlock(Expansion sets)
        {
            Play(sets, "TTN_456", (g, c, s, t) => Engine.Damage(s, Engine.Pick(g, Engine.Board(c.Opponent)), 2));
            Play(sets, "TTN_463", (g, c, s, t) =>
            {
                if (c.HandZone.IsEmpty) return;
                int cost = c.HandZone.Max(card => card.Cost);
                Generic.DiscardBlock(c, Engine.Pick(g, c.HandZone.Where(card => card.Cost == cost)));
                foreach (var minion in Engine.Board(c).Concat(Engine.Board(c.Opponent))) Engine.Damage(s, minion, cost);
            });
            sets.Script("TTN_465", new Power { LocationActivation = new LocationActivation
            {
                Target = LocationTargetKind.Minion,
                RequiresFreeSlot = true,
                TargetCondition = (c, t) => t.Controller == c,
                Task = Engine.Do((g, c, s, t) =>
                {
                    var chosen = (Minion)t;
                    Engine.Summon(c, "TTN_465t", s, m => Engine.SetStats(m, chosen.AttackDamage, chosen.BaseHealth));
                })
            } });
            Watch(sets, "YOG_517", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => Engine.Hand(c, "YOG_514"));
            Play(sets, "YOG_503", (g, c, s, t) =>
            {
                c.Opponent[CardRules.CurseOfFlesh] = g.Turn + 2;
            });
        }

        private static void Warrior(Expansion sets)
        {
            Watch(sets, "TTN_467", TriggerType.ATTACK, TriggerSource.HERO, (g, c, s, t) => c.Hero.GainArmor(s, 4));
            Play(sets, "TTN_468", (g, c, s, t) =>
            {
                Engine.DrawWhere(c, card => card.Card.Type == CardType.SPELL);
                Engine.Cost(Engine.Pick(g, c.HandZone.Where(card => card.Card[GameTag.SPELL_SCHOOL] == 2)), -1);
            });
            Play(sets, "TTN_470", (g, c, s, t) => Engine.Summon(c, "TTN_470t", s, 5));
            Death(sets, "TTN_470t", (g, c, s, t) =>
            {
                foreach (var child in Engine.Board(c).Where(m => m.Card.Id == "TTN_470t" && m.Id != s.Id)) Engine.Enchant(s, child, "TTN_470e");
            });
            sets.Script("TTN_470e", new Power { Enchant = new Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 1)) });
            Play(sets, "TTN_753", (g, c, s, t) => Engine.Damage(s, t, 5, true), Target, MinionTarget);
            Play(sets, "TTN_753t", (g, c, s, t) =>
            {
                Engine.Damage(s, t, 5, true);
                g.DeathProcessingAndAuraUpdate();
                Engine.Split(s, c.Opponent, SpellDamageRules.Amount(s, 5), false);
            }, Target, MinionTarget);
            Play(sets, "TTN_803", (g, c, s, t) =>
            {
                var first = Engine.Pick(g, c.HandZone.OfType<Minion>());
                if (first != null) Engine.Stats(first, 3, 3);
                if (c.Hero.Armor < 3) return;
                c.Hero.Armor -= 3;
                var second = Engine.Pick(g, c.HandZone.OfType<Minion>());
                if (second != null) Engine.Stats(second, 3, 3);
            });
            sets.Script("YOG_500", new Power
            {
                PowerTask = Engine.Do((g, c, s, t) => c.Hero.Armor += 4),
                DeathrattleTask = Engine.Do((g, c, s, t) =>
                {
                    if (c.Hero.Armor < 4) return;
                    c.Hero.Armor -= 4;
                    Engine.Summon(c, "YOG_500", s);
                })
            });
            Play(sets, "YOG_502", (g, c, s, t) => Sanitize(c, s, 0));
            Play(sets, "YOG_502t", (g, c, s, t) => Sanitize(c, s, 3));
        }

        private static void Sanitize(Controller owner, IPlayable source, int armor)
        {
            owner.Hero.Armor += armor;
            int damage = owner.Hero.Armor;
            foreach (var m in Engine.Board(owner).Concat(Engine.Board(owner.Opponent))) Engine.Damage(source, m, damage);
        }

        private static void DemonHunter(Expansion sets)
        {
            Play(sets, "TTN_841", (g, c, s, t) => Engine.Fx("Attack_N", 4).ApplyTo(c.Hero, true));
            Watch(sets, "TTN_843", TriggerType.DRAW, TriggerSource.FRIENDLY, (g, c, s, t) => Engine.Summon(c, "TTN_843t1", s));
            Death(sets, "TTN_861", (g, c, s, t) => Engine.Summon(c, "TTN_862t4", s, 2));
            Play(sets, "TTN_865", (g, c, s, t) => Engine.Draw(c, 2));
            Play(sets, "TTN_865t", (g, c, s, t) =>
            {
                int difference = c.Opponent.HandZone.Count - c.HandZone.Count;
                Engine.Draw(c, Math.Max(0, difference));
                Engine.Draw(c, 2);
            });
            Play(sets, "YOG_521", (g, c, s, t) =>
            {
                if (CastCount(c) >= 5) Engine.Fx("Attack_N", 4).ApplyTo(c.Hero, true);
            });
        }

        private static void Neutral(Expansion sets)
        {
            Play(sets, "TTN_039", (g, c, s, t) => Engine.GiveRandom(c, card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 5));
            Play(sets, "TTN_039t", (g, c, s, t) =>
            {
                Engine.GiveRandom(c, card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 5);
                Engine.Heal(s, c.Hero, 6);
            });
            sets.Keyword("TTN_042");
            sets.Keyword("TTN_042t");
            Play(sets, "TTN_458", (g, c, s, t) => Engine.Split(s, c.Opponent, 5, false));
            Play(sets, "TTN_458t", (g, c, s, t) => Engine.Split(s, c.Opponent, 5, false));
            sets.Keyword("TTN_710");
            sets.Keyword("TTN_724");
            sets.Keyword("TTN_724t");
            Play(sets, "TTN_742", (g, c, s, t) =>
            {
                if (t == null || c.HandZone.IsFull) return;
                Engine.CopyToHand(c, s, t, copy => TemporaryRules.Make(copy));
            }, PlayReq.REQ_TARGET_IF_AVAILABLE, Friendly, MinionTarget);
            Watch(sets, "TTN_812", TriggerType.AFTER_ATTACK, TriggerSource.SELF, (g, c, s, t) =>
                Engine.Cost(Engine.Hand(c, "TTN_812t"), 1, set: true));
            Play(sets, "TTN_832", (g, c, s, t) => Engine.Damage(s, c.Hero, 4));
            Play(sets, "TTN_860", (g, c, s, t) => Sparkbots(c, 1));
            sets.Keyword("TTN_931");
            Play(sets, "YOG_411", (g, c, s, t) =>
            {
                if (CastCount(c) >= 5)
                    foreach (var enemy in Engine.Characters(c.Opponent)) Engine.Damage(s, enemy, 2);
            });
            Play(sets, "YOG_515", (g, c, s, t) => { Engine.Hand(c, "YOG_514"); Engine.Hand(c, "YOG_514"); });
        }

        private static void Sparkbots(Controller owner, int count)
        {
            for (int i = 0; i < count && !owner.HandZone.IsFull; i++)
            {
                int index = Engine.Next(owner.Game, 8);
                Engine.Hand(owner, "TTN_719t" + (index == 0 ? "" : index.ToString()));
            }
        }
    }
}
