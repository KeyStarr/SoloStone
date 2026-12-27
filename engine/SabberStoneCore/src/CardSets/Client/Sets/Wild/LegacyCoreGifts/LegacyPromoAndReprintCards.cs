using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Effects;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// 2020 Priest rework (EX1_195..198), Promo/Event Legacy cards (TOY_100..103, WON_113,
    /// WON_145, BG31_BOB), and misc Core/Legacy reprints (CORE_CS2_231, CORE_VAN_EX1_572,
    /// LEG_TTN_908; CORE_EDR_004, CORE_FP1_011, and TTN_908 are already registered by their sets).
    /// Adapted from OpenHS-Server (commit 0907834, AGPL-3.0) and SoloStone Core implementations.
    /// </summary>
    internal static class LegacyPromoAndReprintCards
    {
        internal static readonly (string MirrorId, int MirrorDbfId, string BaseId)[] Mirrors =
        {
            ("EX1_197", 60070, "CORE_EX1_197"),
            ("EX1_198", 60071, "CORE_EX1_198"),
            ("WON_145", 102691, "CORE_WON_145"),
            ("CORE_CS2_231", 120970, "CS2_231"),
            ("LEG_TTN_908", 130586, "TTN_908"),
        };

        private static readonly string[] AllianceChampions = { "AT_072", "EX1_383", "EX1_559", "LOE_077", "EX1_350" };
        private static readonly string[] HordeChampions = { "EX1_414", "EX1_016", "EX1_110", "RLK_593", "GVG_014" };
        private static readonly string[] DreamIds = { "DREAM_01", "DREAM_02", "DREAM_03", "DREAM_04", "DREAM_05" };

        private static readonly Lazy<Card[]> BobActionCards = new Lazy<Card[]>(() => new[]
        {
            MakeBobAction("BG31_BOBt", "Freeze the Shop", "Freeze all enemy minions."),
            MakeBobAction("BG31_BOBt2", "Recruit a Minion", "Put a copy of an enemy minion into your hand. Your opponent gets 3 Coins."),
            MakeBobAction("BG31_BOBt3", "Refresh the Tavern", "Discover a 3-Cost minion. Refresh 3 Mana Crystals."),
            MakeBobAction("BG31_BOBt4", "Find a Triple", "Draw a minion. Get 2 copies of it."),
        });

        private static Card MakeBobAction(string id, string name, string text)
        {
            var raw = new[]
            {
                new Tag(GameTag.CARDTYPE, (int)CardType.SPELL),
                new Tag(GameTag.CLASS, (int)CardClass.NEUTRAL),
                new Tag(GameTag.COST, 0),
                new Tag(GameTag.CARDNAME, name),
                new Tag(GameTag.CARDTEXT, text),
            };
            var card = new Card(id, 0, raw, new Dictionary<PlayReq, int>(), Array.Empty<string>(),
                Array.Empty<Tag>(), preserveText: true);
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            return card;
        }

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Reg(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // 2020 Priest rework (EX1_195, EX1_196; EX1_197 and EX1_198 mirror CORE_EX1_197/198).
            // [EX1_195] Kul Tiran Chaplain — Battlecry: Give a friendly minion +2 Health.
            Reg(60068, "EX1_195", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_FRIENDLY_TARGET] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("EX1_195e", EntityType.TARGET) };
            });
            Reg(60072, "EX1_195e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Health_N(2))
            });

            // [EX1_196] Scarlet Subjugator — Battlecry: Give an enemy minion -2 Attack until your next turn.
            Reg(60069, "EX1_196", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_ENEMY_TARGET] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("EX1_196e", EntityType.TARGET) };
            });
            Reg(60073, "EX1_196e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(-2)),
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            // Promo/Event Legacy (7 cards)
            // [TOY_100] Gnomelia, S.A.F.E. Pilot — Rush. Cleave. Deathrattle: Deal 2 damage to all enemies.
            Reg(109169, "TOY_100", card =>
            {
                card.Tags[CombatRules.Cleave] = 1;
                card.Power = new Power { DeathrattleTask = new DamageTask(2, EntityType.ENEMIES) };
            });

            // [TOY_101] Night Elf Huntress — Battlecry: Deal 3 damage to three different enemies. (You pick the targets!)
            var huntressTarget = new SelectorSpec(
                SelectorSource.Board, SelectorSide.Enemy, includeHeroes: true,
                groupKey: "toy101-huntress", excludeEarlierPicks: true,
                ifEmpty: EmptySelectorAction.StopRecipe, randomizeAutomatic: true);
            Reg(109165, "TOY_101", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("client/TOY_101/v1",
                    new SelectEntityThenContinueTask(huntressTarget),
                    new CustomTask(HuntressHit),
                    new SelectEntityThenContinueTask(huntressTarget),
                    new CustomTask(HuntressHit),
                    new SelectEntityThenContinueTask(huntressTarget),
                    new CustomTask(HuntressHit))
            });

            // [TOY_102] Footman — Taunt. Adjacent minions are Immune while attacking.
            Reg(109166, "TOY_102", card => card.Power = new Power
            {
                Aura = new AdjacentAura("TOY_102e")
            });
            Reg(109167, "TOY_102e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.SET, 1))
            });

            // [TOY_103] Warsong Grunt — Rush. After this attacks and kills a minion, it may attack again.
            Reg(109168, "TOY_103", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Minion me && !me.IsDead && g.CurrentEventData?.EventTarget is Minion victim
                            && (victim.IsDead || victim.ToBeDestroyed))
                            me.IsExhausted = false;
                    })
                }
            });

            // [WON_113] Champions of Azeroth — Choose Alliance or Horde. Get 2 of their Legendary Champions and reduce their Costs by (2).
            Reg(102657, "WON_113", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("client/WON_113/v1",
                    new DiscoverThenContinueTask("WON_113a", "WON_113b"),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = stack.Playables?.LastOrDefault();
                        if (chosen == null) return;
                        string[] ids = chosen.Card.Id == "WON_113a" ? AllianceChampions : HordeChampions;
                        var pool = ids.Select(Cards.FromId).Where(x => x != null && x.Implemented).ToArray();
                        var picks = pool.Length <= 2 ? pool : pool.ChooseNElements(2, g.Random);
                        foreach (var champ in picks)
                        {
                            if (c.HandZone.IsFull) break;
                            var entity = Entity.FromCard(c, champ, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                            if (Generic.AddHandPhase.Invoke(c, entity))
                                Effects.ReduceCost(2).ApplyTo(entity);
                        }
                    }))
            });
            Reg(118312, "WON_113a");
            Reg(118313, "WON_113b");

            // [BG31_BOB] Bob the Bartender — Battlecry: Choose an action from the Battlegrounds!
            Reg(117723, "BG31_BOB", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("client/BG31_BOB/v1",
                    new DiscoverThenContinueTask((g, c, s, stack) => BobActionCards.Value),
                    new CustomTask(BobResolveAction),
                    new SelectEntityThenContinueTask(new SelectorSpec(
                        SelectorSource.CapturedBoard, SelectorSide.Enemy, cardType: CardType.MINION,
                        ifEmpty: EmptySelectorAction.Continue, randomizeAutomatic: true)),
                    new CustomTask(BobResolveRecruit),
                    new DiscoverThenContinueTask(BobRefreshOffers, DiscoverRealRules.PrepareDiscover),
                    new CustomTask(BobResolveRefresh))
            });

            // [CORE_VAN_EX1_572] Ysera — At the end of your turn, get two random Dream cards.
            Reg(111465, "CORE_VAN_EX1_572", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 2 && !c.HandZone.IsFull; i++)
                        {
                            Card dream = Cards.FromId(DreamIds[g.Random.Next(DreamIds.Length)]);
                            g.OnRandomHappened(true);
                            if (dream != null)
                                Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, dream,
                                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                        }
                    })
                }
            });

            foreach (var mirror in Mirrors)
                Reg(mirror.MirrorDbfId, mirror.MirrorId);
        }

        private static bool IsTargetableEnemyMinion(Minion minion) =>
            minion != null && !minion.IsDead && !minion.ToBeDestroyed && !minion.HasStealth && !minion.IsImmune && !minion.Untouchable;

        private static void HuntressHit(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (g.State != State.RUNNING) return;
            int targetId = g.Resolution.CurrentEffect?.LastSelectionEntityId ?? 0;
            if (targetId == 0) return;
            if (g.IdEntityDic.TryGetValue(targetId, out IPlayable entity) && entity is ICharacter victim && !victim.IsDead)
                Generic.DamageCharFunc((IPlayable)source, victim, 3, false);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void BobResolveAction(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (g.Resolution.CurrentEffect != null)
                g.Resolution.CurrentEffect.CapturedCandidateIds = Array.Empty<int>();
            var chosen = stack.Playables?.LastOrDefault();
            if (chosen == null) { stack.Number = 0; return; }
            switch (chosen.Card.Id)
            {
                case "BG31_BOBt":
                    stack.Number = 1;
                    foreach (var m in c.Opponent.BoardZone.Interactable)
                        if (!m.IsDead && !m.ToBeDestroyed) m.IsFrozen = true;
                    break;
                case "BG31_BOBt2":
                    stack.Number = 2;
                    if (g.Resolution.CurrentEffect != null)
                        g.Resolution.CurrentEffect.CapturedCandidateIds = c.Opponent.BoardZone.Interactable
                            .Where(IsTargetableEnemyMinion)
                            .Select(m => m.Id)
                            .Distinct()
                            .OrderBy(id => id)
                            .ToArray();
                    break;
                case "BG31_BOBt3":
                    stack.Number = 3;
                    break;
                case "BG31_BOBt4":
                    stack.Number = 4;
                    var minions = c.DeckZone.OfType<Minion>().ToArray();
                    if (minions.Length > 0)
                    {
                        var pick = minions.Length == 1 ? minions[0] : minions[g.Random.Next(minions.Length)];
                        if (minions.Length > 1) g.OnRandomHappened(true);
                        int before = c.HandZone.Count;
                        Generic.Draw(c, pick);
                        if (c.HandZone.Count > before)
                        {
                            for (int i = 0; i < 2 && !c.HandZone.IsFull; i++)
                                Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, pick.Card,
                                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                        }
                    }
                    break;
                default:
                    stack.Number = 0;
                    break;
            }
        }

        private static void BobResolveRecruit(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (stack.Number != 2) return;
            int targetId = g.Resolution.CurrentEffect?.LastSelectionEntityId ?? 0;
            if (targetId == 0 || !g.IdEntityDic.TryGetValue(targetId, out IPlayable picked) || !(picked is Minion minion))
                return;
            if (!c.HandZone.IsFull)
                Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, minion.Card,
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            Card coin = Cards.FromId("GAME_005");
            if (coin != null)
            {
                for (int i = 0; i < 3 && !c.Opponent.HandZone.IsFull; i++)
                    Generic.AddHandPhase.Invoke(c.Opponent, Entity.FromCard(c.Opponent, coin,
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }
        }

        private static Card[] BobRefreshOffers(Game g, Controller c, IEntity s, TaskStack stack)
        {
            if (stack.Number != 3) return Array.Empty<Card>();
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).ClassAndNeutral(c.HeroClass)
                .Where(x => x.Type == CardType.MINION && x.Cost == 3)
                .Distinct(CardIdentity.Comparer)
                .ToArray();
            return pool.Length <= 3 ? pool : pool.ChooseNElements(3, g.Random);
        }

        private static void BobResolveRefresh(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (stack.Number != 3) return;
            var chosen = stack.Playables?.LastOrDefault();
            if (chosen != null)
            {
                Generic.RemoveFromZone(c, chosen);
                Generic.AddHandPhase.Invoke(c, chosen);
            }
            c.UsedMana = Math.Max(0, c.UsedMana - 3);
        }
    }
}
