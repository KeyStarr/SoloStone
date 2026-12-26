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
    /// Star Student Stelina (Demon Hunter), final-season Duels hero (guest hero 124). Card ids, costs and texts are the
    /// client's own (data\duels-catalog.json); tokens are the client's cards the texts name (Illidari Initiate BT_036t,
    /// Second Slice BT_175t, Demon Companions SCH_600t1-3), imported into the catalog because the engine lacks them.
    /// </summary>
    internal static class StelinaContent
    {
        internal const string Hero = "PVPDR_Hero_Stelina";
        // Hero Powers
        internal const string InfernalStrike = "PVPDR_SCH_DemonHunterp1", InfernalStrikeE = "PVPDR_SCH_DemonHunterp1e";
        internal const string Outlander = "PVPDR_DMF_DemonHunterp1";
        internal const string IllidariStrike = "PVPDR_YOP_DemonHunterP1";
        // Signature Treasures
        internal const string SummoningRitual = "PVPDR_SCH_DemonHuntert2", SummoningRitualE = "PVPDR_SCH_DemonHuntert2e1";
        internal const string MoargOutcast = "PVPDR_DMF_DemonHuntert1";
        internal const string GiftOfTheLegion = "PVPDR_035", GiftOfTheLegionE = "PVPDR_035e";
        internal const string BindingChains = "PVPDR_YOP_DemonHuntert1", BindingChainsE = "PVPDR_YOP_DemonHuntert1e1";
        internal const string BladeOfQuickening = "PVPDR_YOP_DemonHuntert2", BladeOfQuickeningE = "PVPDR_YOP_DemonHuntert2e1";
        internal const string TraktamerAelessa = "PVPDR_YOP_DemHun";
        // client tokens
        internal const string IllidariInitiate = "BT_036t", SecondSlice = "BT_175t", SecondSliceE = "BT_175e";
        internal const string Reffuh = "SCH_600t1", Shima = "SCH_600t2", Kolek = "SCH_600t3", KolekE = "SCH_600t3e";
        internal static readonly string[] Companions = { Reffuh, Shima, Kolek };

        internal static readonly string[] Powers = { InfernalStrike, Outlander, IllidariStrike };
        internal static readonly string[] Treasures = { SummoningRitual, MoargOutcast, GiftOfTheLegion, BindingChains, BladeOfQuickening, TraktamerAelessa };

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- tokens -------------------------------------------------------------------------------------------------
            Support(r, IllidariInitiate, card => { });                                  // 1/1 Rush (client tags)
            Support(r, Reffuh, card => { });                                            // 2/1 Charge
            Support(r, Shima, card => { });                                             // 2/2 Taunt
            Support(r, KolekE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1)) }; });
            Support(r, Kolek, card => { card.Power = new Power { Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.BOARD_EXCEPT_SOURCE, KolekE) }; }, KolekE);
            Support(r, SecondSliceE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2)) { IsOneTurnEffect = true } }; });
            Support(r, SecondSlice, card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(SecondSliceE, EntityType.HERO) }; }, SecondSliceE);

            // ---- Hero Powers --------------------------------------------------------------------------------------------

            // Infernal Strike (1): Gain +1 Attack this turn. After your hero attacks and kills a minion, get a Second Slice.
            // ("$a1" in the client text is the +1 of the base Demon Hunter power.) The one-turn hero enchantment carries
            // both the Attack and the after-attack trigger, so both end with the turn.
            Support(r, InfernalStrikeE, card =>
            {
                card.Power = new Power
                {
                    Enchant = new Enchant(Fx("Attack_N", 1)) { IsOneTurnEffect = true },
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var killed = TaskRunner.EventTarget(g) as Minion;
                            if (killed == null || !(killed.IsDead || killed.ToBeDestroyed || killed.Health <= 0)) return;
                            if (c.HandZone.IsFull) return;
                            TaskRunner.Run(new AddCardTo(SecondSlice, EntityType.HAND), g, c, (IPlayable)s, null);
                        })
                    }
                };
            }, SecondSlice);
            r.Add(new ContentEntry { Id = InfernalStrike, Kind = "HeroPower", Requires = new[] { InfernalStrikeE },
                Configure = card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(InfernalStrikeE, EntityType.HERO) }; } });

            // Outlander (1): If you played an Outcast card this turn, Discover a Fel spell.
            // Usable only after an Outcast card this turn (the client greys it out otherwise).
            r.Add(new ContentEntry
            {
                Id = Outlander, Kind = "HeroPower",
                Notes = "Fel spells: collectible spells of school Fel that the hero's class may use. Bot search clones do not see 'played an Outcast card' (AI uses it only in the live game).",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_HAND_NOT_FULL, 0 } });
                    EngineCards.AddPlayAvailability(card, (c, k) => DuelsEngineHooks.PlayedOutcastThisTurn(c));
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!DuelsEngineHooks.PlayedOutcastThisTurn(c)) return;
                        var pool = FelSpells(c);
                        if (pool.Count == 0) return;
                        var offers = new List<Card>();
                        var left = new List<Card>(pool);
                        while (offers.Count < 3 && left.Count > 0) { int i = TaskRunner.Next(g, left.Count); offers.Add(left[i]); left.RemoveAt(i); }
                        var ctx = new SabberStoneCore.EffectSystem.EffectContext(g, c.Id, s.Id, null, stack);
                        ctx.Discover(offers.ToArray(), ChoiceAction.HAND, null);
                    }) };
                }
            });

            // Illidari Strike (2): Choose an enemy minion. Summon two 1/1 Illidari with Rush to attack it.
            r.Add(new ContentEntry
            {
                Id = IllidariStrike, Kind = "HeroPower", Requires = new[] { IllidariInitiate },
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int>
                        { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }, { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var target = t as Minion;
                        for (int i = 0; i < 2; i++)
                        {
                            var initiate = SummonOne(g, c, IllidariInitiate, (IPlayable)s);
                            if (initiate != null && Alive(target)) Attack(g, c, initiate, target);
                        }
                    }) };
                }
            });

            // ---- Signature Treasures ----------------------------------------------------------------------------------------

            // Summoning Ritual (5): Summon 3 Demons from your deck. They are Dormant for 2 turns.
            Support(r, SummoningRitualE, card => { card.Power = new Power(); });   // Dormant condition (engine needs a Power, as JAIL_997e3)
            r.Add(new ContentEntry
            {
                Id = SummoningRitual, Kind = "Signature", Requires = new[] { SummoningRitualE },
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 3 && !c.BoardZone.IsFull; i++)
                        {
                            var demons = c.DeckZone.Where(e => e is Minion && e.Card.IsRace(Race.DEMON)).ToList();
                            if (demons.Count == 0) break;
                            var pick = demons[TaskRunner.Next(g, demons.Count)];
                            var pickStack = new TaskStack { Playables = new List<IPlayable> { pick } };
                            TaskRunner.Run(new RemoveFromDeck(EntityType.STACK), g, c, (IPlayable)s, null, pickStack);
                            TaskRunner.Run(new SummonTask(), g, c, (IPlayable)s, null, pickStack);
                            var minion = pick as Minion;
                            if (minion != null && minion.Zone == c.BoardZone) DormantRules.Make(minion, 2, SummoningRitualE, s);
                        }
                    }) };
                }
            });

            // Mo'arg Outcast 3/3 Demon (3): After you play the left- or right-most card, replay it (targets chosen randomly).
            r.Add(new ContentEntry
            {
                Id = MoargOutcast, Kind = "Signature",
                Notes = "Replay = a copy is auto-played by the engine (AutoPlayRules: minions with their Battlecry, spells cast, random targets). Not while a choice is pending.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var played = t;
                            var mo = s as Minion;
                            if (played == null || mo == null || mo.Zone != c.BoardZone || played.Id == mo.Id) return;
                            if (!DuelsEngineHooks.PlayedFromEdge(played)) return;
                            if (g.Resolution.HasSuspendedEffect || c.Choice != null) return;
                            var copy = TaskRunner.Create(c, played.Card.Id);
                            AutoPlayRules.Play(copy, mo, false, false, true);
                        })
                    } };
                }
            });

            // Gift of the Legion (3): Gain +1 Attack for each minion that died this turn. Outcast: Return this to your hand.
            Support(r, GiftOfTheLegionE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1)) { IsOneTurnEffect = true } }; });
            r.Add(new ContentEntry
            {
                Id = GiftOfTheLegion, Kind = "Signature", Requires = new[] { GiftOfTheLegionE },
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int died = c.NumFriendlyMinionsThatDiedThisTurn + c.Opponent.NumFriendlyMinionsThatDiedThisTurn;
                        for (int i = 0; i < died; i++) TaskRunner.Run(new AddEnchantmentTask(GiftOfTheLegionE, EntityType.HERO), g, c, (IPlayable)s, null);
                        if (OutcastRules.PlayedFromEdge((IPlayable)s) && !c.HandZone.IsFull)
                            TaskRunner.Run(new AddCardTo(GiftOfTheLegion, EntityType.HAND), g, c, (IPlayable)s, null);
                    }) };
                }
            });

            // Binding Chains (3): Three random enemy minions go Dormant for 2 turns.
            Support(r, BindingChainsE, card => { card.Power = new Power(); });   // Dormant condition (engine needs a Power, as JAIL_997e3)
            r.Add(new ContentEntry
            {
                Id = BindingChains, Kind = "Signature", Requires = new[] { BindingChainsE },
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var targets = c.Opponent.BoardZone.Where(m => !m.IsDormant && !m.IsDead && !m.ToBeDestroyed).ToList();
                        for (int i = 0; i < 3 && targets.Count > 0; i++)
                        {
                            var m = targets[TaskRunner.Next(g, targets.Count)];
                            targets.Remove(m);
                            DormantRules.Make(m, 2, BindingChainsE, s);
                        }
                    }) };
                }
            });

            // Blade of Quickening 4/2 weapon (4): Battlecry: Draw @ Outcast card(s). They cost (1) less. (Improves during run.)
            Support(r, BladeOfQuickeningE, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 1)) }; });
            r.Add(new ContentEntry
            {
                Id = BladeOfQuickening, Kind = "Signature", Requires = new[] { BladeOfQuickeningE }, ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "Outcast cards drawn",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        for (int i = 0; i < n; i++)
                        {
                            var outcast = c.DeckZone.Where(e => e.Card[GameTag.OUTCAST] == 1).ToList();
                            if (outcast.Count == 0) break;
                            var pick = outcast[TaskRunner.Next(g, outcast.Count)];
                            var drawn = Generic.Draw(c, pick);
                            if (drawn != null && drawn.Zone == c.HandZone)
                                TaskRunner.Run(new AddEnchantmentTask(BladeOfQuickeningE, EntityType.TARGET), g, c, (IPlayable)s, drawn);
                        }
                    }) };
                }
            });

            // Traktamer Aelessa 2/5 (3): After your hero attacks, summon a random Demon Companion attacking the same target.
            r.Add(new ContentEntry
            {
                Id = TraktamerAelessa, Kind = "Signature", Requires = new[] { Reffuh, Shima, Kolek },
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var aelessa = s as Minion;
                            if (aelessa == null || aelessa.Zone != c.BoardZone || aelessa.IsDead) return;
                            var defender = TaskRunner.EventTarget(g) as ICharacter;
                            var companion = SummonOne(g, c, Companions[TaskRunner.Next(g, Companions.Length)], aelessa);
                            if (companion != null && Alive(defender) && defender.Controller != c) Attack(g, c, companion, defender);
                        })
                    } };
                }
            });
        }

        // ---- helpers -----------------------------------------------------------------------------------------------------

        private static bool Alive(ICharacter c)
        {
            if (c == null || c.IsDead || c.ToBeDestroyed || c.Health <= 0) return false;
            var m = c as Minion;
            return m == null || (m.Zone == m.Controller.BoardZone && !m.Untouchable);
        }

        /// <summary>Summons one token for the controller; returns it when it is on the board.</summary>
        private static Minion SummonOne(Game g, Controller c, string cardId, IPlayable source)
        {
            if (c.BoardZone.IsFull) return null;
            var before = new HashSet<int>(c.BoardZone.Select(m => m.Id));
            TaskRunner.Run(new SummonTask(cardId), g, c, source, null);
            return c.BoardZone.FirstOrDefault(m => !before.Contains(m.Id));
        }

        /// <summary>A forced attack, as the engine's Illidari Inquisitor does it.</summary>
        private static void Attack(Game g, Controller c, Minion attacker, ICharacter defender)
        {
            if (attacker == null || attacker.IsDead || attacker.Zone != c.BoardZone) return;
            TaskRunner.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), g, c, attacker, (IPlayable)defender);
        }

        private static List<Card> felSpells;

        internal static List<Card> FelSpells(Controller c)
        {
            // recomputed per use (cheap: the generation pool is cached)
            felSpells = DuelsGenerationPool.Spells(k => k[GameTag.SPELL_SCHOOL] == 7);   // 0.12: Duels Standard generation pool
            return felSpells.Where(k => k.Class == CardClass.NEUTRAL || k.Class == c.HeroClass || k.Class == CardClass.DEMONHUNTER && c.HeroClass == CardClass.DEMONHUNTER)
                .GroupBy(k => k.Name).Select(gp => gp.First()).ToList();
        }
    }
}
