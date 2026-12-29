using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// YOG_ (The Lost City) Wild cards. These 37 collectibles are scripted here as Wild effect modules so they never enter
    /// the Standard corpus. A vanilla shared token (Chaotic Tendril, YOG_514) is registered elsewhere and reused.
    ///
    /// Several mechanics this set leans on have no first-class engine support; each such card is modelled closest-correct
    /// and note the deviation on its registration line:
    ///   - Forge is not an engine mechanic. YOG_502 (Sanitize) and YOG_525 (Muscle-o-Tron) ship their base effect; the
    ///     forged printings (YOG_502t/YOG_525t) are registered for closure but are not reachable through a Forge action.
    ///   - Titan is not an engine mechanic. YOG_516 (Yogg-Saron, Unleashed) resolves one random ability (Reign of Chaos,
    ///     Induce Insanity, or Tentacle Swarm) as a Battlecry, then casts two random spells, instead of presenting the three
    ///     Titan abilities as a post-play choice.
    ///   - "Your next spell/next healing effect" is approximated with a one-turn controller aura (YOG_082e/YOG_300e), so the
    ///     bonus lasts to end of turn rather than exactly one spell/one heal.
    ///   - YOG_522 (Conductivity) only carries its marker enchant (YOG_522e); propagating a spell's effects to adjacent
    ///     minions is not modelled.
    ///   - YOG_530 (Cho'gall) ships its Taunt/Lifesteal body; the "50% chance to corrupt the game with a random anomaly"
    ///     Start of Game effect is not modelled.
    /// </summary>
    internal static class YogCards
    {
        // The 37 collectible YOG_ cards this module implements and admits to Wild.
        internal static readonly string[] CollectibleIds =
        {
            "YOG_082", "YOG_300", "YOG_301", "YOG_401", "YOG_402", "YOG_403", "YOG_410", "YOG_411",
            "YOG_500", "YOG_501", "YOG_502", "YOG_503", "YOG_505", "YOG_506", "YOG_507", "YOG_508",
            "YOG_509", "YOG_510", "YOG_511", "YOG_512", "YOG_513", "YOG_515", "YOG_516", "YOG_517",
            "YOG_518", "YOG_519", "YOG_520", "YOG_521", "YOG_522", "YOG_523", "YOG_524", "YOG_525",
            "YOG_526", "YOG_527", "YOG_528", "YOG_529", "YOG_530"
        };

        // Tokens/enchantments defined by this set (YOG_514 is registered by ChaoticTendril).
        internal static readonly string[] RelatedIds =
        {
            "YOG_082e", "YOG_300e", "YOG_410e", "YOG_410e1", "YOG_500e2", "YOG_502t", "YOG_503e1",
            "YOG_505e", "YOG_506t", "YOG_509e", "YOG_510e", "YOG_510e2", "YOG_511e", "YOG_513e",
            "YOG_516t", "YOG_516t2", "YOG_516t3", "YOG_521e", "YOG_522e", "YOG_525e", "YOG_525e1",
            "YOG_525t", "YOG_529a", "YOG_529b", "YOG_529e", "YOG_530e"
        };

        private const string Tendril = "YOG_514";
        private const string Treant = "GIL_663t"; // shared 2/2 Treant token

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };
            void Enchant(Card card, params IEffect[] effects) => card.Power = new Power { Enchant = new Enchant(effects) };
            void Targeted(Card card, ISimpleTask task, params PlayReq[] requirements)
            {
                card.SetPlayRequirements(requirements.ToDictionary(req => req, _ => 0));
                Spell(card, task);
            }

            // ================= tokens / enchantments =================

            // Shared 2/2 Treant token summoned by YOG_403.
            Register(48911, Treant);

            // "You have Spell Damage +2 for your next spell." Closest-correct: lasts to end of turn.
            Register(101868, "YOG_082e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2))
                {
                    RemoveTrigger = (TriggerType.TURN_END, null)
                }
            });

            // "Your healing effects are dealing damage." Closest-correct: lasts to end of turn.
            Register(101496, "YOG_300e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.HEALING_DOES_DAMAGE, EffectOperator.SET, 1))
                {
                    RemoveTrigger = (TriggerType.TURN_END, null)
                }
            });

            // Assembly Line's spare enchants (unused markers kept for closure).
            Register(101697, "YOG_410e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(106368, "YOG_410e1", card => Enchant(card, Effects.SetCost(0)));

            // General Vezax's "Unstoppable" marker.
            Register(100873, "YOG_500e2", card => card.Power = new Power());

            // Forged Sanitize: Gain 3 Armor, then deal damage equal to your Armor to all minions.
            Register(100876, "YOG_502t", card => Spell(card, new CustomTask(SanitizeForged)));

            // Curse of Flesh marker enchant.
            Register(101512, "YOG_503e1", card => card.Power = new Power());

            // Bestial Madness: +1 Attack.
            Register(100990, "YOG_505e", card => Enchant(card, Effects.Attack_N(1)));

            // Chimaera Matriarch: vanilla token; its stats are set when Twisted Frostwing summons it.
            Register(100994, "YOG_506t");

            // Keeper's Strength: +2/+2.
            Register(101007, "YOG_509e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));

            // Alarmed Securitybot: set stats to 5/5 and Cost to (5).
            Register(101010, "YOG_510e", card => Enchant(card, Effects.SetAttackHealth(5)));
            Register(101011, "YOG_510e2", card => Enchant(card, Effects.SetCost(5)));

            // Runes of Darkness: +1 Attack and +1 Durability on a weapon.
            Register(101839, "YOG_511e", card => Enchant(card,
                Effects.Attack_N(1), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));

            // Sinister Soulcage: +2/+2.
            Register(101017, "YOG_513e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));

            // Yogg-Saron's Titan abilities (resolved from code, registered for closure).
            Register(101035, "YOG_516t");
            Register(101036, "YOG_516t2");
            Register(101037, "YOG_516t3");

            // Saronite Shambler: +4 Attack this turn.
            Register(101081, "YOG_521e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(4)) { IsOneTurnEffect = true }
            });

            // Conductivity marker (adjacent-target propagation not modelled).
            Register(101098, "YOG_522e", card => card.Power = new Power());

            // Muscle-o-Tron buffs.
            Register(101864, "YOG_525e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(108375, "YOG_525e1", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));
            Register(101113, "YOG_525t", card => Spell(card, new CustomTask(
                (g, c, s, t, stack) => BuffHandMinions(g, c, s, "YOG_525e1"))));

            // Forbidden Fruit: one-turn Attack granted from spent Mana.
            Register(101581, "YOG_529e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true, IsOneTurnEffect = true }
            });
            Register(101569, "YOG_529a", card => Spell(card, new CustomTask(ForbiddenAttack)));
            Register(101578, "YOG_529b", card => Spell(card, new CustomTask(ForbiddenArmor)));

            // Cho'gall marker.
            Register(103185, "YOG_530e", card => card.Power = new Power());

            // ================= collectible cards =================

            // Celestial Shot: Deal $3 damage. Your next spell has Spell Damage +2.
            Register(97098, "YOG_082", card => Targeted(card, ComplexTask.Create(
                new DamageTask(3, EntityType.TARGET, true),
                new AddEnchantmentTask("YOG_082e", EntityType.CONTROLLER)), PlayReq.REQ_TARGET_TO_PLAY));

            // Shadowtouched Kvaldir: Battlecry: Your next healing effect deals damage instead.
            Register(101493, "YOG_300", card => Spell(card, new AddEnchantmentTask("YOG_300e", EntityType.CONTROLLER)));

            // Encroaching Insanity: Both players take Fatigue damage, twice.
            Register(101513, "YOG_301", card => Spell(card, new CustomTask(EncroachingInsanity)));

            // Sigil of Time: At the start of your next turn, draw 3 additional cards. (Card data carries the SIGIL tag.)
            Register(101660, "YOG_401", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    RemoveAfterTriggered = true,
                    SingleTask = new DrawTask(3)
                }
            });

            // Mindbender: Battlecry: Deal 1 damage for each card you have drawn this turn.
            Register(101661, "YOG_402", card => Targeted(card, new CustomTask(Mindbender),
                PlayReq.REQ_TARGET_TO_PLAY));

            // Aerosoilizer: Battlecry and Deathrattle: Summon a 2/2 Treant.
            Register(101685, "YOG_403", card => card.Power = new Power
            {
                PowerTask = new SummonTask(Treant),
                DeathrattleTask = new SummonTask(Treant)
            });

            // Assembly Line: Discover a Mech from another class.
            Register(101696, "YOG_410", card => Spell(card, new DiscoverTask(CardType.MINION, CardClass.ANOTHER_CLASS,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.MECHANICAL))));

            // Prison Breaker: Battlecry: If you've cast 5+ spells this game, deal 2 damage to all enemies.
            Register(101698, "YOG_411", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.NumSpellsPlayedThisGame < 5) return;
                new DamageTask(2, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, t, new TaskStack());
            })));

            // General Vezax: Rush. Battlecry: Gain 4 Armor. Deathrattle: Lose 4 Armor to resummon this.
            Register(100870, "YOG_500", card => card.Power = new Power
            {
                PowerTask = new ArmorTask(4),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    c.Hero.Armor = Math.Max(0, c.Hero.Armor - 4);
                    new SummonTask("YOG_500").Process(g, c, s, null, new TaskStack());
                })
            });

            // Battleworn Faceless: Battlecry: Transform into a copy of a damaged minion.
            Register(100874, "YOG_501", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.SourceTargetingPredicate = (source, victim) => victim is Minion m && m.Damage > 0;
                card.Power = new Power { PowerTask = new CustomTask(BattlewornFaceless) };
            });

            // Sanitize: Deal damage equal to your Armor to all minions.
            Register(100875, "YOG_502", card => Spell(card, new CustomTask(Sanitize)));

            // Curse of Flesh: Enemy minions cost Health instead of Mana next turn.
            Register(100887, "YOG_503", card => Spell(card, new CustomTask(CurseOfFlesh)));

            // Bestial Madness: Give +1 Attack to all minions in your hand, deck, and battlefield.
            Register(100989, "YOG_505", card => Spell(card, new CustomTask(
                (g, c, s, t, stack) => BuffAllOwnMinions(g, c, s, "YOG_505e"))));

            // Twisted Frostwing: Rush. Deathrattle: Summon a Chimaera with stats equal to this minion's Attack.
            Register(100992, "YOG_506", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(TwistedFrostwingDeathrattle)
            });

            // Void Scripture: Discover a spell. If you have enough Mana to play it, cast a copy at a random enemy.
            Register(100995, "YOG_507", card => Spell(card, new DiscoverTask(CardType.SPELL,
                afterDiscoverTask: new CustomTask(VoidScriptureCast))));

            // Twilight Torrent: Choose a character. Friendly: restore 6 Health. Enemy: deal 3 damage.
            Register(101003, "YOG_508", card => Targeted(card, new CustomTask(TwilightTorrent),
                PlayReq.REQ_TARGET_TO_PLAY));

            // Keeper's Strength: Give a friendly minion +2/+2. Deal its Attack damage to all other minions.
            Register(101006, "YOG_509", card => Targeted(card, new CustomTask(KeepersStrength),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET));

            // Alarmed Securitybot: Deathrattle: Draw another minion. Set its Attack, Health, and Cost to 5.
            Register(101009, "YOG_510", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(AlarmedSecuritybot)
            });

            // Runes of Darkness: Discover a weapon. Spend 3 Corpses to give it +1/+1.
            Register(101012, "YOG_511", card => Spell(card, new DiscoverTask(CardType.WEAPON,
                afterDiscoverTask: new CustomTask(RunesOfDarkness))));

            // Sickly Grimewalker: After you summon an Undead, give it Poisonous.
            Register(101015, "YOG_512", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.UNDEAD)),
                    SingleTask = new CustomTask(GrimewalkerPoison)
                }
            });

            // Sinister Soulcage: Give a friendly Undead +2/+2. Spend 5 Corpses to summon a copy of it.
            Register(101016, "YOG_513", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.UNDEAD }
                });
                Spell(card, new CustomTask(SinisterSoulcage));
            });

            // Eye of Chaos: Battlecry: Get two 1/1 Chaotic Tendrils.
            Register(101029, "YOG_515", card => Spell(card, new AddCardTo(Tendril, EntityType.HAND, 2)));

            // Yogg-Saron, Unleashed: Titan; after an ability, cast two random spells. Closest-correct (see header).
            Register(101033, "YOG_516", card => Spell(card, new CustomTask(YoggUnleashed)));

            // Tentacle Tender: At the end of your turn, get a 1/1 Chaotic Tendril.
            Register(101045, "YOG_517", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new AddCardTo(Tendril, EntityType.HAND)
                }
            });

            // Meddlesome Servant: Battlecry: If you've cast 5+ spells this game, draw 2 cards.
            Register(101075, "YOG_518", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.NumSpellsPlayedThisGame < 5) return;
                Generic.Draw(c);
                Generic.Draw(c);
            })));

            // Tainted Remnant: Battlecry: If you played an Elemental last turn, deal 7 damage randomly split among all enemies.
            Register(101076, "YOG_519", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.NumElementalsPlayedLastTurn <= 0) return;
                SplitHits.Inline(g, c, s, 7, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), deathProcessing: true);
            })));

            // Soulburner Varia: After a friendly Undead dies, deal 2 damage to the enemy hero and get a random Shadow Priest spell.
            Register(101077, "YOG_520", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.UNDEAD)),
                    SingleTask = new CustomTask(SoulburnerVaria)
                }
            });

            // Saronite Shambler: Battlecry: If you've cast 5+ spells this game, give your hero +4 Attack this turn.
            Register(101080, "YOG_521", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.NumSpellsPlayedThisGame < 5) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_521e"), (IPlayable)s, c.Hero);
            })));

            // Conductivity: The next spell you cast this turn also targets adjacent minions. (Marker only; see header.)
            Register(101097, "YOG_522", card => Spell(card,
                new AddEnchantmentTask("YOG_522e", EntityType.CONTROLLER)));

            // Infested Watcher: Taunt. Deathrattle: Get two 1/1 Chaotic Tendrils.
            Register(101099, "YOG_523", card => card.Power = new Power
                { DeathrattleTask = new AddCardTo(Tendril, EntityType.HAND, 2) });

            // Shock Hopper: Battlecry: Get a random Overload card.
            Register(101100, "YOG_524", card => Spell(card, ComplexTask.Create(
                new RandomCardTask(CardType.INVALID, CardClass.INVALID, gameTagFilter: new[] { GameTag.OVERLOAD }),
                new AddStackTo(EntityType.HAND))));

            // Muscle-o-Tron: Battlecry: Give all minions in your hand +1/+1. (Forge: +2/+2 -> YOG_525t.)
            Register(101112, "YOG_525", card => Spell(card, new CustomTask(
                (g, c, s, t, stack) => BuffHandMinions(g, c, s, "YOG_525e"))));

            // Tentacle Grip: Deal $3 damage. Combo: Get a 1/1 Chaotic Tendril.
            Register(101557, "YOG_526", card => Targeted(card, new CustomTask(TentacleGrip),
                PlayReq.REQ_TARGET_TO_PLAY));

            // Tiny Worldbreaker: Battlecry: If you control another Mech, deal 4 damage.
            Register(101559, "YOG_527", card => Targeted(card, new CustomTask(TinyWorldbreaker),
                PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_MINION_TARGET));

            // Contaminated Lasher: Battlecry: If you've cast 5+ spells this game, refresh 4 Mana Crystals.
            Register(101563, "YOG_528", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.NumSpellsPlayedThisGame < 5) return;
                c.UsedMana = Math.Max(0, c.UsedMana - 4);
            })));

            // Forbidden Fruit: Spend all your Mana. Choose One - Gain that much Attack this turn; or twice as much Armor.
            ChooseOneOptions.Overrides["YOG_529"] = new[] { "YOG_529a", "YOG_529b" };
            Register(101566, "YOG_529", card => card.Power = new Power());

            // Cho'gall, Twilight Chieftain: Taunt, Lifesteal body. Start of Game anomaly not modelled (see header).
            Register(101841, "YOG_530", card => card.Power = new Power());
        }

        // ---- shared effect bodies ----

        private static void EncroachingInsanity(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++)
            {
                foreach (var owner in new[] { c, c.Opponent })
                {
                    if (g.State == State.COMPLETE) return;
                    int damage = ++owner.Hero.Fatigue;
                    owner.Hero.TakeDamage(owner.Hero, damage, fatigue: true);
                }
            }
        }

        private static void Mindbender(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is ICharacter target)) return;
            int damage = c.NumCardsDrawnThisTurn;
            if (damage > 0) Generic.DamageCharFunc((IPlayable)s, target, damage, false);
        }

        private static void Sanitize(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            DamageAllMinions((IPlayable)s, c.Hero.Armor);

        private static void SanitizeForged(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            c.Hero.Armor += 3;
            DamageAllMinions((IPlayable)s, c.Hero.Armor);
        }

        private static void DamageAllMinions(IPlayable source, int amount)
        {
            var c = source.Controller;
            foreach (var minion in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead && !m.Untouchable).ToArray())
            {
                if (minion.IsDead) continue;
                Generic.DamageCharFunc(source, minion, amount, false);
            }
        }

        private static void CurseOfFlesh(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // Closest-correct: only the opponent's current hand is affected; future draws are not.
            int expiry = g.Turn + 1;
            foreach (var minion in c.Opponent.HandZone.OfType<Minion>().ToArray())
                CostRules.AddPaymentOverride(minion, CostPaymentKind.Health, expiry);
        }

        private static void BuffAllOwnMinions(Game g, Controller c, IEntity s, string enchantId)
        {
            var enchant = Cards.FromId(enchantId);
            foreach (var minion in c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>())
                .Concat(c.BoardZone.Interactable).ToArray())
                Generic.AddEnchantmentBlock(g, enchant, (IPlayable)s, minion);
        }

        private static void BuffHandMinions(Game g, Controller c, IEntity s, string enchantId)
        {
            var enchant = Cards.FromId(enchantId);
            foreach (var minion in c.HandZone.OfType<Minion>().ToArray())
                Generic.AddEnchantmentBlock(g, enchant, (IPlayable)s, minion);
        }

        private static void TwistedFrostwingDeathrattle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self) || c.BoardZone.IsFull) return;
            int attack = self.AttackDamage;
            var token = (Minion)Entity.FromCard(c, Cards.FromId("YOG_506t"),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = self.Id });
            token.AttackDamage = attack;
            token.BaseHealth = attack;
            token.Health = attack;
            Generic.SummonBlock(g, token, -1, s);
        }

        private static void VoidScriptureCast(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Playable chosen) || chosen.Zone != c.HandZone) return;
            if (c.RemainingMana < chosen.Cost) return;
            var enemies = c.Opponent.BoardZone.Interactable.Cast<ICharacter>().Append(c.Opponent.Hero)
                .Where(e => !e.IsDead).ToArray();
            if (enemies.Length == 0) return;
            var spell = (Spell)Entity.FromCard(c, chosen.Card,
                new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.CastAutomaticSpell(c, g, spell, enemies[g.Random.Next(enemies.Length)], 0);
        }

        private static void TwilightTorrent(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is ICharacter target) || target.IsDead) return;
            if (target.Controller == c)
                new HealTask(6, EntityType.TARGET).Process(g, c, s, target, new TaskStack());
            else
                new DamageTask(3, EntityType.TARGET, spellDmg: true).Process(g, c, s, target, new TaskStack());
        }

        private static void KeepersStrength(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead || target.Controller != c) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_509e"), (IPlayable)s, target);
            int attack = target.AttackDamage;
            var others = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != target && !m.IsDead && !m.Untouchable).ToArray();
            foreach (var other in others)
            {
                if (other.IsDead) continue;
                Generic.DamageCharFunc((IPlayable)s, other, attack, false);
            }
        }

        private static void AlarmedSecuritybot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var miners = c.DeckZone.OfType<Minion>().ToArray();
            if (miners.Length == 0) return;
            if (miners.Length > 1) g.OnRandomHappened(true);
            var pick = miners.Length == 1 ? miners[0] : miners[g.Random.Next(miners.Length)];
            var drawn = Generic.Draw(c, pick);
            if (drawn == null || drawn.Zone != c.HandZone) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_510e"), (IPlayable)s, drawn);
            Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_510e2"), (IPlayable)s, drawn);
        }

        private static void RunesOfDarkness(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Playable weapon) || weapon.Zone != c.HandZone) return;
            if (!CorpseRules.TrySpend(c, 3)) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_511e"), (IPlayable)s, weapon);
        }

        private static void GrimewalkerPoison(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var summoned = t as Minion ?? g.CurrentEventData?.EventSource as Minion;
            if (summoned == null || summoned.IsDead || summoned.Controller != c) return;
            ComplexTask.Poisonous(EntityType.TARGET).Process(g, c, s, summoned, new TaskStack());
        }

        private static void SinisterSoulcage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead || target.Controller != c) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_513e"), (IPlayable)s, target);
            if (!CorpseRules.TrySpend(c, 5)) return;
            new SummonCopyTask(EntityType.TARGET).Process(g, c, s, target, new TaskStack());
        }

        private static void YoggUnleashed(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // Closest-correct: one random Titan ability, then two random spells (see header).
            int ability = g.Random.Next(3);
            g.OnRandomHappened(true);
            switch (ability)
            {
                case 0: // Reign of Chaos - take control of an enemy minion.
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length != 0)
                        new ControlTask(EntityType.TARGET).Process(g, c, s,
                            enemies[g.Random.Next(enemies.Length)], new TaskStack());
                    break;
                case 1: // Induce Insanity - each enemy minion attacks a random enemy minion.
                    foreach (var attacker in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    {
                        if (attacker.IsDead || attacker.Zone != c.Opponent.BoardZone) continue;
                        var defenders = c.Opponent.BoardZone.Interactable.Where(m => m != attacker && !m.IsDead).ToArray();
                        if (defenders.Length == 0) continue;
                        g.OnRandomHappened(true);
                        BlackTemple.BlackTempleCards.ForceAttack(g, attacker, defenders[g.Random.Next(defenders.Length)]);
                        g.DeathProcessingAndAuraUpdate();
                    }
                    break;
                default: // Tentacle Swarm - fill your hand with Chaotic Tendrils.
                    while (!c.HandZone.IsFull)
                        Generic.DrawCard(c, Cards.FromId(Tendril));
                    break;
            }
            for (int i = 0; i < 2 && g.State == State.RUNNING; i++)
            {
                new CastRandomSpellTask().Process(g, c, s, null, new TaskStack());
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void SoulburnerVaria(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            c.Opponent.Hero.TakeDamage((IPlayable)s, 2);
            var shadows = Cards.All.Where(card => card.Type == CardType.SPELL && card.Class == CardClass.PRIEST
                && card[GameTag.SPELL_SCHOOL] == 6).ToArray();
            if (shadows.Length == 0) return;
            g.OnRandomHappened(true);
            Generic.DrawCard(c, shadows[g.Random.Next(shadows.Length)]);
        }

        private static void TentacleGrip(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is ICharacter target && !target.IsDead)
                Generic.DamageCharFunc((IPlayable)s, target, 3, true);
            if (c.IsComboActive)
                new AddCardTo(Tendril, EntityType.HAND).Process(g, c, s, t, new TaskStack());
        }

        private static void TinyWorldbreaker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            bool anotherMech = c.BoardZone.Any(m => m != self && !m.IsDead && !m.Untouchable && m.IsRace(Race.MECHANICAL));
            if (!anotherMech || !(t is ICharacter target) || target.IsDead) return;
            Generic.DamageCharFunc((IPlayable)s, target, 4, false);
        }

        private static void BattlewornFaceless(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion chosen) || chosen.IsDead || chosen.Damage <= 0) return;
            if (!(s is Minion self) || self.Zone != c.BoardZone) return;
            var changed = Generic.ChangeEntityBlock(c, self, chosen.Card, true);
            if (changed is Minion result)
            {
                result.AttackDamage = chosen.AttackDamage;
                result.BaseHealth = chosen.Health;
            }
        }

        private static void ForbiddenAttack(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int mana = c.RemainingMana;
            c.UsedMana = c.BaseMana + c.TemporaryMana - c.OverloadLocked;
            if (mana > 0)
                Generic.AddEnchantmentBlock(g, Cards.FromId("YOG_529e"), (IPlayable)s, c.Hero, mana);
        }

        private static void ForbiddenArmor(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int mana = c.RemainingMana;
            c.UsedMana = c.BaseMana + c.TemporaryMana - c.OverloadLocked;
            if (mana > 0)
                new ArmorTask(mana * 2).Process(g, c, s, null, new TaskStack());
        }
    }
}
