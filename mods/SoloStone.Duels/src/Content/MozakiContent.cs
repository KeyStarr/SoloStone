using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Mozaki, Master Duelist (Mage), final-season Duels hero (guest hero 127), 0.8. Card ids, costs and texts are the
    /// client's own (data\duels-catalog.json). Tokens: Ice Shard (PVPDR_YOP_MageP1m1) and Devouring Hunger
    /// (PVPDR_YOP_MageT1t) are Duels cards; the other Wheel of Yogg-Saron outcomes (DMF_004t1-t4, t6, enchantment
    /// DMF_004t1e) were imported from the client DBF because the engine has no Wheel of Yogg-Saron at all.
    /// The engine has no Spellburst either: Embercaster's is scripted here (after its owner casts a spell, once).
    /// </summary>
    internal static class MozakiContent
    {
        internal const string Hero = "PVPDR_Hero_Mozaki";
        // Hero Powers
        internal const string FrostShards = "PVPDR_YOP_MageP1", IceShard = "PVPDR_YOP_MageP1m1";
        internal const string SecretStudies = "PVPDR_DMF_Magep1";
        internal const string WyrmBolt = "PVPDR_SCH_Magep3", ManaWyrm = "NEW1_012";
        // Signature Treasures
        internal const string WandOfDueling = "PVPDR_SCH_Maget3";
        internal const string ElementalLearning = "PVPDR_042", ElementalLearningE = "PVPDR_042e";
        internal const string InfiniteArcane = "PVPDR_SCH_Maget5", InfiniteArcaneE = "PVPDR_SCH_Maget5e", InfiniteArcaneDiscount = "PVPDR_SCH_Maget5e2";
        internal const string YoggTasties = "PVPDR_YOP_MageT1";
        internal const string Embercaster = "PVPDR_YOP_MageT3";
        internal const string BritzBlazebucket = "PVPDR_YOP_RogMagT1", AfterImage = "PVPDR_YOP_RogMagT1e";
        // Wheel of Yogg-Saron
        internal const string Mysterybox = "DMF_004t1", Prizes = "DMF_004t1e", HandOfFate = "DMF_004t2", CurseOfFlesh = "DMF_004t3",
            MindflayerGoggles = "DMF_004t4", DevouringHunger = "PVPDR_YOP_MageT1t", RodOfRoasting = "DMF_004t6", Pyroblast = "EX1_279";

        internal static readonly string[] Powers = { FrostShards, SecretStudies, WyrmBolt };
        internal static readonly string[] Treasures = { WandOfDueling, ElementalLearning, InfiniteArcane, YoggTasties, Embercaster, BritzBlazebucket };

        /// <summary>The wheel's six segments in the order of the client's DMF_004t1..t6 cards; Devouring Hunger is the
        /// Duels version (PVPDR_YOP_MageT1t, whose client data points at DMF_004t5). Odds (wiki, Wheel of Yogg-Saron):
        /// Rod of Roasting 5%, each of the other five 19%.</summary>
        internal static readonly string[] Wheel = { Mysterybox, HandOfFate, CurseOfFlesh, MindflayerGoggles, DevouringHunger, RodOfRoasting };
        internal static readonly int[] WheelOdds = { 19, 19, 19, 19, 19, 5 };
        /// <summary>The number the client's wheel spell reads from META_DATA EFFECT_SELECTION (DarkmoonWheelSpell ->
        /// PlayMaker int "YoggWheelOutcome") for each segment, same order as Wheel. See WheelSelectionSource.</summary>
        internal static int[] WheelSelection = { 1, 2, 3, 4, 5, 6 };
        internal static string WheelSelectionSource = "ASSUMPTION: segments numbered 1-6 in DMF_004t1..t6 order";
        internal const int RodCap = 60;

        /// <summary>Private tags (outside the client's range): Embercaster's Spellburst was used; an entity is a card of
        /// its owner's deck destroyed by Infinite Arcane (kept in SETASIDE so bot search clones keep it too).</summary>
        internal const GameTag SpellburstUsed = DuelsSpellburst.Used, DestroyedByArcane = (GameTag)32111;
        internal const GameTag Spellburst = DuelsSpellburst.Keyword;   // client SPELLBURST keyword (card data)

        internal static int LastWheel = -1;                  // tests: the last segment index the wheel landed on
        internal static int ForceWheel = -1;                 // tests only: >= 0 lands on that segment

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        private static readonly Dictionary<PlayReq, int> AnyTarget = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } };

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- tokens and enchantments --------------------------------------------------------------------------------
            // Ice Shard 2/1 Elemental (2): Freeze any character damaged by this minion. The client card carries the FREEZE
            // keyword, which the engine applies itself (as for Water Elemental).
            Support(r, IceShard, card => { });
            Support(r, ElementalLearningE, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 2)) }; });
            Support(r, InfiniteArcaneDiscount, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 2)) }; });
            Support(r, Prizes, card => { card.Power = new Power { Enchant = new Enchant(Fx("SetCost", 0)) { IsOneTurnEffect = true } }; });
            Support(r, AfterImage, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var e = s as Enchantment;
                        var m = e == null ? null : e.Target as Minion;
                        var hit = t as Minion ?? TaskRunner.EventTarget(g) as Minion;
                        if (m == null || (hit != null && hit != m) || m.IsDead || m.ToBeDestroyed) return;
                        m.Destroy();
                    })
                } };
            });

            // ---- Hero Powers --------------------------------------------------------------------------------------------

            // Frost Shards (1): Deal $1 damage. Add a 2/1 Ice Shard that Freezes to your hand.
            r.Add(new ContentEntry
            {
                Id = FrostShards, Kind = "HeroPower", Requires = new[] { IceShard },
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, AnyTarget);
                    // Presentation (0.10): the client CardDef of Frost Shards has no play effect, so the server sends it
                    // (DuelsFx): a frost lance from the hero to the target around the damage, then a frost spawn-to-hand
                    // around the Ice Shard.
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        DuelsFx.SubSpell(g, c.Hero, DuelsFx.FrostLanceMissile, new IEntity[] { t },
                            () => TaskRunner.Run(new DamageTask(1, EntityType.TARGET), g, c, s, t));
                        if (!c.HandZone.IsFull)
                            DuelsFx.SubSpell(g, s, DuelsFx.FrostSpawnToHand, null, () => TaskRunner.Run(new AddCardTo(IceShard, EntityType.HAND), g, c, s, null));
                    }) };
                }
            });

            // Secret Studies (1): Draw a Secret.
            r.Add(new ContentEntry
            {
                Id = SecretStudies, Kind = "HeroPower",
                Notes = "Nothing happens when the deck has no Secret (the power can still be used, as in the client).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var secrets = c.DeckZone.Where(e => e.Card.IsSecret).ToList();
                        if (secrets.Count == 0) return;
                        Generic.Draw(c, secrets[TaskRunner.Next(g, secrets.Count)]);
                    }) };
                }
            });

            // Wyrm Bolt (2): Deal $1 damage. If this kills a minion, summon a 1/3 Mana Wyrm.
            r.Add(new ContentEntry
            {
                Id = WyrmBolt, Kind = "HeroPower",
                Notes = "Mana Wyrm is the engine's NEW1_012 (1/3, the card the text names).",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, AnyTarget);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var minion = t as Minion;
                        TaskRunner.Run(new DamageTask(1, EntityType.TARGET), g, c, s, t);
                        // Presentation (0.10): the damage uses Wyrm Bolt's own CardDef play effect (arcane bolt); the Mana Wyrm
                        // is summoned in a nested block with SubOption 0, which plays its CardDef sub-option effect
                        // (ReuseFX_CustomSpawn_Arcane_Hop_Super) - the spawn the card was built with.
                        if (minion != null && (minion.IsDead || minion.ToBeDestroyed || minion.Health <= 0) && !c.BoardZone.IsFull)
                            DuelsFx.SubOption(g, (IPlayable)s, 0, null, () => TaskRunner.Run(new SummonTask(ManaWyrm), g, c, s, null));
                    }) };
                }
            });

            // ---- Signature Treasures ------------------------------------------------------------------------------------

            // Wand of Dueling 0/5 weapon (1): Your Hero Power deals 1 extra damage. After each use, lose 1 Durability.
            r.Add(new ContentEntry
            {
                Id = WandOfDueling, Kind = "Signature",
                Configure = card =>
                {
                    card.Power = new Power
                    {
                        Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HERO, new Effect(GameTag.HEROPOWER_DAMAGE, EffectOperator.ADD, 1)),
                        Trigger = new Trigger(TriggerType.INSPIRE) { SingleTask = new DamageWeaponTask(false) }
                    };
                }
            });

            // Elemental Learning (3): Add three random Elementals to your hand. Reduce their Cost by (2) if you played an
            // Elemental last turn.
            r.Add(new ContentEntry
            {
                Id = ElementalLearning, Kind = "Signature", Requires = new[] { ElementalLearningE },
                Notes = "Random Elementals: collectible Elemental minions of any class in the match format.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        bool cheaper = c.NumElementalsPlayedLastTurn > 0;
                        var pool = Elementals(g);
                        // Presentation (0.10): no play effect in its client CardDef: a fire spawn-to-hand (DuelsFx).
                        DuelsFx.SubSpell(g, s, DuelsFx.FireSpawnToHand, null, () =>
                        {
                            for (int i = 0; i < 3 && pool.Count > 0 && !c.HandZone.IsFull; i++)
                            {
                                var added = AddToHand(g, c, pool[TaskRunner.Next(g, pool.Count)].Id, (IPlayable)s);
                                if (added != null && cheaper) TaskRunner.Run(new AddEnchantmentTask(ElementalLearningE, EntityType.TARGET), g, c, (IPlayable)s, added);
                            }
                        });
                    }) };
                }
            });

            // Infinite Arcane (9): Destroy your deck. Each turn, Discover a card from your destroyed deck to draw. It costs (2) less.
            Support(r, InfiniteArcaneE, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) => DiscoverFromDestroyed(g, c, (IPlayable)s, stack))
                } };
            }, InfiniteArcaneDiscount);
            r.Add(new ContentEntry
            {
                Id = InfiniteArcane, Kind = "Signature", Requires = new[] { InfiniteArcaneE, InfiniteArcaneDiscount },
                Notes = "The destroyed cards leave the deck for the owner's SETASIDE zone (marked); each start of the owner's turn offers up to 3 different ones. The chosen card is a new copy (2 cheaper) and leaves the pool.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var e in c.DeckZone.ToList())
                        {
                            c.DeckZone.Remove(e);
                            c.SetasideZone.Add(e);
                            e[DestroyedByArcane] = 1;
                        }
                        TaskRunner.Run(new AddEnchantmentTask(InfiniteArcaneE, EntityType.CONTROLLER), g, c, (IPlayable)s, null);
                    }) };
                }
            });

            // Yogg-tastic Tasties (10): Spin the Wheel of Yogg-Saron. Costs (@) less. (Improves during run.)
            Support(r, Mysterybox, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int n = Math.Min(c.NumSpellsPlayedThisGame, 100);
                    for (int i = 0; i < n && !GameOver(g); i++) TaskRunner.Run(new CastRandomSpellTask(), g, c, s, null);
                }) };
            });
            Support(r, HandOfFate, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = RandomSpells(g);
                    while (!c.HandZone.IsFull && pool.Count > 0)
                    {
                        var added = AddToHand(g, c, pool[TaskRunner.Next(g, pool.Count)].Id, (IPlayable)s);
                        if (added == null) break;
                        TaskRunner.Run(new AddEnchantmentTask(Prizes, EntityType.TARGET), g, c, (IPlayable)s, added);
                    }
                }) };
            }, Prizes);
            Support(r, CurseOfFlesh, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = RandomMinions(g, -1);
                    foreach (var side in new[] { c, c.Opponent })
                        for (int guard = 0; guard < 7 && !side.BoardZone.IsFull && pool.Count > 0; guard++)
                        {
                            var id = pool[TaskRunner.Next(g, pool.Count)].Id;
                            if (side == c) TaskRunner.Run(new SummonTask(id), g, c, s, null);
                            else TaskRunner.Run(new SummonOpTask(id), g, c, s, null);
                        }
                    foreach (var m in c.BoardZone.ToList()) GiveRush(m);
                }) };
            });
            Support(r, MindflayerGoggles, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var enemies = c.Opponent.BoardZone.Where(m => !m.Untouchable).ToList();
                    for (int i = 0; i < 3 && enemies.Count > 0; i++)
                    {
                        var m = enemies[TaskRunner.Next(g, enemies.Count)];
                        enemies.Remove(m);
                        TaskRunner.Run(new ControlTask(EntityType.TARGET), g, c, s, m);
                    }
                }) };
            });
            Support(r, DevouringHunger, card => { card.Power = new Power { PowerTask = new DestroyTask(EntityType.ALLMINIONS) }; });
            Support(r, RodOfRoasting, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < RodCap && !GameOver(g); i++)
                        TaskRunner.Run(new CastRandomSpellTask(), g, c, s, TaskRunner.Create(c, Pyroblast));
                }) };
            });
            r.Add(new ContentEntry
            {
                Id = YoggTasties, Kind = "Signature", ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(0), UpgradeMeaning = "cost reduction",
                Requires = new[] { Mysterybox, HandOfFate, CurseOfFlesh, MindflayerGoggles, DevouringHunger, RodOfRoasting },
                Notes = "Wheel odds from the wiki (Rod 5%, others 19%); Rod of Roasting stops at 60 Pyroblasts. Discount 0..7 by level (+1 per level, levels after 2,4,5,7,9,11,13 completed matches) is an assumption (only the level-0 value 0 is client data).",
                Configure = card =>
                {
                    card.Power = new Power
                    {
                        Aura = new SabberStoneCore.Auras.AdaptiveCostEffect(p => Math.Max(0, p[GameTag.TAG_SCRIPT_DATA_NUM_1])),
                        PowerTask = new CustomTask((g, c, s, t, stack) => SpinWheel(g, c, (IPlayable)s))
                    };
                }
            });

            // Embercaster 4/5 (5): Spellburst: Add 3 copies of the spell to your hand.
            r.Add(new ContentEntry
            {
                Id = Embercaster, Kind = "Signature",
                Notes = "Spellburst scripted here (the engine has none): the first spell its owner casts while it is on the board, then the keyword is spent (SPELLBURST = 0).",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = DuelsSpellburst.Create((g, c, self, spell) =>
                    {
                        for (int i = 0; i < 3 && !c.HandZone.IsFull; i++) AddToHand(g, c, spell.Card.Id, self);
                    }) };
                }
            });

            // Britz Blazebucket 3/3 (3): After you play a spell, summon two random minions of the same Cost that die when
            // they take damage.
            r.Add(new ContentEntry
            {
                Id = BritzBlazebucket, Kind = "Signature", Requires = new[] { AfterImage },
                Notes = "'Same Cost' = the spell's cost when it was cast; random collectible minions of any class in the match format. Every spell its owner casts counts (also ones cast by other effects).",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var britz = s as Minion;
                            var spell = t as Spell;
                            if (britz == null || spell == null || britz.Zone != c.BoardZone) return;
                            int cost = Math.Max(0, spell.Cost);
                            var pool = RandomMinions(g, cost);
                            for (int i = 0; i < 2 && pool.Count > 0 && !c.BoardZone.IsFull; i++)
                            {
                                var m = SummonOne(g, c, pool[TaskRunner.Next(g, pool.Count)].Id, britz);
                                if (m != null) TaskRunner.Run(new AddEnchantmentTask(AfterImage, EntityType.TARGET), g, c, britz, m);
                            }
                        })
                    } };
                }
            });
        }

        // ---- Wheel of Yogg-Saron ---------------------------------------------------------------------------------------

        internal static int PickWheel(Game g)
        {
            if (ForceWheel >= 0 && ForceWheel < Wheel.Length) return ForceWheel;
            int roll = TaskRunner.Next(g, WheelOdds.Sum()), acc = 0;
            for (int i = 0; i < WheelOdds.Length; i++) { acc += WheelOdds[i]; if (roll < acc) return i; }
            return Wheel.Length - 1;
        }

        /// <summary>Lands on a segment, tells the client's wheel spell which one (META_DATA EFFECT_SELECTION inside the
        /// Tasties POWER block, read by DarkmoonWheelSpell), then casts that segment's spell from the Tasties.</summary>
        private static void SpinWheel(Game g, Controller c, IPlayable source)
        {
            int i = PickWheel(g);
            LastWheel = i;
            if (g.History)
                g.PowerHistory.Add(new SabberStoneCore.Kettle.PowerHistoryMetaData { Type = MetaDataType.EFFECT_SELECTION, Data = WheelSelection[i], Info = new List<int>() });
            var outcome = TaskRunner.Create(c, Wheel[i]);
            TaskRunner.Run(new CastRandomSpellTask(), g, c, source, outcome);
        }

        internal static bool GameOver(Game g)
        {
            return g.State == State.COMPLETE || g.Player1.Hero.Health <= 0 || g.Player2.Hero.Health <= 0
                || g.Player1.Hero.ToBeDestroyed || g.Player2.Hero.ToBeDestroyed;
        }

        // ---- Infinite Arcane ------------------------------------------------------------------------------------------

        internal static List<IPlayable> DestroyedPool(Controller c)
        {
            return c.SetasideZone.Where(e => e[DestroyedByArcane] == 1).ToList();
        }

        private static void DiscoverFromDestroyed(Game g, Controller c, IPlayable source, TaskStack stack)
        {
            var pool = DestroyedPool(c);
            if (pool.Count == 0 || c.HandZone.IsFull) return;
            var distinct = pool.GroupBy(e => e.Card.Id).Select(gp => gp.First().Card).ToList();
            var offers = new List<Card>();
            while (offers.Count < 3 && distinct.Count > 0) { int k = TaskRunner.Next(g, distinct.Count); offers.Add(distinct[k]); distinct.RemoveAt(k); }
            var ctx = new SabberStoneCore.EffectSystem.EffectContext(g, c.Id, source.Id, null, stack);
            ctx.Discover(offers.ToArray(), ChoiceAction.HAND, new CustomTask((g2, c2, s2, chosen, st) =>
            {
                if (chosen == null) return;
                var used = DestroyedPool(c2).FirstOrDefault(e => e.Card.Id == chosen.Card.Id);
                if (used != null) used[DestroyedByArcane] = 0;
                TaskRunner.Run(new AddEnchantmentTask(InfiniteArcaneDiscount, EntityType.TARGET), g2, c2, (IPlayable)s2, chosen);
            }));
        }

        // ---- helpers --------------------------------------------------------------------------------------------------

        /// <summary>Rush granted after the summon (Curse of Flesh). 0.12 fix: the engine readies a Rush minion only when it is
        /// summoned WITH Rush (Generic summon: IsExhausted=false, AttackableByRush, Game.RushMinions); granting it later
        /// left the minion exhausted, so Curse of Flesh's minions could never attack (an earlier test passed only when the
        /// random results included a Charge minion). Same three steps here, for a minion of the current player that entered
        /// the board this turn and has not attacked.</summary>
        private static void GiveRush(Minion m)
        {
            if (m == null) return;
            if (!m.IsRush) m.IsRush = true;
            var g = m.Game;
            if (m.HasCharge || m[GameTag.NUM_TURNS_IN_PLAY] != 0 || m.Zone != m.Controller.BoardZone || m.Controller != g.CurrentPlayer || m.NumAttacksThisTurn != 0) return;
            m.IsExhausted = false;
            m.AttackableByRush = true;
            if (!g.RushMinions.Contains(m.Id)) g.RushMinions.Add(m.Id);
        }

        internal static IPlayable AddToHand(Game g, Controller c, string cardId, IPlayable source)
        {
            if (c.HandZone.IsFull) return null;
            var before = new HashSet<int>(c.HandZone.Select(e => e.Id));
            TaskRunner.Run(new AddCardTo(cardId, EntityType.HAND), g, c, source, null);
            return c.HandZone.FirstOrDefault(e => !before.Contains(e.Id));
        }

        internal static Minion SummonOne(Game g, Controller c, string cardId, IPlayable source)
        {
            if (c.BoardZone.IsFull) return null;
            var before = new HashSet<int>(c.BoardZone.Select(m => m.Id));
            TaskRunner.Run(new SummonTask(cardId), g, c, source, null);
            return c.BoardZone.FirstOrDefault(m => !before.Contains(m.Id));
        }

        internal static IEnumerable<Card> FormatPool(Game g)
        {
            // 0.12: the Duels generation pool (SoloStone Standard, implemented, deny list), not the match format: Duels
            // matches run as FT_WILD, so the format pool handed out Wild cards (Connections, user report 2026-11-14).
            return DuelsGenerationPool.All();
        }

        internal static List<Card> Elementals(Game g)
        {
            return FormatPool(g).Where(k => k.Type == CardType.MINION && k.IsRace(Race.ELEMENTAL)).OrderBy(k => k.Id, StringComparer.Ordinal).ToList();
        }

        internal static List<Card> RandomSpells(Game g)
        {
            return FormatPool(g).Where(k => k.Type == CardType.SPELL && !k.IsQuest).OrderBy(k => k.Id, StringComparer.Ordinal).ToList();
        }

        /// <summary>cost &lt; 0: any cost.</summary>
        internal static List<Card> RandomMinions(Game g, int cost)
        {
            return FormatPool(g).Where(k => k.Type == CardType.MINION && (cost < 0 || k.Cost == cost)).OrderBy(k => k.Id, StringComparer.Ordinal).ToList();
        }
    }
}
