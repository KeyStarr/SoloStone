// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        static partial void AddTeammatesB(IDictionary<string, CardDef> cards)
        {
            // ---------------------------------------------------------------- Shaman Teammates (6)

            // [TRLA_156] Deepsea Diver (1, 2/2) — Start of Game: Draw this. Battlecry: Unlock your Overloaded Mana Crystals.
            // (Start of Game draw is registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_156", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(
                    new SetControllerGameTagTask(GameTag.OVERLOAD_LOCKED, 0),
                    new SetControllerGameTagTask(GameTag.OVERLOAD_OWED, 0))
            }));

            // [TRLA_157] Leap Frog (4, 3/6) — Battlecry: Deal 3 damage to a random enemy minion. If it dies, repeat this.
            cards.Add("TRLA_157", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int step = 0; step < 30 && g.State != State.COMPLETE; step++)
                    {
                        var targets = c.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && !m.ToBeDestroyed)
                            .ToList();
                        if (targets.Count == 0) break;
                        Minion victim = targets[g.Random.Next(targets.Count)];
                        if (targets.Count > 1) g.OnRandomHappened(true);
                        new DamageTask(3, EntityType.TARGET).Process(g, c, s, victim);
                        g.DeathProcessingAndAuraUpdate();
                        if (victim.Zone?.Type != Zone.GRAVEYARD && !victim.IsDead && !victim.ToBeDestroyed) break;
                    }
                })
            }));

            // [TRLA_158] Overcharged Totem (0, 0/4) — After you Overload, deal 2 damage to all enemy minions.
            cards.Add("TRLA_158", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.OVERLOAD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    FastExecution = true,
                    SingleTask = new DamageTask(2, EntityType.OP_MINIONS)
                }
            }));

            // [TRLA_159] Croak Jouster (3, 4/5) — Battlecry: Discover a spell. If you're Overloaded, keep all 3.
            cards.Add("TRLA_159", new CardDef(new Power
            {
                PowerTask = ComplexTask.Conditional(
                    new SelfCondition(p => p.Controller.OverloadLocked > 0 || p.Controller.OverloadOwed > 0),
                    new DiscoverTask(DiscoverType.SPELL, _ => true),
                    new DiscoverTask(DiscoverType.SPELL))
            })
            {
                Configure = card => card.PoweredUpWhen(CroakJousterPoweredUp)
            });

            // [TRLA_160] Naga Tonguelasher (1, 4/4) — Battlecry: Overload 3 of your opponent's Mana Crystals.
            cards.Add("TRLA_160", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => AdventureEffects.AddOverload(c.Opponent, 3))
            }));

            // [TRLA_161] War Heralder (3, 3/5) — Rush. Overkill: Add 3 random Shaman spells to your hand.
            cards.Add("TRLA_161", new CardDef(new Power
            {
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = AdventureEffects.GenerationPool(g, c)
                        .Where(card => card.Type == CardType.SPELL && card.Class == CardClass.SHAMAN)
                        .ToList();
                    if (pool.Count == 0) return;
                    for (int i = 0; i < 3 && !c.HandZone.IsFull; i++)
                    {
                        Card picked = pool[g.Random.Next(pool.Count)];
                        g.OnRandomHappened(true);
                        IPlayable created = Entity.FromCard(c, picked,
                            new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                        if (!Generic.AddHandPhase.Invoke(c, created)) break;
                    }
                })
            }));

            // ---------------------------------------------------------------- Warrior Teammates (6 + 3 enchants)

            // [TRLA_172] Rallying Quilboar (1, 2/4) — Adjacent minions have Taunt. Start of Game: Draw this.
            // (Start of Game draw is registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_172", new CardDef(new Power
            {
                Aura = new AdjacentAura("TRLA_172e")
            }));
            cards.Add("TRLA_172e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.TauntEff)
            }));

            // [TRLA_173] Redcrest Rocker (1, 3/4) — Rush. Overkill: Discover a Dragon. If you control a Dragon, keep all 3.
            cards.Add("TRLA_173", new CardDef(new Power
            {
                OverkillTask = ComplexTask.Conditional(
                    new SelfCondition(p => p.Controller.BoardZone.AnyInteractable(m => !m.IsDead && !m.ToBeDestroyed && m.IsRace(Race.DRAGON))),
                    new DiscoverTask(DiscoverType.DRAGON, _ => true),
                    new DiscoverTask(DiscoverType.DRAGON))
            }));

            // [TRLA_174] Ironhorn Drummer (5, 4/4) — Your minions can't be reduced below 1 Health on your turn.
            cards.Add("TRLA_174", new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD, "TRLA_174e")
                {
                    Condition = SelfCondition.IsMyTurn,
                    Restless = true
                }
            }));
            cards.Add("TRLA_174e", new CardDef(new Power
            {
                Enchant = new Enchant(GameTag.HEALTH_MINIMUM, EffectOperator.SET, 1),
                Trigger = new Trigger(TriggerType.PREDAMAGE)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    FastExecution = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        // Guard on HEALTH_MINIMUM and turn ownership because Aura.DeApply detaches without disposing triggers.
                        if (t is Minion m && m[GameTag.HEALTH_MINIMUM] > 0 && m.Controller == g.CurrentPlayer
                            && g.CurrentEventData.EventNumber >= m.Health)
                            g.CurrentEventData.EventNumber = Math.Max(0, m.Health - 1);
                    })
                }
            }));

            // [TRLA_175] Seasoned Pitbrawler (4, 3/6) — Whenever you gain Armor, gain twice as much.
            // Resolved directly in Character.GainArmor (before Armor += armor) so stacked copies multiply cleanly without
            // re-entering OnArmorTrigger.
            cards.Add("TRLA_175", AdventureEffects.EngineOnly);

            // [TRLA_176] Herald of Flame (4, 7/7) — Whenever you play a Dragon, give it Rush and draw a Dragon.
            cards.Add("TRLA_176", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.DRAGON)),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion dragon && dragon.Zone?.Type == Zone.PLAY)
                            AdventureEffects.Give(g, s, dragon, "TRLA_176e");
                        var dragons = c.DeckZone.Where(p => p.Card.IsRace(Race.DRAGON)).ToList();
                        if (dragons.Count > 0)
                        {
                            IPlayable picked = dragons[g.Random.Next(dragons.Count)];
                            if (dragons.Count > 1) g.OnRandomHappened(true);
                            Generic.Draw(c, picked);
                        }
                    })
                }
            }));
            cards.Add("TRLA_176e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Rush)
            }));

            // [TRLA_177] Unbound Punisher (8, 4/10) — Battlecry: Destroy all enemy minions. Gain 2 Armor for each minion destroyed.
            cards.Add("TRLA_177", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var victims = c.Opponent.BoardZone.Interactable
                        .Where(m => !m.IsDead && !m.ToBeDestroyed)
                        .ToList();
                    int destroyed = 0;
                    foreach (Minion m in victims)
                    {
                        if (m.Zone?.Type != Zone.PLAY || m.IsDead || m.ToBeDestroyed) continue;
                        m.Destroy();
                        if (m.ToBeDestroyed || m.IsDead || m.Zone?.Type != Zone.PLAY) destroyed++;
                    }
                    if (destroyed > 0) c.Hero.GainArmor((IPlayable)s, destroyed * 2);
                })
            }));

            // ---------------------------------------------------------------- Warlock Teammates (6 + 1 enchant)

            // [TRLA_180] Leering Bat (2, 3/3) — Your hero is Immune on your turn. Start of Game: Draw this.
            // (Start of Game draw is registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_180", new CardDef(new Power
            {
                Aura = new Aura(AuraType.HERO, "TRLA_180e")
                {
                    Condition = SelfCondition.IsMyTurn,
                    Restless = true
                }
            }));
            cards.Add("TRLA_180e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Immune)
            }));

            // [TRLA_181] Ravenous Familiar (2, 3/4) — Rush. Overkill: Discard your lowest Cost card and draw a card.
            cards.Add("TRLA_181", new CardDef(new Power
            {
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.HandZone.Count > 0)
                    {
                        int minCost = c.HandZone.Min(p => p.Cost);
                        var lowest = c.HandZone.Where(p => p.Cost == minCost).ToList();
                        IPlayable toDiscard = lowest[g.Random.Next(lowest.Count)];
                        if (lowest.Count > 1) g.OnRandomHappened(true);
                        Generic.DiscardBlock.Invoke(c, toDiscard);
                    }
                    Generic.Draw(c);
                })
            }));

            // [TRLA_182] Vile Necrodoctor (5, 3/6) — Lifesteal. Battlecry: Deal 3 damage to all enemy minions.
            cards.Add("TRLA_182", new CardDef(new Power
            {
                PowerTask = new DamageTask(3, EntityType.OP_MINIONS)
            }));

            // [TRLA_183] Warp Stalker (3, 3/5) — Stealth. You can use your Hero Power any number of times.
            cards.Add("TRLA_183", new CardDef(new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.INSPIRE)
                    {
                        TriggerSource = TriggerSource.HERO_POWER,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (s is Minion self && (self.IsDead || self.ToBeDestroyed || self.IsSilenced || self.Zone?.Type != Zone.PLAY))
                                return;
                            HeroPower hp = t as HeroPower ?? c.Hero?.HeroPower;
                            if (hp != null && !hp.IsPassiveHeroPower)
                                BasicHeroPowerRules.RequestRefresh(hp);
                        })
                    },
                    new Trigger(TriggerType.AFTER_SUMMON)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c == g.CurrentPlayer && c.Hero?.HeroPower is HeroPower hp && !hp.IsPassiveHeroPower && hp.IsExhausted)
                                hp.IsExhausted = false;
                        })
                    })
            }));

            // [TRLA_184] Dark Diviner (4, 4/5) — Battlecry: Fill your hand with random spells.
            cards.Add("TRLA_184", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = AdventureEffects.GenerationPool(g, c)
                        .Where(card => card.Type == CardType.SPELL)
                        .ToList();
                    if (pool.Count == 0) return;
                    while (!c.HandZone.IsFull)
                    {
                        Card picked = pool[g.Random.Next(pool.Count)];
                        g.OnRandomHappened(true);
                        IPlayable created = Entity.FromCard(c, picked,
                            new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                        if (!Generic.AddHandPhase.Invoke(c, created)) break;
                    }
                })
            }));

            // [TRLA_185] Blood Portal (2, 0/6) — Whenever your hero takes damage, add a random Warlock spell to your hand.
            cards.Add("TRLA_185", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.IsFull) return;
                        var pool = AdventureEffects.GenerationPool(g, c)
                            .Where(card => card.Type == CardType.SPELL && card.Class == CardClass.WARLOCK)
                            .ToList();
                        if (pool.Count == 0) return;
                        Card picked = pool[g.Random.Next(pool.Count)];
                        g.OnRandomHappened(true);
                        IPlayable created = Entity.FromCard(c, picked,
                            new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.AddHandPhase.Invoke(c, created);
                    })
                }
            }));

            // ---------------------------------------------------------------- Rogue Teammates (6)

            // [TRLA_188] Pesky Rascal (3, 1/1) — Immune. Start of Game: Draw this.
            // (Start of Game draw is registered in RumbleRunCommon.cs; IMMUNE is not a printed tag in card data.)
            cards.Add("TRLA_188", new CardDef(new Power
            {
                Aura = new Aura(AuraType.SELF, Effects.Immune)
            }));

            // [TRLA_189] Parrot Mascot (3, 2/2) — Combo: Add a copy of each card you've played this turn to your hand.
            cards.Add("TRLA_189", new CardDef(new Power
            {
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int count = c.CardsPlayedThisTurn.Count;
                    if (count > 0 && s is IPlayable self && c.CardsPlayedThisTurn[count - 1].IsSameCardAs(self.Card))
                        count--;
                    var played = c.CardsPlayedThisTurn.Take(count).ToList();
                    foreach (Card card in played)
                    {
                        if (c.HandZone.IsFull) break;
                        IPlayable copy = Entity.FromCard(c, card,
                            new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                        if (!Generic.AddHandPhase.Invoke(c, copy)) break;
                    }
                })
            })
            {
                Configure = card => card.PoweredUpWhen(ParrotMascotPoweredUp)
            });

            // [TRLA_190] Salty Looter (6, 6/6) — Battlecry and Deathrattle: Steal a card from your opponent's hand.
            var stealFromHand = new CustomTask((g, c, s, t, stack) => StealFromOpponentHand(g, c));
            cards.Add("TRLA_190", new CardDef(new Power
            {
                PowerTask = stealFromHand,
                DeathrattleTask = stealFromHand
            }));

            // [TRLA_191] Sharktoothed Harpooner (2, 4/3) — Battlecry: If you're holding any cards that didn't start in your deck, reduce their Cost by (4).
            cards.Add("TRLA_191", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (IPlayable p in c.HandZone.ToArray())
                        if (!AdventureEffects.StartedInDeck(p))
                            ReduceCardCost(g, p, 4);
                })
            })
            {
                Configure = card =>
                {
                    card.ConsumesHistory = true;
                    card.PoweredUpWhen(SharktoothedHarpoonerPoweredUp);
                }
            });

            // [TRLA_192] Lobstrok Tastetester (4, 3/3) — After you cast a spell, draw a spell from your deck. It costs (2) less.
            cards.Add("TRLA_192", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var spells = c.DeckZone.Where(p => p.Card.Type == CardType.SPELL).ToList();
                        if (spells.Count == 0) return;
                        IPlayable picked = spells[g.Random.Next(spells.Count)];
                        if (spells.Count > 1) g.OnRandomHappened(true);
                        IPlayable drawn = Generic.Draw(c, picked);
                        if (drawn != null && drawn.Zone == c.HandZone)
                            ReduceCardCost(g, drawn, 2);
                    })
                }
            }));

            // [TRLA_193] Raging Contender (6, 8/4) — Rush. Deathrattle: Fill your board with random Pirates.
            cards.Add("TRLA_193", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 7 && !c.BoardZone.IsFull; i++)
                    {
                        Card pirate = AdventureEffects.RandomBoardMinion(g, card => card.IsRace(Race.PIRATE));
                        if (pirate == null) break;
                        g.OnRandomHappened(true);
                        int before = c.BoardZone.SlotCount;
                        AdventureEffects.Summon(g, c, pirate, s);
                        if (c.BoardZone.SlotCount <= before && !c.BoardZone.IsFull) break;
                    }
                })
            }));
        }

        private static bool CroakJousterPoweredUp(IPlayable p) =>
            p.Controller.OverloadLocked > 0 || p.Controller.OverloadOwed > 0;

        private static bool ParrotMascotPoweredUp(IPlayable p) =>
            p.Controller.IsComboActive;

        private static bool SharktoothedHarpoonerPoweredUp(IPlayable p) =>
            p.Controller.HandZone.Any(card => !AdventureEffects.StartedInDeck(card));

        private static void StealFromOpponentHand(Game g, Controller c)
        {
            if (c.HandZone.IsFull) return;
            var opHand = c.Opponent.HandZone.GetAll().ToList();
            if (opHand.Count == 0) return;
            IPlayable stolen = opHand[g.Random.Next(opHand.Count)];
            if (opHand.Count > 1) g.OnRandomHappened(true);
            Generic.AddHandPhase.Invoke(c, AdventureEffects.GiveTo(stolen, c));
        }

        private static void ReduceCardCost(Game g, IPlayable card, int amount)
        {
            int before = card.Cost;
            Effects.ReduceCost(amount).ApplyTo(card);
            if (g.History && before != card.Cost)
                g.PowerHistory.Add(PowerHistoryBuilder.TagChange(card.Id, GameTag.COST, card.Cost));
        }
    }
}
