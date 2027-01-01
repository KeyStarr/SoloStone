using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.Duels
{
    /// <summary>
    /// Duels Season 0 Active Treasures (<c>PVPDR_SCH_Active*</c>).
    /// </summary>
    internal static class DuelsActives
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Sow the Seeds (1): Give all minions in your deck +1/+1.
            register(65745, "PVPDR_SCH_Active03e1", card => DuelsCards.Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            register(65744, "PVPDR_SCH_Active03", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var m in c.DeckZone.OfType<Minion>().ToList())
                            DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active03e1", s, m);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Wand of Disintegration (5): Silence and destroy all enemy minions.
            register(65750, "PVPDR_SCH_Active07", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var m in c.Opponent.BoardZone.Interactable.Where(x => !x.IsDead).ToList())
                        {
                            m.Silence();
                            m.Destroy();
                        }
                    })
                };
                DuelsCards.Plain(card);
            });

            // Party Portal (1, 0/10): Whenever you cast a spell, summon a random minion of the same Cost.
            register(65751, "PVPDR_SCH_Active08", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.CAST_SPELL) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (c.BoardZone.IsFull || !((t ?? g.CurrentEventData?.EventSource) is Spell cast)) return;
                            int cost = Math.Max(0, DuelsCards.PlayedCost(cast));
                            var pool = DuelsCards.RandomPool(g, def => def.Type == CardType.MINION && def.Cost == cost, c);
                            var picked = DuelsCards.PickOne(g, pool);
                            if (picked != null) DuelsCards.Summon(c, picked, s);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Archmage Staff (1, 0/3 weapon): At the start of your turn, add a random Mage spell to your hand.
            register(65752, "PVPDR_SCH_Active10", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.TURN_START) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            var pool = DuelsCards.RandomPool(g, def => def.Type == CardType.SPELL && def.Class == CardClass.MAGE, c);
                            var picked = DuelsCards.PickOne(g, pool);
                            if (picked != null) DuelsCards.AddToHand(c, picked, s);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Bag of Stuffing (4): Draw cards until your hand is full.
            register(65753, "PVPDR_SCH_Active11", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        while (!c.HandZone.IsFull && c.DeckZone.Count > 0 && g.State != State.COMPLETE)
                            Generic.Draw(c);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Bag of Coins (0): Add 3 Coins to your hand.
            register(65758, "PVPDR_SCH_Active14", card => {
                card.Power = new Power { PowerTask = new AddCardTo("GAME_005", EntityType.HAND, 3) };
                DuelsCards.Plain(card);
            });

            // Hunter's Insight (1): Reduce the Cost of all cards in your hand by (1).
            register(65760, "PVPDR_SCH_Active17e1", card => DuelsCards.Enchant(card, Effects.ReduceCost(1)));
            register(65759, "PVPDR_SCH_Active17", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var handCard in c.HandZone.ToList())
                            DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active17e1", s, handCard);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Ancient Reflections (4): Choose a minion. Fill your board with 1/1 copies of it.
            register(65767, "PVPDR_SCH_Active21e1", card => DuelsCards.Enchant(card, Effects.SetAttack(1), Effects.SetMaxHealth(1)));
            register(65766, "PVPDR_SCH_Active21", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(t is Minion target)) return;
                        while (!c.BoardZone.IsFull)
                        {
                            int before = c.BoardZone.Count; // untouchable-ok: detects whether SummonCopyTask added a minion to the board
                            var copyStack = new TaskStack();
                            new SummonCopyTask(EntityType.TARGET, addToStack: true).Process(g, c, s, target, copyStack);
                            if (c.BoardZone.Count <= before) break; // untouchable-ok: exits loop when summon did not grow board
                            var newest = copyStack.Playables.LastOrDefault();
                            if (newest != null) DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active21e1", s, newest);
                        }
                    })
                };
                DuelsCards.Plain(card);
            });

            // Banana Split (5): Give a friendly minion +2/+2. Summon two copies of it.
            register(65769, "PVPDR_SCH_Active23e1", card => DuelsCards.Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));
            register(65768, "PVPDR_SCH_Active23", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(t is Minion target)) return;
                        DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active23e1", s, target);
                        for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                            new SummonCopyTask(EntityType.TARGET).Process(g, c, s, target, stack);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Quel'Delar (6, 6/6 weapon): Start of Game: Draw this. After your hero attacks, deal 4 damage to all enemies.
            register(65775, "PVPDR_SCH_Active25", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                        TriggerSource = TriggerSource.HERO,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new DamageTask(4, EntityType.ENEMIES)
                    }
                };
                DuelsCards.Plain(card);
                StartOfGameRules.Declare(card, s => {
                    if (s.Zone == s.Controller.DeckZone && !s.Controller.HandZone.IsFull)
                        Generic.Draw(s.Controller, s);
                }, null, 0, false);
            });

            // Greedy Pickaxe (4, 2/2 weapon): After your hero attacks, gain an empty Mana Crystal.
            // ManaCrystalEmptyTask raises the maximum and spends the new crystal, so the available Mana is unchanged.
            register(65936, "PVPDR_SCH_Active27", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                        TriggerSource = TriggerSource.HERO,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new ManaCrystalEmptyTask(1)
                    }
                };
                DuelsCards.Plain(card);
            });

            // Blood Moon (3): Give your minions +1/+1 and Lifesteal.
            register(66233, "PVPDR_SCH_Active30e1", card => DuelsCards.Enchant(card,
                Effects.Attack_N(1), Effects.Health_N(1), new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1)));
            register(66228, "PVPDR_SCH_Active30", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToList())
                            DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active30e1", s, m);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Book of the Dead (14): Deal $7 damage to all enemies. Costs (1) less for each minion that's died this game.
            register(66231, "PVPDR_SCH_Active54", card => {
                card.Power = new Power {
                    PowerTask = new DamageTask(7, EntityType.ENEMIES, spellDmg: true),
                    Aura = new Auras.AdaptiveCostEffect(p =>
                        p.Controller.GraveyardZone.OfType<Minion>().Count()
                        + p.Controller.Opponent.GraveyardZone.OfType<Minion>().Count())
                };
                DuelsCards.Plain(card);
            });

            // Embers of Ragnaros (10): Shoot three fireballs at random enemies that deal $8 damage each.
            register(66229, "PVPDR_SCH_Active55", card => {
                card.Power = new Power {
                    PowerTask = ComplexTask.Repeat(ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 8, spellDmg: true), 3)
                };
                DuelsCards.Plain(card);
            });

            // Wish (10): Fill your board with Legendary minions. Fully heal your hero.
            register(66224, "PVPDR_SCH_Active56", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        var pool = DuelsCards.RandomPool(g, def => def.Type == CardType.MINION && def.Rarity == Rarity.LEGENDARY, c);
                        while (!c.BoardZone.IsFull)
                        {
                            var picked = DuelsCards.PickOne(g, pool);
                            if (picked == null) break;
                            DuelsCards.Summon(c, picked, s);
                        }
                        if (c.Hero.Damage > 0)
                            new HealTask(c.Hero.Damage, EntityType.HERO).Process(g, c, s, c.Hero, stack);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Necrotic Poison (2): Destroy a minion.
            register(66223, "PVPDR_SCH_Active57", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new DestroyTask(EntityType.TARGET) };
                DuelsCards.Plain(card);
            });

            // Mindpocalypse (0): Both players draw 2 cards and gain a Mana Crystal.
            register(66220, "PVPDR_SCH_Active58", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        Generic.Draw(c); Generic.Draw(c);
                        Generic.Draw(c.Opponent); Generic.Draw(c.Opponent);
                        // "Gain a Mana Crystal" (no "empty") is a filled crystal: raise the maximum up to the
                        // cap and refill a spent crystal past it, for both players.
                        Generic.ChangeManaCrystal(c, 1, true);
                        Generic.ChangeManaCrystal(c.Opponent, 1, true);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Jaws (3, 1/3 weapon): Whenever a minion with Deathrattle dies, gain +2 Attack.
            register(66208, "PVPDR_SCH_Active59e", card => DuelsCards.Enchant(card, Effects.Attack_N(2)));
            register(66206, "PVPDR_SCH_Active59", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.ALL_MINIONS,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource) is Minion dead && dead.HasDeathrattle
                                && s is Weapon w && w == c.Hero?.Weapon)
                            {
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active59e", s, w);
                            }
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Supercharge (0): Give your minions +2 Health.
            register(66199, "PVPDR_SCH_Active60e", card => DuelsCards.Enchant(card, Effects.Health_N(2)));
            register(66198, "PVPDR_SCH_Active60", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToList())
                            DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active60e", s, m);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Pure Cold (5): Deal $8 damage to the enemy hero, and Freeze it.
            register(66173, "PVPDR_SCH_Active61", card => {
                card.Power = new Power {
                    PowerTask = ComplexTask.Create(
                        new DamageTask(8, EntityType.OP_HERO, spellDmg: true),
                        new SetGameTagTask(GameTag.FROZEN, 1, EntityType.OP_HERO))
                };
                DuelsCards.Plain(card);
            });
        }
    }
}
