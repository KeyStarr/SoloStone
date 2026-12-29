using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Murder at Castle Nathria "Maw" (MAW) Wild cards. These 35 collectibles are scripted here as Wild effect modules so
    /// they never enter the Standard corpus. Several mechanics (Infuse, the Accusation cycle, the Maw courtroom keywords)
    /// reuse engine primitives where they exist. A handful of effects are modelled closest-correct because the engine has
    /// no first-class support for them; each such card carries a note explaining the deviation:
    ///   - MAW_006 Objection! resolves after the minion has entered play (the engine has no pre-Battlecry minion counter).
    ///   - MAW_011 Nathanos triggers a random friendly Deathrattle death instead of a Deathrattle-only Discover, and does
    ///     not permanently graft the Deathrattle onto his body.
    ///   - MAW_014 Prosecutor Mel'tranix locks the middle cards of the opponent's current hand (new draws are not locked).
    ///   - MAW_021 Clear Conscience grants a permanent Elusive instead of an opponent-turn-only one.
    ///   - MAW_031 Afterlife Attendant's "Infuse while in your deck" extension is not modelled (Infuse still works in hand).
    /// Infuse itself is implemented per-card: while the card is in hand, friendly deaths of the right tribe advance a
    /// private counter, and reaching the threshold transforms the card in hand into its infused printing (the card data's
    /// related printings, e.g. MAW_003t).
    /// </summary>
    internal static class MawCards
    {
        // Private per-entity Infuse progress counter, kept outside the native tag range so it survives hand shuffles.
        private const GameTag InfuseCount = (GameTag)32260;

        /// <summary>The 35 collectible MAW cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "MAW_000", "MAW_001", "MAW_002", "MAW_003", "MAW_004", "MAW_005", "MAW_006", "MAW_008",
            "MAW_009", "MAW_010", "MAW_011", "MAW_012", "MAW_013", "MAW_014", "MAW_015", "MAW_016",
            "MAW_017", "MAW_018", "MAW_019", "MAW_020", "MAW_021", "MAW_022", "MAW_023", "MAW_024",
            "MAW_025", "MAW_026", "MAW_027", "MAW_028", "MAW_029", "MAW_030", "MAW_031", "MAW_032",
            "MAW_033", "MAW_034", "MAW_101"
        };

        /// <summary>Collectible MAW cards that are deliberately not implemented/admitted (none).</summary>
        internal static readonly string[] DeferredIds = { };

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

            void Enchant(Card card, params IEffect[] effects) =>
                card.Power = new Power { Enchant = new Enchant(effects) };

            // ================= Enchantments / tokens =================

            // Arson Accusation's mark on the accused minion.
            Register(79610, "MAW_001e2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.ALL,
                    Condition = new SelfCondition(p => p is Enchantment e && e.Target is Minion m && !m.IsDead
                        && p.Game.CurrentEventData?.EventSource is Hero h
                        && h.Controller.Id == e[GameTag.TAG_SCRIPT_DATA_NUM_1]),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment e && e.Target is Minion m && !m.IsDead) m.Destroy();
                    })
                }
            });

            // Habeas Corpse: dies at the end of the turn.
            Register(79541, "MAW_002e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    RemoveAfterTriggered = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment e && e.Target is Minion m && !m.IsDead) m.Destroy();
                    })
                }
            });

            // Infused Totemic Evidence: summon all four basic Totems.
            Register(79545, "MAW_003t", card => Spell(card, new CustomTask(SummonAllBasicTotems)));

            // Framed: Casts When Drawn. Overload: (2).
            Register(86229, "MAW_005t", card =>
            {
                card.Tags[GameTag.OVERLOAD] = 2;
                card.Power = new Power
                {
                    PowerTask = new CustomTask(OverloadTwo),
                    TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        OverloadTwo(g, c, s, t, stack);
                        if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                        if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                    })
                };
            });

            // Maw Bound: +2/+2 (Shadehound's Infuse buff).
            Register(79553, "MAW_009e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));
            // Infused Shadehound: Rush is a printed tag on MAW_009t; it keeps the attack trigger.
            Register(79554, "MAW_009t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask(ShadehoundAttack)
                }
            });

            // Infused All Fel Breaks Loose: summon three friendly Demons that died this game.
            Register(79595, "MAW_012t", card => Spell(card,
                ComplexTask.SummonRandomMinionThatDied(race: Race.DEMON, amount: 3)));

            // Literally Unplayable: the hand-lock marker used by Mel'tranix (expires at the owner's turn end).
            Register(86230, "MAW_014e2", card => card.Power = new Power { Trigger = PlayLockRules.Expiry() });

            // Jury Summons: +1/+1.
            Register(79601, "MAW_015e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));

            // Class Action: set stats to 1/1.
            Register(79936, "MAW_017e", card => Enchant(card, Effects.SetAttackHealth(1)));

            // Murder Trial's mark.
            Register(79611, "MAW_019e2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.ALL,
                    Condition = new SelfCondition(p => p is Enchantment e && e.Target is Minion accused && !accused.IsDead
                        && p.Game.CurrentEventData?.EventSource is Minion dead
                        && dead.Id != accused.Id
                        && dead.Controller.Id != e[GameTag.TAG_SCRIPT_DATA_NUM_1]),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment e && e.Target is Minion m && !m.IsDead) m.Destroy();
                    })
                }
            });

            // Cleared Conscience: +2/+3 and Elusive (closest-correct: permanent, not opponent-turn-only).
            Register(79740, "MAW_021e", card => Enchant(card,
                Effects.Attack_N(2), Effects.Health_N(3),
                new Effect(GameTag.CANT_BE_TARGETED_BY_SPELLS, EffectOperator.SET, 1),
                new Effect(GameTag.CANT_BE_TARGETED_BY_HERO_POWERS, EffectOperator.SET, 1)));

            // Theft Trial's mark.
            Register(79747, "MAW_023e2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.ALL,
                    Condition = new SelfCondition(p => p is Enchantment e && e.Target is Minion accused && !accused.IsDead
                        && p.Game.CurrentEventData?.EventSource is IPlayable played
                        && played.Controller.Id == e[GameTag.TAG_SCRIPT_DATA_NUM_1]
                        && PayloadRules.HeldOpponentCopy(played)),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment e && e.Target is Minion m && !m.IsDead) m.Destroy();
                    })
                }
            });

            // Maw Rules: draw an extra card at the start of your turn.
            Register(84987, "MAW_024e2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.ALL,
                    Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller),
                    SingleTask = new DrawTask(1)
                }
            });

            // Attorney-at-Maw's Choose One modes.
            Register(79758, "MAW_025a", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new SilenceTask(EntityType.TARGET) };
            });
            Register(79759, "MAW_025b", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("MAW_025e", EntityType.TARGET) };
            });
            // Proven Innocent: Immune this turn.
            Register(79761, "MAW_025e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Immune) { IsOneTurnEffect = true } });

            // Doing Time: the Dormant condition marker for Incarceration.
            Register(77489, "MAW_026e", card => card.Power = new Power());

            // This Man Is Charged! : +4/+4.
            Register(86899, "MAW_028e2", card => Enchant(card, Effects.Attack_N(4), Effects.Health_N(4)));

            // Sharpened: +1/+1 on a weapon.
            Register(86221, "MAW_029e2", card => Enchant(card,
                Effects.Attack_N(1), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));

            // Torghast Custodian keyword grants.
            Register(86515, "MAW_030e2", card => Enchant(card, Effects.Rush));
            Register(86516, "MAW_030e3", card => Enchant(card, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1)));
            Register(86517, "MAW_030e4", card => Enchant(card, Effects.Windfury));

            // Infused Sylvanas: take control of an enemy minion.
            Register(79781, "MAW_033t", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new ControlTask(EntityType.TARGET) };
            });

            // Mawsworn: The Jailer is Immune.
            Register(79993, "MAW_034e", card => Enchant(card, Effects.Immune));

            // ================= Warlock =================

            // Imp-oster: Battlecry: Choose a friendly Imp. Transform into a copy of it.
            Register(79537, "MAW_000", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.SourceTargetingPredicate = (IPlayable source, ICharacter victim) => victim is Minion m && IsImp(m);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion chosen) || chosen.IsDead || !(s is Minion self) || self.Zone != c.BoardZone) return;
                        if (!IsImp(chosen)) return;
                        var changed = Generic.ChangeEntityBlock(c, self, chosen.Card, true);
                        if (changed is Minion result)
                        {
                            result.AttackDamage = chosen.AttackDamage;
                            result.BaseHealth = chosen.Health;
                        }
                    })
                };
            });

            // Arson Accusation: Choose a minion. Destroy it after your hero takes damage.
            Register(79538, "MAW_001", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion m && !m.IsDead)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_001e2"), (IPlayable)s, m, c.Id);
                }));
            });

            // Habeas Corpses: Discover a friendly minion to resurrect, give it Rush; it dies at the end of the turn.
            Register(79540, "MAW_002", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    PowerTask = new DiscoverTask(DiscoverType.DIED_THIS_GAME, new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion revived) || revived.Zone != c.BoardZone || revived.IsDead) return;
                        Effects.Rush.ApplyTo(revived);
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_002e"), (IPlayable)s, revived);
                    }))
                };
            });

            // Totemic Evidence: Choose a basic Totem and summon it. Infuse (4 Totems): Summon all 4 instead.
            Register(79542, "MAW_003", card => card.Power = new Power
            {
                PowerTask = new DiscoverTask(DiscoverType.BASIC_TOTEM, 4),
                Trigger = InfuseTrigger("MAW_003t", 4, Race.TOTEM)
            });

            // Soul Seeker: Battlecry: Swap this with a random minion from your opponent's deck.
            Register(79546, "MAW_004", card => Spell(card, new CustomTask(SoulSeeker)));

            // Framester: Battlecry: Shuffle 3 'Framed' into the opponent's deck. When drawn, they Overload for (2).
            Register(77033, "MAW_005", card => Spell(card, new AddCardTo("MAW_005t", EntityType.OP_DECK, 3)));

            // Objection!: Secret: When your opponent plays a minion, Counter it. (closest-correct: resolves after play)
            Register(79548, "MAW_006", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion played && !played.IsDead) played.Destroy();
                    }))
                }
            });

            // ================= Hunter =================

            // Shadehound: Whenever this attacks, give your other Beasts +2/+2. Infuse (3 Beasts): Gain Rush.
            Register(79552, "MAW_009", card => card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask(ShadehoundAttack)
                    },
                    InfuseTrigger("MAW_009t", 3, Race.BEAST))
            });

            // Motion Denied: Secret: After your opponent plays three cards in a turn, deal 6 damage to the enemy hero.
            Register(79555, "MAW_010", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    OwnerCondition = new SelfCondition(p => p.Controller.Opponent.NumCardsPlayedThisTurn >= 3),
                    SingleTask = ComplexTask.Secret(new DamageTask(6, EntityType.OP_HERO, spellDmg: true))
                }
            });

            // Defense Attorney Nathanos: Battlecry: Discover a friendly Deathrattle minion that died this game. Gain its
            // Deathrattle and then trigger it. (closest-correct: a random Deathrattle death is triggered, not grafted)
            Register(79556, "MAW_011", card => card.Power = new Power
                { PowerTask = new CustomTask(DefenseAttorneyNathanos) });

            // ================= Demon Hunter =================

            // Sightless Magistrate: Battlecry: Both players draw until they have 5 cards.
            Register(79549, "MAW_008", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                DrawUntil(g, c, 5);
                DrawUntil(g, c.Opponent, 5);
            })));

            // All Fel Breaks Loose: Summon a friendly Demon that died this game. Infuse (3 Demons): Summon three instead.
            Register(79593, "MAW_012", card => card.Power = new Power
            {
                PowerTask = ComplexTask.SummonRandomMinionThatDied(race: Race.DEMON, amount: 1),
                Trigger = InfuseTrigger("MAW_012t", 3, Race.DEMON)
            });

            // Life Sentence: Remove a minion from the game.
            Register(79596, "MAW_013", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion m && !m.IsDead) Generic.RemoveMinionFromGame(m);
                }));
            });

            // Prosecutor Mel'tranix: Battlecry: Your opponent can only play their left- and right-most cards next turn.
            Register(79598, "MAW_014", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                var hand = c.Opponent.HandZone;
                int count = hand.Count;
                if (count <= 2) return;
                for (int i = 1; i < count - 1; i++)
                    PlayLockRules.LockHand(hand[i], (IPlayable)s, "MAW_014e2");
                PlayLockRules.PublishHand(c.Opponent);
            })));

            // ================= Paladin =================

            // Jury Duty: Summon two Silver Hand Recruits. Give your Silver Hand Recruits +1/+1.
            Register(78145, "MAW_015", card => Spell(card, ComplexTask.Create(
                new SummonTask("CS2_101t", 2),
                new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var recruit in c.BoardZone.Interactable
                        .Where(m => m.Card.Id == "CS2_101t" && !m.IsDead).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_015e"), (IPlayable)s, recruit);
                }))));

            // Order in the Court: Reorder your deck from highest Cost to lowest. Draw a card.
            Register(78144, "MAW_016", card => Spell(card, ComplexTask.Create(
                new CustomTask(ReorderDeck),
                new DrawTask(1))));

            // Class Action Lawyer: Battlecry: If your deck has no Neutral cards, set a minion's stats to 1/1.
            Register(79602, "MAW_017", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.DeckZone.Any(p => p.Card.Class == CardClass.NEUTRAL)) return;
                    if (t is Minion m && !m.IsDead)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_017e"), (IPlayable)s, m);
                }));
            });

            // ================= Rogue =================

            // Perjury: Secret: When your turn starts, Discover and cast a Secret from another class.
            Register(79607, "MAW_018", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.ALL,
                    OwnerCondition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller),
                    SingleTask = ComplexTask.Secret(new DiscoverTask(CardType.SPELL, CardClass.ANOTHER_CLASS,
                        tagValueCriteria: (GameTag.SECRET, RelaSign.EQ, 1), choiceAction: ChoiceAction.CAST))
                }
            });

            // Murder Accusation: Choose a minion. Destroy it after another enemy minion dies.
            Register(79608, "MAW_019", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion m && !m.IsDead)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_019e2"), (IPlayable)s, m, c.Id);
                }));
            });

            // Scribbling Stenographer: Rush. Costs (1) less for each card you've played this turn.
            Register(79612, "MAW_020", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller.NumCardsPlayedThisTurn, EffectOperator.SUB)
            });

            // ================= Priest =================

            // Clear Conscience: Give a friendly minion +2/+3 and "Elusive on your opponent's turn."
            Register(79739, "MAW_021", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                Spell(card, new AddEnchantmentTask("MAW_021e", EntityType.TARGET));
            });

            // Incriminating Psychic: Taunt. Deathrattle: Copy two random cards from your opponent's hand.
            Register(79742, "MAW_022", card => card.Power = new Power
                { DeathrattleTask = new CustomTask(CopyTwoOpponentCards) });

            // Theft Accusation: Choose a minion. Destroy it after you play a card copied from the opponent.
            Register(79745, "MAW_023", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion m && !m.IsDead)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_023e2"), (IPlayable)s, m, c.Id);
                }));
            });

            // ================= Druid =================

            // Dew Process: For the rest of the game, players draw an extra card at the start of their turn.
            Register(79748, "MAW_024", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var hero in new[] { c.Hero, c.Opponent.Hero })
                    Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_024e2"), (IPlayable)s, hero);
            })));

            // Attorney-at-Maw: Choose One - Silence a minion; or Give a minion Immune this turn.
            ChooseOneOptions.Overrides["MAW_025"] = new[] { "MAW_025a", "MAW_025b" };
            Register(79757, "MAW_025", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power();
            });

            // Incarceration: Choose a minion. It goes Dormant for 3 turns.
            Register(77488, "MAW_026", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion m && !m.IsDead) DormantRules.Make(m, 3, "MAW_026e", (IEntity)s);
                }));
            });

            // ================= Warrior =================

            // Call to the Stand: Your opponent summons a random minion from their hand.
            Register(79770, "MAW_027", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                var minions = c.Opponent.HandZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) return;
                if (minions.Length > 1) g.OnRandomHappened(true);
                var pick = minions[g.Random.Next(minions.Length)];
                c.Opponent.HandZone.Remove(pick);
                Generic.SummonBlock(g, pick, -1, s);
            })));

            // Mawsworn Bailiff: Taunt. Battlecry: If you have 4 or more Armor, gain +4/+4.
            Register(79771, "MAW_028", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Hero.Armor >= 4 && s is Minion self)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_028e2"), (IPlayable)s, self);
                })
            });

            // Weapons Expert: Battlecry: If you have a weapon equipped, give it +1/+1. Otherwise, draw a weapon.
            Register(79772, "MAW_029", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.Hero.Weapon is Weapon weapon)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_029e2"), (IPlayable)s, weapon);
                else
                    ComplexTask.DrawFromDeck(1, SelfCondition.IsWeapon).Process(g, c, s, t, stack);
            })));

            // ================= Shaman =================

            // Torghast Custodian: Battlecry: For each enemy minion, randomly gain Rush, Divine Shield, or Windfury.
            Register(79774, "MAW_030", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int enemies = c.Opponent.BoardZone.CountInteractable();
                    string[] modes = { "MAW_030e2", "MAW_030e3", "MAW_030e4" };
                    for (int i = 0; i < enemies; i++)
                    {
                        if (!(s is Minion self) || self.IsDead) break;
                        g.OnRandomHappened(true);
                        var mode = modes[g.Random.Next(modes.Length)];
                        Generic.AddEnchantmentBlock(g, Cards.FromId(mode), (IPlayable)s, self);
                    }
                })
            });

            // ================= Neutral =================

            // Afterlife Attendant: Your Infuse cards also Infuse while in your deck. (closest-correct: not modelled)
            Register(79778, "MAW_031", card => card.Power = new Power());

            // Tight-Lipped Witness: Secrets can't be revealed. (board state is consulted from the shared Wild hook)
            Register(79779, "MAW_032", card => card.Power = new Power());

            // Sylvanas, the Accused: Battlecry: Destroy an enemy minion. Infuse (3): Take control of it instead.
            Register(79780, "MAW_033", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new DestroyTask(EntityType.TARGET),
                    Trigger = InfuseTrigger("MAW_033t", 3, null)
                };
            });

            // The Jailer: Battlecry: Destroy your deck. This minion gains Immune.
            Register(79782, "MAW_034", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var deckCard in c.DeckZone.ToArray())
                    {
                        c.DeckZone.Remove(deckCard);
                        c.GraveyardZone.Add(deckCard);
                    }
                    if (s is Minion self)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_034e"), (IPlayable)s, self);
                })
            });

            // ================= Mage =================

            // Contract Conjurer: Costs (3) less for each Secret you control.
            Register(84351, "MAW_101", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => 3 * p.Controller.SecretZone.Count, EffectOperator.SUB)
            });

            // Suppress Secret reveal while a Tight-Lipped Witness is on the battlefield (both sides).
            WildEffectHooks.SecretsSuppressed = game =>
                game.Player1.BoardZone.Any(m => m.Card.Id == "MAW_032" && !m.IsSilenced && !m.IsDead)
                || game.Player2.BoardZone.Any(m => m.Card.Id == "MAW_032" && !m.IsSilenced && !m.IsDead);
        }

        // ---- Infuse wiring ----

        private static Trigger InfuseTrigger(string infusedId, int threshold, Race? race) => new Trigger(TriggerType.DEATH)
        {
            TriggerActivation = TriggerActivation.HAND,
            TriggerSource = TriggerSource.FRIENDLY,
            SingleTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (!(s is Minion self) || self.Zone != c.HandZone) return;
                var dead = (t as Minion) ?? (g.CurrentEventData?.EventSource as Minion);
                if (dead == null || dead.Id == self.Id) return;
                if (race.HasValue && !dead.IsRace(race.Value)) return;
                int count = self[InfuseCount] + 1;
                self[InfuseCount] = count;
                if (count < threshold) return;
                var infused = Cards.FromId(infusedId);
                if (infused == null || self.Card.Id == infusedId) return;
                using var handBuff = g.History ? g.PowerHistory.HandBuff(self) : null;
                Generic.ChangeEntityBlock(c, self, infused, false);
            })
        };

        // ---- shared effect bodies ----

        private static bool IsImp(Minion minion) =>
            minion?.Card?.Name != null
            && minion.Card.Name.IndexOf("Imp", StringComparison.OrdinalIgnoreCase) >= 0;

        private static void SummonAllBasicTotems(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var totem in Cards.BasicTotems)
            {
                if (c.BoardZone.IsFull) return;
                new SummonTask(totem.Id).Process(g, c, s, null, new TaskStack());
            }
        }

        private static void OverloadTwo(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            Generic.OverloadBlock(c, (IPlayable)s, g.History);

        private static void ShadehoundAttack(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            foreach (var beast in c.BoardZone.Interactable
                .Where(m => m != self && !m.IsDead && m.IsRace(Race.BEAST)).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("MAW_009e"), (IPlayable)s, beast);
        }

        private static void SoulSeeker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var opponent = c.Opponent;
            var minions = opponent.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            if (minions.Length > 1) g.OnRandomHappened(true);
            var pick = minions[g.Random.Next(minions.Length)];
            // This minion (already in play) is shuffled into the opponent's deck; their minion takes its place.
            if (s is Minion self && self.Zone == c.BoardZone)
                Generic.ShuffleIntoDeck(opponent, self, (IPlayable)s);
            opponent.DeckZone.Remove(pick);
            Generic.SummonBlock(g, pick, -1, s);
        }

        private static void DrawUntil(Game g, Controller owner, int target)
        {
            while (owner.HandZone.Count < target && !owner.DeckZone.IsEmpty && !owner.HandZone.IsFull
                && !owner.Hero.IsDead && g.State == State.RUNNING)
                Generic.Draw(owner);
        }

        private static void ReorderDeck(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            List<IPlayable> deck = c.DeckZone.ToList();
            if (deck.Count < 2) return;
            if (deck.GroupBy(playable => playable.Cost).Any(group => group.Count() > 1))
            {
                deck.Shuffle(g.Random);
                g.OnRandomHappened(true);
            }
            IPlayable[] ordered = deck.OrderBy(playable => playable.Cost).ToArray();
            for (int i = 0; i < ordered.Length; i++) c.DeckZone.SetEntity(i, ordered[i]);
        }

        private static void DefenseAttorneyNathanos(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var death = g.HistoryFacts.Query.FriendlyDeathrattles(c.Id).LastOrDefault();
            if (death == null || !death.DefinitionKnown) return;
            var definition = death.Definition.ReadDefinition();
            var temp = (Minion)Entity.FromCard(c, definition,
                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }, c.SetasideZone);
            new ActivateDeathrattleTask(EntityType.TARGET).Process(g, c, s, temp, new TaskStack());
            if (temp.Zone == c.SetasideZone) c.SetasideZone.Remove(temp);
        }

        private static void CopyTwoOpponentCards(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var cards = c.Opponent.HandZone.ToArray();
            if (cards.Length == 0) return;
            int count = Math.Min(2, cards.Length);
            if (cards.Length > count) g.OnRandomHappened(true);
            var picks = cards.Length == count ? cards : cards.ChooseNElements(count, g.Random);
            foreach (var card in picks)
            {
                if (c.HandZone.IsFull) break;
                Generic.AddHandPhase(c, Entity.FromCard(c, card.Card));
            }
        }
    }
}
