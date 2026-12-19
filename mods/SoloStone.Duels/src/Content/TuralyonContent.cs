using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Content
{
    using Card = SabberStoneCore.Model.Card;
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// Turalyon, the Tenured (Paladin), final-season Duels hero (guest hero 121). Card text is the client's own
    /// (data\duels-catalog.json); each script follows that text. Assumptions are listed in Notes and in
    /// docs\06-content-status.md. Engine composition only (C# 5: CustomTask instead of task subclasses).
    /// </summary>
    internal static class TuralyonContent
    {
        internal const string Hero = "PVPDR_Hero_Turalyon";
        internal const string BringOnRecruits = "PVPDR_DMF_Paladinp1";
        internal const string FromGoldenLight = "PVPDR_SCH_Paladinp1";
        internal const string ModestAspirations = "PVPDR_YOP_PaladinP1";
        internal const string ModestAspirationsEnchant = "PVPDR_YOP_PaladinP1e1";
        internal const string RoyalGreatsword = "PVPDR_SCH_Paladint1";
        internal const string Drocomurchanicas = "PVPDR_DMF_Paladint2";
        internal const string DrocomurchanicasEnchant = "PVPDR_DMF_Paladint2e";
        internal const string SuLeadfoot = "PVPDR_YOP_WarPalT1";
        internal const string Recruit = "CS2_101t";
        internal const string MenAtArms = "PVPDR_DMF_Paladint1", MenAtArmsAura = "PVPDR_DMF_Paladint1e", MenAtArmsBuff = "PVPDR_DMF_Paladint1e2";
        internal const string HumbleBlessings = "PVPDR_YOP_PaladinT3", HumbleBlessingsAura = "PVPDR_YOP_PaladinT3e1";
        internal const string FavoredRacer = "PVPDR_YOP_PaladinT1";

        /// <summary>Hero data for the registry (HeroRegistry): the catalog lists powers and treasures; this names the hero's
        /// class for the deck builder and which of his cards are scripted.</summary>
        internal static readonly string[] Powers = { FromGoldenLight, BringOnRecruits, ModestAspirations };
        internal static readonly string[] Treasures = { RoyalGreatsword, MenAtArms, Drocomurchanicas, FavoredRacer, HumbleBlessings, SuLeadfoot };

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // [x]Summon a 1/1 Silver Hand Recruit, then add one to your hand. (2)
            r.Add(new ContentEntry
            {
                Id = BringOnRecruits, Kind = "HeroPower",
                Notes = "Board-slot requirement copied from Reinforce (CS2_101); retail requirement not recorded.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                    // Presentation (0.10): no play effect in its client CardDef; holy spawn on the board, holy hero-power
                    // spawn-to-hand for the second Recruit (DuelsFx).
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        DuelsFx.SubSpell(g, s, DuelsFx.HolyGoldSpawn, null, () => TaskRunner.Run(new SummonTask(Recruit), g, c, s, null));
                        DuelsFx.SubSpell(g, s, DuelsFx.HolySpawnToHandHeroPower, null, () => TaskRunner.Run(new AddCardTo(Recruit, EntityType.HAND), g, c, s, null));
                    }) };
                }
            });

            // Resurrect a friendly minion with 1 Health remaining. (2)
            r.Add(new ContentEntry
            {
                Id = FromGoldenLight, Kind = "HeroPower",
                Notes = "Requirements copied from Resurrect (BRM_017): a free slot and a friendly minion that died this game.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int>
                        { { PlayReq.REQ_NUM_MINION_SLOTS, 1 }, { PlayReq.REQ_FRIENDLY_MINION_DIED_THIS_GAME, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => ResurrectWithOneHealth(c)) };
                }
            });

            // Set a minion's Attack and Health to 3. (2)
            r.Add(new ContentEntry { Id = ModestAspirationsEnchant, Kind = "Support",
                Configure = card => { card.Power = new Power { Enchant = new Enchant(EngineCards.Effect("SetAttack", 3),
                    EngineCards.Effect("SetMaxHealth", 3)) }; } });
            r.Add(new ContentEntry
            {
                Id = ModestAspirations, Kind = "HeroPower", Requires = new[] { ModestAspirationsEnchant },
                Notes = "Health set to 3 also clears damage (retail 'set Health' semantics).",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int>
                        { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                    card.Power = new Power { PowerTask = StateTaskList.Chain(
                        new AddEnchantmentTask(ModestAspirationsEnchant, EntityType.TARGET),
                        new CustomTask((g, c, s, t, stack) => { if (t != null) t[GameTag.DAMAGE] = 0; })) };
                }
            });

            // Royal Greatsword 5/3 weapon (7): After your hero attacks, summon a Legendary minion from your deck.
            r.Add(new ContentEntry
            {
                Id = RoyalGreatsword, Kind = "Signature",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = StateTaskList.Chain(
                            new IncludeTask(EntityType.DECK),
                            new FilterStackTask(SelfCondition.IsMinion, new SelfCondition(p => p.Card.Rarity == Rarity.LEGENDARY)),
                            new RandomTask(1, EntityType.STACK),
                            new RemoveFromDeck(EntityType.STACK),
                            new SummonTask())
                    } };
                }
            });

            // Drocomurchanicas 4/6 (4): Deathrattle: Draw a Dragon, Murloc, and Mech. They cost (3) less.
            r.Add(new ContentEntry { Id = DrocomurchanicasEnchant, Kind = "Support",
                Configure = card => { card.Power = new Power { Enchant = new Enchant(EngineCards.Effect("ReduceCost", 3)) }; } });
            r.Add(new ContentEntry
            {
                Id = Drocomurchanicas, Kind = "Signature", Requires = new[] { DrocomurchanicasEnchant },
                Configure = card =>
                {
                    var tasks = new List<ISimpleTask>();
                    foreach (var race in new[] { Race.DRAGON, Race.MURLOC, Race.MECHANICAL })
                    {
                        tasks.Add(new IncludeTask(EntityType.DECK));
                        tasks.Add(new FilterStackTask(SelfCondition.IsRace(race)));
                        tasks.Add(new RandomTask(1, EntityType.STACK));
                        tasks.Add(new DrawStackTask());
                        tasks.Add(new AddEnchantmentTask(DrocomurchanicasEnchant, EntityType.STACK));
                    }
                    card.Power = new Power { DeathrattleTask = StateTaskList.Chain(tasks.ToArray()) };
                }
            });

            // Men at Arms (5): For the rest of the game, your Silver Hand Recruits have +2/+2.
            // A player enchantment (To Arms!, ...e) whose aura gives every friendly Silver Hand Recruit (any version, by
            // name: Bring on Recruits, Reinforce and the core recruits) the +2/+2 buff (To Arms!, ...e2), in hand and on the board.
            r.Add(new ContentEntry { Id = MenAtArmsBuff, Kind = "Support",
                Configure = card => { card.Power = new Power { Enchant = new Enchant(EngineCards.Effect("Attack_N", 2), EngineCards.Effect("Health_N", 2)) }; } });
            r.Add(new ContentEntry { Id = MenAtArmsAura, Kind = "Support", Requires = new[] { MenAtArmsBuff },
                Configure = card => { card.Power = new Power { Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HAND_AND_BOARD, MenAtArmsBuff)
                    { Condition = new SelfCondition(p => p.Card.Name == "Silver Hand Recruit") } }; } });
            r.Add(new ContentEntry
            {
                Id = MenAtArms, Kind = "Signature", Requires = new[] { MenAtArmsAura },
                Configure = card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(MenAtArmsAura, EntityType.CONTROLLER) }; }
            });

            // Humble Blessings (5): Change the Attack, Health, and Cost of all your minions to 3 for the rest of the game.
            // A player enchantment (Humble Blessing, ...e1) whose aura sets Attack, Health and Cost to 3 for every friendly
            // minion in hand and on the board; deck minions take it when drawn, minions summoned later too.
            r.Add(new ContentEntry { Id = HumbleBlessingsAura, Kind = "Support",
                Configure = card => { card.Power = new Power { Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HAND_AND_BOARD,
                    EngineCards.Effect("SetAttack", 3), EngineCards.Effect("SetMaxHealth", 3), EngineCards.Effect("SetCost", 3))
                    { Condition = new SelfCondition(p => p is Minion) } }; } });
            r.Add(new ContentEntry
            {
                Id = HumbleBlessings, Kind = "Signature", Requires = new[] { HumbleBlessingsAura },
                Notes = "Damage taken before the change stays (Health is set to 3 as maximum).",
                Configure = card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(HumbleBlessingsAura, EntityType.CONTROLLER) }; }
            });

            // Favored Racer 3/3 Rush (4): Battlecry: Cast @ random Blessing(s) on this minion. (Improves during run: @ is
            // the entity's TAG_SCRIPT_DATA_NUM_1, set per match from the run's completed matches - DuelsTreasureUpgradeService.Level.)
            r.Add(new ContentEntry
            {
                Id = FavoredRacer, Kind = "Signature", ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "Blessings cast",
                Notes = "Blessings: collectible Paladin spells named 'Blessing of ...' that target a minion, cast on this minion.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var self = s as Minion;
                        if (self == null || self.Zone != c.BoardZone) return;
                        int n = Math.Max(1, self[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        var pool = Blessings();
                        for (int i = 0; i < n && pool.Count > 0; i++)
                        {
                            if (self.Zone != c.BoardZone || self.IsDead) break;
                            var spell = TaskRunner.Create(c, pool[TaskRunner.Next(g, pool.Count)].Id);
                            var cast = new TaskStack { Playables = new List<IPlayable> { spell } };
                            TaskRunner.Run(new PlayTask(PlayType.SPELL, EntityType.SOURCE), g, c, self, null, cast);
                        }
                    }) };
                }
            });

            // Su Leadfoot 2/6 (3): After you summon a minion, it gains Divine Shield and Rush.
            r.Add(new ContentEntry
            {
                Id = SuLeadfoot, Kind = "Signature",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                    {
                        TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var minion = t as Minion;
                            if (minion == null || minion.Zone == null || minion.Zone.Type != Zone.PLAY) return;
                            minion[GameTag.DIVINE_SHIELD] = 1;
                            minion.IsRush = true;
                            // A minion that gains Rush on the turn it entered may attack minions now (engine summon rule).
                            if (minion.Controller == g.CurrentPlayer && !minion.AttackableByRush && minion.NumAttacksThisTurn == 0
                                && !minion.HasCharge)
                            {
                                minion.AttackableByRush = true;
                                g.RushMinions.Add(minion.Id);
                                minion.IsExhausted = false;
                            }
                        })
                    } };
                }
            });
        }

        private static List<Card> blessings;

        internal static List<Card> Blessings()
        {
            // 0.12 exception to the Duels Standard generation pool (checked 2026-11-14): SoloStone's Standard list holds NO
            // "Blessing of ..." spell, so the Standard pool would make Favored Racer do nothing. Its Blessings are cast at once
            // (never given to a player), so the card keeps its original pool: every collectible, implemented Paladin
            // "Blessing of ..." minion spell (any set), as in 0.7.
            if (blessings == null)
                blessings = SabberStoneCore.Model.Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.SPELL && c.Class == CardClass.PALADIN && (c.Name ?? "").StartsWith("Blessing of", StringComparison.Ordinal)
                        && c.PlayRequirements != null && c.PlayRequirements.ContainsKey(PlayReq.REQ_MINION_TARGET))
                    .GroupBy(c => c.Name).Select(gp => gp.OrderBy(c => c.Id, StringComparer.Ordinal).First()).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
            return blessings;
        }

        private static MethodInfo summonDied;

        /// <summary>Summons a random friendly minion that died this game (engine's own Resurrect logic), then leaves it at 1 Health.</summary>
        private static void ResurrectWithOneHealth(Controller c)
        {
            var before = new HashSet<int>(c.BoardZone.Select(m => m.Id));
            if (summonDied == null)
            {
                var complex = typeof(SimpleTask).Assembly.GetType("SabberStoneCore.Tasks.ComplexTask");
                summonDied = complex.GetMethod("SummonRandomMinionThatDied", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            }
            var parameters = summonDied.GetParameters();
            var args = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
            var task = (ISimpleTask)summonDied.Invoke(null, args);
            TaskRunner.Run(task, c.Game, c, c.Hero, null);
            foreach (var m in c.BoardZone)
                if (!before.Contains(m.Id))
                    m[GameTag.DAMAGE] = Math.Max(0, m.Health + m[GameTag.DAMAGE] - 1);
        }
    }

    /// <summary>Runs an ISimpleTask from C# 5 code (Process has 'in' parameters, so it is invoked by reflection).</summary>
    internal static class TaskRunner
    {
        private static MethodInfo process;

        internal static void Run(ISimpleTask task, Game game, Controller controller, IEntity source, IPlayable target)
        {
            Run(task, game, controller, source, target, null);
        }

        internal static void Run(ISimpleTask task, Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            if (process == null) process = typeof(ISimpleTask).GetMethod("Process");
            var simple = task as SimpleTask;
            if (simple != null) simple.ResetState();
            var args = new object[process.GetParameters().Length];
            args[0] = game; args[1] = controller; args[2] = source; args[3] = target;
            if (args.Length > 4) args[4] = stack;
            process.Invoke(task, args);
        }

        private static PropertyInfo randomProp, eventProp;
        private static MethodInfo nextMethod;

        /// <summary>The game's own seeded random (Game.Random is internal): 0..n-1.</summary>
        internal static int Next(Game game, int n)
        {
            if (n <= 1) return 0;
            if (randomProp == null) randomProp = typeof(Game).GetProperty("Random", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var rng = randomProp.GetValue(game, null);
            if (nextMethod == null) nextMethod = rng.GetType().GetMethod("Next", new[] { typeof(int) });
            return (int)nextMethod.Invoke(rng, new object[] { n });
        }

        /// <summary>The current event's target (Game.CurrentEventData is internal), e.g. the defender in an after-attack trigger.</summary>
        internal static IEntity EventTarget(Game game)
        {
            if (eventProp == null) eventProp = typeof(Game).GetProperty("CurrentEventData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var data = eventProp == null ? null : eventProp.GetValue(game, null);
            if (data == null) return null;
            var target = data.GetType().GetProperty("EventTarget", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return target == null ? null : target.GetValue(data, null) as IEntity;
        }

        /// <summary>0.17: a new entity of this card in NO zone, the way the engine's own AddCardTo / Discover create cards, for
        /// cards that go straight to the hand or the deck. Create() below puts the entity into the SETASIDE zone's list, and a
        /// later HandZone/DeckZone.Add does not take it out of that list: the card then stays listed in SETASIDE while it is in
        /// the hand. A Temporary card listed like that crashed every copy of the game (TemporaryRules.OnHandExit on a
        /// half-built clone) - the Forbidden Bargain softlock of 2026-11-14.</summary>
        internal static IPlayable CreateLoose(Controller controller, string cardId)
        {
            var owner = controller;
            var card = SabberStoneCore.Model.Cards.FromId(cardId);
            SabberStoneCore.Model.Zones.IZone zone = null;
            int id = -1, pos = -1; IEntity creator = null;
            return SabberStoneCore.Model.Entities.Entity.FromCard(ref owner, ref card, null, ref zone, ref id, ref pos, ref creator);
        }

        /// <summary>A new entity of this card in the controller's SETASIDE zone (engine Entity.FromCard; 'in' params by ref).
        /// Use it for cards that are cast/played from SETASIDE; use CreateLoose for cards that go to the hand or deck.</summary>
        internal static IPlayable Create(Controller controller, string cardId)
        {
            var owner = controller;
            var card = SabberStoneCore.Model.Cards.FromId(cardId);
            var zone = (SabberStoneCore.Model.Zones.IZone)controller.SetasideZone;
            int id = -1, pos = -1; IEntity creator = null;
            return SabberStoneCore.Model.Entities.Entity.FromCard(ref owner, ref card, null, ref zone, ref id, ref pos, ref creator);
        }
    }
}
