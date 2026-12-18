using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Effects;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Titans
{
    internal static class TitanAbilities
    {
        private static readonly MethodInfo NativeCast = typeof(Generic).GetMethod("CastAutomaticSpell", Expansion.Any);
        private static readonly GameTag AutomaticCast = (GameTag)typeof(Generic)
            .GetField("AutomaticDecisionTag", Expansion.Any).GetRawConstantValue();
        private static readonly GameTag Used = (GameTag)33707;
        private static readonly GameTag PortalBuff = (GameTag)33708;
        private const int FirstActor = 33760;
        private const GameTag UnavailableFourth = (GameTag)4790;
        private const GameTag AbilityLocked = (GameTag)1020;
        private const int FirstUsedTag = 3140;
        private static readonly Dictionary<string, string[]> Abilities = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "TTN_075", new[] { "TTN_075t", "TTN_075t2", "TTN_075t3" } },
            { "TTN_092", new[] { "TTN_092t1", "TTN_092t2", "TTN_092t3" } },
            { "TTN_415", new[] { "TTN_415t", "TTN_415t2", "TTN_415t3" } },
            { "TTN_429", new[] { "TTN_429t", "TTN_429t2", "TTN_429t3" } },
            { "TTN_721", new[] { "TTN_721t", "TTN_721t1", "TTN_721t2" } },
            { "TTN_737", new[] { "TTN_737t", "TTN_737t1", "TTN_737t3" } },
            { "TTN_800", new[] { "TTN_800t", "TTN_800t2", "TTN_800t3" } },
            { "TTN_858", new[] { "TTN_858t1", "TTN_858t2", "TTN_858t3" } },
            { "TTN_862", new[] { "TTN_862t1", "TTN_862t2", "TTN_862t3" } },
            { "TTN_903", new[] { "TTN_903t", "TTN_903t2", "TTN_903t3" } },
            { "TTN_960", new[] { "TTN_960t2", "TTN_960t3", "TTN_960t4" } },
            { "YOG_516", new[] { "YOG_516t", "YOG_516t2", "YOG_516t3" } }
        };

        internal static bool HasUnused(Minion body)
        {
            return !body.IsSilenced && body[Expansion.Titan] > 0
                && Abilities.ContainsKey(body.Card.Id) && (body[Used] & 7) != 7;
        }

        internal static bool BlocksAttack(Minion body)
        {
            return body != null && Abilities.ContainsKey(body.Card.Id) &&
                (HasUnused(body) || (body.IsSilenced && body[GameTag.NUM_TURNS_IN_PLAY] == 0 &&
                    !body.HasCharge && !body.IsRush));
        }

        internal static void Patch(Harmony harmony)
        {
            CardRules.Patch(harmony, AccessTools.Method(typeof(BoardZone), "Add",
                new[] { typeof(Minion), typeof(int), typeof(bool), typeof(bool) }), after: "EnteredBoard",
                handlers: typeof(TitanAbilities));
            CardRules.Patch(harmony, AccessTools.Method(typeof(Game), "AuraUpdate"), after: "RefreshActorViews",
                handlers: typeof(TitanAbilities));
            CardRules.Patch(harmony, AccessTools.Method(typeof(Minion), "Reset"), before: "ResetActors",
                handlers: typeof(TitanAbilities));
        }

        internal static int AbilityIndex(Minion minion, string ability)
        {
            return Array.IndexOf(Abilities[minion.Card.Id], ability);
        }

        internal static IPlayable FindActor(Minion minion, string ability)
        {
            var actor = LinkedActor(minion, AbilityIndex(minion, ability), ability);
            return actor != null && actor.Controller == minion.Controller ? actor : null;
        }

        private static IPlayable LinkedActor(Minion body, int index, string ability)
        {
            if (index < 0) return null;
            int id = body[(GameTag)(FirstActor + index)];
            IPlayable actor;
            if (!body.Game.IdEntityDic.TryGetValue(id, out actor) || actor[GameTag.PARENT_CARD] != body.Id ||
                actor.Card.Id != ability || actor.Zone != actor.Controller.SetasideZone) return null;
            return actor;
        }

        private static void RetireActor(IPlayable actor)
        {
            // The client keeps a subcard registered with its parent until this link is cleared.
            actor[GameTag.PARENT_CARD] = 0;
            actor.Controller.SetasideZone.Remove(actor);
            actor[GameTag.ZONE] = (int)Zone.REMOVEDFROMGAME;
        }

        private static void EnteredBoard(Minion entity)
        {
            if (entity.Card[Expansion.Titan] == 0) return;
            EnsureActors(entity);
            if (HasUnused(entity) && entity.Controller == entity.Game.CurrentPlayer &&
                entity.NumAttacksThisTurn < CombatRules.AttackLimit(entity))
                entity.IsExhausted = false;
        }

        private static void RefreshActorViews(Game __instance)
        {
            foreach (var titan in __instance.Player1.BoardZone.Concat(__instance.Player2.BoardZone).Where(m => m.Card[Expansion.Titan] != 0))
                EnsureActors(titan);
        }

        private static void EnsureActors(Minion body)
        {
            string[] ids;
            if (body.IsSilenced || !Abilities.TryGetValue(body.Card.Id, out ids)) return;
            if (body[UnavailableFourth] == 0)
            {
                body[UnavailableFourth] = 1;
                if (body.Game.History) body.Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(body.Id, UnavailableFourth, 1));
            }
            var c = body.Controller;
            for (int i = 0; i < ids.Length; i++)
            {
                var actor = LinkedActor(body, i, ids[i]);
                if (actor != null)
                {
                    if (actor.Controller == c) continue;
                    RetireActor(actor);
                }
                actor = Engine.Create(c, Cards.FromId(ids[i]), c.SetasideZone, new Dictionary<GameTag, int>
                {
                    // The client uses the owner's visibility to load the ability's face as a hand actor.
                    { GameTag.CONTROLLER, c.PlayerId },
                    { GameTag.CREATOR, body.Id },
                    { GameTag.PARENT_CARD, body.Id },
                    { AbilityLocked, (body[Used] >> i) & 1 }
                });
                body[(GameTag)(FirstActor + i)] = actor.Id;
                SetShownValue(body, actor, ids[i]);
                if (body.Game.History) body.Game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(actor));
            }
        }

        /// <summary>The number printed on each of Norgannon's abilities before any ability was used.</summary>
        private static int BaseValue(string ability)
        {
            switch (ability)
            {
                case "TTN_075t": return 5;
                case "TTN_075t2": return 2;
                case "TTN_075t3": return 1;
                default: return 0;
            }
        }

        /// <summary>Text and effect of a doubling ability use the same number: base x 2 for every ability already used.</summary>
        private static int Value(string ability, int multiplier) { return BaseValue(ability) * multiplier; }

        private static void SetShownValue(Minion body, IPlayable actor, string ability)
        {
            if (BaseValue(ability) == 0) return;
            int index = AbilityIndex(body, ability);
            // A spent ability keeps the number it was used with.
            if ((body[Used] & (1 << index)) != 0 && actor[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) return;
            int value = Value(ability, 1 << BitCount(body[Used]));
            if (actor[GameTag.TAG_SCRIPT_DATA_NUM_1] != value) actor[GameTag.TAG_SCRIPT_DATA_NUM_1] = value;
        }

        private static void RefreshShownValues(Minion body)
        {
            string[] ids;
            if (!Abilities.TryGetValue(body.Card.Id, out ids)) return;
            for (int i = 0; i < ids.Length; i++)
            {
                var actor = LinkedActor(body, i, ids[i]);
                if (actor != null) SetShownValue(body, actor, ids[i]);
            }
        }

        private static void ResetActors(Minion __instance)
        {
            string[] ids;
            if (!Abilities.TryGetValue(__instance.Card.Id, out ids)) return;
            __instance.NativeTags.Remove(Used);
            for (int i = 0; i < ids.Length; i++)
            {
                var actor = LinkedActor(__instance, i, ids[i]);
                if (actor != null) RetireActor(actor);
                __instance.NativeTags.Remove((GameTag)(FirstActor + i));
                var usedTag = (GameTag)(FirstUsedTag + i);
                if (__instance[usedTag] == 0) continue;
                __instance.NativeTags.Remove(usedTag);
                if (__instance.Game.History) __instance.Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(__instance.Id, usedTag, 0));
            }
        }

        private static bool MayAct(Controller owner, Minion body)
        {
            return body != null && body.Controller == owner && Engine.Live(body) && owner.Game.CurrentPlayer == owner
                && owner.Game.State == State.RUNNING && owner.Game.Step == Step.MAIN_ACTION
                && owner.Choice == null && owner.Opponent.Choice == null && !owner.Game.Resolution.HasSuspendedEffect
                && !body.IsFrozen && !body.IsDormant && !body.CantAttack
                && body.NumAttacksThisTurn < CombatRules.AttackLimit(body) && HasUnused(body);
        }

        internal static IEnumerable<TitanTask> Options(Controller owner, Minion body)
        {
            if (!MayAct(owner, body)) yield break;
            string[] ids = Abilities[body.Card.Id];
            for (int i = 0; i < ids.Length; i++)
            {
                if ((body[Used] & (1 << i)) != 0) continue;
                string ability = ids[i];
                foreach (var target in Targets(owner, body, ability))
                    yield return new TitanTask(owner, body, ability, target);
            }
        }

        private static IEnumerable<IPlayable> Targets(Controller owner, Minion body, string ability)
        {
            switch (ability)
            {
                case "TTN_075t":
                    return Engine.Characters(owner).Concat(Engine.Characters(owner.Opponent))
                        .Where(target => target.Id != body.Id);
                case "TTN_429t":
                    return Engine.Board(owner).Concat(Engine.Board(owner.Opponent))
                        .Where(target => target[Expansion.Titan] == 0);
                case "TTN_429t2":
                case "TTN_737t":
                    return Engine.Board(owner.Opponent);
                case "TTN_800t2":
                    return Engine.Board(owner).Concat(Engine.Board(owner.Opponent)).Where(target => target.Id != body.Id);
                case "YOG_516t":
                    return owner.BoardZone.IsFull ? new IPlayable[0] : Engine.Board(owner.Opponent);
                default:
                    return new IPlayable[] { null };
            }
        }

        internal static bool CanUse(Controller owner, Minion body, string ability, IPlayable target)
        {
            if (!MayAct(owner, body)) return false;
            int index = Array.IndexOf(Abilities[body.Card.Id], ability);
            return index >= 0 && (body[Used] & (1 << index)) == 0
                && Targets(owner, body, ability).Any(candidate => ReferenceEquals(candidate, target));
        }

        internal static bool Use(Controller owner, Minion body, string abilityId, IPlayable target)
        {
            if (!CanUse(owner, body, abilityId, target)) return false;
            int index = AbilityIndex(body, abilityId);
            int previous = body[Used];
            body[Used] = previous | (1 << index);
            body.NumAttacksThisTurn++;
            body.IsExhausted = body.NumAttacksThisTurn >= CombatRules.AttackLimit(body);
            var game = owner.Game;
            var definition = Cards.FromId(abilityId);
            EnsureActors(body);
            var ability = FindActor(body, abilityId);
            var usedTag = (GameTag)(FirstUsedTag + index);
            body[usedTag] = 1;
            ability[AbilityLocked] = 1;
            if (game.History)
            {
                game.PowerHistory.Add(PowerHistoryBuilder.TagChange(body.Id, usedTag, 1));
                game.PowerHistory.Add(PowerHistoryBuilder.TagChange(ability.Id, AbilityLocked, 1));
                game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, ability.Id, "", -1, target == null ? 0 : target.Id));
            }
            // The Titan remains the effect source. The ability actor is for the client's native presentation.
            var stack = new TaskStack { Number = 1 << BitCount(previous) };
            Engine.Run(definition.Power.PowerTask, game, owner, body, target, stack);
            RefreshShownValues(body);
            if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            game.DeathProcessingAndAuraUpdate();
            return true;
        }

        private static int BitCount(int bits)
        {
            return (bits & 1) + ((bits >> 1) & 1) + ((bits >> 2) & 1);
        }

        internal static void Install(Expansion sets)
        {
            foreach (var pair in Abilities)
                Expansion.Entourage(sets.Script(pair.Key, new Power()), pair.Value);

            Body(sets, "TTN_092", (g, c, s, t) => Engine.Run(new WeaponTask("TTN_092t"), g, c, s));
            Body(sets, "TTN_960", (g, c, s, t) => Engine.Summon(c, "TTN_960t", s,
                portal => portal[GameTag.CREATOR] = s.Id));
            sets.Script("TTN_960t", new Power { Trigger = new Trigger(TriggerType.TURN_END)
            {
                SingleTask = Engine.Do((g, c, s, t) => SummonDemons(c, s, "TTN_960t6"))
            } });

            Titan(sets, "TTN_075t", (g, c, s, t, n) => Engine.Damage(s, t, Value("TTN_075t", n)));
            Titan(sets, "TTN_075t2", (g, c, s, t, n) =>
            {
                c.Opponent[(GameTag)33709] = g.Turn + 1;
                c.Opponent[(GameTag)33710] += Value("TTN_075t2", n);
            });
            Titan(sets, "TTN_075t3", (g, c, s, t, n) =>
            {
                var secrets = Engine.Pool(g, card => card.Class == CardClass.MAGE && card[GameTag.SECRET] > 0).ToList();
                int count = Value("TTN_075t3", n);
                for (int i = 0; i < count && c.SecretZone.Count < 5; i++)
                {
                    var secret = Engine.Pick(g, secrets.Where(card => c.SecretZone.All(e => e.Card.Id != card.Id)));
                    if (secret == null) break;
                    Cast(c, secret, null);
                }
            });
            Titan(sets, "TTN_092t1", (g, c, s, t, n) => WeaponFlag(c, s, 33711, "TTN_092e", true));
            Titan(sets, "TTN_092t2", (g, c, s, t, n) => WeaponFlag(c, s, 33712, "TTN_092e2", true));
            Titan(sets, "TTN_092t3", (g, c, s, t, n) =>
            {
                if (c.Hero.Weapon == null) return;
                Engine.Stats(c.Hero.Weapon, 2, 0);
                WeaponFlag(c, s, 33713, "TTN_092e3", false);
            });
            foreach (string id in new[] { "TTN_092e", "TTN_092e2", "TTN_092e3" }) sets.Keyword(id);
            sets.Script("TTN_092t", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
            {
                TriggerSource = TriggerSource.HERO,
                SingleTask = Engine.Do((g, c, s, t) =>
                {
                    if (s[(GameTag)33711] != 0) Engine.Draw(c);
                    if (s[(GameTag)33712] != 0) Engine.Summon(c, "TTN_092e2t", s);
                })
            } });

            Titan(sets, "TTN_415t", (g, c, s, t, n) =>
            {
                Engine.Stats(s, 2, 2);
                Engine.DrawWhere(c, x => x.Card.Type == CardType.WEAPON);
                AttackWithKhaz(c, s);
            });
            Titan(sets, "TTN_415t2", (g, c, s, t, n) =>
            {
                Engine.Stats(s, 5, 0);
                Engine.Fx("Attack_N", 5).ApplyTo(c.Hero, true);
                AttackWithKhaz(c, s);
            });
            Titan(sets, "TTN_415t3", (g, c, s, t, n) =>
            {
                Engine.Stats(s, 0, 5);
                c.Hero.Armor += 5;
                AttackWithKhaz(c, s);
            });

            ChoiceAfter(sets, "TTN_429t", Engine.Do((g, c, s, t) =>
                Engine.CopyToBoard(c, s, t, copy => Engine.Stats(copy, 2, 2))), Legendary);
            ChoiceAfter(sets, "TTN_429t2", new ISimpleTask[]
            {
                new SelectEntityThenContinueTask(new SelectorSpec(SelectorSource.Board, SelectorSide.Enemy, excludePlayTarget: true)),
                new CustomTask((g, c, s, t, stack) =>
                {
                    var second = Engine.Picked(stack) as Minion;
                    Banish(t as Minion);
                    if (second != null && second.Id != (t == null ? 0 : t.Id)) Banish(second);
                })
            }, Legendary);
            ChoiceAfter(sets, "TTN_429t3", Engine.Do((g, c, s, t) =>
            {
                var definition = Engine.Pick(g, Engine.Pool(g, card => card.Type == CardType.MINION && card.Cost == 6));
                if (definition == null) return;
                Engine.Summon(c, definition.Id, s, m => { m[GameTag.TAUNT] = 1; m[GameTag.LIFESTEAL] = 1; });
            }), Legendary);

            Titan(sets, "TTN_721t", (g, c, s, t, n) => RepeatOnAlly(c, s, minion =>
            {
                Engine.Stats(minion, 2, 1);
                Engine.Damage(minion, Engine.Pick(g, Engine.Characters(c.Opponent)), 4);
            }));
            Titan(sets, "TTN_721t1", (g, c, s, t, n) => RepeatOnAlly(c, s, minion =>
            {
                Engine.Stats(minion, 1, 2);
                Engine.Draw(c);
            }));
            Titan(sets, "TTN_721t2", (g, c, s, t, n) => RepeatOnAlly(c, s, minion =>
            {
                Engine.Stats(minion, 0, 3);
                minion[GameTag.CANT_BE_TARGETED_BY_SPELLS] = 1;
                minion[GameTag.CANT_BE_TARGETED_BY_HERO_POWERS] = 1;
            }));

            ChoiceAfter(sets, "TTN_737t", Engine.Do((g, c, s, t) =>
            {
                if (t == null) return;
                int life = ((Minion)t).Health;
                ((Minion)t).ToBeDestroyed = true;
                Engine.Stats(s, 0, life);
                Engine.Stats(c.Hero, 0, life);
            }), (g, c) => RuneCards(g, GameTag.COST_BLOOD));
            ChoiceAfter(sets, "TTN_737t1", Engine.Do((g, c, s, t) => Engine.Summon(c, "TTN_737t2", s, 2)),
                (g, c) => RuneCards(g, GameTag.COST_UNHOLY));
            ChoiceAfter(sets, "TTN_737t3", Engine.Do((g, c, s, t) => c[CardRules.PrimusFrost]++),
                (g, c) => RuneCards(g, GameTag.COST_FROST));

            Titan(sets, "TTN_800t", (g, c, s, t, n) =>
            {
                foreach (var enemy in Engine.Characters(c.Opponent)) Engine.Damage(s, enemy, 3);
                foreach (var ally in Engine.Characters(c)) Engine.Heal(s, ally, 6);
            });
            Titan(sets, "TTN_800t2", (g, c, s, t, n) => Engine.Damage(s, t, 20));
            Titan(sets, "TTN_800t3", (g, c, s, t, n) =>
            {
                for (int i = 0; i < 3; i++) Engine.DrawWhere(c, card => card.Card.HasOverload);
            });

            Titan(sets, "TTN_858t1", (g, c, s, t, n) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var drawn = Engine.DrawWhere(c, card => card.Card.Type == CardType.MINION);
                    if (drawn == null || drawn.Zone != c.HandZone) continue;
                    Engine.SetStats(drawn, 2, 2);
                    Engine.Cost(drawn, 2, set: true);
                }
            });
            Titan(sets, "TTN_858t2", (g, c, s, t, n) =>
            {
                foreach (var ally in Engine.Board(c).Where(m => m.Id != s.Id)) Engine.Stats(ally, 2, 2);
            });
            Titan(sets, "TTN_858t3", (g, c, s, t, n) =>
            {
                foreach (var enemy in Engine.Board(c.Opponent)) Engine.SetStats(enemy, 2, 2);
            });
            ChoiceAfter(sets, "TTN_862t1", (ISimpleTask)null,
                (g, c) => Engine.Pool(g, card => card.Type == CardType.MINION && card.Deathrattle && CardEffects.SameClass(card, c)), -3);
            Titan(sets, "TTN_862t2", (g, c, s, t, n) =>
            {
                foreach (var minion in c.HandZone.OfType<Minion>()) Engine.Cost(minion, -2);
            });
            Titan(sets, "TTN_862t3", (g, c, s, t, n) => Engine.Summon(c, "TTN_862t4", s, 4));

            Titan(sets, "TTN_903t", (g, c, s, t, n) =>
            {
                while (!c.HandZone.IsFull && !c.DeckZone.IsEmpty && g.State == State.RUNNING) Engine.Draw(c);
                Engine.Summon(c, "TTN_903t4", s);
            });
            Titan(sets, "TTN_903t2", (g, c, s, t, n) =>
            {
                Engine.Heal(s, c.Hero, c.Hero.Damage);
                Engine.Summon(c, "TTN_903t4", s);
            });
            Titan(sets, "TTN_903t3", (g, c, s, t, n) =>
            {
                c.UsedMana = 0;
                Engine.Summon(c, "TTN_903t4", s);
            });

            sets.Keyword("TTN_960t4e2");
            Titan(sets, "TTN_960t2", (g, c, s, t, n) =>
            {
                var portal = Portal(c, s);
                if (portal == null) return;
                foreach (var other in Engine.Board(c).Concat(Engine.Board(c.Opponent)).Where(m => m.Id != s.Id && m.Id != portal.Id))
                    Banish(other);
            });
            Titan(sets, "TTN_960t3", (g, c, s, t, n) =>
            {
                var portal = Portal(c, s);
                if (portal != null) SummonDemons(c, portal, "TTN_960t5");
            });
            Titan(sets, "TTN_960t4", (g, c, s, t, n) =>
            {
                var portal = Portal(c, s);
                if (portal == null) return;
                portal[PortalBuff] += 2;
                Engine.Enchant(s, portal, "TTN_960t4e2");
            });

            Titan(sets, "YOG_516t", (g, c, s, t, n) =>
            {
                Engine.Run(new ControlTask(EntityType.TARGET), g, c, s, t);
                RandomSpells(c, 2);
            });
            Titan(sets, "YOG_516t2", (g, c, s, t, n) =>
            {
                foreach (var attacker in Engine.Board(c.Opponent).OrderBy(m => m.OrderOfPlay))
                {
                    if (!Engine.Live(attacker)) continue;
                    var defender = Engine.Pick(g, Engine.Board(c.Opponent).Where(m => m.Id != attacker.Id));
                    if (defender == null) continue;
                    Engine.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), g, attacker.Controller, attacker, defender);
                    g.DeathProcessingAndAuraUpdate();
                }
                RandomSpells(c, 2);
            });
            Titan(sets, "YOG_516t3", (g, c, s, t, n) =>
            {
                for (int i = c.HandZone.Count; i < 10 && !c.HandZone.IsFull; i++) Engine.Hand(c, "YOG_514");
                RandomSpells(c, 2);
            });
        }

        private static void Body(Expansion sets, string id, Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            Expansion.Entourage(sets.Script(id, new Power { PowerTask = Engine.Do(effect) }), Abilities[id]);
        }

        private static void Titan(Expansion sets, string id, Action<Game, Controller, IPlayable, IPlayable, int> effect)
        {
            sets.Script(id, new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                effect(g, c, (IPlayable)s, t, stack.Number)) });
        }

        private static void ChoiceAfter(Expansion sets, string id, ISimpleTask first, Func<Game, Controller, Card[]> candidates, int costChange = 0)
        {
            ChoiceAfter(sets, id, first == null ? new ISimpleTask[0] : new[] { first }, candidates, costChange);
        }

        private static void ChoiceAfter(Expansion sets, string id, ISimpleTask[] first, Func<Game, Controller, Card[]> candidates, int costChange = 0)
        {
            var tasks = new List<ISimpleTask>(first);
            tasks.Add(new DiscoverThenContinueTask((g, c, s, stack) => CardEffects.Offer(g, candidates(g, c))));
            tasks.Add(new CustomTask((g, c, s, t, stack) =>
            {
                var chosen = Engine.PickedOffer(c, stack);
                if (chosen == null || c.HandZone.IsFull) return;
                if (costChange != 0) Engine.Cost(chosen, costChange);
                Generic.AddHandPhase(c, c.SetasideZone.Remove(chosen));
            }));
            sets.Script(id, new Power { PowerTask = StateTaskList.Suspendable("titans/" + id, tasks.ToArray()) });
        }

        private static Card[] Legendary(Game game, Controller owner)
        {
            return Engine.Pool(game, card => card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY);
        }

        private static Card[] RuneCards(Game game, GameTag rune)
        {
            return Engine.Pool(game, card => card[rune] > 0);
        }

        /// <summary>The weapon gains a line of text: its enchantment, and the lightning bolt when the line is a trigger.</summary>
        private static void WeaponFlag(Controller owner, IPlayable source, int tag, string enchantment, bool trigger)
        {
            var weapon = owner.Hero.Weapon;
            if (weapon == null) return;
            weapon[(GameTag)tag] = 1;
            Engine.Enchant(source, weapon, enchantment);
            if (trigger) weapon[GameTag.TRIGGER_VISUAL] = 1;
            else weapon[GameTag.IMMUNE_WHILE_ATTACKING] = 1;
        }

        private static void RepeatOnAlly(Controller owner, IPlayable body, Action<IPlayable> effect)
        {
            var other = Engine.Pick(owner.Game, Engine.Board(owner).Where(m => m.Id != body.Id));
            effect(body);
            if (Engine.Live(other)) effect(other);
        }

        private static void AttackWithKhaz(Controller owner, IPlayable body)
        {
            Engine.Immune((Minion)body, true);
            body[(GameTag)33714] = owner.Game.Turn + 1;
            var target = Engine.Pick(owner.Game, Engine.Board(owner.Opponent));
            if (target == null) return;
            Engine.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), owner.Game, owner, body, target);
        }

        private static Minion Portal(Controller owner, IPlayable source)
        {
            var portals = owner.BoardZone.Where(minion => minion.Card.Id == "TTN_960t" && !minion.IsDead).ToArray();
            return portals.FirstOrDefault(minion => minion[GameTag.CREATOR] == source.Id) ??
                (portals.Length == 1 ? portals[0] : null);
        }

        private static void SummonDemons(Controller owner, IPlayable source, string id)
        {
            Engine.Summon(owner, id, source, 2, minion =>
            {
                if (source[PortalBuff] == 0) return;
                Engine.Stats(minion, 0, source[PortalBuff]);
                minion[GameTag.TAUNT] = 1;
            });
        }

        private static void Banish(Minion minion)
        {
            if (!Engine.Live(minion)) return;
            Engine.RemoveFromGame(minion);
        }

        internal static void Cast(Controller owner, Card card, ICharacter target, bool exactTarget = false)
        {
            if (card == null || card.Type != CardType.SPELL) return;
            CastExisting(owner, (Spell)Engine.Create(owner, card), target, exactTarget);
        }

        internal static void CastAtEnemies(Controller owner, Card card)
        {
            if (card == null || card.Type != CardType.SPELL) return;
            CastExisting(owner, (Spell)Engine.Create(owner, card), null, onlyEnemy: true);
        }

        internal static void CastExisting(Controller owner, Spell spell, ICharacter target, bool exactTarget = false,
            bool onlyEnemy = false)
        {
            if (owner.Game.State == State.COMPLETE) return;
            int option = spell.Card.ChooseOne && !owner.ChooseBoth && spell.ChooseOnePlayables != null
                ? 1 + Engine.Next(owner.Game, spell.ChooseOnePlayables.Length) : 0;
            var profile = option == 0 ? spell : spell.ChooseOnePlayables[option - 1];
            var targets = profile.ValidPlayTargets.Where(candidate => !onlyEnemy || candidate.Controller == owner.Opponent).Cast<ICharacter>().ToArray();
            if (target == null || !targets.Contains(target))
            {
                if (exactTarget) return;
                target = Engine.Pick(owner.Game, targets);
            }
            int previous = owner[AutomaticCast];
            owner[AutomaticCast] = 1;
            try
            {
                NativeCast.Invoke(null, new object[] { owner, owner.Game, spell, target, option, onlyEnemy || exactTarget });
            }
            finally { owner[AutomaticCast] = previous; }
        }

        internal static void RandomSpells(Controller owner, int count, ICharacter preferred = null)
        {
            var pool = Engine.Pool(owner.Game, card => card.Type == CardType.SPELL);
            for (int i = 0; i < count && owner.Game.State == State.RUNNING && owner.Choice == null; i++)
                Cast(owner, Engine.Pick(owner.Game, pool), preferred);
        }
    }

    internal sealed class TitanTask : PlayerTask
    {
        internal readonly string Ability;
        private readonly long decision;

        internal TitanTask(Controller owner, Minion body, string id, IPlayable target)
        {
            PlayerTaskType = (PlayerTaskType)12;
            Game = owner.Game;
            Controller = owner;
            Source = body;
            ActionTarget = target;
            Ability = id;
            ChooseOne = TitanAbilities.AbilityIndex(body, id) + 1;
            decision = ExpansionActions.Decision(Game);
        }

        internal bool Valid()
        {
            return decision == ExpansionActions.Decision(Game) && TitanAbilities.CanUse(Controller, Source as Minion, Ability, ActionTarget);
        }

        public override bool Process()
        {
            return TitanAbilities.Use(Controller, Source as Minion, Ability, ActionTarget);
        }

        public override string FullPrint() { return "Titan " + Source.Card.Id + " " + Ability; }
    }
}
