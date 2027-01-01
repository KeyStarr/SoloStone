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

namespace SabberStoneCore.CardSets.Client.Adventures.Duels
{
    /// <summary>
    /// Duels Season 1 additional Passive Treasures (<c>PVPDR_DMF_Passive*</c>, remaining <c>PVPDR_SCH_Passive*</c>)
    /// and Active Treasures (<c>PVPDR_YOP_Active*</c>, remaining <c>PVPDR_SCH_Active*</c>).
    /// </summary>
    internal static class DuelsSeason1Treasures
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            ApplyPassives(register);
            ApplyActives(register);
        }

        private static void Passive(Card card, Action<IPlayable> effect)
        {
            DuelsCards.Plain(card);
            StartOfGameRules.Declare(card, effect, null, 0, false);
        }

        private static void PlayerEnchant(IPlayable source, string enchantId) =>
            Generic.AddEnchantmentBlock(source.Game, Cards.FromId(enchantId), source, source.Controller);

        private static bool OncePerTurn(IEntity source)
        {
            int turn = source.Game.Turn;
            if (source[GameTag.TAG_SCRIPT_DATA_NUM_1] == turn) return false;
            source[GameTag.TAG_SCRIPT_DATA_NUM_1] = turn;
            return true;
        }

        // =========================================================================
        // Season 1 Passive Treasures
        // =========================================================================
        private static void ApplyPassives(Action<int, string, Action<Card>> register)
        {
            // Grommash's Armguards: At the start of the game, draw a weapon. Your weapons cost (1) less.
            register(67232, "PVPDR_DMF_Passive01e1", card => {
                card.Power = new Power {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) {
                        Condition = new SelfCondition(p => p.Card.Type == CardType.WEAPON),
                        Restless = true
                    }
                };
                DuelsCards.Plain(card);
            });
            register(67231, "PVPDR_DMF_Passive01", card => Passive(card, s => {
                PlayerEnchant(s, "PVPDR_DMF_Passive01e1");
                var weapon = s.Controller.DeckZone.FirstOrDefault(e => e.Card.Type == CardType.WEAPON);
                if (weapon != null && !s.Controller.HandZone.IsFull)
                    Generic.Draw(s.Controller, weapon);
            }));

            // Sticky Fingers: Cards that didn't start in your deck cost (1) less, but not less than (1).
            register(67380, "PVPDR_DMF_Passive02e1", card => {
                CostRules.DeclareFloorCostReduction(card, 1, 1, p => p[GameTag.CREATOR] != 0);
                card.Power = new Power();
                DuelsCards.Plain(card);
            });
            register(67379, "PVPDR_DMF_Passive02", card => Passive(card, s => PlayerEnchant(s, "PVPDR_DMF_Passive02e1")));

            // Rhonin's Scrying Orb: The first spell you cast each turn costs (1) less.
            register(65623, "PVPDR_SCH_Passive05e1", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) {
                        Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL
                            && p.Game.CurrentPlayer == p.Controller
                            && !p.Game.HistoryFacts.Query.Casts().Any(f => f.ControllerId == p.Controller.Id && f.Turn == p.Game.Turn && f.CasterKind == HistoryCastKind.Player)),
                        Restless = true
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65622, "PVPDR_SCH_Passive05", card => { card.ConsumesHistory = true; Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive05e1")); });

            // Emerald Goggles: The left-most card in your hand costs (2) less, but not less than (1).
            register(65711, "PVPDR_SCH_Passive12e2", card => DuelsCards.Enchant(card, Effects.ReduceCost(2)));
            register(65710, "PVPDR_SCH_Passive12e1", card => {
                CostRules.DeclareFloorCostReduction(card, 2, 1, p => p.Zone == p.Controller.HandZone && p.ZonePosition == 0);
                card.Power = new Power();
                DuelsCards.Plain(card);
            });
            register(65709, "PVPDR_SCH_Passive12", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive12e1")));

            // Dragon Affinity: The first Dragon you play each turn costs (1) less.
            register(65733, "PVPDR_SCH_Passive20e", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) {
                        // First Dragon only: no Dragon may have been played this turn yet.
                        Condition = new SelfCondition(p => p.Card.IsRace(Race.DRAGON) && p.Game.CurrentPlayer == p.Controller
                            && !p.Game.HistoryFacts.Query.Plays().Any(f => f.ControllerId == p.Controller.Id && f.Turn == p.Game.Turn
                                && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.DRAGON))),
                        Restless = true
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65732, "PVPDR_SCH_Passive20", card => { card.ConsumesHistory = true; Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive20e")); });

            // Dragonbone Ritual: After you play a Dragon, give it "Deathrattle: Go dormant. Revive in two turns. When this awakens, give it +1 Attack."
            register(105585, "PVPDR_SCH_Passive22e3", card => DuelsCards.Enchant(card, Effects.Attack_N(1)));
            DormantRules.RegisterHelperAwaken("PVPDR_SCH_Passive22e2", new CustomTask((g, c, s, t, stack) => {
                if (s is Minion awakened && !awakened.IsDead)
                {
                    DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive22e3", awakened, awakened);
                    awakened.HasDeathrattle = awakened.Card.Deathrattle
                        || (awakened.AppliedEnchantments?.Any(e => e.Power?.DeathrattleTask != null) ?? false);
                }
            }));
            register(65743, "PVPDR_SCH_Passive22e2", card => {
                card.Power = new Power {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                        if (c.BoardZone.IsFull) return;
                        var summoned = DuelsCards.Summon(c, s.Card, s);
                        if (summoned != null && !summoned.IsDead)
                            DormantRules.Make(summoned, 2, "PVPDR_SCH_Passive22e2", s);
                    })
                };
                DuelsCards.Plain(card);
            });
            register(65742, "PVPDR_SCH_Passive22e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource) is Minion m && m.IsRace(Race.DRAGON) && !m.IsDead)
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive22e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65741, "PVPDR_SCH_Passive22", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive22e")));

            // From the Swamp: After the first enemy dies each turn, raise a 1/1 Bloated Zombie.
            register(65761, "PVPDR_SCH_Passive24t", DuelsCards.Plain);
            register(65757, "PVPDR_SCH_Passive24e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.ALL_MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource)?.Controller != c.Opponent) return;
                            if (c.BoardZone.IsFull || !OncePerTurn(s)) return;
                            DuelsCards.Summon(c, Cards.FromId("PVPDR_SCH_Passive24t"), s);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65754, "PVPDR_SCH_Passive24", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive24e")));

            // Plaguebringer: Your spells Overload (1) and cost (2) less, but not less than (1).
            register(67378, "PVPDR_SCH_Passive30e2", card => DuelsCards.Enchant(card, Effects.ReduceCost(2)));
            register(65773, "PVPDR_SCH_Passive30e", card => {
                CostRules.DeclareFloorCostReduction(card, 2, 1, p => p.Card.Type == CardType.SPELL);
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource) is Spell)
                                c.OverloadOwed += 1;
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65772, "PVPDR_SCH_Passive30", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive30e")));

            // Staking A Claim: After you play your first Discover card in a turn, all friendly minions gain +1 Attack.
            register(65782, "PVPDR_SCH_Passive34e2", card => DuelsCards.Enchant(card, Effects.Attack_N(1)));
            register(65781, "PVPDR_SCH_Passive34e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource)?.Card[GameTag.DISCOVER] != 1) return;
                            if (!OncePerTurn(s)) return;
                            foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToList())
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive34e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65780, "PVPDR_SCH_Passive34", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive34e")));
        }

        // =========================================================================
        // Season 1 Active Treasures
        // =========================================================================
        private static void ApplyActives(Action<int, string, Action<Card>> register)
        {
            // Astral Portal (1): Summon a random Legendary minion.
            register(67798, "PVPDR_YOP_Active01", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (c.BoardZone.IsFull) return;
                        var legs = DuelsCards.RandomPool(g, def => def.Type == CardType.MINION && def.Rarity == Rarity.LEGENDARY, c);
                        var picked = DuelsCards.PickOne(g, legs);
                        if (picked != null) DuelsCards.Summon(c, picked, s);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Mage Armor (1): Gain 10 Armor.
            register(67799, "PVPDR_YOP_Active02", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => c.Hero.Armor += 10)
                };
                DuelsCards.Plain(card);
            });

            // Overpowered (2): After you play a card this turn, replay it (targets chosen randomly).
            register(65749, "PVPDR_SCH_Active05e1", card => {
                card.Power = new Power {
                    Trigger = DuelsCards.OneTurnTrigger(new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            var played = t ?? g.CurrentEventData?.EventSource;
                            if (played == null || played.Card.Id == "PVPDR_SCH_Active05") return;
                            DuelsCards.ReplayCard(g, c, s, played.Card);
                        })
                    })
                };
                DuelsCards.Plain(card);
            });
            register(65748, "PVPDR_SCH_Active05", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active05e1", s, c))
                };
                DuelsCards.Plain(card);
            });

            // Canopic Jars (5): Give your minions "Deathrattle: Summon a random Legendary minion."
            register(65763, "PVPDR_SCH_Active19e1", card => {
                card.Power = new Power {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                        if (c.BoardZone.IsFull) return;
                        var legs = DuelsCards.RandomPool(g, def => def.Type == CardType.MINION && def.Rarity == Rarity.LEGENDARY, c);
                        var picked = DuelsCards.PickOne(g, legs);
                        if (picked != null) DuelsCards.Summon(c, picked, s);
                    })
                };
                DuelsCards.Plain(card);
            });
            register(65762, "PVPDR_SCH_Active19", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToList())
                            DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active19e1", s, m);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Phaoris' Blade (3, 2/3 Windfury): After your hero attacks and kills a minion, this gains +2/+1.
            register(65765, "PVPDR_SCH_Active20e1", card => DuelsCards.Enchant(card,
                Effects.Attack_N(2), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));
            register(65764, "PVPDR_SCH_Active20", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                        TriggerSource = TriggerSource.HERO,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (g.CurrentEventData?.EventTarget is Minion victim
                                && (victim.IsDead || victim.ToBeDestroyed || victim.Zone == victim.Controller.GraveyardZone))
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active20e1", s, s);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Loyal Sidekick (1, 2/2 Taunt): Has +1/+1 for each Opponent you've defeated this run.
            register(65779, "PVPDR_SCH_Active26", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_SUMMON) {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!(s is Minion self)) return;
                            int bonus = Math.Max(0, s[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                            if (bonus > 0)
                            {
                                self.AttackDamage += bonus;
                                self.BaseHealth += bonus;
                            }
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Beastly Beauty (3, 1/6 Rush): After this attacks a minion and survives, transform this into an 8/8.
            register(66222, "PVPDR_SCH_Active29m1", DuelsCards.Plain);
            register(66221, "PVPDR_SCH_Active29", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (s is Minion self && self.Zone == c.BoardZone && !self.IsDead && g.CurrentEventData?.EventTarget is Minion)
                                Generic.ChangeEntityBlock(c, self, Cards.FromId("PVPDR_SCH_Active29m1"), true);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Detective Murloc Holmes (3, 3/4): Whenever your opponent draws a card, add a copy to your hand.
            register(66244, "PVPDR_SCH_Active34", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DRAW) {
                        TriggerSource = TriggerSource.ENEMY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (s.Zone != c.BoardZone || c.HandZone.IsFull) return;
                            if ((t ?? g.CurrentEventData?.EventSource) is IPlayable drawn)
                                DuelsCards.AddToHand(c, drawn.Card, s);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Spyglass (1): Put a copy of a random card in your opponent's hand into yours. It costs (3) less.
            register(66260, "PVPDR_SCH_Active38", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (c.HandZone.IsFull || c.Opponent.HandZone.Count == 0) return;
                        var picked = DuelsCards.PickOne(g, c.Opponent.HandZone.ToList());
                        var copy = picked != null ? DuelsCards.AddToHand(c, picked.Card, s) : null;
                        if (copy != null) Effects.ReduceCost(3).ApplyTo(copy);
                    })
                };
                DuelsCards.Plain(card);
            });

            // The Exorcisor (3, 3/3 Weapon): Silence any minion attacked by this weapon.
            register(66262, "PVPDR_SCH_Active42", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.ATTACK) {
                        TriggerSource = TriggerSource.HERO,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (g.CurrentEventData?.EventTarget is Minion victim && !victim.IsDead)
                                victim.Silence();
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Holy Book (5): Silence and destroy a minion. Summon a 10/10 copy of it.
            register(66264, "PVPDR_SCH_Active43e1", card => DuelsCards.Enchant(card, Effects.SetAttack(10), Effects.SetMaxHealth(10)));
            register(66263, "PVPDR_SCH_Active43", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(t is Minion victim)) return;
                        Card def = victim.Card;
                        victim.Silence();
                        victim.Destroy();
                        // Settle the death first so a full board frees the slot for the 10/10 copy.
                        g.DeathProcessingAndAuraUpdate();
                        var copy = DuelsCards.Summon(c, def, s);
                        if (copy != null) DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active43e1", s, copy);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Amalgamate (0): Destroy all friendly minions. Summon an Amalgamation with their combined Attack and Health.
            register(66277, "PVPDR_SCH_Active44m1", DuelsCards.Plain);
            register(66276, "PVPDR_SCH_Active44", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        var allies = c.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                        if (allies.Count == 0) return;
                        int totalAtk = allies.Sum(m => Math.Max(0, m.AttackDamage));
                        int totalHp = allies.Sum(m => Math.Max(0, m.Health));
                        foreach (var m in allies) m.Destroy();
                        g.DeathProcessingAndAuraUpdate();
                        var amalgam = DuelsCards.Summon(c, Cards.FromId("PVPDR_SCH_Active44m1"), s);
                        if (amalgam != null)
                        {
                            amalgam.AttackDamage = Math.Max(1, totalAtk);
                            amalgam.BaseHealth = Math.Max(1, totalHp);
                        }
                    })
                };
                DuelsCards.Plain(card);
            });

            // Butch (5, 1/1 Rush): Has +1/+1 for each friendly Beast that died this game.
            register(66278, "PVPDR_SCH_Active45", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_SUMMON) {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!(s is Minion self)) return;
                            int beasts = g.HistoryFacts.Query.Deaths().Count(f =>
                                f.ControllerId == c.Id && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.BEAST));
                            if (beasts > 0)
                            {
                                self.AttackDamage += beasts;
                                self.BaseHealth += beasts;
                            }
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Bubba (4, 2/4): Battlecry: Summon six 1/1 Bloodhounds to attack an enemy minion.
            register(66281, "PVPDR_SCH_Active47t", DuelsCards.Plain);
            register(66279, "PVPDR_SCH_Active47", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        Card hound = Cards.FromId("PVPDR_SCH_Active47t");
                        for (int i = 0; i < 6 && !c.BoardZone.IsFull; i++)
                        {
                            var summoned = DuelsCards.Summon(c, hound, s);
                            if (summoned != null && t is Minion enemy && !enemy.IsDead && enemy.Zone == c.Opponent.BoardZone)
                                Sets.Wild.BlackTemple.BlackTempleCards.ForceAttack(g, summoned, enemy);
                        }
                    })
                };
                DuelsCards.Plain(card);
            });

            // Clockwork Assistant (5, 1/1): Has +1/+1 for each spell you've cast this game.
            register(66266, "PVPDR_SCH_Active48", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_SUMMON) {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!(s is Minion self)) return;
                            int spells = g.HistoryFacts.Query.Casts().Count(f =>
                                f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player && f.Outcome == HistoryCastOutcome.Completed);
                            if (spells > 0)
                            {
                                self.AttackDamage += spells;
                                self.BaseHealth += spells;
                            }
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Chaos Theory (3): Both players cast all spells in their hand (targets chosen randomly).
            register(66265, "PVPDR_SCH_Active49", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var owner in new[] { c, c.Opponent })
                        {
                            foreach (var spell in owner.HandZone.OfType<Spell>().ToList())
                            {
                                if (g.State == State.COMPLETE) return;
                                if (spell.Zone != owner.HandZone) continue;
                                AutoPlayRules.Play(spell, s);
                            }
                        }
                    })
                };
                DuelsCards.Plain(card);
            });

            // Loyal Henchman (2, 1/1 Taunt): Start of Game: Draw this. Each turn this is in your hand, gain +1/+1.
            register(66255, "PVPDR_SCH_Active50e", card => DuelsCards.Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            register(66254, "PVPDR_SCH_Active50", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.TURN_START) {
                        TriggerActivation = TriggerActivation.HAND,
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (s.Zone == c.HandZone)
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Active50e", s, s);
                        })
                    }
                };
                DuelsCards.Plain(card);
                StartOfGameRules.Declare(card, s => {
                    if (s.Zone == s.Controller.DeckZone && !s.Controller.HandZone.IsFull)
                        Generic.Draw(s.Controller, s);
                }, null, 0, false);
            });

            // Hyperblaster (4, 1/3 Weapon): Poisonous. Your hero is Immune while attacking.
            register(66250, "PVPDR_SCH_Active51e", card => DuelsCards.Enchant(card, new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.SET, 1)));
            register(66249, "PVPDR_SCH_Active51", card => {
                card.Power = new Power {
                    Aura = new Aura(AuraType.HERO, new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.SET, 1))
                };
                DuelsCards.Plain(card);
            });

            // Crusty the Crustacean (7, 4/4): Battlecry: Destroy a minion. Gain its Attack and Health.
            register(66245, "PVPDR_SCH_Active52e", DuelsCards.Plain);
            register(66242, "PVPDR_SCH_Active52", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(s is Minion self) || !(t is Minion victim)) return;
                        int atk = Math.Max(0, victim.AttackDamage);
                        int hp = Math.Max(0, victim.Health);
                        victim.Destroy();
                        self.AttackDamage += atk;
                        self.BaseHealth += hp;
                    })
                };
                DuelsCards.Plain(card);
            });

            // LOCUUUUSTS!!! (7): Twinspell. Choose an enemy. Fill your board with 2/2 Locusts that attack it.
            register(66236, "PVPDR_SCH_Active53t", DuelsCards.Plain);
            Action<Card, bool> locusts = (card, twinspell) => {
                if (twinspell) card.Tags[GameTag.TWINSPELL_COPY] = 66235;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        int slots = c.BoardZone.FreeSpace;
                        Card locust = Cards.FromId("PVPDR_SCH_Active53t");
                        for (int i = 0; i < slots && !c.BoardZone.IsFull; i++)
                        {
                            var summoned = DuelsCards.Summon(c, locust, s);
                            if (summoned == null) break;
                            if (t is ICharacter target && !target.IsDead)
                                Sets.Wild.BlackTemple.BlackTempleCards.ForceAttack(g, summoned, target);
                        }
                    })
                };
                DuelsCards.Plain(card);
            };
            register(66234, "PVPDR_SCH_Active53", card => locusts(card, true));
            register(66235, "PVPDR_SCH_Active53s", card => locusts(card, false));
        }
    }
}
