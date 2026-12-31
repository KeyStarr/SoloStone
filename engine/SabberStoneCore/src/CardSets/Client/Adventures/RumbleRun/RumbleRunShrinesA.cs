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
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        // Per-game transient recursion guard for Shirvallah's Vengeance (TRLA_137), always cleared in finally.
        private const GameTag ShirvallahsVengeanceDepth = (GameTag)32995;
        private const int MaxShirvallahsVengeanceDepth = 30;

        static partial void AddShrinesA(IDictionary<string, CardDef> cards)
        {
            // ================================================================ DRUID

            // [TRLA_112] Gonk's Armament (0/5) — Shrine. Whenever you gain Armor, refresh your Mana Crystals.
            cards.Add("TRLA_112", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.ARMOR)
                {
                    TriggerSource = TriggerSource.HERO,
                    FastExecution = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c)) return;
                        if ((g.CurrentEventData?.EventNumber ?? 0) <= 0) return;
                        c.UsedMana = 0;
                    })
                }
            }));

            // [TRLA_115] Gonk's Mark (0/3) — Shrine. After you summon a minion, give it +1/+1.
            cards.Add("TRLA_115", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c)) return;
                        if (!(t is Minion m) || m.Id == s.Id || m.Zone != c.BoardZone
                            // untouchable-ok: single summoned minion trigger target already excludes Untouchable and Dormant
                            || m.Untouchable || m.IsDormant || m.IsDead || m.ToBeDestroyed) return;
                        AdventureEffects.Give(g, s, m, "TRLA_115e");
                    })
                }
            }));
            // [TRLA_115e] Gonk's Mark — +1/+1.
            cards.Add("TRLA_115e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            }));

            // [TRLA_116] Bonds of Balance (0/7) — Shrine. At the end of your turn, gain Attack equal to your hero's Attack.
            cards.Add("TRLA_116", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c)) return;
                        int heroAttack = c.Hero?.AttackDamage ?? 0;
                        if (heroAttack > 0)
                            AdventureEffects.Give(g, s, (IPlayable)s, "TRLA_116e", heroAttack);
                    })
                }
            }));
            // [TRLA_116e] Bonds of Balance — Increased Attack.
            cards.Add("TRLA_116e", new CardDef(new Power
            {
                Enchant = SabberStoneCore.Enchants.Enchants.AddAttackScriptTag
            }));

            // ================================================================ HUNTER

            // [TRLA_110] Halazzi's Trap (0/8) — Shrine. After you cast a spell, put a random Hunter Secret into the battlefield.
            cards.Add("TRLA_110", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c) || c.SecretZone.IsFull) return;
                        var pool = AdventureEffects.GenerationPool(g, c)
                            .Where(card => card.IsSecret && card.Class == CardClass.HUNTER && AdventureEffects.CanHoldSecret(c, card))
                            .ToList();
                        if (pool.Count == 0) return;
                        if (pool.Count > 1) g.OnRandomHappened(true);
                        Card chosen = pool[g.Random.Next(pool.Count)];
                        var secret = (Spell)Entity.FromCard(c, chosen, new EntityData
                        {
                            [GameTag.CREATOR] = s.Id,
                            [GameTag.DISPLAYED_CREATOR] = s.Id
                        });
                        AdventureEffects.PutSecretIntoPlay(c, secret);
                    })
                }
            }));

            // [TRLA_162] Halazzi's Hunt (0/5) — Shrine. Your minions have "Overkill: Cards in your hand cost (1) less."
            cards.Add("TRLA_162", new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD, "TRLA_162e")
            }));
            // [TRLA_162e] Halazzi's Hunt aura enchantment — Overkill: Cards in your hand cost (1) less.
            cards.Add("TRLA_162e", new CardDef(new Power
            {
                Enchant = new Enchant(Array.Empty<IEffect>()),
                RetainEnchantmentActor = true,
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var card in c.HandZone.ToArray())
                        AdventureEffects.Give(g, s, card, "TRLA_162e2");
                })
            }));
            // [TRLA_162e2] Halazzi's Hunt — Costs (1) less.
            cards.Add("TRLA_162e2", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.ReduceCost(1))
            }));

            // [TRLA_163] Halazzi's Guise (0/6) — Shrine. Whenever you summon a Beast, it gains Rush, Taunt, or Poisonous.
            cards.Add("TRLA_163", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c)) return;
                        if (!(t is Minion beast) || beast.Id == s.Id || beast.Zone != c.BoardZone
                            // untouchable-ok: single summoned Beast trigger target already excludes Untouchable and Dormant
                            || beast.Untouchable || beast.IsDormant || beast.IsDead || beast.ToBeDestroyed) return;
                        if (!beast.IsRace(Race.BEAST)) return;

                        var candidates = new List<string>(3);
                        if (!beast.IsRush) candidates.Add("TRLA_163e");
                        if (!beast.HasTaunt) candidates.Add("TRLA_163e3");
                        if (!beast.Poisonous) candidates.Add("TRLA_163e4");
                        if (candidates.Count == 0)
                        {
                            candidates.Add("TRLA_163e");
                            candidates.Add("TRLA_163e3");
                            candidates.Add("TRLA_163e4");
                        }

                        if (candidates.Count > 1) g.OnRandomHappened(true);
                        string chosen = candidates[g.Random.Next(candidates.Count)];
                        AdventureEffects.Give(g, s, beast, chosen);
                    })
                }
            }));
            // [TRLA_163e] Halazzi's Guise — Rush.
            cards.Add("TRLA_163e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Rush)
            }));
            // [TRLA_163e3] Halazzi's Guise — Taunt.
            cards.Add("TRLA_163e3", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.TauntEff)
            }));
            // [TRLA_163e4] Halazzi's Guise — Poisonous.
            cards.Add("TRLA_163e4", new CardDef(new Power
            {
                Enchant = new Enchant(new Effect(GameTag.POISONOUS, EffectOperator.SET, 1))
            }));

            // ================================================================ MAGE

            // [TRLA_108] Jan'alai's Mantle (0/5) — Shrine. Has Spell Damage +1 for each spell in your hand.
            // Note: Requires core AdaptiveEffect (or AuraEffects / Minion.SpellPower) support for GameTag.SPELLPOWER.
            cards.Add("TRLA_108", new CardDef(new Power
            {
                Aura = new AdaptiveEffect(GameTag.SPELLPOWER, EffectOperator.SET,
                    p => p.Controller.HandZone.Count(card => card.Card.Type == CardType.SPELL))
            }));

            // [TRLA_128] Jan'alai's Flame (0/8) — Shrine. Your Hero Power costs (0). Whenever it kills a minion, refresh it.
            cards.Add("TRLA_128", new CardDef(new Power
            {
                Aura = new Aura(AuraType.HEROPOWER, "TRLA_128e"),
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.DEAL_DAMAGE)
                    {
                        TriggerSource = TriggerSource.HERO_POWER,
                        FastExecution = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!IsActiveShrine(s, c)) return;
                            if (t is HeroPower hp && hp.Controller == c
                                && g.CurrentEventData?.EventTarget is Minion victim
                                && (victim.IsDead || victim.ToBeDestroyed))
                                RefreshHeroPower(hp);
                        })
                    },
                    new Trigger(TriggerType.DEATH)
                    {
                        TriggerSource = TriggerSource.ALL_MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!IsActiveShrine(s, c)) return;
                            if (!(t is Minion victim)) return;
                            var death = g.HistoryFacts.Query.Deaths().LastOrDefault(d => d.EntityId == victim.Id);
                            if (death != null && death.SourceControllerId == c.Id
                                && g.IdEntityDic.TryGetValue(death.SourceId, out var killer)
                                && killer is HeroPower hp && hp.Controller == c)
                                RefreshHeroPower(hp);
                        })
                    })
            }));
            // [TRLA_128e] Jan'alai's Flame — Your Hero Power costs (0).
            cards.Add("TRLA_128e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.SetCost(0))
            }));

            // [TRLA_129] Jan'alai's Progeny (0/7) — Shrine. Whenever you Freeze a character, put a Frostfire into your hand.
            cards.Add("TRLA_129", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.FROZEN)
                {
                    TriggerSource = TriggerSource.ALL,
                    FastExecution = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c) || c.HandZone.IsFull) return;
                        if (!(t is ICharacter)) return;
                        var ev = g.CurrentEventData;
                        IEntity freezer = ev?.EventSource == null
                            ? null
                            : ReferenceEquals(ev.EventSource, t) && ev.EventTarget != null
                                ? ev.EventTarget
                                : ev.EventSource;
                        if (freezer != null ? freezer.Controller != c : g.CurrentPlayer != c) return;

                        var frostfire = Entity.FromCard(c, Cards.FromId("TRLA_129s"), new EntityData
                        {
                            [GameTag.CREATOR] = s.Id,
                            [GameTag.DISPLAYED_CREATOR] = s.Id
                        });
                        Generic.AddHandPhase.Invoke(c, frostfire);
                    })
                }
            }));
            // [TRLA_129s] Frostfire (0) — Deal $1 damage.
            cards.Add("TRLA_129s", new CardDef(AdventureEffects.TargetAny, new Power
            {
                PowerTask = new DamageTask(1, EntityType.TARGET, spellDmg: true)
            }));

            // ================================================================ PALADIN

            // [TRLA_105] Shirvallah's Protection (0/4) — Shrine. After a friendly minion survives damage, give it Divine Shield.
            cards.Add("TRLA_105", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = SelfCondition.IsNotDead,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c)) return;
                        if (t is Minion m && m.Zone == c.BoardZone && !m.IsDead && !m.ToBeDestroyed
                            // untouchable-ok: single damaged minion trigger target already excludes Untouchable and Dormant
                            && m.Health > 0 && !m.Untouchable && !m.IsDormant && !m.HasDivineShield)
                            m.HasDivineShield = true;
                    })
                }
            }));

            // [TRLA_137] Shirvallah's Vengeance (0/5) — Shrine. After your hero takes damage, deal 5 damage to the enemy hero.
            cards.Add("TRLA_137", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c) || g.State == State.COMPLETE) return;
                        var enemyHero = c.Opponent?.Hero;
                        if (enemyHero == null || enemyHero.IsDead || enemyHero.ToBeDestroyed) return;

                        int depth = g[ShirvallahsVengeanceDepth];
                        if (depth >= MaxShirvallahsVengeanceDepth) return;
                        g[ShirvallahsVengeanceDepth] = depth + 1;
                        try
                        {
                            enemyHero.TakeDamage((IPlayable)s, 5);
                        }
                        finally
                        {
                            if (depth == 0) g.NativeTags.Remove(ShirvallahsVengeanceDepth);
                            else g[ShirvallahsVengeanceDepth] = depth;
                        }
                    })
                }
            }));

            // [TRLA_138] Shirvallah's Grace (0/5) — Shrine. After you cast a spell on a friendly minion, cast a copy of it on this one.
            cards.Add("TRLA_138", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion shrine) || !IsActiveShrine(shrine, c)) return;
                        if (!(t is Spell spell) || spell.Controller != c || spell.IsCountered) return;
                        if (spell[GameTag.CREATOR] == shrine.Id) return;

                        int friendlyTarget = spell[Generic.FriendlyMinionSpellTarget];
                        if (friendlyTarget == 0 || friendlyTarget == shrine.Id) return;

                        int mode = 0;
                        foreach (var entry in c.PlayHistory)
                            if (entry.SourceId == spell.Id) mode = entry.SubOption;

                        var copy = (Spell)Entity.FromCard(c, spell.Card, new EntityData
                        {
                            [GameTag.CREATOR] = shrine.Id,
                            [GameTag.DISPLAYED_CREATOR] = shrine.Id
                        });
                        copy.CardTarget = shrine.Id;
                        Generic.CastAutomaticSpell(c, g, copy, shrine, mode > 0 ? mode : 0, lockedTarget: true);
                    })
                }
            }));

            // ================================================================ PRIEST

            // [TRLA_114] Bwonsamdi's Sanctum (0/3) — Shrine. Your Deathrattles trigger two additional times.
            cards.Add("TRLA_114", new CardDef(new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, "TRLA_114e")
            }));
            // [TRLA_114e] Bwonsamdi's Sanctum — Your Deathrattles trigger two additional times.
            cards.Add("TRLA_114e", new CardDef(new Power
            {
                Enchant = new Enchant(new Effect(GameTag.EXTRA_DEATHRATTLES_ADDITIONAL, EffectOperator.ADD, 2))
            }));

            // [TRLA_146] Bwonsamdi's Tome (0/5) — Shrine. After you cast a spell, add a random Priest spell to your hand.
            cards.Add("TRLA_146", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!IsActiveShrine(s, c) || c.HandZone.IsFull) return;
                        Card spell = AdventureEffects.RandomCard(g,
                            card => card.Type == CardType.SPELL && card.Class == CardClass.PRIEST);
                        if (spell == null) return;
                        g.OnRandomHappened(true);
                        var created = Entity.FromCard(c, spell, new EntityData
                        {
                            [GameTag.CREATOR] = s.Id,
                            [GameTag.DISPLAYED_CREATOR] = s.Id
                        });
                        Generic.AddHandPhase.Invoke(c, created);
                    })
                }
            }));

            // [TRLA_147] Bwonsamdi's Covenant (0/8) — Shrine. Healing enemies damages them instead.
            // Note: Marker enchantment retained on Controller.AppliedEnchantments via AuraType.CONTROLLER with empty Effects;
            // requires a small core hook in HealingRules.HealAndCountOverheals for enemy-only conversion.
            cards.Add("TRLA_147", new CardDef(new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, "TRLA_147e")
            }));
            // [TRLA_147e] Bwonsamdi's Covenant — Healing enemies damages them instead.
            cards.Add("TRLA_147e", new CardDef(new Power
            {
                Enchant = new Enchant(Array.Empty<IEffect>())
            }));
        }

        private static bool IsActiveShrine(IEntity source, Controller owner) =>
            source is Minion shrine
            && shrine.Zone == owner.BoardZone
            && !shrine.Untouchable
            // untouchable-ok: active Shrine check explicitly excludes Dormant and Untouchable
            && !shrine.IsDormant
            && !shrine.IsDead
            && !shrine.ToBeDestroyed;

        private static void RefreshHeroPower(HeroPower heroPower)
        {
            if (heroPower.IsExhausted)
                heroPower.IsExhausted = false;
            else
                BasicHeroPowerRules.RequestRefresh(heroPower);
        }
    }
}
