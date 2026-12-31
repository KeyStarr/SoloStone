// SPDX-License-Identifier: AGPL-3.0-only
// Rumble Run Teammates (Batch A: Druid, Mage, Paladin, Priest, Hunter) and their enchantments.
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
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        private static bool RumbleIsHealingSpell(Card card) => card.Type == CardType.SPELL && card.Text != null &&
            card.Text.IndexOf("Restore", StringComparison.Ordinal) >= 0 &&
            card.Text.IndexOf("Health", StringComparison.Ordinal) >= 0;

        private static void DrawRandomMatchingFromDeck(Game g, Controller c, Func<IPlayable, bool> predicate)
        {
            var pool = c.DeckZone.Where(predicate).ToList();
            if (pool.Count == 0) return;
            if (pool.Count > 1) g.OnRandomHappened(true);
            Generic.Draw(c, pool[g.Random.Next(pool.Count)]);
        }

        private static void DrawMatchingUntilHandFull(Game g, Controller c, Func<IPlayable, bool> predicate)
        {
            while (!c.HandZone.IsFull && g.State != State.COMPLETE)
            {
                var pool = c.DeckZone.Where(predicate).ToList();
                if (pool.Count == 0) break;
                if (pool.Count > 1) g.OnRandomHappened(true);
                int deckBefore = c.DeckZone.Count;
                Generic.Draw(c, pool[g.Random.Next(pool.Count)]);
                if (c.DeckZone.Count == deckBefore) break;
            }
        }

        static partial void AddTeammatesA(IDictionary<string, CardDef> cards)
        {
            // ========================================================================= Druid (6 + 2 enchants)

            // [TRLA_121] Water Spirit (0, 2/1): Start of Game: Draw this. Deathrattle: Gain 2 Mana Crystals.
            // (Start-of-Game draw registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_121", new CardDef(new Power
            {
                DeathrattleTask = new ManaCrystalFullTask(2)
            }));

            // [TRLA_122] Direhorn Stomper (5, 4/6): Rush. Overkill: Summon a minion from your deck with the highest Attack.
            cards.Add("TRLA_122", new CardDef(new Power
            {
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var minions = c.DeckZone.OfType<Minion>().ToList();
                    if (minions.Count == 0) return;
                    int maxAttack = minions.Max(m => m.AttackDamage);
                    var highest = minions.Where(m => m.AttackDamage == maxAttack).ToList();
                    if (highest.Count > 1) g.OnRandomHappened(true);
                    Minion pick = highest[g.Random.Next(highest.Count)];
                    Generic.RemoveFromZone.Invoke(c, pick);
                    Generic.SummonBlock.Invoke(g, pick, -1, s);
                })
            }));

            // [TRLA_123] Succoring Skyscreamer (3, 3/4): Whenever you gain Armor, draw a card. It costs (2) less.
            cards.Add("TRLA_123", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.ARMOR)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (Generic.Draw(c) is Playable drawn && drawn.Zone == c.HandZone)
                            CostRules.AddModifier(drawn, EffectOperator.SUB, 2);
                    })
                }
            }));

            // [TRLA_124] Zandalari Striker (5, 2/5): After your hero attacks, give your minions +2 Attack.
            cards.Add("TRLA_124", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new AddEnchantmentTask("TRLA_124e", EntityType.MINIONS)
                }
            }));
            // [TRLA_124e] Increased Attack. (+2 Attack)
            cards.Add("TRLA_124e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(2))
            }));

            // [TRLA_125] The Fan Favorite (6, 10/10): Overkill: Give your hero +10 Attack this turn.
            cards.Add("TRLA_125", new CardDef(new Power
            {
                OverkillTask = new AddEnchantmentTask("TRLA_125e", EntityType.HERO)
            }));
            // [TRLA_125e] +10 Attack this turn.
            cards.Add("TRLA_125e", OneTurn(Effects.Attack_N(10)));

            // [TRLA_127] Astral Raptor (3, 3/3): Rush. Overkill: Summon another Astral Raptor.
            cards.Add("TRLA_127", new CardDef(new Power
            {
                OverkillTask = new SummonTask("TRLA_127")
            }));

            // ========================================================================= Mage (6 + 1 enchant)

            // [TRLA_130] Razzle Dazzler (4, 2/5): Taunt. Battlecry: Fill your hand with Arcane Missiles.
            cards.Add("TRLA_130", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Card missiles = Cards.FromId("EX1_277");
                    while (!c.HandZone.IsFull)
                    {
                        var copy = Entity.FromCard(c, missiles, new EntityData { [GameTag.CREATOR] = s.Id });
                        if (!Generic.AddHandPhase.Invoke(c, copy)) break;
                    }
                })
            }));

            // [TRLA_131] Glyph Guardian (4, 4/6): Whenever a character is Frozen, gain Spell Damage +1.
            cards.Add("TRLA_131", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.FROZEN)
                {
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new AddEnchantmentTask("TRLA_131e", EntityType.SOURCE)
                }
            }));
            // [TRLA_131e] Increased Spell Damage. (+1 Spell Damage)
            cards.Add("TRLA_131e", new CardDef(new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1))
            }));

            // [TRLA_132] Frostweaver (2, 2/5): Your Hero Power also Freezes the target.
            // If the target is a Frozen minion, destroy it.
            cards.Add("TRLA_132", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.HERO_POWER,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(g.CurrentEventData?.EventSource is HeroPower)
                            || !(g.CurrentEventData.EventTarget is ICharacter targetChar))
                            return;
                        if (targetChar is Minion m)
                        {
                            if (m.Zone?.Type != Zone.PLAY || m.IsDead || m.ToBeDestroyed) return;
                            if (m.IsFrozen) m.Destroy();
                            else g.Facts.Freeze(m, s);
                        }
                        else if (!targetChar.IsDead && !targetChar.ToBeDestroyed)
                        {
                            g.Facts.Freeze(targetChar, s);
                        }
                    })
                }
            }));

            // [TRLA_133] Fireslinger (5, 3/3): After you cast a spell, cast a Fireball at a random enemy.
            cards.Add("TRLA_133", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var enemies = c.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && !m.ToBeDestroyed)
                            .Cast<ICharacter>()
                            .ToList();
                        if (c.Opponent.Hero != null && !c.Opponent.Hero.IsDead && !c.Opponent.Hero.ToBeDestroyed)
                            enemies.Add(c.Opponent.Hero);
                        if (enemies.Count == 0) return;
                        if (enemies.Count > 1) g.OnRandomHappened(true);
                        ICharacter enemy = enemies[g.Random.Next(enemies.Count)];
                        var fireball = (Spell)Entity.FromCard(c, Cards.FromId("CS2_029"),
                            new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                        fireball.CardTarget = enemy.Id;
                        Generic.CastAutomaticSpell(c, g, fireball, enemy, 0, lockedTarget: false, caster: s);
                    })
                }
            }));

            // [TRLA_134] Showstopping Conjurer (3, 3/5): Rush. Overkill: Draw a spell from your deck.
            cards.Add("TRLA_134", new CardDef(new Power
            {
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                    DrawRandomMatchingFromDeck(g, c, p => p.Card.Type == CardType.SPELL))
            }));

            // [TRLA_135] Fan of Flames (1, 2/2): Start of Game: Draw this. Battlecry: Upgrade your Hero Power.
            // (Start-of-Game draw registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_135", new CardDef(new Power
            {
                PowerTask = SpecificTask.JusticarTrueheart
            }));

            // ========================================================================= Paladin (6)

            // [TRLA_139] Parading Marshal (3, 3/3): Start of Game: Draw this. Battlecry: Equip a Truesilver Champion.
            // (Start-of-Game draw registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_139", new CardDef(new Power
            {
                PowerTask = new WeaponTask("CS2_097")
            }));

            // [TRLA_140] Blessed One (4, 4/5): Battlecry: Draw spells until your hand is full.
            cards.Add("TRLA_140", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    DrawMatchingUntilHandFull(g, c, p => p.Card.Type == CardType.SPELL))
            }));

            // [TRLA_141] Lightchucker (3, 4/6): After a character is healed, destroy a random enemy minion.
            cards.Add("TRLA_141", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.HEAL)
                {
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var enemies = c.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && !m.ToBeDestroyed)
                            .ToList();
                        if (enemies.Count == 0) return;
                        if (enemies.Count > 1) g.OnRandomHappened(true);
                        enemies[g.Random.Next(enemies.Count)].Destroy();
                    })
                }
            }));

            // [TRLA_142] The Walking Fort (6, 2/5): Taunt. This minion can only take 1 damage at a time.
            cards.Add("TRLA_142", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.PREDAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    FastExecution = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        EventMetaData data = g.CurrentEventData;
                        if (data != null && data.EventNumber > 1)
                            data.EventNumber = 1;
                    })
                }
            }));

            // [TRLA_143] Gloryseeker (4, 3/1): Whenever this minion takes damage, your hero takes it instead.
            cards.Add("TRLA_143", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.PREDAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Character self && self.IsImmune) return;
                        EventMetaData data = g.CurrentEventData;
                        if (data == null || data.EventNumber <= 0) return;
                        int damage = data.EventNumber;
                        data.EventNumber = 0;
                        if (c.Hero != null && !c.Hero.IsDead)
                            c.Hero.TakeDamage(data.EventSource, damage, combat: false, outgoingApplied: true, fatigue: data.IsFatigue);
                    })
                }
            }));

            // [TRLA_144] Exactor of Justice (5, 5/7): Divine Shield. Overkill: Gain Divine Shield.
            cards.Add("TRLA_144", new CardDef(new Power
            {
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s is Minion m && m.Zone?.Type == Zone.PLAY && !m.IsDead && !m.ToBeDestroyed)
                        m.HasDivineShield = true;
                })
            }));

            // ========================================================================= Priest (6 + 2 enchants)

            // [TRLA_148] Weaponized Zombie (1, 2/3): Start of Game: Draw this.
            // Deathrattle: Give a random friendly minion +1/+1. (Start-of-Game draw registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_148", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var friendly = c.BoardZone.Interactable
                        .Where(m => m != s && !m.IsDead && !m.ToBeDestroyed)
                        .ToList();
                    if (friendly.Count == 0) return;
                    if (friendly.Count > 1) g.OnRandomHappened(true);
                    Give(g, s, friendly[g.Random.Next(friendly.Count)], "TRLA_148e");
                })
            }));
            // [TRLA_148e] +1/+1.
            cards.Add("TRLA_148e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            }));

            // [TRLA_149] Ghastcoiler (6, 7/7): Deathrattle: Summon 2 random Deathrattle minions.
            cards.Add("TRLA_149", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                    {
                        Card pick = RandomBoardMinion(g, card => card.Deathrattle);
                        if (pick == null) break;
                        g.OnRandomHappened(true);
                        Summon(g, c, pick, s);
                    }
                })
            }));

            // [TRLA_150] Bloodwash Medic (3, 3/5): Rush. Overkill: Add 3 healing spells to your hand.
            cards.Add("TRLA_150", new CardDef(new Power
            {
                OverkillTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = GenerationPool(g, c).Where(RumbleIsHealingSpell).ToList();
                    if (pool.Count == 0) return;
                    for (int i = 0; i < 3 && !c.HandZone.IsFull; i++)
                    {
                        if (pool.Count > 1) g.OnRandomHappened(true);
                        Card pick = pool[g.Random.Next(pool.Count)];
                        var copy = Entity.FromCard(c, pick, new EntityData { [GameTag.CREATOR] = s.Id });
                        if (!Generic.AddHandPhase.Invoke(c, copy)) break;
                    }
                })
            }));

            // [TRLA_151] Bwonsamdi's Keeper (4, 4/5): Battlecry: Restore all minions to full Health.
            cards.Add("TRLA_151", new CardDef(new Power
            {
                PowerTask = new HealFullTask(EntityType.ALLMINIONS)
            }));

            // [TRLA_152] Soulsapper (5, 6/6): Deathrattle: Steal 2 spells from your opponent's deck.
            cards.Add("TRLA_152", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2 && !c.HandZone.IsFull; i++)
                    {
                        var spells = c.Opponent.DeckZone.Where(p => p.Card.Type == CardType.SPELL).ToList();
                        if (spells.Count == 0) break;
                        if (spells.Count > 1) g.OnRandomHappened(true);
                        IPlayable stolen = spells[g.Random.Next(spells.Count)];
                        if (!Generic.AddHandPhase.Invoke(c, GiveTo(stolen, c))) break;
                    }
                })
            }));

            // [TRLA_153] Conjuring Attendant (3, 2/5): Your spells cost (2) less.
            cards.Add("TRLA_153", new CardDef(new Power
            {
                Aura = new Aura(AuraType.HAND, "TRLA_153e")
                {
                    Condition = SelfCondition.IsSpell
                }
            }));
            // [TRLA_153e] Costs (2) less.
            cards.Add("TRLA_153e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.ReduceCost(2))
            }));

            // ========================================================================= Hunter (6 + 2 enchants)

            // [TRLA_164] Shadowmaw Panther (3, 3/3): Your Beasts have Rush. Start of Game: Draw this.
            // (Start-of-Game draw registered in RumbleRunCommon.cs.)
            cards.Add("TRLA_164", new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD, "TRLA_164e")
                {
                    Condition = SelfCondition.IsRace(Race.BEAST)
                }
            }));
            // [TRLA_164e] Has Rush.
            cards.Add("TRLA_164e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Rush)
            }));

            // [TRLA_165] Battlestarved Lynx (4, 3/4): Battlecry: Draw Beasts until your hand is full.
            cards.Add("TRLA_165", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    DrawMatchingUntilHandFull(g, c, p => p.Card.IsRace(Race.BEAST)))
            }));

            // [TRLA_166] Troll Harbinger (5, 8/8): Taunt. After a minion dies, add a random Hunter spell to your hand.
            cards.Add("TRLA_166", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.ALL_MINIONS,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.IsFull) return;
                        Card pick = RandomCard(g, card => card.Type == CardType.SPELL && card.Class == CardClass.HUNTER);
                        if (pick == null) return;
                        g.OnRandomHappened(true);
                        Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, pick, new EntityData { [GameTag.CREATOR] = s.Id }));
                    })
                }
            }));

            // [TRLA_167] Rabid Saurolisk (3, 4/1): Poisonous. Deathrattle: Deal 1 damage to all enemies.
            cards.Add("TRLA_167", new CardDef(new Power
            {
                DeathrattleTask = new DamageTask(1, EntityType.ENEMIES)
            }));

            // [TRLA_168] Streetsmuggler (4, 3/5): After a friendly Secret is revealed, put a random Hunter Secret into the battlefield.
            cards.Add("TRLA_168", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.SECRET_REVEALED)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = SpecificTask.PutRandomSecret(CardClass.HUNTER)
                }
            }));

            // [TRLA_169] Slamma Jamma (5, 5/5): Battlecry: Double the Attack of all your other minions.
            cards.Add("TRLA_169", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.BoardZone.Interactable.ToList())
                    {
                        if (m == s || m.IsDead || m.ToBeDestroyed) continue;
                        int atk = m.AttackDamage;
                        if (atk > 0) Give(g, s, m, "TRLA_169e", num1: atk);
                    }
                })
            }));
            // [TRLA_169e] This minion's Attack has been doubled.
            cards.Add("TRLA_169e", new CardDef(new Power
            {
                Enchant = SabberStoneCore.Enchants.Enchants.AddAttackScriptTag
            }));
        }
    }
}
