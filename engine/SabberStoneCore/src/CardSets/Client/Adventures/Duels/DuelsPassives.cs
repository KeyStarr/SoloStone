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
    /// Duels Season 0 Passive Treasures (<c>PVPDR_SCH_Passive*</c>), resolved at Start of Game via
    /// <see cref="GameConfig.Player1Loadout"/> / <see cref="GameConfig.Player2Loadout"/> (same shape as
    /// <see cref="DungeonRun.DungeonRunTreasures"/>). Shared <c>LOOTA_*</c> passives live in
    /// <see cref="DungeonRun.DungeonRunTreasures"/> and are reused directly.
    /// </summary>
    internal static class DuelsPassives
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Small Pouches: At the start of the game, draw 1 card.
            register(65638, "PVPDR_SCH_Passive08", card => Passive(card, s => Generic.Draw(s.Controller)));

            // Robe of the Apprentice: Spell Damage +1.
            register(65631, "PVPDR_SCH_Passive09", card => {
                card.Power = new Power { Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)) };
                Passive(card, s => {
                    if (s.OngoingEffect == null) s.Power.Aura.Activate(s);
                    s.Game.AuraUpdate();
                });
            });

            // Mysterious Tome: At the start of the game, play 2 random Secrets.
            register(65633, "PVPDR_SCH_Passive06", card => Passive(card, s => {
                var c = s.Controller;
                var pool = DuelsCards.RandomPool(c.Game, def => def[GameTag.SECRET] == 1, c);
                for (int i = 0; i < 2 && c.SecretZone.Count < 5; i++)
                {
                    var available = pool.Where(def => !c.SecretZone.Any(sec => sec.Card.IsSameCardAs(def))).ToList();
                    var picked = DuelsCards.PickOne(c.Game, available);
                    if (picked == null) break;
                    var secret = (Spell)Entity.FromCard(c, picked, new EntityData {
                        { GameTag.CREATOR, s.Id }, { GameTag.DISPLAYED_CREATOR, s.Id }
                    });
                    c.SecretZone.Add(secret);
                    secret.Power?.Trigger?.Activate(secret);
                }
            }));

            // Manastorm: Players start with 10 Mana Crystals.
            register(65770, "PVPDR_SCH_Passive28", card => Passive(card, s => {
                s.Game.Player1.BaseMana = 10;
                s.Game.Player2.BaseMana = 10;
            }));

            // Crystal Gem: On your first two turns, you have 1 extra Mana Crystal.
            register(65648, "PVPDR_SCH_Passive14e1", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.TURN_START) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (s[GameTag.TAG_SCRIPT_DATA_NUM_1] < 2)
                            {
                                s[GameTag.TAG_SCRIPT_DATA_NUM_1] += 1;
                                c[GameTag.TEMP_RESOURCES] += 1;
                            }
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65647, "PVPDR_SCH_Passive14", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive14e1")));

            // Robes of Shrinking: After you draw a spell, reduce its Cost by (1) this turn.
            register(65644, "PVPDR_SCH_Passive07e2", card => DuelsCards.OneTurnEnchant(card, Effects.ReduceCost(1)));
            register(65643, "PVPDR_SCH_Passive07e1", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DRAW) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource) is Spell drawn && drawn.Zone == c.HandZone)
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive07e2", s, drawn);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65642, "PVPDR_SCH_Passive07", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive07e1")));

            // Lunar Band: The first Deathrattle minion you play each turn triggers its effect.
            register(65641, "PVPDR_SCH_Passive10e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion m) || !m.HasDeathrattle || m.IsDead) return;
                            if (!OncePerTurn(s)) return;
                            m.ActivateTask(PowerActivation.DEATHRATTLE, null, 0, m, false);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65639, "PVPDR_SCH_Passive10", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive10e")));

            // Rocket Backpacks: The first minion you play each turn has Rush.
            register(65651, "PVPDR_SCH_Passive11e2", card => DuelsCards.Enchant(card, Effects.Rush));
            register(65650, "PVPDR_SCH_Passive11e1", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion m) || m.IsDead) return;
                            if (!OncePerTurn(s)) return;
                            DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive11e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65649, "PVPDR_SCH_Passive11", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive11e1")));

            // Scattered Caltrops: After your opponent plays their first minion each turn, deal 1 damage to it.
            register(65635, "PVPDR_SCH_Passive15a1e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.ENEMY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion m) || m.IsDead) return;
                            if (!OncePerTurn(s)) return;
                            new DamageTask(1, EntityType.TARGET).Process(g, c, s, m, stack);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65634, "PVPDR_SCH_Passive15a1", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive15a1e")));

            // Pillage the Fallen: Whenever your weapon is destroyed, equip a random weapon of the same cost. Give it +1 Attack.
            register(80235, "PVPDR_SCH_Passive16e3", card => DuelsCards.Enchant(card, Effects.Attack_N(1)));
            register(65680, "PVPDR_SCH_Passive16e2", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.WEAPON,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            var broken = t as Weapon ?? g.CurrentEventData?.EventSource as Weapon;
                            if (broken == null || broken.Controller != c) return;
                            if (c.Hero?.Weapon != null && c.Hero.Weapon.Id != broken.Id) return;
                            var pool = DuelsCards.RandomPool(g, def => def.Type == CardType.WEAPON && def.Cost == broken.Card.Cost, c);
                            var picked = DuelsCards.PickOne(g, pool);
                            if (picked == null) return;
                            new WeaponTask(picked.Id).Process(g, c, s, t, stack);
                            if (c.Hero?.Weapon != null)
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive16e3", s, c.Hero.Weapon);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65679, "PVPDR_SCH_Passive16", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive16e2")));

            // Recycling: After a friendly minion dies, gain 1 Armor.
            register(65688, "PVPDR_SCH_Passive17e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) => c.Hero.Armor += 1)
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65686, "PVPDR_SCH_Passive17", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive17e")));

            // All Shall Serve: After the first time a friendly Demon dies in a turn, draw a minion and give it +1 Attack.
            register(105588, "PVPDR_SCH_Passive18e2", card => DuelsCards.Enchant(card, Effects.Attack_N(1)));
            register(65690, "PVPDR_SCH_Passive18e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion dead) || !dead.IsRace(Race.DEMON)) return;
                            if (!OncePerTurn(s)) return;
                            var minions = c.DeckZone.OfType<Minion>().ToList();
                            var picked = DuelsCards.PickOne(g, minions);
                            if (picked == null) return;
                            Generic.Draw(c, picked);
                            if (picked.Zone == c.HandZone)
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive18e2", s, picked);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65689, "PVPDR_SCH_Passive18", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive18e")));

            // Cannibalism: Whenever a friendly minion dies, give adjacent minions +1 Attack.
            register(65698, "PVPDR_SCH_Passive19e2", card => DuelsCards.Enchant(card, Effects.Attack_N(1)));
            register(65697, "PVPDR_SCH_Passive19e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.MINIONS,
                        FastExecution = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion dead)) return;
                            int pos = dead.LastBoardPosition;
                            var gone = g.DeadMinions
                                .Where(d => d.Controller == c && d.Zone != c.BoardZone)
                                .Select(d => d.LastBoardPosition)
                                .OrderBy(p => p)
                                .ToList();
                            int OrigPos(Minion m)
                            {
                                int p = m.ZonePosition;
                                for (int i = 0; i < gone.Count; i++)
                                    if (gone[i] <= p) p++;
                                return p;
                            }
                            foreach (var m in c.BoardZone.Interactable.Where(x => x.Id != dead.Id && !x.IsDead && !x.ToBeDestroyed && Math.Abs(OrigPos(x) - pos) == 1).ToList())
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive19e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65696, "PVPDR_SCH_Passive19", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive19e")));

            // Dragonblood: After the first time a friendly Dragon dies each turn, give minions in your hand +1/+1.
            register(65737, "PVPDR_SCH_Passive21e2", card => DuelsCards.Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            register(65736, "PVPDR_SCH_Passive21e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion dead) || !dead.IsRace(Race.DRAGON)) return;
                            if (!OncePerTurn(s)) return;
                            foreach (var m in c.HandZone.OfType<Minion>().ToList())
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive21e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65735, "PVPDR_SCH_Passive21", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive21e")));

            // Fireshaper: After you cast a spell, deal $1 damage to a random enemy.
            register(65747, "PVPDR_SCH_Passive23e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_CAST) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1)
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65746, "PVPDR_SCH_Passive23", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive23e")));

            // Sandy Surprise: After you play a minion that costs 3 or less, give it Stealth.
            register(65778, "PVPDR_SCH_Passive32e2", card => DuelsCards.Enchant(card, Effects.StealthEff));
            register(65777, "PVPDR_SCH_Passive32e", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if ((t ?? g.CurrentEventData?.EventSource) is Minion m && !m.IsDead
                                && DuelsCards.PlayedCost(m) <= 3)
                                DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive32e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65776, "PVPDR_SCH_Passive32", card => { card.ConsumesHistory = true; Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive32e")); });

            // Starving: After the first time a friendly Beast dies in your turn, draw a card.
            register(65784, "PVPDR_SCH_Passive36e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.DEATH) {
                        TriggerSource = TriggerSource.MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (g.CurrentPlayer != c) return;
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion dead) || !dead.IsRace(Race.BEAST)) return;
                            if (!OncePerTurn(s)) return;
                            Generic.Draw(c);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65783, "PVPDR_SCH_Passive36", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive36e")));

            // The Floor is Lava: After you play your first minion each turn, deal 1 damage to it and give it +2 Attack.
            register(67791, "PVPDR_SCH_Passive39e2", card => DuelsCards.Enchant(card, Effects.Attack_N(2)));
            register(65907, "PVPDR_SCH_Passive39e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion m) || m.IsDead) return;
                            if (!OncePerTurn(s)) return;
                            new DamageTask(1, EntityType.TARGET).Process(g, c, s, m, stack);
                            if (!m.IsDead) DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Passive39e2", s, m);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(65905, "PVPDR_SCH_Passive39", card => Passive(card, s => PlayerEnchant(s, "PVPDR_SCH_Passive39e")));
        }

        private static bool OncePerTurn(IEntity source)
        {
            int turn = source.Game.Turn;
            if (source[GameTag.TAG_SCRIPT_DATA_NUM_1] == turn) return false;
            source[GameTag.TAG_SCRIPT_DATA_NUM_1] = turn;
            return true;
        }

        private static void Passive(Card card, Action<IPlayable> effect)
        {
            DuelsCards.Plain(card);
            StartOfGameRules.Declare(card, effect, null, 0, false);
        }

        private static void PlayerEnchant(IPlayable source, string enchantId) =>
            Generic.AddEnchantmentBlock(source.Game, Cards.FromId(enchantId), source, source.Controller);
    }
}
