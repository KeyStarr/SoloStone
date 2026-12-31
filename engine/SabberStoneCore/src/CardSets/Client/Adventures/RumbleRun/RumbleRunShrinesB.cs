// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        static partial void AddShrinesB(IDictionary<string, CardDef> cards)
        {
            // ================================================================ Rogue Shrines

            // [TRLA_106] Bottled Terror (0/2)
            // Shrine. Your other minions have Stealth. Deathrattle: Give your minions +2 Attack.
            cards.Add("TRLA_106", new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, Effects.StealthAuraEff),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion minion in c.BoardZone.Interactable.ToArray())
                        if (!minion.IsDead && !minion.ToBeDestroyed)
                            AdventureEffects.Give(g, s, minion, "TRLA_106e");
                })
            }));

            // [TRLA_106e] Bottled Terror enchantment: +2 Attack.
            cards.Add("TRLA_106e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(2))
            }));

            // [TRLA_186] Treasure from Below (0/2)
            // Shrine. At the start of your turn, steal a card from your opponent's deck. It costs (2) less.
            cards.Add("TRLA_186", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.IsFull || c.Opponent.DeckZone.Count == 0) return;
                        if (c.Opponent.DeckZone.Count > 1) g.OnRandomHappened(true);
                        IPlayable stolen = c.Opponent.DeckZone[g.Random.Next(c.Opponent.DeckZone.Count)];
                        Generic.AddHandPhase.Invoke(c, AdventureEffects.GiveTo(stolen, c));
                        if (stolen.Zone == c.HandZone)
                            Effects.ReduceCost(2).ApplyTo(stolen);
                    })
                }
            }));

            // [TRLA_187] Pirate's Mark (0/5)
            // Shrine. After you cast a spell, cast it again (on the same target).
            // Uses RepeatRules.AddCast (same engine repeat pipeline as DALA_504 Kirin Tor Elemental):
            // guards against infinite recursion, preserves target/Choose One/Discover state, and attributes
            // the repeat TRIGGER block to this Shrine.
            cards.Add("TRLA_187", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.CAST_SPELL)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Spell spell) RepeatRules.AddCast(spell, (IPlayable)s);
                    })
                }
            }));

            // ================================================================ Shaman Shrines

            // [TRLA_109] Krag'wa's Lure (0/2)
            // Shrine. After you Overload, give your minions that much Attack.
            cards.Add("TRLA_109", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.OVERLOAD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    FastExecution = true, // OverloadEvent restores CurrentEventData immediately after Raise.
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int amount = g.CurrentEventData?.EventNumber ?? 0;
                        if (amount <= 0) return;
                        foreach (Minion minion in c.BoardZone.Interactable.ToArray())
                            if (!minion.IsDead && !minion.ToBeDestroyed)
                                AdventureEffects.Give(g, s, minion, "TRLA_109e", amount);
                    })
                }
            }));

            // [TRLA_109e] Krag'wa's Lure enchantment: +1 Attack for each Mana Crystal you've Overloaded.
            cards.Add("TRLA_109e", new CardDef(new Power
            {
                Enchant = Enchants.Enchants.AddAttackScriptTag
            }));

            // [TRLA_154] Tribute from the Tides (0/3)
            // Shrine. Your Battlecries trigger two additional times.
            // Adds +2 to EXTRA_BATTLECRIES_BASE; requires core Battlecry dispatch to respect counts > 1
            // (currently Controller.ExtraBattlecry is boolean and triggers 2x instead of 3x).
            cards.Add("TRLA_154", new CardDef(new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.EXTRA_BATTLECRIES_BASE, EffectOperator.ADD, 2))
            }));

            // [TRLA_155] Krag'wa's Grace (0/10)
            // Shrine. Your spells cost (2) less.
            cards.Add("TRLA_155", new CardDef(new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2))
                {
                    Condition = SelfCondition.IsSpell
                }
            }));

            // ================================================================ Warlock Shrines

            // [TRLA_113] Blood Pact (0/10)
            // Shrine. Your spells cost Health instead of Mana.
            cards.Add("TRLA_113", new CardDef(new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, "TRLA_113e")
            }));

            // [TRLA_113e] Blood Pact enchantment: Your spells cost Health instead of Mana.
            cards.Add("TRLA_113e", new CardDef(new Power
            {
                Enchant = new Enchant(GameTag.SPELLS_COST_HEALTH, EffectOperator.SET, 1)
            }));

            // [TRLA_178] Dark Reliquary (0/4)
            // Shrine. Whenever you discard a card, summon a random Demon.
            cards.Add("TRLA_178", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DISCARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        AdventureEffects.Summon(g, c, AdventureEffects.RandomBoardMinion(g, card => card.IsRace(Race.DEMON)), s);
                    })
                }
            }));

            // [TRLA_179] Hir'eek's Hunger (0/8)
            // Shrine. Whenever your hero takes damage on your turn, the enemy hero takes it instead.
            // Registered via CombatRules.DeclareHeroDamageRedirectToOpponentHero; requires extending
            // CombatRules.HasHeroDamageRedirect to also check active friendly board minions (not just
            // player AppliedEnchantments) so Armor, Fatigue, and self-damage redirect cleanly.
            cards.Add("TRLA_179", new CardDef(new Power())
            {
                Configure = CombatRules.DeclareHeroDamageRedirectToOpponentHero
            });

            // ================================================================ Warrior Shrines

            // [TRLA_104] Akali's Champion (0/8)
            // Shrine. This minion's Attack is always equal to your Armor.
            cards.Add("TRLA_104", new CardDef(new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.SET, p => p.Controller.Hero?.Armor ?? 0)
            }));

            // [TRLA_170] Akali's War Drum (0/8)
            // Shrine. After you summon a Dragon, reduce the Costs of Dragons in your hand by (1).
            cards.Add("TRLA_170", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = SelfCondition.IsRace(Race.DRAGON),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (IPlayable card in c.HandZone.ToArray())
                            if (card.Card.IsRace(Race.DRAGON))
                                Effects.ReduceCost(1).ApplyTo(card);
                    })
                }
            }));

            // [TRLA_171] Akali's Horn (0/5)
            // Shrine. Your minions have "Overkill: This can attack again."
            cards.Add("TRLA_171", new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD, "TRLA_171e")
            }));

            // [TRLA_171e] Akali's Horn enchantment: Overkill: This can attack again.
            // OverkillTask runs inside Character.TakeDamage before AttackPhase increments NumAttacksThisTurn
            // and marks the attacker exhausted, so combat overkills mark ScratchTag1 and ready the minion
            // in AFTER_ATTACK (avoiding negative NUM_ATTACKS_THIS_TURN tags); non-combat overkills ready immediately.
            cards.Add("TRLA_171e", new CardDef(new Power
            {
                Enchant = new Enchant(),
                RetainEnchantmentActor = true,
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion m) || m.IsDead || m.ToBeDestroyed) return;
                    if (m.IsAttacking)
                    {
                        m[CombatRules.ScratchTag1] = 1;
                    }
                    else
                    {
                        if (m.NumAttacksThisTurn > 0) m.NumAttacksThisTurn--;
                        m.IsExhausted = false;
                    }
                }),
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    Condition = new SelfCondition(p => p[CombatRules.ScratchTag1] != 0),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Minion m = s is Enchantment e ? e.Target as Minion : t as Minion;
                        if (m == null || m[CombatRules.ScratchTag1] == 0) return;
                        m.NativeTags.Remove(CombatRules.ScratchTag1);
                        if (!m.IsDead && !m.ToBeDestroyed)
                        {
                            if (m.NumAttacksThisTurn > 0) m.NumAttacksThisTurn--;
                            m.IsExhausted = false;
                        }
                    })
                }
            }));
        }
    }
}
