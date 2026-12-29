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

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Festival of Legends / Battle of the Bands (JAM, set 1809) Wild cards. The 34 collectibles here are scripted as
    /// Wild effect modules so they never enter the Standard corpus. The "Remixed" instruments carry their changing
    /// effect in hand via a stored form tag that rerolls each turn and is revealed (transformed into) when played, the
    /// same idiom the engine uses for other changing-in-hand cards. A few intricate minigames (notably Elite Tauren
    /// Champion's ROCK DUEL) are modelled closest-correct: see the notes on each card.
    /// </summary>
    internal static class JamCards
    {
        // The stored "current printed form" for a changing card lives in the first script-data slot.
        private const GameTag Selected = GameTag.TAG_SCRIPT_DATA_NUM_1;
        private const GameTag RockDamage = GameTag.TAG_SCRIPT_DATA_NUM_1;

        internal static readonly string[] CollectibleIds =
        {
            "JAM_000", "JAM_001", "JAM_002", "JAM_003", "JAM_004", "JAM_009", "JAM_010", "JAM_011",
            "JAM_012", "JAM_013", "JAM_014", "JAM_015", "JAM_016", "JAM_017", "JAM_018", "JAM_019",
            "JAM_020", "JAM_021", "JAM_022", "JAM_023", "JAM_024", "JAM_025", "JAM_026", "JAM_027",
            "JAM_028", "JAM_029", "JAM_030", "JAM_031", "JAM_032", "JAM_033", "JAM_034", "JAM_035",
            "JAM_036", "JAM_037"
        };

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

            void Power(int dbfId, string id, ISimpleTask task) =>
                Register(dbfId, id, card => card.Power = new Power { PowerTask = task });

            // ---- Enchantments ----
            Register(101583, "JAM_009e", card => card.Power = new Power { Enchant = new Enchant(Effects.Rush) });
            Register(96980, "JAM_011e", card => card.Power = new Power { Enchant = new Enchant(Effects.SetAttackHealth(3)) });
            Register(102169, "JAM_013e", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(3)) });
            Register(95416, "JAM_015e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(2)) });
            Register(98426, "JAM_017e", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });
            Register(98374, "JAM_018t3e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(5)) { IsOneTurnEffect = true } });
            Register(94807, "JAM_019e", card => card.Power = new Power { Enchant = new Enchant(Effects.SetCost(1)) });
            Register(98445, "JAM_024e", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });
            Register(95399, "JAM_026e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetCost(0)) { IsOneTurnEffect = true } });
            Register(98628, "JAM_027ae", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(2), Effects.Rush) });
            Register(98629, "JAM_027be", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Health_N(2), Effects.Lifesteal) });
            Register(98418, "JAM_031e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    RemoveAfterTriggered = true,
                    SingleTask = new DestroyTask(EntityType.TARGET)
                }
            });
            Register(95407, "JAM_034e2", card => card.Power = new Power { Enchant = new Enchant(Effects.AddCost(2)) });
            // "Too Loud": the enemy's spells cost (2) more through their next turn (Cult Neophyte's shape).
            Register(95406, "JAM_034e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.OP_HAND, Effects.AddCost(2))
                {
                    Condition = SelfCondition.IsSpell,
                    RemoveTrigger = (TriggerType.TURN_END, SelfCondition.IsOpTurn)
                }
            });

            // ================= NEUTRAL =================

            // JAM_033 Remixed Musician: Rush. Gains an extra effect in hand that changes each turn.
            Changing(register, 95464, "JAM_033", new[] { "JAM_033t", "JAM_033t2", "JAM_033t3", "JAM_033t4" });
            Register(95465, "JAM_033t");
            Register(95466, "JAM_033t2");
            Register(95467, "JAM_033t3");
            Register(95468, "JAM_033t4");

            // JAM_034 Speaker Stomper: Tradeable. Battlecry: Enemy spells cost (2) more next turn.
            Register(95405, "JAM_034", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var tax = Cards.FromId("JAM_034e");
                    var enchantment = Enchantment.GetInstance(c, (IPlayable)s, c.Opponent, tax);
                    g.OneTurnEffectEnchantments.Remove(enchantment);
                    tax.Power.Aura.Activate(enchantment);
                })
            });

            // JAM_035 Grimtotem Buzzkill: Battlecry: Discard a weapon to draw 3 cards.
            Register(95630, "JAM_035", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var weapon = c.HandZone.FirstOrDefault(p => p.Card.Type == CardType.WEAPON);
                    if (weapon == null) return;
                    Generic.DiscardBlock(c, weapon);
                    new DrawTask(3).Process(g, c, s, t, stack);
                })
            });

            // JAM_036 Magatha, Bane of Music: Battlecry: Draw 5 cards. Give any spells drawn to your opponent.
            Register(94822, "JAM_036", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 5 && c.Hero.Health > 0 && g.State == State.RUNNING; i++)
                    {
                        if (c.DeckZone.IsEmpty) break;
                        var drawn = Generic.Draw(c);
                        if (drawn == null || drawn.Zone != c.HandZone || !(drawn is Spell)) continue;
                        if (c.Opponent.HandZone.IsFull) continue;
                        c.HandZone.Remove(drawn);
                        c.SetasideZone.Add(drawn);
                        var copy = Entity.FromCard(c.Opponent, drawn.Card);
                        Generic.AddHandPhase(c.Opponent, copy);
                    }
                })
            });

            // JAM_037 Elite Tauren Champion: Finale: Start a ROCK DUEL! (Molten Pick of ROCK into the opponent's hand.)
            RockDuel(register);

            // ================= MAGE =================

            // JAM_000 Remixed Dispense-o-bot: gains an extra effect in hand that changes each turn.
            Changing(register, 94727, "JAM_000", new[] { "JAM_000t", "JAM_000t2", "JAM_000t3", "JAM_000t4" });
            Power(94728, "JAM_000t", new CustomTask((g, c, s, t, stack) =>
                GiveRandom(g, c, s, RandomCardTask.GetCardList(s, CardType.SPELL, controller: c)
                    .Where(x => x[GameTag.SPELL_SCHOOL] == 3), 2)));                       // two random Frost spells
            Power(94729, "JAM_000t2", new CustomTask((g, c, s, t, stack) =>
                GiveRandom(g, c, s, RandomCardTask.GetCardList(s, CardType.MINION, race: Race.MECHANICAL, controller: c), 2)));
            Power(94730, "JAM_000t3", new AddCardTo("GAME_005", EntityType.HAND, 2));       // two Coins
            Power(94732, "JAM_000t4", new CustomTask((g, c, s, t, stack) =>
                GiveRandom(g, c, s, RandomCardTask.GetCardList(s, CardType.SPELL, CardClass.MAGE, controller: c)
                    .Where(x => x.IsSecret), 2)));                                          // two random Mage Secrets

            // JAM_001 Costumed Singer: At the end of your turn, draw a Secret.
            Register(95336, "JAM_001", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var secrets = c.DeckZone.Where(p => p is Spell && p.Card.IsSecret).ToArray();
                        if (secrets.Length == 0) return;
                        if (secrets.Length > 1) g.OnRandomHappened(true);
                        Generic.Draw(c, secrets[secrets.Length == 1 ? 0 : g.Random.Next(secrets.Length)]);
                    })
                }
            });

            // JAM_002 Star Power: Deal $5 to a random enemy minion. Repeat with 1 less damage.
            Register(96627, "JAM_002", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int dmg = 5; dmg >= 1; dmg--)
                    {
                        var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                        if (enemies.Length == 0) break;
                        if (enemies.Length > 1) g.OnRandomHappened(true);
                        var target = enemies[enemies.Length == 1 ? 0 : g.Random.Next(enemies.Length)];
                        Generic.DamageCharFunc((IPlayable)s, target, dmg, true);
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            });

            // ================= HUNTER =================

            // JAM_003 Hidden Meaning: Secret: When your opponent ends their turn with no Mana, summon a random 3-Cost minion.
            Register(96618, "JAM_003", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.ALL,
                    OwnerCondition = new SelfCondition(secret =>
                        secret.Controller != secret.Game.CurrentPlayer && secret.Game.CurrentPlayer.RemainingMana == 0),
                    SingleTask = ComplexTask.Secret(ComplexTask.Create(
                        new RandomMinionTask(GameTag.COST, 3), new SummonTask()))
                }
            });

            // JAM_004 Hollow Hound: Lifesteal, Rush. Also damages minions next to whomever this attacks.
            Register(94735, "JAM_004", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion hound) || !(g.CurrentEventData?.EventTarget is Minion defender)) return;
                        if (defender.Controller == hound.Controller) return;
                        int dmg = hound.AttackDamage;
                        foreach (var neighbour in defender.GetAdjacentMinions().Where(m => !m.IsDead).ToArray())
                            Generic.DamageCharFunc(hound, neighbour, dmg, false);
                        g.DeathProcessingAndAuraUpdate();
                    })
                }
            });

            // ================= PALADIN =================

            // JAM_009 Dance Floor: Location. Give your minions Rush.
            Register(98411, "JAM_009", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var minion in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_009e"), (IPlayable)s, minion);
                    })
                }
            });

            // JAM_010 Jukebox Totem: At the end of your turn, summon a 1/1 Silver Hand Recruit.
            Register(95345, "JAM_010", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new SummonTask("CS2_101t")
                }
            });

            // ================= SHAMAN =================

            // JAM_011 Horn of the Windlord: Windfury. Whenever your hero attacks a minion, set its stats to 3/3.
            Register(95350, "JAM_011", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion victim && !victim.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_011e"), (IPlayable)s, victim);
                    })
                }
            });

            // JAM_012 Remixed Totemcarver: gains an extra effect in hand that changes each turn.
            Changing(register, 95454, "JAM_012", new[] { "JAM_012t", "JAM_012t2", "JAM_012t3", "JAM_012t4" });
            Power(95455, "JAM_012t", new SummonTask("ETC_105"));     // Stereo Totem 0/3
            Power(95826, "JAM_012t2", new SummonTask("EX1_575"));    // Mana Tide Totem 0/3
            Power(95827, "JAM_012t3", new SummonTask("EX1_565"));    // Flametongue Totem 0/3
            Power(95828, "JAM_012t4", new SummonTask("JAM_010"));    // Jukebox Totem 0/4

            // ================= WARRIOR =================

            // JAM_013 Jam Session: Give a friendly minion +3/+3. Deal $1 damage to all other minions. Overload (1).
            Register(96628, "JAM_013", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_013e"), (IPlayable)s, m);
                        foreach (var other in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                            .Where(x => x != m && !x.IsDead).ToArray())
                            Generic.DamageCharFunc((IPlayable)s, other, 1, false);
                        g.DeathProcessingAndAuraUpdate();
                    })
                };
            });

            // JAM_014 Backstage Bouncer: Taunt. Battlecry: Transform a friendly minion into a copy of this.
            Register(94821, "JAM_014", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion friendly && friendly != s && friendly.Zone == c.BoardZone)
                            Generic.ChangeEntityBlock(c, friendly, Cards.FromId("JAM_014"), true);
                    })
                };
            });

            // JAM_015 Remixed Tuning Fork: gains an extra effect in hand that changes each turn.
            Changing(register, 95408, "JAM_015", new[] { "JAM_015t", "JAM_015t2", "JAM_015t3", "JAM_015t4" });
            Power(95409, "JAM_015t", new CustomTask((g, c, s, t, stack) =>
                Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_015e"), (IPlayable)s, s)));        // Gain +2 Attack
            Power(95410, "JAM_015t2", new ArmorTask(5));                                             // Gain 5 Armor
            Register(95411, "JAM_015t3", card => card.Power = new Power                          // also damages neighbours of the attacked minion
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(g.CurrentEventData?.EventTarget is Minion defender)) return;
                        int dmg = c.Hero.AttackDamage;
                        foreach (var n in defender.GetAdjacentMinions().Where(m => !m.IsDead).ToArray())
                            Generic.DamageCharFunc(c.Hero, n, dmg, false);
                        g.DeathProcessingAndAuraUpdate();
                    })
                }
            });
            Power(95412, "JAM_015t4", new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.TAUNT, RelaSign.EQ, 1)));                                 // Discover a Taunt minion

            // JAM_016 Abyssal Bassist: Taunt, Lifesteal. Costs (2) less for each weapon equipped this game.
            Register(94819, "JAM_016", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => 2 * p.Controller.PlayHistory
                    .Count(e => e.SourceCard != null && e.SourceCard.Type == CardType.WEAPON), EffectOperator.SUB)
            });

            // JAM_017 Through Fel and Flames: Give a minion Rush. Finale: And +1/+1.
            Register(94820, "JAM_017", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        Effects.Rush.ApplyTo(m);
                        if (c.RemainingMana == 0) // Finale
                            Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_017e"), (IPlayable)s, m);
                    })
                };
            });

            // JAM_018 Remixed Rhapsody: Deal $3 damage to all minions. Gains an extra effect in hand that changes each turn.
            Changing(register, 95856, "JAM_018", new[] { "JAM_018t", "JAM_018t2", "JAM_018t3", "JAM_018t4" });
            Power(95857, "JAM_018t", ComplexTask.Create(
                new DamageTask(3, EntityType.ALLMINIONS, spellDmg: true), new DrawTask(3)));        // + Draw 3
            Power(95860, "JAM_018t2", ComplexTask.Create(
                new DamageTask(3, EntityType.ALLMINIONS, spellDmg: true),
                new DamageTask(3, EntityType.ALLMINIONS, spellDmg: true)));                         // twice
            Power(95861, "JAM_018t3", ComplexTask.Create(
                new DamageTask(3, EntityType.ALLMINIONS, spellDmg: true),
                new AddEnchantmentTask("JAM_018t3e", EntityType.HERO)));                            // hero +5 Attack this turn
            Power(95862, "JAM_018t4", ComplexTask.Create(
                new DamageTask(3, EntityType.ALLMINIONS, spellDmg: true),
                new SummonTask("JAM_018t5")));                                                      // summon 5/5 Demon
            Register(95863, "JAM_018t5");

            // ================= ROGUE =================

            // JAM_019 Rhythmdancer Risa: Rush. After your hero attacks, return this to hand and set its Cost to (1).
            Register(94802, "JAM_019", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion risa) || risa.Zone != c.BoardZone) return;
                        if (Generic.ReturnToHandBlock(c, risa) && risa.Zone == c.HandZone)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_019e"), (IPlayable)s, (IPlayable)s);
                    })
                }
            });

            // JAM_020 Tough Crowd: Outcast: Return a minion to its owner's hand.
            Register(95374, "JAM_020", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!OutcastRules.PlayedFromEdge((IPlayable)s)) return;
                        if (t is Minion m && m.Zone == m.Controller.BoardZone)
                            Generic.ReturnToHandBlock(m.Controller, m);
                    })
                };
            });

            // JAM_021 One Hit Wonder: Rush. Combo: Gain Poisonous.
            Register(95377, "JAM_021", card => card.Power = new Power
            {
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                    new Effect(GameTag.POISONOUS, EffectOperator.SET, 1).ApplyTo(s))
            });

            // ================= PRIEST =================

            // JAM_022 Deafen: Silence a minion. Combo: Also deal $2 damage to it.
            Register(98377, "JAM_022", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new SilenceTask(EntityType.TARGET),
                    ComboTask = ComplexTask.Create(new SilenceTask(EntityType.TARGET),
                        new DamageTask(2, EntityType.TARGET, spellDmg: true))
                };
            });

            // JAM_023 Plagiarizarrr: Battlecry: Get a copy of the top card of your opponent's deck.
            Register(95825, "JAM_023", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var deck = c.Opponent.DeckZone;
                    if (deck.IsEmpty) return;
                    var top = deck.TopCard;
                    if (top == null) return;
                    Generic.DrawCard(c, top.Card);
                })
            });

            // JAM_024 Ambient Lightspawn: Finale and Overheal: Give another random friendly minion +2/+2.
            Register(97579, "JAM_024", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.RemainingMana == 0) BuffAnotherFriendly(g, c, s);
                }),
                Trigger = new Trigger(TriggerType.HEAL_INTENT)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p =>
                    {
                        var e = p.Game.CurrentEventData;
                        return e != null && p is Character ch && e.EventNumber > ch.Damage;
                    }),
                    SingleTask = new CustomTask((g, c, s, t, stack) => BuffAnotherFriendly(g, c, s))
                }
            });

            // JAM_025 Funnel Cake: Restore #3 Health to a minion and its neighbors. For each Overhealed, refresh a Mana Crystal.
            Register(95394, "JAM_025", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        var targets = new List<ICharacter> { m };
                        targets.AddRange(m.GetAdjacentMinions());
                        int overhealed = targets.Count(x => x.Damage < 3);
                        HealingRules.Heal((IPlayable)s, targets.Where(x => !x.IsDead).ToArray(), 3);
                        if (overhealed > 0) c.UsedMana = Math.Max(0, c.UsedMana - overhealed);
                    })
                };
            });

            // ================= DRUID =================

            // JAM_026 Popular Pixie: Choose One - Refresh your Hero Power; or your next one costs (0).
            Register(95395, "JAM_026", card => card.Power = new Power());
            Power(95400, "JAM_026a", new CustomTask((g, c, s, t, stack) =>
            {
                var power = c.Hero.HeroPower;
                if (power == null) return;
                power.IsExhausted = false;
                power[GameTag.EXHAUSTED] = 0;
            }));
            Power(95403, "JAM_026b", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.Hero.HeroPower != null)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_026e"), (IPlayable)s, c.Hero.HeroPower);
            }));

            // JAM_027 Fanboy: Choose One - Give a friendly minion +2 Attack and Rush; or +2 Health and Lifesteal.
            Register(98413, "JAM_027", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power();
            });
            Register(98414, "JAM_027a", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("JAM_027ae", EntityType.TARGET) };
            });
            Register(98415, "JAM_027b", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("JAM_027be", EntityType.TARGET) };
            });

            // JAM_028 Blood Treant: Costs Health instead of Mana.
            Register(94798, "JAM_028", card => card.HealthCostCondition = _ => true);

            // JAM_029 Doomkin: Battlecry: Take one of your opponent's empty Mana Crystals.
            Register(98382, "JAM_029", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var op = c.Opponent;
                    if (op.BaseMana <= 0) return;
                    op.BaseMana -= 1;
                    if (op.UsedMana > op.BaseMana) op.UsedMana = op.BaseMana;
                    if (c.BaseMana < c[GameTag.MAXRESOURCES]) c.BaseMana += 1;
                })
            });

            // ================= WARLOCK =================

            // JAM_030 Fanottem, Lord of the Opera: Taunt, Lifesteal. This card's Cost equals the cards in your deck.
            Register(95404, "JAM_030", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller.DeckZone.Count, EffectOperator.SET)
            });

            // JAM_031 Reverberations: Summon a copy of a minion. Each one dies after taking damage.
            Register(98417, "JAM_031", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion copyOf) || c.BoardZone.IsFull) return;
                        var copy = Generic.Copy(c, (IPlayable)s, copyOf, Zone.PLAY, preserveBoardMinionState: true);
                        if (copy != null && copy.Zone == c.BoardZone)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_031e"), (IPlayable)s, copy);
                    })
                };
            });

            // JAM_032 Fiddlefire Imp: Battlecry: Add a random Fire Mage and Fire Warlock spell to your hand.
            Register(94852, "JAM_032", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    GiveRandom(g, c, s, RandomCardTask.GetCardList(s, CardType.SPELL, CardClass.MAGE, controller: c)
                        .Where(x => x[GameTag.SPELL_SCHOOL] == 2), 1);
                    GiveRandom(g, c, s, RandomCardTask.GetCardList(s, CardType.SPELL, CardClass.WARLOCK, controller: c)
                        .Where(x => x[GameTag.SPELL_SCHOOL] == 2), 1);
                })
            });
        }

        // ---- changing-in-hand wiring (same idiom as Tome Translator / Shadowed Informant) ----

        private static void Changing(Action<int, string, Action<Card>> register, int dbfId, string id, string[] forms)
        {
            register(dbfId, id, card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) =>
                        s[Selected] = Cards.FromId(forms[g.Random.Next(forms.Length)]).AssetId),
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        TriggerActivation = TriggerActivation.HAND,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (s.Zone != c.HandZone) return;
                            s[Selected] = Cards.FromId(forms[g.Random.Next(forms.Length)]).AssetId;
                        })
                    },
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int selected = s[Selected];
                        if (selected == 0) selected = Cards.FromId(forms[g.Random.Next(forms.Length)]).AssetId;
                        s[Selected] = 0;
                        var revealed = Generic.ChangeEntityBlock(c, (IPlayable)s, Cards.FromAssetId(selected), false);
                        revealed?.Power?.PowerTask?.Process(g, c, revealed, t, stack);
                    })
                };
            });
        }

        // ---- Elite Tauren Champion / Molten Pick of ROCK ----

        private static void RockDuel(Action<int, string, Action<Card>> register)
        {
            register(96621, "JAM_037", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.RemainingMana != 0) return; // Finale
                        if (c.Opponent.HandZone.IsFull) return;
                        var pick = Entity.FromCard(c.Opponent, Cards.FromId("JAM_037t"));
                        Generic.AddHandPhase(c.Opponent, pick);
                    })
                };
            });

            // The pick pings the hero still holding it when they end a turn with unspent Mana; spending all Mana
            // hands it to the opponent with 2 more damage. (Closest-correct: the shared global timer is compressed
            // into the single held card's end-of-turn trigger; the growing count starts at 8 from card data.)
            register(98419, "JAM_037t", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        TriggerActivation = TriggerActivation.HAND,
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!(s is Playable pick) || pick.Zone != pick.Controller.HandZone) return;
                            var holder = pick.Controller;
                            int damage = pick[RockDamage];
                            if (damage <= 0) damage = 8;
                            if (holder.RemainingMana == 0)
                            {
                                var opponent = holder.Opponent;
                                if (opponent.HandZone.IsFull) { holder.Hero.TakeDamage(pick, damage); return; }
                                holder.HandZone.Remove(pick);
                                holder.SetasideZone.Add(pick);
                                var passed = Entity.FromCard(opponent, Cards.FromId("JAM_037t"));
                                passed[RockDamage] = damage + 2;
                                Generic.AddHandPhase(opponent, passed);
                            }
                            else
                            {
                                holder.Hero.TakeDamage(pick, damage);
                            }
                        })
                    }
                };
            });
        }

        // ---- shared effect helpers ----

        private static void GiveRandom(Game g, Controller c, IEntity source, IEnumerable<Card> pool, int count)
        {
            var list = pool.Where(x => x != null).ToList();
            for (int i = 0; i < count && list.Count > 0 && !c.HandZone.IsFull; i++)
            {
                g.OnRandomHappened(true);
                var card = list[g.Random.Next(list.Count)];
                var entity = Entity.FromCard(c, card);
                entity[GameTag.DISPLAYED_CREATOR] = source.Id;
                Generic.AddHandPhase(c, entity);
            }
        }

        private static void BuffAnotherFriendly(Game g, Controller c, IEntity source)
        {
            var candidates = c.BoardZone.Interactable.Where(m => m.Id != source.Id && !m.IsDead).ToArray();
            if (candidates.Length == 0) return;
            if (candidates.Length > 1) g.OnRandomHappened(true);
            var chosen = candidates[candidates.Length == 1 ? 0 : g.Random.Next(candidates.Length)];
            Generic.AddEnchantmentBlock(g, Cards.FromId("JAM_024e"), (IPlayable)source, chosen);
        }
    }
}
