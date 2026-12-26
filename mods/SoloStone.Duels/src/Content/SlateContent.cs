using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    using Game = SabberStoneCore.Model.Game;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Professor Slate (Hunter), final-season Duels hero (guest hero 125), 0.12. Card ids, costs, stats and texts are the
    /// client's own (data\duels-catalog.json); final versions per the hearthstone.wiki.gg patch histories (read 2026-11-14):
    /// Slate's Syringe 2 Mana "up to 4" (23.0 / 25.2.2), Bonecrusher 6 Mana 5/3 Beast Rush (25.4.3), Deathstrider 3 Mana 2/3
    /// Beast (25.4.3), Carrot on a Stick 3 Mana 1/3 (26.6.2), Traktamer Aelessa 3 Mana 2/5 (shared with Stelina).
    ///
    /// SOLOSTONE-CUSTOM (user ruling 2026-11-14, too few Hunter Secrets in the SoloStone Standard pool):
    ///  - the client's Savage Secrets (PVPDR_YOP_HunterP1) is played as "Savage Instincts": Passive, after you play your
    ///    first Beast each turn, a random 2-Cost Beast; its art and id are the original's, its name and text are replaced
    ///    for this card only (Plugin\DuelsCardText);
    ///  - Stalking Pride (PVPDR_DMF_Huntert2, 4 Mana): one random Beast, repeated for each Beast you've played this game,
    ///    at most 2 repeats.
    /// Random Beasts come from the Duels Standard generation pool (DuelsGenerationPool).
    /// </summary>
    internal static class SlateContent
    {
        internal const string Hero = "PVPDR_Hero_Slate";
        // Hero Powers
        internal const string SurvivalTraining = "PVPDR_SCH_Hunterp1", SurvivalTrainingE = "PVPDR_SCH_Hunterp1e1";
        internal const string DeathGames = "PVPDR_DMF_Hunterp1";
        internal const string SavageInstincts = "PVPDR_YOP_HunterP1";          // client card: Savage Secrets
        // Signature Treasures
        internal const string SlatesSyringe = "PVPDR_036", Syringed = "PVPDR_036e", Infused = "PVPDR_036e2";
        internal const string Bonecrusher = "PVPDR_SCH_Huntert2";
        internal const string StalkingPride = "PVPDR_DMF_Huntert2";
        internal const string Deathstrider = "PVPDR_YOP_HunterT1";
        internal const string CarrotOnAStick = "PVPDR_YOP_HunterT2", BeastlyVigor = "PVPDR_YOP_HunterT2e";
        internal const string TraktamerAelessa = StelinaContent.TraktamerAelessa;

        internal static readonly string[] Powers = { SurvivalTraining, DeathGames, SavageInstincts };
        internal static readonly string[] Treasures = { TraktamerAelessa, CarrotOnAStick, Deathstrider, StalkingPride, Bonecrusher, SlatesSyringe };

        // ---- SoloStone-custom texts (shown only for these Duels-only card ids) -----------------------------------------
        internal const string SavageInstinctsName = "Savage Instincts";
        internal const string SavageInstinctsText = "After you play your first Beast each turn, add a random 2-Cost Beast to your hand.";
        internal const string StalkingPrideText = "Summon a random Beast. Repeat for each Beast you've played this game (up to 2 times).";
        internal const int StalkingPrideMaxRepeats = 2;

        // ---- labelled approximations (config section "Slate"; the wiki documents none of them) -------------------------
        /// <summary>Slate's Syringe with no friendly Beast: the enemy minion still loses the stats (default) or nothing happens.</summary>
        internal static bool SyringeStealsWithoutBeast = true;
        /// <summary>Bonecrusher: only friendly minions that died (default; the wiki's trivia says retail did this, although the
        /// text reads "minions"), or both players' dead minions.</summary>
        internal static bool BonecrusherFriendlyOnly = true;

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static Enchant ScriptEnchant(params IEffect[] effects)
        {
            var e = new Enchant(effects);
            e.UseScriptTag = true;
            return e;
        }

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- Survival Training (2): Deal 2 damage to the enemy hero, then give a random friendly minion +1 Attack. -----
            Support(r, SurvivalTrainingE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1)) }; });
            r.Add(new ContentEntry
            {
                Id = SurvivalTraining, Kind = "HeroPower", Requires = new[] { SurvivalTrainingE },
                Notes = "Final text (25.0 only dropped the 'Hero Power' prefix). Permanent +1 Attack enchantment; no friendly minion = damage only. Presentation: its own CardDef arrow, aimed by a META TARGET row (retail Steady Shot shape).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        DuelsFx.MetaTarget(g, new IEntity[] { c.Opponent.Hero });
                        TaskRunner.Run(new DamageTask(2, EntityType.OP_HERO), g, c, s, null);
                        if (MozakiContent.GameOver(g)) return;
                        var pick = RandomOf(g, LiveMinions(c));
                        if (pick != null) TaskRunner.Run(new AddEnchantmentTask(SurvivalTrainingE, EntityType.TARGET), g, c, (IPlayable)s, pick);
                    }) };
                }
            });

            // ---- Death Games (2): Trigger a random friendly minion's Deathrattle. ------------------------------------------
            r.Add(new ContentEntry
            {
                Id = DeathGames, Kind = "HeroPower",
                Notes = "Final random-friendly version (19.4.1). The Deathrattle runs without the minion dying (DuelsDeathrattles). Usable only with a friendly Deathrattle minion (SoloStone rule: no documented behaviour without one).",
                Configure = card =>
                {
                    EngineCards.AddPlayAvailability(card, (c, k) => DeathrattleMinions(c, null).Count > 0);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pick = RandomOf(g, DeathrattleMinions(c, null));
                        if (pick != null) TriggerDeathrattle(g, c, s, pick);
                    }) };
                }
            });

            // ---- Savage Instincts (SoloStone custom, client card Savage Secrets): Passive. After you play your first Beast
            // each turn, add a random 2-Cost Beast to your hand. ----------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = SavageInstincts, Kind = "HeroPower", PassiveHeroPower = true, CustomName = SavageInstinctsName, CustomText = SavageInstinctsText,
                Notes = "SOLOSTONE CUSTOM (user ruling 2026-11-14) replacing Savage Secrets: after the first Beast CARD played each turn (not summoned or copied Beasts), a random 2-Cost Beast from the Duels Standard pool. Stops when replaced (DuelsPassivePowers).",
                Configure = card =>
                {
                    EngineCards.AddPlayAvailability(card, (c, k) => false);
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!DuelsPassivePowers.IsLive(s) || MozakiContent.GameOver(g)) return;
                            var played = t as Minion;
                            if (played == null || played.Controller != c || !IsBeastCard(played.Card)) return;
                            // first Beast card played this turn: the one just played is the only Beast in this turn's plays
                            if (c.CardsPlayedThisTurn.Count(IsBeastCard) != 1) return;
                            if (c.HandZone.IsFull) return;
                            var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Beasts(2));
                            if (pick == null) return;
                            DuelsFx.SubSpell(g, s, DuelsFx.EarthSandSpawnToHand, null, () => MozakiContent.AddToHand(g, c, pick.Id, (IPlayable)s));
                        })
                    } };
                }
            });

            // ---- Slate's Syringe (2): Steal up to 4 Attack and Health from an enemy minion. Give those stats to a random
            // friendly Beast. -----------------------------------------------------------------------------------------------
            // the engine's own stat effects (raw ATK/HEALTH tag effects do not change a minion's stats); values from the task stack:
            // Syringed gets the stolen amounts negated, Infused the same amounts positive
            Support(r, Syringed, card => { card.Power = new Power { Enchant = ScriptEnchant(Fx("Attack_N", 0), Fx("Health_N", 0)) }; });
            Support(r, Infused, card => { card.Power = new Power { Enchant = ScriptEnchant(Fx("Attack_N", 0), Fx("Health_N", 0)) }; });
            r.Add(new ContentEntry
            {
                Id = SlatesSyringe, Kind = "Signature", Requires = new[] { Syringed, Infused },
                Notes = "Final 2-Mana 'up to 4'. Steals min(4, Attack) and min(4, current Health): the enemy's stats really drop (enchantment -X/-X) and it dies at 0 Health; the Beast gets the same +X/+X. No friendly Beast: the enemy still loses them (approximation, config Slate.SyringeStealsWithoutBeast). Effect: its CardDef's own absorb sub-spell.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var enemy = t as Minion;
                        if (enemy == null || enemy.Controller == c || enemy.IsDead) return;
                        int cap = ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1];
                        if (cap <= 0) cap = 4;
                        int atk = Math.Min(cap, Math.Max(0, enemy.AttackDamage));
                        int hp = Math.Min(cap, Math.Max(0, enemy.Health));
                        var beast = RandomOf(g, LiveMinions(c).Where(m => m.IsRace(Race.BEAST)).ToList());
                        if (beast == null && !SyringeStealsWithoutBeast) return;
                        var targets = beast == null ? new IEntity[] { enemy } : new IEntity[] { enemy, beast };
                        DuelsFx.SubSpell(g, s, DuelsFx.AbsorbGreen, targets, () =>
                        {
                            if (atk > 0 || hp > 0) ScriptEnchantTo(g, c, (IPlayable)s, Syringed, enemy, -atk, -hp);
                            if (beast != null && (atk > 0 || hp > 0)) ScriptEnchantTo(g, c, (IPlayable)s, Infused, beast, atk, hp);
                        });
                    }) };
                }
            });

            // ---- Bonecrusher 5/3 Beast (6): Rush. Deathrattle: Summon two other minions with Deathrattle that died this game.
            r.Add(new ContentEntry
            {
                Id = Bonecrusher, Kind = "Signature",
                Notes = "Final 6 Mana 5/3 Beast, Rush (client tags). 'Died' = in the graveyard after being destroyed (engine ToBeDestroyed). Two different dead minions with a printed Deathrattle, not this Bonecrusher itself; fresh copies at its position. Friendly only by default (wiki trivia: retail did this; config Slate.BonecrusherFriendlyOnly).",
                Configure = card =>
                {
                    card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var dead = DeadDeathrattleMinions(c, s.Id);
                        for (int i = 0; i < 2 && dead.Count > 0 && !c.BoardZone.IsFull; i++)
                        {
                            int k = TaskRunner.Next(g, dead.Count);
                            var id = dead[k].Card.Id;
                            dead.RemoveAt(k);
                            TaskRunner.Run(new SummonTask(id, SummonSide.DEATHRATTLE), g, c, s, null);
                        }
                    }) };
                }
            });

            // ---- Stalking Pride (4, SoloStone custom text): Summon a random Beast. Repeat for each Beast you've played this
            // game (up to 2 times). --------------------------------------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = StalkingPride, Kind = "Signature", CustomText = StalkingPrideText,
                Notes = "SOLOSTONE CUSTOM (user ruling 2026-11-14; original: repeat per Secret played). 1 + min(2, Beast cards played by you this match: the engine's play history, so summoned/copied Beasts do not count). Random Beasts from the Duels Standard pool; stops at a full board.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int total = 1 + Math.Min(StalkingPrideMaxRepeats, BeastsPlayedThisGame(c));
                        var pool = DuelsGenerationPool.Beasts();
                        for (int i = 0; i < total && pool.Count > 0 && !c.BoardZone.IsFull; i++)
                        {
                            var pick = DuelsGenerationPool.Pick(g, pool);
                            DuelsFx.SubSpell(g, s, DuelsFx.BeastPawSpawnRandom, null, () => MozakiContent.SummonOne(g, c, pick.Id, (IPlayable)s));
                        }
                    }) };
                }
            });

            // ---- Deathstrider 2/3 Beast (3): Battlecry: Trigger @ random friendly minion's Deathrattle. (Improves) ---------
            r.Add(new ContentEntry
            {
                Id = Deathstrider, Kind = "Signature", ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "Deathrattles triggered",
                Notes = "Final 3 Mana 2/3 Beast. @ different random friendly Deathrattle minions (not itself), each Deathrattle once, without dying. Values 1..8 by level (levels after 2,4,5,7,9,11,13 completed matches) are the shared SoloStone APPROXIMATION (Rules.ImproveAfterMatches); no source documents the original.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var self = s as Minion;
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        var list = DeathrattleMinions(c, self);
                        for (int i = 0; i < n && list.Count > 0; i++)
                        {
                            int k = TaskRunner.Next(g, list.Count);
                            var m = list[k];
                            list.RemoveAt(k);
                            TriggerDeathrattle(g, c, s, m);
                        }
                    }) };
                }
            });

            // ---- Carrot on a Stick 1/3 weapon (3): After you attack, give your Beasts +1/+1. ---------------------------------
            Support(r, BeastlyVigor, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1), Fx("Health_N", 1)) }; });
            r.Add(new ContentEntry
            {
                Id = CarrotOnAStick, Kind = "Signature", Requires = new[] { BeastlyVigor },
                Notes = "Final 3 Mana 1/3 (26.6.2). After each hero attack while equipped: every friendly Beast on the board +1/+1 (Beastly Vigor).",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (MozakiContent.GameOver(g)) return;
                            var beasts = LiveMinions(c).Where(m => m.IsRace(Race.BEAST)).ToList();
                            if (beasts.Count == 0) return;
                            DuelsFx.SubSpell(g, s, DuelsFx.BeastBuffRoar, beasts.Cast<IEntity>(), () =>
                            {
                                foreach (var m in beasts)
                                    TaskRunner.Run(new AddEnchantmentTask(BeastlyVigor, EntityType.TARGET), g, c, (IPlayable)s, m);
                            });
                        })
                    } };
                }
            });

            // Traktamer Aelessa: Stelina's script (StelinaContent), registered there once.
        }

        // ---- shared helpers -------------------------------------------------------------------------------------------

        /// <summary>A Beast minion card (Amalgam-style ALL counts).</summary>
        internal static bool IsBeastCard(Card card) { return card != null && card.Type == CardType.MINION && card.IsRace(Race.BEAST); }

        /// <summary>Beast minion cards this controller played this match (the engine's play history; per game, copied into
        /// AI search clones). Summoned or copied Beasts are not plays.</summary>
        internal static int BeastsPlayedThisGame(Controller c)
        {
            return c.PlayHistory.Count(h => h.SourceController == c.PlayerId && IsBeastCard(h.SourceCard));
        }

        /// <summary>Friendly minions on the board that random effects may pick (alive, not Dormant/untouchable).</summary>
        internal static List<Minion> LiveMinions(Controller c)
        {
            return c.BoardZone.Where(m => m != null && !m.IsDead && !m.ToBeDestroyed && !m.Untouchable).ToList();
        }

        internal static Minion RandomOf(Game g, IList<Minion> list)
        {
            return list == null || list.Count == 0 ? null : list[TaskRunner.Next(g, list.Count)];
        }

        /// <summary>A minion whose Deathrattle can be triggered: its own (not Silenced) or one granted by an enchantment.</summary>
        internal static bool HasTriggerableDeathrattle(Minion m)
        {
            if (m == null) return false;
            if (!m.IsSilenced && m.HasDeathrattle) return true;
            return m.AppliedEnchantments != null && m.AppliedEnchantments.Any(e => e.Power != null && e.Power.DeathrattleTask != null);
        }

        internal static List<Minion> DeathrattleMinions(Controller c, Minion except)
        {
            return LiveMinions(c).Where(m => m != except && HasTriggerableDeathrattle(m)).ToList();
        }

        /// <summary>
        /// Shared Deathrattle trigger (Death Games, Deathstrider, later content): the engine's own ActivateDeathrattleTask
        /// on that minion, so the Deathrattle runs with the MINION as its source and controller, enchantment-granted
        /// Deathrattles included, and the minion does NOT die. Its tasks are queued like a real Deathrattle (normal client
        /// trigger presentation). Triggering is never the same as destroying.
        /// </summary>
        internal static void TriggerDeathrattle(Game g, Controller c, IEntity source, Minion m)
        {
            if (m == null || m.IsDead) return;
            TaskRunner.Run(new ActivateDeathrattleTask(EntityType.TARGET), g, c, source, m);
            DeathrattlesTriggered++;
        }

        internal static int DeathrattlesTriggered;

        /// <summary>Minions with a printed Deathrattle that died this game (Bonecrusher), excluding the entity 'self'.</summary>
        internal static List<Minion> DeadDeathrattleMinions(Controller c, int selfId)
        {
            var sides = BonecrusherFriendlyOnly ? new[] { c } : new[] { c, c.Opponent };
            return sides.SelectMany(p => p.GraveyardZone.OfType<Minion>())
                .Where(m => m.ToBeDestroyed && m.Id != selfId && m.Card.Deathrattle).ToList();
        }

        private static void ScriptEnchantTo(Game g, Controller c, IPlayable source, string enchantment, IPlayable target, int n1, int n2)
        {
            TaskRunner.Run(new AddEnchantmentTask(enchantment, EntityType.TARGET, true), g, c, source, target, new TaskStack { Number = n1, Number1 = n2 });
        }
    }
}
