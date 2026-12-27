using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // Blackrock Crash (July 2019 solo Tavern Brawl, TB_EVILBRM_* + BRMA* + BRMC* + TBA01_6;
    // https://hearthstone.wiki.gg/wiki/Blackrock_Crash).
    // Five playable E.V.I.L. villains (Dr. Boom, Madame Lazul, King Togwaggle, Hagatha, Rafaam) vs eight fixed
    // Blackrock Mountain / Showdown bosses: Highlord Omokk -> Baron Geddon -> Omnotron Defense System -> Garr ->
    // Atramedes -> Nefarian -> Vaelastrasz the Corrupt -> Ragnaros the Firelord.
    // None of these event cards are collectible and all stay out of legacy random pools.
    public static class BlackrockCrashCards
    {
        private static readonly string[] TronIds = { "BRMA14_3", "BRMA14_5", "BRMA14_7", "BRMA14_9" };

        // Private state tags inside CoopRules.IsInternalTag (34710..34719):
        // Geddon's Ignite Mana tracks whether the opponent ended their previous turn with unspent Mana.
        private const GameTag OpponentHadUnspentMana = (GameTag)34715;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // 5 playable E.V.I.L. villain heroes (Lazul/Togwaggle/Hagatha use already-implemented Dalaran Heist powers).
            register(57252, "TB_EVILBRM_BoomH", Plain);
            register(57254, "TB_EVILBRM_LazulH", Plain);
            register(57256, "TB_EVILBRM_TogwaggleH", Plain);
            register(57261, "TB_EVILBRM_HagathaH", Plain);
            register(57267, "TB_EVILBRM_RafaamH", Plain);

            // [TB_EVILBRM_BoomHeroPower] Overmine (1): Shuffle two Bombs into your opponent's deck.
            register(57795, "TB_EVILBRM_BoomHeroPower", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new AddCardTo("BOT_511t", EntityType.OP_DECK, 2)
                };
                Plain(card);
            });

            // [TB_EVILBRM_RafaamHeroPower] Arch-Villainy (2): Steal a card from your opponent's deck. If it's a minion, summon it.
            register(57696, "TB_EVILBRM_RafaamHeroPower", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        var opDeck = controller.Opponent.DeckZone;
                        if (opDeck.IsEmpty) return;
                        IPlayable stolen = opDeck[Pick(game, opDeck.Count)];
                        using var transfer = game.Facts.CardTransfer(stolen, controller.Opponent.Id, Zone.DECK, source);
                        opDeck.Remove(stolen);
                        SwapRules.TransferController(stolen, controller);
                        if (stolen is Minion minion && !controller.BoardZone.IsFull)
                        {
                            Generic.SummonBlock(game, minion, -1, source);
                        }
                        else
                        {
                            int revealedCost = stolen.Cost;
                            if (Generic.AddHandPhase(controller, stolen) && stolen.Zone == controller.HandZone)
                            {
                                game.AuraUpdate();
                                if (game.History && stolen.Cost != revealedCost)
                                    game.PowerHistory.Add(PowerHistoryBuilder.TagChange(stolen.Id, GameTag.COST, stolen.Cost));
                            }
                        }
                    })
                };
                Plain(card);
            });

            // [TB_EVILBRM_LOOTA_805] Amulet of Domination (2): Take control of an enemy minion. Add it to your Dungeon Deck.
            register(57532, "TB_EVILBRM_LOOTA_805", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_ENEMY_TARGET, 0 },
                    { PlayReq.REQ_NUM_MINION_SLOTS, 1 }
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new ControlTask(EntityType.TARGET),
                        new CustomTask((game, controller, source, target, stack) =>
                        {
                            if (target?.Controller == controller) RunDeckRules.Add(controller, target);
                        }))
                };
                Plain(card);
            });

            // [TB_EVILBRM_LOOTA_813] Magic Mirror (1): Choose a minion and summon a copy of it. Add it to your Dungeon Deck.
            register(57533, "TB_EVILBRM_LOOTA_813", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_NUM_MINION_SLOTS, 1 }
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new SummonCopyTask(EntityType.TARGET, addToStack: true),
                        new CustomTask((game, controller, source, target, stack) =>
                        {
                            if (stack?.Playables.Count > 0) RunDeckRules.Add(controller, stack.Playables.Last());
                        }))
                };
                Plain(card);
            });

            // =========================================================================
            // Round 1 — Highlord Omokk (TB_EVILBRM_Omokk) + ME SMASH (BRMA07_2)
            // =========================================================================
            register(56553, "TB_EVILBRM_Omokk", Plain);
            register(2338, "BRMA07_2", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.PlayAvailabilityPredicate = (c, _) => c.Opponent.BoardZone.AnyInteractable(m => !m.IsDead && m.Damage > 0);
                card.Power = new Power
                {
                    Trigger = OpeningTurnEvent(10),
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        var damaged = controller.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && m.Damage > 0)
                            .ToList();
                        if (damaged.Count == 0) return;
                        Minion victim = damaged[Pick(game, damaged.Count)];
                        DeathContextRules.RecordDestroy(victim, source);
                        victim.Destroy();
                    })
                };
                Plain(card);
            });
            register(2339, "BRMA07_3", card =>
            {
                // TIME FOR SMASH (4): Deal 5 damage to a random enemy. Gain 5 Armor.
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new CustomTask((game, controller, source, target, stack) =>
                        {
                            var enemies = new List<ICharacter>();
                            if (controller.Opponent.Hero != null && !controller.Opponent.Hero.IsDead)
                                enemies.Add(controller.Opponent.Hero);
                            enemies.AddRange(controller.Opponent.BoardZone.Interactable.Where(m => !m.IsDead));
                            if (enemies.Count == 0) return;
                            ICharacter victim = enemies[Pick(game, enemies.Count)];
                            new DamageTask(5, EntityType.TARGET, spellDmg: true).Process(game, controller, source, victim);
                        }),
                        new ArmorTask(5))
                };
                Plain(card);
            });

            // =========================================================================
            // Round 2 — Baron Geddon (TB_EVILBRM_Geddon) + Ignite Mana (BRMA05_2)
            // =========================================================================
            register(56560, "TB_EVILBRM_Geddon", Plain);
            register(2329, "BRMA05_2", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.Tags[GameTag.AI_MUST_PLAY] = 1;
                card.PlayAvailabilityPredicate = (c, _) => c.Hero.HeroPower[OpponentHadUnspentMana] > 0 || c.Opponent.RemainingMana > 0;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        EitherTurn = true,
                        Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller.Opponent),
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            source[OpponentHadUnspentMana] = controller.Opponent.RemainingMana > 0 ? 1 : 0;
                        })
                    },
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (source[OpponentHadUnspentMana] > 0 || controller.Opponent.RemainingMana > 0)
                        {
                            source[OpponentHadUnspentMana] = 0;
                            new DamageTask(5, EntityType.OP_HERO).Process(game, controller, source, null);
                        }
                    })
                };
                Plain(card);
            });
            RegisterLivingBomb(register, 2330, "BRMA05_3", 2331, "BRMA05_3e");

            // =========================================================================
            // Round 3 — Omnotron Defense System (TB_EVILBRM_Omnotron01) + 4-Tron Cycle
            // =========================================================================
            register(56286, "TB_EVILBRM_Omnotron01", Plain);
            RegisterTronPower(register, 2388, "BRMA14_2", "BRMA14_3", "BRMA14_4");
            RegisterTronPower(register, 2390, "BRMA14_4", "BRMA14_5", "BRMA14_6");
            RegisterTronPower(register, 2392, "BRMA14_6", "BRMA14_7", "BRMA14_8");
            RegisterTronPower(register, 2394, "BRMA14_8", "BRMA14_9", "BRMA14_10");
            register(2386, "BRMA14_10", card =>
            {
                card.Tags[GameTag.AI_MUST_PLAY] = 1;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.BoardZone.IsFull) return;
                        new SummonTask(TronIds[Pick(game, TronIds.Length)]).Process(game, controller, source, null);
                    })
                };
                Plain(card);
            });
            register(2389, "BRMA14_3", card =>
            {
                // Arcanotron (2/2): Both players have Spell Damage +2.
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.OPPONENT, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2))
                };
                Plain(card);
            });
            register(2391, "BRMA14_5", card =>
            {
                // Toxitron (2/2): At the start of your turn, deal 1 damage to all other minions.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            var targets = controller.BoardZone.Interactable
                                .Concat(controller.Opponent.BoardZone.Interactable)
                                .Where(m => !m.IsDead && m.Id != source.Id)
                                .ToList();
                            foreach (Minion m in targets)
                                new DamageTask(1, EntityType.TARGET).Process(game, controller, source, m);
                        })
                    }
                };
                Plain(card);
            });
            register(2393, "BRMA14_7", card =>
            {
                // Electron (2/2): All spells cost (3) less.
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HANDS, Effects.ReduceCost(3))
                    {
                        Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL)
                    }
                };
                Plain(card);
            });
            register(2395, "BRMA14_9", card =>
            {
                // Magmatron (2/2): Whenever a player plays a card, Magmatron deals 2 damage to them.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.PLAY_CARD)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ALL,
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            Hero actor = game.CurrentPlayer?.Hero;
                            if (actor != null && !actor.IsDead)
                                new DamageTask(2, EntityType.TARGET).Process(game, controller, source, actor);
                        })
                    }
                };
                Plain(card);
            });
            register(2387, "BRMA14_11", card =>
            {
                // Recharge (0): Fill all empty Mana Crystals.
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        controller.UsedMana = 0;
                    })
                };
                Plain(card);
            });
            register(2422, "BRMA14_12", Plain); // Magmaw (5 Mana 10/2 Taunt)

            // =========================================================================
            // Round 4 — Garr (TB_EVILBRM_Garr) + Magma Pulse (BRMA04_2) + Firesworn (BRMA04_3)
            // =========================================================================
            register(56552, "TB_EVILBRM_Garr", Plain);
            register(2325, "BRMA04_2", card =>
            {
                card.Tags[GameTag.AI_MUST_PLAY] = 1;
                card.Power = new Power
                {
                    PowerTask = new DamageTask(1, EntityType.ALLMINIONS)
                };
                Plain(card);
            });
            register(2326, "BRMA04_3", card =>
            {
                // Firesworn (0/5): Deathrattle: Deal 1 damage to the enemy hero for each Firesworn that died this turn.
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    DeathrattleTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        var history = game.HistoryFacts.Query;
                        int deadThisTurn = history.Deaths(history.ThisTurn).Count(f =>
                            f.DefinitionKnown && f.Definition.ReadDefinition().Id == "BRMA04_3");
                        new DamageTask(deadThisTurn, EntityType.OP_HERO).Process(game, controller, source, null);
                    })
                };
                Plain(card);
            });
            register(2343, "BRMA04_4", card =>
            {
                // Rock Out (3, Overload 2): Summon 3 Firesworn.
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    PowerTask = new SummonTask("BRMA04_3", 3)
                };
                Plain(card);
            });

            // =========================================================================
            // Round 5 — Atramedes (TB_EVILBRM_Atramedes) + Echolocate (BRMA16_2) + Dragonteeth (BRMA16_5)
            // =========================================================================
            register(56559, "TB_EVILBRM_Atramedes", Plain);
            register(2401, "BRMA16_2", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new WeaponTask("BRMA16_5")
                };
                Plain(card);
            });
            register(2425, "BRMA16_5", card =>
            {
                // Dragonteeth (1 Mana 0/6 weapon): Whenever your opponent plays a card, gain +1 Attack.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.PLAY_CARD)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ENEMY,
                        SingleTask = new AddEnchantmentTask("BRMA16_5e", EntityType.SOURCE)
                    }
                };
                Plain(card);
            });
            register(2427, "BRMA16_5e", card =>
            {
                card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(1)) };
                Plain(card);
            });
            register(2426, "BRMA16_3e", card =>
            {
                card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(3)) };
                Plain(card);
            });
            register(2402, "BRMA16_3", card =>
            {
                // Sonic Breath (1): Deal 3 damage to a minion. Give your weapon +3 Attack.
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new DamageTask(3, EntityType.TARGET, spellDmg: true),
                        new AddEnchantmentTask("BRMA16_3e", EntityType.WEAPON))
                };
                Plain(card);
            });
            register(2423, "BRMA16_4", card =>
            {
                // Reverberating Gong (1): Destroy your opponent's weapon.
                card.PlayAvailabilityPredicate = (c, _) => c.Opponent.Hero.Weapon != null;
                card.Power = new Power
                {
                    PowerTask = new DestroyTask(EntityType.OP_WEAPON)
                };
                Plain(card);
            });

            // =========================================================================
            // Round 6 — Nefarian (TB_EVILBRM_Nefarian) + Wild Magic (BRMA13_4) + Showdown cards
            // =========================================================================
            register(56542, "TB_EVILBRM_Nefarian", Plain);
            register(2381, "BRMA13_4", card =>
            {
                card.Tags[GameTag.AI_MUST_PLAY] = 1;
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.HandZone.IsFull) return;
                        CardClass opClass = controller.Opponent.Hero.Card.Class;
                        var spells = Cards.RandomPool(game, PoolDestination.Hand, source, controller).All
                            .Where(c => c.Collectible && c.Type == CardType.SPELL && c.Class == opClass && c.Implemented)
                            .OrderBy(c => c.Id, StringComparer.Ordinal)
                            .Distinct(CardIdentity.Comparer)
                            .ToList();
                        if (spells.Count == 0) return;
                        Card chosen = spells[Pick(game, spells.Count)];
                        Generic.AddHandPhase(controller, Entity.FromCard(controller, chosen));
                    })
                };
                Plain(card);
            });
            register(2527, "BRMA09_2Ht", Plain); // 2/2 Whelp (Dragon)
            register(2853, "BRMC_83", card =>
            {
                // Open the Gates (8): Fill your board with 2/2 Whelps.
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    PowerTask = new SummonTask("BRMA09_2Ht", 7)
                };
                Plain(card);
            });
            register(2839, "BRMC_84", card =>
            {
                // Dragonkin Spellcaster (5 Mana 4/6): Battlecry: Summon two 2/2 Whelps.
                card.Power = new Power
                {
                    PowerTask = new SummonTask("BRMA09_2Ht", 2)
                };
                Plain(card);
            });
            register(2776, "BRMC_86", card =>
            {
                // Atramedes (4 Mana 2/8 Dragon): Whenever your opponent plays a card, gain +2 Attack.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.PLAY_CARD)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ENEMY,
                        SingleTask = new AddEnchantmentTask("BRMC_86e", EntityType.SOURCE)
                    }
                };
                Plain(card);
            });
            register(2865, "BRMC_86e", card =>
            {
                card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(2)) };
                Plain(card);
            });
            register(2774, "BRMC_88", card =>
            {
                // Drakonid Slayer (6 Mana 6/6 Dragon): Also damages the minions next to whomever he attacks.
                card.Tags[CombatRules.Cleave] = 1;
                Plain(card);
            });
            register(2687, "BRMC_97", card =>
            {
                // Vaelastrasz (6 Mana 7/7 Dragon): Your cards cost (3) less.
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(3))
                };
                Plain(card);
            });
            register(2688, "BRMC_98", card =>
            {
                // Razorgore (6 Mana 4/12 Dragon): At the start of your turn, give your minions +3 Attack.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new AddEnchantmentTask("BRMC_98e", EntityType.MINIONS)
                    }
                };
                Plain(card);
            });
            register(2866, "BRMC_98e", card =>
            {
                card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(3)) };
                Plain(card);
            });

            // =========================================================================
            // Round 7 — Vaelastrasz the Corrupt (TB_EVILBRM_Vaelastrasz) + Essence of the Red (BRMA11_2)
            // =========================================================================
            register(57617, "TB_EVILBRM_Vaelastrasz", Plain);
            register(2358, "BRMA11_2", card =>
            {
                card.Tags[GameTag.AI_MUST_PLAY] = 1;
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        Generic.Draw(controller);
                        Generic.Draw(controller);
                        Generic.Draw(controller.Opponent);
                        Generic.Draw(controller.Opponent);
                    })
                };
                Plain(card);
            });
            register(2359, "BRMA11_3", card =>
            {
                // Burning Adrenaline (0): Deal 2 damage to the enemy hero.
                card.Power = new Power
                {
                    PowerTask = new DamageTask(2, EntityType.OP_HERO, spellDmg: true)
                };
                Plain(card);
            });

            // =========================================================================
            // Round 8 — Ragnaros the Firelord (TB_EVILBRM_Ragnaros01) + Molten Rage (TBA01_6) + Sulfuras (BRMC_94)
            // =========================================================================
            register(56295, "TB_EVILBRM_Ragnaros01", Plain);
            register(2660, "TBA01_6", card =>
            {
                // Molten Rage (2): Summon a 5/1 Magma Rager.
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    PowerTask = new SummonTask("CS2_118")
                };
                Plain(card);
            });
            register(2691, "BRMC_94", card =>
            {
                // Sulfuras (2 Mana 2/6 weapon): Deathrattle: Your Hero Power becomes 'Deal 8 damage to a random enemy' (BRM_027p).
                card.Power = new Power
                {
                    DeathrattleTask = new ReplaceHeroPower(Cards.FromId("BRM_027p"))
                };
                Plain(card);
            });
            register(2771, "BRMC_89", Plain); // Whirling Ash (2 Mana 4/5 Windfury)
            register(2772, "BRMC_90", Plain); // Living Lava (2 Mana 6/6 Taunt)
            register(2773, "BRMC_91", card =>
            {
                // Son of the Flame (3 Mana 6/3): Battlecry: Deal 6 damage.
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    PowerTask = new DamageTask(6, EntityType.TARGET)
                };
                Plain(card);
            });
            register(2690, "BRMC_95", card =>
            {
                // Golemagg (50 Mana 20/20): Costs (1) less for each damage your hero has taken.
                card.Power = new Power
                {
                    Aura = new AdaptiveCostEffect(p => p.Controller.Hero.Damage)
                };
                Plain(card);
            });
            register(2697, "BRMC_95h", card =>
            {
                // Core Hound Puppies (3): Summon two 2/4 Core Hound Pups.
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    PowerTask = new SummonTask("BRMC_95he", 2)
                };
                Plain(card);
            });
            register(2700, "BRMC_95he", card =>
            {
                // Core Hound Pup (2/4 Beast): At the end of each turn, summon all Core Hound Pups that died this turn.
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        EitherTurn = true,
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            var history = game.HistoryFacts.Query;
                            int deadPups = history.FriendlyDeaths(controller.Id, history.ThisTurn)
                                .Count(f => f.DefinitionKnown && f.Definition.ReadDefinition().Id == "BRMC_95he");
                            for (int i = 0; i < deadPups && !controller.BoardZone.IsFull; i++)
                                new SummonTask("BRMC_95he").Process(game, controller, source, null);
                        })
                    }
                };
                Plain(card);
            });
            register(2689, "BRMC_96", card =>
            {
                // High Justice Grimstone (3 Mana 4/5): At the start of your turn, summon a Legendary minion.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            if (controller.BoardZone.IsFull) return;
                            var legendaries = Cards.RandomPool(game, PoolDestination.Summon, source, controller).All
                                .Where(c => c.Collectible && c.Type == CardType.MINION && c.Rarity == Rarity.LEGENDARY && c.Implemented)
                                .OrderBy(c => c.Id, StringComparer.Ordinal)
                                .Distinct(CardIdentity.Comparer)
                                .ToList();
                            if (legendaries.Count == 0) return;
                            new SummonTask(legendaries[Pick(game, legendaries.Count)].Id).Process(game, controller, source, null);
                        })
                    }
                };
                Plain(card);
            });
            register(2686, "BRMC_99", card =>
            {
                // Garr (5 Mana 4/8): Whenever this minion takes damage, summon a 2/3 Elemental with Taunt.
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new SummonTask("BRMC_99e")
                    }
                };
                Plain(card);
            });
            register(2692, "BRMC_99e", Plain); // Rock Elemental (2 Mana 2/3 Taunt Elemental)
            RegisterLivingBomb(register, 2864, "BRMC_100", 2863, "BRMC_100e");
        }

        private static void RegisterTronPower(Action<int, string, Action<Card>> register, int dbfId, string powerId, string tronId, string nextPowerId)
        {
            register(dbfId, powerId, card =>
            {
                card.Tags[GameTag.AI_MUST_PLAY] = 1;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new SummonTask(tronId),
                        new ReplaceHeroPower(Cards.FromId(nextPowerId)))
                };
                Plain(card);
            });
        }

        private static void RegisterLivingBomb(Action<int, string, Action<Card>> register, int spellDbf, string spellId, int enchDbf, string enchId)
        {
            register(spellDbf, spellId, card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new AddEnchantmentTask(enchId, EntityType.TARGET)
                };
                Plain(card);
            });
            register(enchDbf, enchId, card =>
            {
                card.Power = new Power
                {
                    Trigger = Trigger.WithPreservedControllerOnCopy(new Trigger(TriggerType.TURN_START)
                    {
                        EitherTurn = true,
                        Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller),
                        SingleTask = ComplexTask.Create(
                            new CustomTask((game, controller, source, target, stack) =>
                            {
                                var op = controller.Opponent;
                                if (op.Hero != null && !op.Hero.IsDead)
                                    new DamageTask(5, EntityType.TARGET).Process(game, controller, source, op.Hero);
                                foreach (Minion m in op.BoardZone.Interactable.Where(m => !m.IsDead).ToList())
                                    new DamageTask(5, EntityType.TARGET).Process(game, controller, source, m);
                            }),
                            RemoveEnchantmentTask.Task)
                    })
                };
                Plain(card);
            });
        }

        private static Trigger OpeningTurnEvent(int missionEvent) => new Trigger(TriggerType.TURN_START)
        {
            EitherTurn = true,
            Condition = new SelfCondition(p => p.Game.Turn == 1),
            SingleTask = new CustomTask((game, controller, source, target, stack) => game[GameTag.MISSION_EVENT] = missionEvent)
        };

        private static int Pick(Game game, int count)
        {
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }

        internal static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }
    }
}
