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
    /// SC_ (Heroes of StarCraft) Wild collectible cards from the violet-hold meta. These 49 cards are scripted as Wild
    /// effect modules so they never enter the Standard corpus. The set introduces three factions (Zerg, Protoss, Terran)
    /// and the Starship mechanic; the faction membership rides the explicit SC faction tags (Zerg 3457, Terran 3458,
    /// Protoss 3469) that the facts carry, since the engine's Race enum has no such values.
    ///
    /// Closest-correct approximations (recorded here and in the proof):
    ///  - The Starship launch subsystem is not modeled. Starship Pieces are ordinary 2/1 minions; the "also triggers on
    ///    launch" clause and anything that reads launched Starships (Jim Raynor's relaunch, SCV's launch discount, the
    ///    "transforms if you launched a Starship" forms) are inert. The pieces' Battlecries and the rest of the Terran
    ///    cards work.
    ///  - "May pick a target" effects (Grunty's shot Murlocs, Consume's location, Viper's summoned minion) pick
    ///    automatically/randomly instead of prompting.
    ///  - "Next Protoss card/minion/spell costs less" (Warp Gate, Construct Pylons, Shield Battery) reduces a matching
    ///    card already in hand by the amount, standing in for a one-shot rule that cannot filter the Protoss tag.
    ///  - Hallucination's copy is summoned but "takes double damage" is not enforced (no engine hook).
    ///  - The Templar merge transforms the played Templar into an Archon and removes the other, at the played slot.
    /// </summary>
    internal static class ScCards
    {
        // Fact tags the set uses for its factions; the Race enum has no Zerg/Protoss/Terran values.
        private static readonly GameTag FactionZerg = (GameTag)3457;
        private static readonly GameTag FactionTerran = (GameTag)3458;
        private static readonly GameTag FactionProtoss = (GameTag)3469;

        private const string Zergling = "SC_010";
        private const string Larva = "SC_003t";
        private const string Baneling = "SC_019t";
        private const string Ultralisk = "SC_006";
        private const string Marine = "SC_403t";
        private const string Zealot = "SC_751t";
        private const string Archon = "SC_671t1";
        private const string Interceptor = "SC_756t";

        private static readonly string[] StarshipPieces =
            { "SC_403a", "SC_403b", "SC_403c", "SC_403d", "SC_403f" };

        /// <summary>The 49 collectible SC_ cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "SC_000", "SC_001", "SC_002", "SC_003", "SC_004", "SC_008", "SC_009", "SC_010", "SC_011",
            "SC_012", "SC_013", "SC_015", "SC_018", "SC_019", "SC_020", "SC_021", "SC_022", "SC_023",
            "SC_400", "SC_401", "SC_403", "SC_404", "SC_405", "SC_406", "SC_407", "SC_408", "SC_409",
            "SC_410", "SC_411", "SC_412", "SC_413", "SC_414",
            "SC_750", "SC_751", "SC_752", "SC_753", "SC_754", "SC_755", "SC_756", "SC_757", "SC_758",
            "SC_759", "SC_760", "SC_761", "SC_762", "SC_763", "SC_764", "SC_765", "SC_783"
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

            // ---------------- Enchantments and tokens ----------------
            Register(112803, "SC_000te", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, Effects.Rush) { Condition = IsZergCondition }
            });
            Register(113656, "SC_000te2", card => OneTurnEnchant(card, Effects.Rush));
            Register(112832, "SC_002e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, Effects.Attack_N(1)) { Condition = IsZergCondition }
            });
            Register(113566, "SC_002e2", card => Enchant(card, Effects.Attack_N(1)));
            Register(113569, "SC_003t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(TransformLarva)
                }
            });
            Register(113571, "SC_003te");
            Register(112847, "SC_004hp", card => Spell(card, new CustomTask(Ravage)));
            Register(112854, "SC_006");
            Register(112871, "SC_011e", card => Enchant(card, Effects.Attack_N(1), Effects.Rush));
            Register(118189, "SC_012e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(2)));
            Register(116952, "SC_015e");
            Register(116953, "SC_015e2", card => OneTurnEnchant(card, Effects.Attack_N(2)));
            Register(113666, "SC_019t", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(BanelingBurst)
            });
            Register(118190, "SC_020e", card => Enchant(card, Effects.Health_N(10)));
            Register(113705, "SC_021e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(1)));
            Register(114028, "SC_021e2", card => Enchant(card, Effects.Attack_N(1)));
            Register(112816, "SC_400e", card => Enchant(card, Effects.Attack_N(2)));
            Register(112818, "SC_400p", card => Spell(card, new CustomTask(Stimpack)));
            Register(112861, "SC_403t");
            // Starship Piece tokens (2/1 bodies; their launch effects are not modeled).
            Register(113237, "SC_403a");
            Register(113238, "SC_403ae");
            Register(113240, "SC_403b");
            Register(113241, "SC_403be");
            Register(113242, "SC_403c");
            Register(113243, "SC_403ce");
            Register(113244, "SC_403d");
            Register(113245, "SC_403de");
            Register(113247, "SC_403f");
            Register(113248, "SC_403fe");
            Register(113854, "SC_405e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(112870, "SC_405te");
            Register(112875, "SC_406e");
            Register(112877, "SC_407e", card => Enchant(card, Effects.SetMaxHealth(1)));
            Register(113210, "SC_409e");
            Register(113856, "SC_412e1", card => Enchant(card, Effects.Attack_N(1)));
            Register(113857, "SC_412e2", card => Enchant(card, Effects.Attack_N(2), Effects.Rush));
            Register(113858, "SC_412t", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, Effects.Attack_N(2), Effects.Rush)
            });
            Register(113865, "SC_413t", card => Spell(card, new CustomTask(SiegeTankDeployed)));
            Register(113871, "SC_414t", card => Spell(card, new CustomTask(ThorPayload)));
            Register(113202, "SC_671t1", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(ArchonPulse)
                }
            });
            Register(118200, "SC_751e");
            Register(113732, "SC_751t");
            Register(113734, "SC_754e", card => OneTurnEnchant(card, Effects.Attack_N(2)));
            Register(113172, "SC_754p", card => Targeted(card, new CustomTask(TwinBlades), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET));
            Register(113235, "SC_755e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) { Condition = IsProtossMinionCondition }
            });
            Register(118197, "SC_755e2");
            Register(113175, "SC_756t");
            Register(113737, "SC_757e");
            Register(118216, "SC_759e");
            Register(118196, "SC_763e");
            Register(118198, "SC_783e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));

            // ---------------- Zerg ----------------
            // Spawning Pool: LOCATION - Get a 1/1 Zergling. Deathrattle: Your Zerg minions have Rush this turn.
            Register(112799, "SC_000", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new AddCardTo(Zergling, EntityType.HAND)
                },
                DeathrattleTask = new CustomTask(ZergRushThisTurn)
            });

            // Baneling Barrage: Get a 1/1 Baneling that explodes. If you control a Zerg minion, get another Baneling.
            Register(112812, "SC_001", card => Spell(card, new CustomTask(BanelingBarrage)));

            // Infestor: Deathrattle: Your Zerg minions have +1 Attack for the rest of the game.
            Register(112830, "SC_002", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(ZergAttackForGame)
            });

            // Hive Queen: At the end of your turn, get a Larva that transforms into random Zerg minions.
            Register(112834, "SC_003", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddCardTo(Larva, EntityType.HAND)
                }
            });

            // Kerrigan, Queen of Blades: HERO - Battlecry: Summon two 2/5 Hive Queens. Deal 3 damage to all enemies.
            Register(112846, "SC_004", card => Spell(card, ComplexTask.Create(
                new SummonTask("SC_003", 2), new DamageTask(3, EntityType.ENEMIES))));

            // Hydralisk: Battlecry: Deal 2 damage to a random enemy. Repeat for each other Zerg minion you control.
            Register(112859, "SC_008", card => Spell(card, new CustomTask(HydraliskVolley)));

            // Lurker: After a friendly minion attacks, deal 1 damage to a random enemy (or 2 if your minion is a Zerg).
            Register(112862, "SC_009", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(LurkerShot)
                }
            });

            // Zergling: Battlecry: Summon a 1/1 Zergling.
            Register(112867, "SC_010", card => Spell(card, new SummonTask(Zergling)));

            // Creep Tumor: Your Zerg minions have +1 Attack and Rush. Lasts 3 turns.
            Register(112869, "SC_011", card => Spell(card, new CustomTask(CreepTumor)));

            // Roach: When you draw this, get a copy of it. Battlecry: If you control another Zerg minion, gain +1/+2.
            Register(112872, "SC_012", card => card.Power = new Power
            {
                PowerTask = new CustomTask(RoachBattlecry),
                TopdeckTask = new CustomTask(RoachCopyOnDraw)
            });

            // Grunty: Battlecry: Summon four random Murlocs, then shoot them at enemy minions.
            Register(113249, "SC_013", card => Spell(card, new CustomTask(Grunty)));

            // Nydus Worm: Draw two Zerg cards. They cost (1) less.
            Register(113576, "SC_015", card => Spell(card, new CustomTask(NydusWorm)));

            // Viper: Battlecry: Summon a minion from your opponent's hand. Your other Zerg minions gain Reborn and attack it.
            Register(113663, "SC_018", card => Spell(card, new CustomTask(Viper)));

            // Ultralisk Cavern: LOCATION - Deal 1 damage to all enemies. Deathrattle: Summon an 8/8 Ultralisk with Rush.
            Register(113664, "SC_019", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new DamageTask(1, EntityType.ENEMIES)
                },
                DeathrattleTask = new SummonTask(Ultralisk)
            });

            // Consume: Remove 1 Durability from a friendly location to restore #8 Health to your hero.
            Register(113667, "SC_020", card => Spell(card, new CustomTask(ConsumeLocation)));

            // Evolution Chamber: Give your minions +1 Attack. Give your Zerg an extra +1/+1.
            Register(113671, "SC_021", card => Spell(card, new CustomTask(EvolutionChamber)));

            // Mutalisk: Also damages minions next to whomever this attacks (and the enemy hero if a neighbor is missing).
            Register(113672, "SC_022", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask(MutaliskSplash)
                }
            });

            // Spine Crawler: Taunt. Can't attack. Has +3 Attack if you control a location.
            Register(113673, "SC_023", card => card.Power = new Power
            {
                Aura = new MultiAura(
                    new Aura(AuraType.SELF, new Effect(GameTag.CANT_ATTACK, EffectOperator.SET, 1)),
                    new Aura(AuraType.SELF, Effects.Attack_N(3)) { Condition = new SelfCondition(p => ControlsLocation(p.Controller)) })
            });

            // ---------------- Terran / Starship ----------------
            // Jim Raynor: HERO - Battlecry: Relaunch every Starship that you launched this game. (Launch not modeled.)
            Register(112815, "SC_400", card => Spell(card, new CustomTask(NoOp)));

            // SCV: Battlecry: Your next Starship launch costs (2) less. (Launch not modeled.)
            Register(112820, "SC_401", card => Spell(card, new CustomTask(NoOp)));

            // Starport: LOCATION - Summon a 2/1 Starship Piece with an effect when launched.
            Register(112856, "SC_403", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask(SummonStarshipPiece)
                }
            });

            // Salvage the Bunker: Summon two 2/2 Marines with Taunt. Your next Starship launch costs (2) less.
            Register(112858, "SC_404", card => Spell(card, new SummonTask(Marine, 2)));

            // Ultra-Capacitor: Starship Piece - Battlecry: Gain +1/+1 for each other friendly minion. Also triggers on launch.
            Register(112866, "SC_405", card => Spell(card, new CustomTask(UltraCapacitor)));

            // Yamato Cannon: Starship Piece - Battlecry: Destroy a random enemy minion. Also triggers on launch.
            Register(112873, "SC_406", card => Spell(card, ComplexTask.DestroyRandomTargets(1, EntityType.OP_MINIONS)));

            // Lock On: Set a minion's Health to 1. Your next Starship launch costs (2) less.
            Register(112876, "SC_407", card => Targeted(card,
                new AddEnchantmentTask("SC_407e", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));

            // Ghost: Stealth. Battlecry: If you're building a Starship, destroy the lowest-Cost card in your opponent's hand.
            Register(112912, "SC_408", card => Spell(card, new CustomTask(Ghost)));

            // Missile Pod: Starship Piece - Battlecry: Deal 1 damage to all enemies. Also triggers on launch.
            Register(113209, "SC_409", card => Spell(card, new DamageTask(1, EntityType.ENEMIES)));

            // Lift Off: Draw 2 Terran cards. Summon a 2/1 Starship Piece with an effect when launched.
            Register(113211, "SC_410", card => Spell(card, new CustomTask(LiftOff)));

            // Concussive Shells: Deal $2 damage and gain 2 Armor. Your next Starship launch costs (2) less.
            Register(113212, "SC_411", card => Targeted(card, ComplexTask.Create(
                new DamageTask(2, EntityType.TARGET, spellDmg: true), new ArmorTask(2)),
                PlayReq.REQ_TARGET_TO_PLAY));

            // Hellion: Your other minions have +1 Attack. (Transforms if you launched a Starship this game.)
            Register(113855, "SC_412", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, Effects.Attack_N(1))
            });

            // Siege Tank: Battlecry: Deal 10 damage to a random enemy minion. (Transforms if you launched a Starship this game.)
            Register(113864, "SC_413", card => Spell(card, new CustomTask(SiegeTankBattlecry)));

            // Thor: Battlecry: Deal 5 damage. (Transforms if you launched a Starship this game.)
            Register(113869, "SC_414", card => Targeted(card,
                new DamageTask(5, EntityType.TARGET), PlayReq.REQ_TARGET_TO_PLAY));

            // ---------------- Protoss ----------------
            // Chrono Boost: Draw 2 Protoss cards. Summon a 3/4 Zealot with Charge.
            Register(113163, "SC_750", card => Spell(card, ComplexTask.Create(
                new CustomTask(DrawTwoProtoss), new SummonTask(Zealot))));

            // Warp Gate: LOCATION - Your next Protoss minion costs (3) less.
            Register(113164, "SC_751", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, stack) => ReduceNextProtoss(g, c, CardType.MINION, 3, thisTurn: false))
                }
            });

            // Dark Templar: Stealth. Battlecry: Destroy an enemy minion. Play another Templar to merge into an Archon!
            Register(113165, "SC_752", card => Targeted(card, new CustomTask(DarkTemplar),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET));

            // Photon Cannon: Deal $3 damage. If this kills a minion, your Protoss minions cost (1) less this game.
            Register(113168, "SC_753", card => Targeted(card, new CustomTask(PhotonCannon),
                PlayReq.REQ_TARGET_TO_PLAY));

            // Artanis: HERO - Battlecry: Summon two 3/4 Zealots with Charge. Your Protoss minions cost (2) less this game.
            Register(113171, "SC_754", card => Spell(card, new CustomTask(Artanis)));

            // Construct Pylons: Your next Protoss card this turn costs (2) less.
            Register(113173, "SC_755", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ReduceNextProtoss(g, c, CardType.INVALID, 2, thisTurn: true))));

            // Carrier: At the end of your turn, summon four 4/1 Interceptors that attack random enemies.
            Register(113174, "SC_756", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(CarrierLaunch)
                }
            });

            // Hallucination: Summon a copy of a friendly Protoss minion. It takes double damage.
            Register(113176, "SC_757", card => Targeted(card, new CustomTask(Hallucination),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET));

            // Colossus: Battlecry: Deal @ damage to all enemies, twice. (Improved by Protoss spells you cast this game!)
            Register(113177, "SC_758", card => Spell(card, new CustomTask(Colossus)));

            // Shield Battery: Gain 6 Armor. Your next Protoss spell costs (2) less.
            Register(113178, "SC_759", card => Spell(card, ComplexTask.Create(
                new ArmorTask(6),
                new CustomTask((g, c, s, t, stack) => ReduceNextProtoss(g, c, CardType.SPELL, 2, thisTurn: false)))));

            // Resonance Coil: Deal $5 damage to a minion. Get a random Protoss spell.
            Register(113181, "SC_760", card => Targeted(card, new CustomTask(ResonanceCoil),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));

            // Blink: Draw a Protoss minion. Combo: It costs (2) less.
            Register(113192, "SC_761", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => DrawProtossMinion(g, c, s, 2, discount: false)),
                ComboTask = new CustomTask((g, c, s, t, stack) => DrawProtossMinion(g, c, s, 2, discount: true))
            });

            // Mothership: Taunt. Battlecry and Deathrattle: Get two random Protoss minions.
            Register(113203, "SC_762", card => card.Power = new Power
            {
                PowerTask = new CustomTask(GetTwoProtossMinions),
                DeathrattleTask = new CustomTask(GetTwoProtossMinions)
            });

            // Immortal: Taunt, Divine Shield. Battlecry: Spend 4 Mana to double this minion's stats.
            Register(113735, "SC_763", card => Spell(card, new CustomTask(Immortal)));

            // Sentry: Lifesteal. Deathrattle: Your Protoss minions cost (1) less this game.
            Register(113738, "SC_764", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => AddProtossCostReduction(g, c, 1))
            });

            // High Templar: Battlecry: Deal 2 damage to all enemies. Play another Templar to merge into an Archon!
            Register(113739, "SC_765", card => Spell(card, new CustomTask(HighTemplar)));

            // Void Ray: Rush, Divine Shield. Battlecry: If this costs (0), gain +2/+2.
            Register(113733, "SC_783", card => Spell(card, new CustomTask(VoidRay)));
        }

        // ---------------- configuration helpers ----------------

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void Targeted(Card card, ISimpleTask task, params PlayReq[] requirements)
        {
            card.SetPlayRequirements(requirements.ToDictionary(req => req, _ => 0));
            card.Power = new Power { PowerTask = task };
        }

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void OneTurnEnchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } };

        private static SelfCondition IsZergCondition => new SelfCondition(p => p.Card[FactionZerg] != 0);

        private static SelfCondition IsProtossMinionCondition =>
            new SelfCondition(p => p.Card[FactionProtoss] != 0 && p.Card.Type == CardType.MINION);

        private static bool IsZerg(IEntity e) => e?.Card != null && e.Card[FactionZerg] != 0;
        private static bool IsProtoss(IEntity e) => e?.Card != null && e.Card[FactionProtoss] != 0;
        private static bool IsTerran(IEntity e) => e?.Card != null && e.Card[FactionTerran] != 0;

        private static bool ControlsLocation(Controller c) =>
            c.BoardZone.Slots.Any(s => s is BoardObject);

        private static bool ControlsStarshipPiece(Controller c) =>
            c.BoardZone.Slots.Any(s => s is Minion m && StarshipPieces.Contains(m.Card.Id));

        private static T Pick<T>(Game game, IReadOnlyList<T> options)
        {
            if (options.Count > 1) game.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[game.Random.Next(options.Count)];
        }

        private static ICharacter RandomEnemy(Game g, Controller c)
        {
            var list = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>().ToList();
            if (!c.Opponent.Hero.IsDead) list.Add(c.Opponent.Hero);
            if (list.Count == 0) return null;
            return Pick(g, list.AsReadOnly());
        }

        private static void AddHand(Controller c, string id)
        {
            if (c.HandZone.IsFull) return;
            Generic.AddHandPhase(c, Entity.FromCard(c, Cards.FromId(id)));
        }

        private static void AddProtossCostReduction(Game g, Controller c, int amount)
        {
            for (int i = 0; i < amount; i++)
            {
                var e = Enchantment.GetInstance(c, (IPlayable)c.Hero, c, Cards.FromId("SC_755e"));
                e.Power.Aura?.Activate(e);
            }
        }

        private static IEnumerable<Card> ZergMinionCards() =>
            Cards.All.Where(card => card.Collectible && card.Type == CardType.MINION && card[FactionZerg] != 0);

        private static IEnumerable<Card> ProtossSpellCards() =>
            Cards.All.Where(card => card.Collectible && card.Type == CardType.SPELL && card[FactionProtoss] != 0);

        private static IEnumerable<Card> ProtossMinionCards() =>
            Cards.All.Where(card => card.Collectible && card.Type == CardType.MINION && card[FactionProtoss] != 0);

        // ---------------- card effect bodies ----------------

        private static void NoOp(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) { }

        private static void BanelingBurst(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int damage = (s as Minion)?.AttackDamage ?? 0;
            new DamageTask(damage, EntityType.OP_MINIONS).Process(g, c, s, null, new TaskStack());
        }

        private static void ZergRushThisTurn(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Where(IsZerg).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("SC_000te2"), (IPlayable)s, m);
        }

        private static void BanelingBarrage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            AddHand(c, Baneling);
            if (c.BoardZone.Interactable.Any(IsZerg)) AddHand(c, Baneling);
        }

        private static void ZergAttackForGame(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var e = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("SC_002e"));
            e.Power.Aura?.Activate(e);
        }

        private static void TransformLarva(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is IPlayable self) || self.Zone != c.HandZone) return;
            var pool = ZergMinionCards().ToArray();
            if (pool.Length == 0) return;
            var pick = Pick(g, pool);
            Generic.ChangeEntityBlock(c, self, pick, true);
        }

        private static void Ravage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int hits = c.BoardZone.Interactable.Count(IsZerg);
            if (hits <= 0) return;
            var missile = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1);
            SplitHits.Inline(g, c, s, hits, missile, deathProcessing: true);
        }

        private static void Stimpack(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new SummonTask(Marine).Process(g, c, s, null, new TaskStack());
            foreach (var m in c.BoardZone.Interactable.Where(IsTerran).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("SC_400e"), (IPlayable)s, m);
        }

        private static void HydraliskVolley(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int repeats = 1 + c.BoardZone.Interactable.Count(m => m != s && IsZerg(m));
            for (int i = 0; i < repeats; i++)
            {
                var target = RandomEnemy(g, c);
                if (target == null) break;
                Generic.DamageCharFunc((IPlayable)s, target, 2, false);
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void LurkerShot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(g.CurrentEventData?.EventSource is Minion attacker) || attacker.Controller != c) return;
            int damage = IsZerg(attacker) ? 2 : 1;
            var target = RandomEnemy(g, c);
            if (target != null) Generic.DamageCharFunc((IPlayable)s, target, damage, false);
        }

        private static void CreepTumor(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var e = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("SC_011e"), 3);
            e.Power.Aura?.Activate(e);
            e.Power.Trigger?.Activate(e);
        }

        private static void RoachBattlecry(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.BoardZone.Interactable.Any(m => m != s && IsZerg(m)))
                Generic.AddEnchantmentBlock(g, Cards.FromId("SC_012e"), (IPlayable)s, s);
        }

        private static void RoachCopyOnDraw(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (s is IPlayable self) AddHand(c, self.Card.Id);
        }

        private static void Grunty(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var murlocs = Cards.All.Where(card => card.Collectible && card.Type == CardType.MINION
                && card.IsRace(Race.MURLOC)).ToArray();
            if (murlocs.Length == 0) return;
            for (int i = 0; i < 4; i++)
            {
                if (c.BoardZone.IsFull) break;
                var murloc = (Minion)Entity.FromCard(c, Pick(g, murlocs));
                Generic.SummonBlock(g, murloc, -1, s);
                if (murloc.Zone != c.BoardZone) continue;
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (enemies.Length != 0)
                {
                    var victim = Pick(g, enemies);
                    if (!victim.IsDead) BlackTemple.BlackTempleCards.ForceAttack(g, murloc, victim);
                    g.DeathProcessingAndAuraUpdate();
                }
                if (murloc.Zone == c.BoardZone && !murloc.IsDead) Generic.RemoveMinionFromGame(murloc);
            }
        }

        private static void NydusWorm(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++)
            {
                var options = c.DeckZone.Where(p => p.Card[FactionZerg] != 0).ToArray();
                if (options.Length == 0) break;
                var drawn = Generic.DrawBlock(c, Pick(g, options));
                if (drawn != null && drawn.Zone == c.HandZone)
                    CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 1);
            }
        }

        private static void Viper(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var opp = c.Opponent;
            var handMinions = opp.HandZone.OfType<Minion>().ToArray();
            if (handMinions.Length == 0 || opp.BoardZone.IsFull) return;
            var summoned = Pick(g, handMinions);
            opp.HandZone.Remove(summoned);
            Generic.SummonBlock(g, summoned, -1, s);
            if (summoned.Zone != opp.BoardZone) return;
            var zergs = c.BoardZone.Interactable.Where(m => m != s && IsZerg(m)).ToArray();
            foreach (var zerg in zergs)
                new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(zerg);
            foreach (var zerg in zergs)
            {
                if (zerg.IsDead || zerg.Zone != c.BoardZone) continue;
                if (summoned.IsDead || summoned.Zone != opp.BoardZone) break;
                BlackTemple.BlackTempleCards.ForceAttack(g, zerg, summoned);
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void ConsumeLocation(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var location = c.BoardZone.Slots.OfType<BoardObject>().FirstOrDefault(b => b.Durability > 0);
            if (location == null) return;
            location[GameTag.DAMAGE]++;
            new HealTask(8, EntityType.HERO).Process(g, c, s, null, new TaskStack());
        }

        private static void EvolutionChamber(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId(IsZerg(m) ? "SC_021e" : "SC_021e2"), (IPlayable)s, m);
        }

        private static void MutaliskSplash(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(g.CurrentEventData?.EventTarget is Minion victim) || victim.IsDead || !(s is Minion self)) return;
            int damage = self.AttackDamage;
            var neighbors = victim.GetAdjacentMinions().Where(m => !m.IsDead).ToArray();
            if (neighbors.Length > 0)
            {
                foreach (var neighbor in neighbors)
                    if (!neighbor.IsDead) Generic.DamageCharFunc((IPlayable)s, neighbor, damage, false);
            }
            else if (c.Opponent.Hero.Health > 0)
            {
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, damage, false);
            }
        }

        private static void SummonStarshipPiece(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            new SummonTask(Pick(g, StarshipPieces)).Process(g, c, s, null, new TaskStack());
        }

        private static void UltraCapacitor(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int others = c.BoardZone.Interactable.Count(m => m != s);
            for (int i = 0; i < others; i++)
                Generic.AddEnchantmentBlock(g, Cards.FromId("SC_405e"), (IPlayable)s, s);
        }

        private static void Ghost(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!ControlsStarshipPiece(c)) return;
            var cards = c.Opponent.HandZone.ToArray();
            if (cards.Length == 0) return;
            var lowest = cards.OrderBy(p => p.Cost).First();
            Generic.RemoveFromZone(c.Opponent, lowest);
        }

        private static void LiftOff(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++)
            {
                var options = c.DeckZone.Where(p => p.Card[FactionTerran] != 0).ToArray();
                if (options.Length == 0) break;
                Generic.DrawBlock(c, Pick(g, options));
            }
            if (!c.BoardZone.IsFull)
                new SummonTask(Pick(g, StarshipPieces)).Process(g, c, s, null, new TaskStack());
        }

        private static void SiegeTankBattlecry(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            if (enemies.Length == 0) return;
            Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), 10, false);
        }

        private static void SiegeTankDeployed(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            if (enemies.Length == 0) return;
            var victim = Pick(g, enemies);
            int healthBefore = victim.Health;
            Generic.DamageCharFunc((IPlayable)s, victim, 10, false);
            if (victim.IsDead && 10 > healthBefore && c.Opponent.Hero.Health > 0)
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 10 - healthBefore, false);
        }

        private static void ThorPayload(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int repeats = 1 + c.PlayHistory.Count(entry => entry.SourceCard != null
                && entry.SourceCard.Type == CardType.MINION && entry.SourceCard[FactionTerran] != 0
                && entry.SourceCard.Id == "SC_999t");
            for (int i = 0; i < repeats; i++)
            {
                var target = RandomEnemy(g, c);
                if (target == null) break;
                Generic.DamageCharFunc((IPlayable)s, target, 5, false);
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void ArchonPulse(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Opponent.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 8, false);
            new DamageTask(2, EntityType.OP_MINIONS).Process(g, c, s, null, new TaskStack());
        }

        private static void TwinBlades(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("SC_754e"), (IPlayable)s, target);
            Generic.AddEnchantmentBlock(g, Cards.FromId("SC_754e"), (IPlayable)s, c.Hero);
            new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(target);
        }

        private static void DrawTwoProtoss(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++)
            {
                var options = c.DeckZone.Where(p => p.Card[FactionProtoss] != 0).ToArray();
                if (options.Length == 0) break;
                Generic.DrawBlock(c, Pick(g, options));
            }
        }

        private static void ReduceNextProtoss(Game g, Controller c, CardType type, int amount, bool thisTurn)
        {
            var options = c.HandZone.Where(p => p.Card[FactionProtoss] != 0
                && (type == CardType.INVALID || p.Card.Type == type)).ToArray();
            if (options.Length == 0) return;
            var pick = options.OrderBy(p => p.Cost).First();
            CostRules.AddModifier((Playable)pick, EffectOperator.SUB, amount, expiryTurn: thisTurn ? g.Turn : (int?)null);
        }

        private static void DarkTemplar(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            victim.Destroy();
            g.DeathProcessingAndAuraUpdate();
            TryMergeArchon(g, c, s);
        }

        private static void HighTemplar(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new DamageTask(2, EntityType.ENEMIES).Process(g, c, s, null, new TaskStack());
            TryMergeArchon(g, c, s);
        }

        private static void TryMergeArchon(Game g, Controller c, IEntity s)
        {
            if (!(s is Minion self) || self.Zone != c.BoardZone) return;
            var other = c.BoardZone.Interactable.FirstOrDefault(m => m != self
                && (m.Card.Id == "SC_752" || m.Card.Id == "SC_765"));
            if (other == null) return;
            Generic.RemoveMinionFromGame(other);
            Generic.ChangeEntityBlock(c, self, Cards.FromId(Archon), true);
        }

        private static void PhotonCannon(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is ICharacter target)) return;
            Generic.DamageCharFunc((IPlayable)s, target, 3, true);
            if (target is Minion minion && minion.IsDead)
                AddProtossCostReduction(g, c, 1);
        }

        private static void Artanis(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new SummonTask(Zealot, 2).Process(g, c, s, null, new TaskStack());
            AddProtossCostReduction(g, c, 2);
        }

        private static void CarrierLaunch(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 4; i++)
            {
                if (c.BoardZone.IsFull) break;
                var interceptor = (Minion)Entity.FromCard(c, Cards.FromId(Interceptor));
                Generic.SummonBlock(g, interceptor, -1, s);
                if (interceptor.Zone != c.BoardZone) continue;
                var target = RandomEnemy(g, c);
                if (target != null && !interceptor.IsDead)
                {
                    BlackTemple.BlackTempleCards.ForceAttack(g, interceptor, target);
                    g.DeathProcessingAndAuraUpdate();
                }
                if (interceptor.Zone == c.BoardZone && !interceptor.IsDead) Generic.RemoveMinionFromGame(interceptor);
            }
        }

        private static void Hallucination(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead) return;
            if (!IsProtoss(target)) return;
            if (c.BoardZone.IsFull) return;
            var copy = Generic.Copy(c, s, target, Zone.PLAY, preserveBoardMinionState: true);
            if (copy != null) Generic.AddEnchantmentBlock(g, Cards.FromId("SC_757e"), (IPlayable)s, copy);
        }

        private static void Colossus(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int bonus = c.PlayHistory.Count(entry => entry.SourceCard != null
                && entry.SourceCard.Type == CardType.SPELL && entry.SourceCard[FactionProtoss] != 0);
            int damage = 1 + bonus;
            new DamageTask(damage, EntityType.ENEMIES).Process(g, c, s, null, new TaskStack());
            new DamageTask(damage, EntityType.ENEMIES).Process(g, c, s, null, new TaskStack());
        }

        private static void ResonanceCoil(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            Generic.DamageCharFunc((IPlayable)s, victim, 5, true);
            var pool = ProtossSpellCards().ToArray();
            if (pool.Length != 0) AddHand(c, Pick(g, pool).Id);
        }

        private static void DrawProtossMinion(Game g, Controller c, IEntity s, int amount, bool discount = false)
        {
            var options = c.DeckZone.Where(p => p.Card.Type == CardType.MINION && p.Card[FactionProtoss] != 0).ToArray();
            if (options.Length == 0) return;
            var drawn = Generic.DrawBlock(c, Pick(g, options));
            if (drawn != null && drawn.Zone == c.HandZone && discount)
                CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, amount);
        }

        private static void GetTwoProtossMinions(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = ProtossMinionCards().ToArray();
            if (pool.Length == 0) return;
            for (int i = 0; i < 2; i++) AddHand(c, Pick(g, pool).Id);
        }

        private static void Immortal(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            if (c.RemainingMana < 4) return;
            c.UsedMana += 4;
            int atk = self.AttackDamage, hp = self.Health;
            self.AttackDamage = atk * 2;
            self.BaseHealth = hp * 2;
        }

        private static void VoidRay(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (s is IPlayable self
                && SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects.PlayedCost(self) == 0)
                Generic.AddEnchantmentBlock(g, Cards.FromId("SC_783e"), (IPlayable)s, s);
        }
    }
}
