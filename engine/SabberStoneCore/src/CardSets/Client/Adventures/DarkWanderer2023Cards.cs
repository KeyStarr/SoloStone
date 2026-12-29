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
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    public static class DarkWanderer2023Cards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(103602, DarkWanderer2023Rules.Hero, BlackrockCrashCards.Plain);
            register(103605, DarkWanderer2023Rules.Hero2, card =>
            {
                card.Tags[GameTag.HERO_POWER] = 103606;
                BlackrockCrashCards.Plain(card);
            });
            register(103606, DarkWanderer2023Rules.HeroPower, card =>
            {
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var drawn = Generic.Draw(c);
                        if (drawn is Playable playable && drawn.Zone == c.HandZone)
                            CostRules.AddModifier(playable, EffectOperator.SUB, 3);
                    }
                }));
            });

            register(103582, DarkWanderer2023Rules.Secret3, card =>
                Vision2023(card, 40, new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId(DarkWanderer2023Rules.Secret3e),
                        (IPlayable)s, c, 0, 0, 0);
                    g.AuraUpdate();
                })));
            register(103600, DarkWanderer2023Rules.Secret3e, card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.CONTROLLER,
                        new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2))
                };
                BlackrockCrashCards.Plain(card);
            });
            register(103581, DarkWanderer2023Rules.Secret2, card =>
                Vision2023(card, 30, new CustomTask((g, c, s, t, stack) =>
                {
                    while (!c.HandZone.IsFull && !c.DeckZone.IsEmpty)
                        Generic.Draw(c);
                    Generic.AddEnchantmentBlock(g, Cards.FromId(DarkWanderer2023Rules.Secret2e),
                        (IPlayable)s, c, 0, 0, 0);
                    g.AuraUpdate();
                })));
            register(103642, DarkWanderer2023Rules.Secret2e, card =>
            {
                card.Power = new Power { Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) };
                BlackrockCrashCards.Plain(card);
            });
            register(103643, DarkWanderer2023Rules.Secret2e2, card =>
            {
                card.Power = new Power { Enchant = new Enchant(Effects.ReduceCost(1)) };
                BlackrockCrashCards.Plain(card);
            });
            register(103580, DarkWanderer2023Rules.Secret1, card =>
                Vision2023(card, 20, new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId(DarkWanderer2023Rules.Secret1e),
                        (IPlayable)s, c.Opponent, 0, 0, 0);
                    c.Opponent[CombatRules.DoubleHeroDamage] = 1;
                })));
            register(103601, DarkWanderer2023Rules.Secret1e, card =>
            {
                card.Power = new Power();
                BlackrockCrashCards.Plain(card);
            });

            register(103614, DarkWanderer2023Rules.Card1, card =>
                PowerTask(card, new DamageTask(6, EntityType.OP_MINIONS, spellDmg: true)));
            register(103615, DarkWanderer2023Rules.Card2, card =>
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                {
                    var before = c.BoardZone.Interactable
                        .Concat(c.Opponent.BoardZone.Interactable)
                        .Where(m => !m.IsDead && !m.ToBeDestroyed).ToArray();
                    new DestroyTask(EntityType.ALLMINIONS).Process(g, c, s, null);
                    int destroyed = before.Count(m => m.ToBeDestroyed || m.IsDead);
                    if (destroyed > 0)
                        new DamageTask(destroyed * (3 + c.CurrentSpellPower), EntityType.OP_HERO)
                            .Process(g, c, s, null);
                })));
            register(103616, DarkWanderer2023Rules.Card3, card =>
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 4; i++)
                    {
                        var targets = c.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0).ToArray();
                        if (targets.Length == 0) break;
                        var target = targets[DarkWandererCards.Pick(g, targets.Length)];
                        new DamageTask(1, EntityType.TARGET, spellDmg: true).Process(g, c, s, target);
                    }
                })));
            register(103617, DarkWanderer2023Rules.Card4, card =>
            {
                card.Tags[GameTag.SECRET] = 1;
                card.Tags[GameTag.CLASS] = (int)CardClass.WARRIOR;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.PREDAMAGE)
                    {
                        TriggerSource = TriggerSource.OP_HERO,
                        EitherTurn = true,
                        FastExecution = true,
                        Condition = new SelfCondition(p => p is Hero hero && !hero.IsImmune &&
                            SelfCondition.IsHeroLethalPreDamaged.Eval(hero)),
                        OwnerCondition = new SelfCondition(p => p.Zone == p.Controller.SecretZone &&
                            !SecretRules.Suppressed(p.Game) && !SecretRules.Firing(p)),
                        SingleTask = ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                            DarkWanderer2023Rules.OnBlackSoulstoneTriggered(g, c)))
                    }
                };
                BlackrockCrashCards.Plain(card);
            });
            register(103618, DarkWanderer2023Rules.Card5, card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                            Generic.ChangeManaCrystal(c.Opponent, -1, false))
                    }
                };
                BlackrockCrashCards.Plain(card);
            });

            register(103647, DarkWanderer2023Rules.Card4_1, card =>
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                    DarkWanderer2023Rules.ApplySoulstone(g, c, s, DarkWanderer2023Rules.Card4_1))));
            register(103644, DarkWanderer2023Rules.Card4_1e1, card =>
            {
                card.Power = new Power
                {
                    Aura = new MultiAura(
                        new Aura(AuraType.HANDS, Effects.SetCost(4)) { Condition = SelfCondition.IsMinion },
                        new Aura(AuraType.HANDS, Effects.SetAttack(7)) { Condition = SelfCondition.IsMinion },
                        new Aura(AuraType.HANDS, Effects.SetMaxHealth(7)) { Condition = SelfCondition.IsMinion })
                };
                BlackrockCrashCards.Plain(card);
            });
            register(103648, DarkWanderer2023Rules.Card4_1e2, card =>
            {
                card.Power = new Power
                {
                    Aura = new MultiAura(
                        new Aura(AuraType.BOARD, Effects.SetAttack(7)),
                        new Aura(AuraType.BOARD, Effects.SetMaxHealth(7)),
                        new Aura(AuraType.OP_BOARD, Effects.SetAttack(7)),
                        new Aura(AuraType.OP_BOARD, Effects.SetMaxHealth(7)))
                };
                BlackrockCrashCards.Plain(card);
            });
            register(103649, DarkWanderer2023Rules.Card4_2, card =>
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                    DarkWanderer2023Rules.ApplySoulstone(g, c, s, DarkWanderer2023Rules.Card4_2))));
            register(103645, DarkWanderer2023Rules.Card4_2e, card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        EitherTurn = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (DarkWandererCards.Pick(g, 2) == 0) Generic.Draw(g.Player1);
                            if (DarkWandererCards.Pick(g, 2) == 0) Generic.Draw(g.Player2);
                        })
                    }
                };
                BlackrockCrashCards.Plain(card);
            });
            register(103650, DarkWanderer2023Rules.Card4_3, card =>
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                    DarkWanderer2023Rules.ApplySoulstone(g, c, s, DarkWanderer2023Rules.Card4_3))));
            register(103646, DarkWanderer2023Rules.Card4_3e, card =>
            {
                card.Power = new Power { RetainEnchantmentActor = true };
                RepeatRules.DeclareAllSpellsTwice(card);
                BlackrockCrashCards.Plain(card);
            });
        }

        private static void PowerTask(Card card, ISimpleTask effect)
        {
            card.Power = new Power { PowerTask = effect };
            BlackrockCrashCards.Plain(card);
        }

        private static void Vision2023(Card card, int thresholdHealth, ISimpleTask onReveal)
        {
            var ownerCondition = new SelfCondition(p => p.Zone == p.Controller.SecretZone &&
                p.Controller.Hero.Card.IsSameCardAs(Cards.FromId(DarkWanderer2023Rules.Hero)) &&
                p.Controller.Hero.Health <= thresholdHealth);
            card.Tags[GameTag.SECRET] = 1;
            card.Tags[GameTag.CLASS] = (int)CardClass.WARRIOR;
            card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TAKE_DAMAGE)
                    {
                        EitherTurn = true,
                        OwnerCondition = ownerCondition,
                        SingleTask = ComplexTask.Secret(onReveal)
                    },
                    new Trigger(TriggerType.TURN_START)
                    {
                        EitherTurn = true,
                        OwnerCondition = ownerCondition,
                        SingleTask = ComplexTask.Secret(onReveal)
                    })
            };
            BlackrockCrashCards.Plain(card);
        }
    }

    public static class DarkWanderer2023Rules
    {
        public const string Hero = "TB_Diablo4_Promo_Hero";
        public const string Hero2 = "TB_Diablo4_Promo_Hero2";
        public const string HeroPower = "TB_Diablo4_promo_HP";
        public const string Secret1 = "TB_Diablo4_Promo_Secret1";
        public const string Secret1e = "TB_Diablo4_Promo_Secret1e";
        public const string Secret2 = "TB_Diablo4_Promo_Secret2";
        public const string Secret2e = "TB_Diablo4_Promo_Secret2e";
        public const string Secret2e2 = "TB_Diablo4_Promo_Secret2e2";
        public const string Secret3 = "TB_Diablo4_Promo_Secret3";
        public const string Secret3e = "TB_Diablo4_Promo_Secret3e";
        public const string Card1 = "TB_Diablo4_Promo_Card1";
        public const string Card2 = "TB_Diablo4_Promo_Card2";
        public const string Card3 = "TB_Diablo4_Promo_Card3";
        public const string Card4 = "TB_Diablo4_Promo_Card4";
        public const string Card5 = "TB_Diablo4_Promo_Card5";
        public const string Card4_1 = "TB_Diablo4_Promo_Card4_1";
        public const string Card4_1e1 = "TB_Diablo4_Promo_Card4_1e1";
        public const string Card4_1e2 = "TB_Diablo4_Promo_Card4_1e2";
        public const string Card4_2 = "TB_Diablo4_Promo_Card4_2";
        public const string Card4_2e = "TB_Diablo4_Promo_Card4_2e";
        public const string Card4_3 = "TB_Diablo4_Promo_Card4_3";
        public const string Card4_3e = "TB_Diablo4_Promo_Card4_3e";

        private const GameTag Phase2Tag = (GameTag)35310;
        private const GameTag SoulCapturedTag = (GameTag)35311;

        public static readonly IReadOnlyList<string> SoulstonePool = Array.AsReadOnly(new[]
        {
            Card4_1, Card4_2, Card4_3
        });

        public static readonly IReadOnlyList<string> Phase1Secrets = Array.AsReadOnly(new[]
        {
            Secret3, Secret2, Secret1
        });

        public static bool IsInternalTag(GameTag tag) => (int)tag >= 35310 && (int)tag <= 35325;

        public static bool IsPhase2(Game game) =>
            game.Player2[Phase2Tag] != 0 ||
            game.Player2.Hero.Card.IsSameCardAs(Cards.FromId(Hero2));

        public static bool SoulCaptured(Game game) => game.Player2[SoulCapturedTag] != 0;

        public static int RemainingDiabloHealth(Game game) =>
            IsPhase2(game) ? Math.Max(0, game.Player2.Hero.Health) : 0;

        public static void OnBlackSoulstoneTriggered(Game game, Controller controller)
        {
            game.Player2[SoulCapturedTag] = 1;
        }

        public static void ApplySoulstone(Game game, Controller controller, IEntity source, string soulstoneId)
        {
            if (string.IsNullOrEmpty(soulstoneId) || !SoulstonePool.Contains(soulstoneId))
                throw new ArgumentException("Unknown soulstone: " + soulstoneId, nameof(soulstoneId));
            var creator = source as IPlayable ?? controller.Hero;
            switch (soulstoneId)
            {
                case Card4_1:
                    Generic.AddEnchantmentBlock(game, Cards.FromId(Card4_1e1), creator, controller, 0, 0, 0);
                    Generic.AddEnchantmentBlock(game, Cards.FromId(Card4_1e2), creator, controller, 0, 0, 0);
                    break;
                case Card4_2:
                    Generic.AddEnchantmentBlock(game, Cards.FromId(Card4_2e), creator, controller, 0, 0, 0);
                    break;
                case Card4_3:
                    Generic.AddEnchantmentBlock(game, Cards.FromId(Card4_3e), creator, game.Player1, 0, 0, 0);
                    Generic.AddEnchantmentBlock(game, Cards.FromId(Card4_3e), creator, game.Player2, 0, 0, 0);
                    break;
            }
            game.AuraUpdate();
        }

        public static void Setup2023Encounter(Game game, int? resumeDiabloHealth = null, string activeSoulstoneId = null)
        {
            var boss = game.Player2;
            if (resumeDiabloHealth.HasValue)
            {
                if (resumeDiabloHealth.Value <= 0 || resumeDiabloHealth.Value > 150)
                    throw new ArgumentOutOfRangeException(nameof(resumeDiabloHealth),
                        "Diablo health must be between 1 and 150.");
                boss[Phase2Tag] = 1;
                if (!boss.Hero.Card.IsSameCardAs(Cards.FromId(Hero2)))
                    HeroSwapRules.ReplacePhaseHero(boss, Cards.FromId(Hero2), Cards.FromId(HeroPower), 150);
                if (boss.Hero.BaseHealth != 150) boss.Hero.BaseHealth = 150;
                boss.Hero.Damage = Math.Max(0, boss.Hero.BaseHealth - resumeDiabloHealth.Value);
                ArmSecret(boss, Card4);
                if (!string.IsNullOrEmpty(activeSoulstoneId))
                    ApplySoulstone(game, boss, boss.Hero, activeSoulstoneId);
                return;
            }

            if (IsPhase2(game))
                throw new InvalidOperationException("The 2023 encounter has already entered Phase 2.");
            if (boss.SecretZone.FreeSpace < Phase1Secrets.Count)
                throw new InvalidOperationException("The encounter needs three available Secret slots.");
            foreach (string id in Phase1Secrets)
                ArmSecret(boss, id);

            new Trigger(TriggerType.PREDAMAGE)
            {
                TriggerSource = TriggerSource.HERO,
                EitherTurn = true,
                FastExecution = true,
                Condition = new SelfCondition(p => p is Hero hero &&
                    hero.Card.IsSameCardAs(Cards.FromId(Hero)) &&
                    SelfCondition.IsHeroLethalPreDamaged.Eval(hero)),
                SingleTask = new CustomTask((g, c, s, t, stack) => TransformToDiablo(g, c, s))
            }.Activate(boss.Hero);
        }

        private static void TransformToDiablo(Game game, Controller controller, IEntity source)
        {
            if (IsPhase2(game)) return;
            var boss = game.Player2;
            if (game.CurrentEventData != null)
                game.CurrentEventData.EventNumber = 0;
            boss[Phase2Tag] = 1;
            var diablo = HeroSwapRules.ReplacePhaseHero(boss, Cards.FromId(Hero2),
                Cards.FromId(HeroPower), 150);
            diablo.Damage = 0;
            ArmSecret(boss, Card4);
            game[GameTag.MISSION_EVENT] = 20;
        }

        private static void ArmSecret(Controller boss, string id)
        {
            if (boss.SecretZone.IsFull || boss.SecretZone.HasSameCard(Cards.FromId(id))) return;
            var secret = (Spell)Entity.FromCard(boss, Cards.FromId(id), new EntityData
            {
                [GameTag.ZONE] = (int)Zone.SECRET,
                [GameTag.SECRET] = 1,
                [GameTag.CLASS] = (int)CardClass.WARRIOR
            }, zone: boss.SecretZone);
            secret.Power.Trigger?.Activate(secret);
        }
    }
}
