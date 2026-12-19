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
using SabberStoneCore.Tasks.PlayerTasks;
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
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Forest Warden Omu (Druid), final-season Duels hero (guest hero 126), 0.10. Card ids, costs and texts are the client's
    /// own (data\duels-catalog.json), final versions per hearthstone.wiki.gg patch history (2026-11-14):
    ///  - Harvest Time! (3): two 1/1 Saplings for the destroyed minion's owner (26.2.2; not the old 2/2 Treants);
    ///  - Moonbeast (4, 3/5): BOTH Eclipse spells each end of turn (26.0.4; not the old random one);
    ///  - Marvelous Mycelium (1): Discover a Choose One card, shuffle it in with both effects combined, 3 times (24.2.2).
    /// Tokens: Sapling AT_037t (the client's 1/1 Sapling), Treant EX1_tk9 (2/2, ASSUMPTION: the server data naming the
    /// exact Treant is gone), Warden's Insight options PVPDR_TEST_Will "Will of the Warden" (refresh) and
    /// PVPDR_SCH_Druidt1s2 "Vision of the Warden" (Treants) - the only client cards with those texts; Eclipse spells
    /// DMF_057 / DMF_058 and their player enchantments DMF_057o / DMF_058o, imported from the client (the engine has none).
    /// </summary>
    internal static class OmuContent
    {
        internal const string Hero = "PVPDR_Hero_Omu";
        // Hero Powers
        internal const string NaturesGifts = "PVPDR_SCH_Druidp3", RazorClaws = "PVPDR_SCH_Druidp3s1", RazorClawsE = "PVPDR_SCH_Druidp3s1e1",
            Starlight = "PVPDR_SCH_Druidp3s3", StarlightE = "PVPDR_SCH_Druidp3s3e1";
        internal const string InvigoratingBloom = "PVPDR_DMF_Druidp1", Invigorated = "PVPDR_DMF_Druidp1e1";
        internal const string HarvestTime = "PVPDR_YOP_DruidP1", Sapling = "AT_037t";
        // Signature Treasures
        internal const string WardensInsight = "PVPDR_SCH_Druidt2", WillOfTheWarden = "PVPDR_TEST_Will", VisionOfTheWarden = "PVPDR_SCH_Druidt1s2", Treant = "EX1_tk9";
        internal const string Moonbeast = "PVPDR_DMF_Druidt1";
        internal const string LunarEclipse = "DMF_057", LunarEmpowerment = "DMF_057o", SolarEclipse = "DMF_058", SolarEmpowerment = "DMF_058o";
        internal const string HerdingHorn = "PVPDR_SCH_Druidt6";
        internal const string MarvelousMycelium = "PVPDR_SCH_Druidt5";
        internal const string AwakenedAncient = "PVPDR_YOP_DruidT1";
        internal const string Zukara = "PVPDR_YOP_DruShaT1";

        internal static readonly string[] Powers = { NaturesGifts, InvigoratingBloom, HarvestTime };
        internal static readonly string[] Treasures = { WardensInsight, Moonbeast, HerdingHorn, MarvelousMycelium, AwakenedAncient, Zukara };
        internal static readonly HashSet<string> Eclipses = new HashSet<string>(StringComparer.Ordinal) { LunarEclipse, SolarEclipse, "CORE_DMF_057", "CORE_DMF_058" };

        /// <summary>Private tag: a Zukara recast (never recast again).</summary>
        internal const GameTag ZukaraCopy = (GameTag)32112;

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });
            DuelsEngineHooks.ChooseOne[NaturesGifts] = new[] { RazorClaws, Starlight };
            DuelsEngineHooks.ChooseOne[WardensInsight] = new[] { WillOfTheWarden, VisionOfTheWarden };

            // ---- Nature's Gifts (2): Choose One - +2 Attack this turn; or Spell Damage +2 this turn ---------------------
            // Its client CardDef has a play effect and one per choice (m_SubOptionEffectDefs), so no server sub-spell.
            Support(r, RazorClawsE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2)) { IsOneTurnEffect = true } }; });
            Support(r, StarlightE, card =>
            {
                card.Tags.Remove(GameTag.SPELLPOWER);   // the enchantment card itself must not count as a Spell Damage minion
                card.Power = new Power { Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)) { IsOneTurnEffect = true } };
            });
            Support(r, RazorClaws, card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(RazorClawsE, EntityType.HERO) }; }, RazorClawsE);
            Support(r, Starlight, card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(StarlightE, EntityType.HERO) }; }, StarlightE);
            r.Add(new ContentEntry
            {
                Id = NaturesGifts, Kind = "HeroPower", Requires = new[] { RazorClaws, Starlight },
                Configure = card => { card.Implemented = true; }   // Choose One: the engine plays the chosen sub-card's power
            });

            // ---- Invigorating Bloom (2): Reduce the Cost of cards in your hand that cost (5) or more by (1) -------------
            Support(r, Invigorated, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 1)) }; });
            r.Add(new ContentEntry
            {
                Id = InvigoratingBloom, Kind = "HeroPower", Requires = new[] { Invigorated },
                Notes = "Eligibility is the card's CURRENT cost (after other modifiers). Each card keeps its own 'Invigorated' enchantment.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var cards = c.HandZone.Where(e => e.Cost >= 5).ToList();
                        if (cards.Count == 0) return;
                        // Presentation (0.10): no play effect in its client CardDef: a hand buff on the affected cards.
                        DuelsFx.SubSpell(g, s, DuelsFx.HandBuffNoMotes, cards.Cast<IEntity>(), () =>
                        {
                            foreach (var e in cards) TaskRunner.Run(new AddEnchantmentTask(Invigorated, EntityType.TARGET), g, c, s, e);
                        });
                    }) };
                }
            });

            // ---- Harvest Time! (3): Destroy a minion, then summon two 1/1 Saplings for that minion's owner --------------
            r.Add(new ContentEntry
            {
                Id = HarvestTime, Kind = "HeroPower",
                Notes = "Final version (patch 26.2.2): 1/1 Saplings (AT_037t), not 2/2 Treants. The owner is the minion's controller when it is destroyed; its Deathrattles resolve before the Saplings arrive.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, MinionTarget);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var target = t as Minion;
                        if (target == null) return;
                        var owner = target.Controller;
                        target.Destroy();
                        g.DeathProcessingAndAuraUpdate();
                        // Presentation (0.10): no play effect in its client CardDef: an earth spawn for the Saplings.
                        DuelsFx.SubSpell(g, s, DuelsFx.EarthSpawn, null, () =>
                        {
                            for (int i = 0; i < 2 && !owner.BoardZone.IsFull; i++)
                            {
                                if (owner == c) TaskRunner.Run(new SummonTask(Sapling), g, c, s, null);
                                else TaskRunner.Run(new SummonOpTask(Sapling), g, c, s, null);
                            }
                        });
                    }) };
                }
            });

            // ---- Warden's Insight (4): Choose One - Refresh your Mana Crystals; or summon a Treant per Mana Crystal ------
            Support(r, WillOfTheWarden, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => { c.UsedMana = 0; }) };   // Overload-locked crystals stay locked
            });
            Support(r, VisionOfTheWarden, card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int n = c.BaseMana;
                    for (int i = 0; i < n && !c.BoardZone.IsFull; i++) TaskRunner.Run(new SummonTask(Treant), g, c, s, null);
                }) };
            });
            r.Add(new ContentEntry
            {
                Id = WardensInsight, Kind = "Signature", Requires = new[] { WillOfTheWarden, VisionOfTheWarden },
                Notes = "Choose One sub-cards are the client's 'Will of the Warden' (PVPDR_TEST_Will) and 'Vision of the Warden' (PVPDR_SCH_Druidt1s2). Treant = EX1_tk9 (assumption). 'Each Mana Crystal you have' = your maximum Mana Crystals (the engine caps them at 10).",
                Configure = card => { card.Implemented = true; }
            });

            // ---- Moonbeast 3/5 (4): At the end of your turn, add both Eclipse spells to your hand. Your Eclipse spells cost (0)
            Support(r, LunarEmpowerment, card =>
            {
                card.Power = new Power
                {
                    Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HAND, Fx("ReduceCost", 2))
                    {
                        Condition = SelfCondition.IsSpell, RemoveTrigger = System.ValueTuple.Create<TriggerType, SelfCondition>(TriggerType.CAST_SPELL, null)
                    },
                    Trigger = new Trigger(TriggerType.TURN_END) { EitherTurn = true, SingleTask = RemoveEnchantmentTask.Task }
                };
            });
            Support(r, SolarEmpowerment, card =>
            {
                card.Power = new Power { Trigger = new MultiTrigger(
                    new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var e = s as Enchantment;
                            var spell = t as Spell;
                            if (e == null || spell == null || (e.Creator != null && spell.Id == e.Creator.Id)) return;   // not the Solar Eclipse itself
                            e.Remove();
                            // cast the same spell entity again, at its target when that is still there (Electra's rule)
                            ICharacter target = null;
                            IPlayable previous;
                            if (spell.CardTarget != 0 && g.IdEntityDic.TryGetValue(spell.CardTarget, out previous)) target = previous as ICharacter;
                            if (target != null && (target.IsDead || target.Zone == null || target.Zone.Type != Zone.PLAY)) target = null;
                            if (target == null && spell.Card.RequiresTarget) return;   // nothing left to cast it at
                            g.TaskQueue.StartEvent();
                            Generic.CastSpell.Invoke(c, g, spell, target, 0);
                            g.DeathProcessingAndAuraUpdate();
                            g.TaskQueue.EndEvent();
                        })
                    },
                    new Trigger(TriggerType.TURN_END) { EitherTurn = true, SingleTask = RemoveEnchantmentTask.Task }) };
            });
            Support(r, LunarEclipse, card =>
            {
                EngineCards.SetPlayRequirements(card, MinionTarget);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    TaskRunner.Run(new DamageTask(3, EntityType.TARGET, true), g, c, s, t);
                    TaskRunner.Run(new AddEnchantmentTask(LunarEmpowerment, EntityType.CONTROLLER), g, c, s, null);
                }) };
            }, LunarEmpowerment);
            Support(r, SolarEclipse, card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(SolarEmpowerment, EntityType.CONTROLLER) }; }, SolarEmpowerment);
            r.Add(new ContentEntry
            {
                Id = Moonbeast, Kind = "Signature", Requires = new[] { LunarEclipse, SolarEclipse },
                Notes = "Final version (patch 26.0.4): both Eclipse spells each end of your turn; 'Your Eclipse spells cost (0)' is an aura on the hand while Moonbeast is on the board (also older Eclipses).",
                Configure = card =>
                {
                    card.Power = new Power
                    {
                        Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HAND, Fx("SetCost", 0))
                        {
                            Condition = new SelfCondition(p => Eclipses.Contains(p.Card.Id))
                        },
                        Trigger = new Trigger(TriggerType.TURN_END)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                var beast = s as Minion;
                                if (beast == null || beast.Zone != c.BoardZone || beast.IsSilenced) return;
                                MozakiContent.AddToHand(g, c, LunarEclipse, beast);
                                MozakiContent.AddToHand(g, c, SolarEclipse, beast);
                            })
                        }
                    };
                }
            });

            // ---- Herding Horn 0/3 weapon (2): After you play a Beast, summon a copy of it and lose 1 Durability ---------
            r.Add(new ContentEntry
            {
                Id = HerdingHorn, Kind = "Signature",
                Notes = "The copy is summoned (no Battlecry). With a full board there is no copy, but the Horn still loses 1 Durability (undocumented; assumption).",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var beast = t as Minion;
                            if (beast == null || !beast.Card.IsRace(Race.BEAST)) return;
                            if (beast.Zone == c.BoardZone && !c.BoardZone.IsFull) TaskRunner.Run(new CopyTask(EntityType.TARGET, Zone.PLAY), g, c, s, beast);
                            TaskRunner.Run(new DamageWeaponTask(false), g, c, s, null);
                        })
                    } };
                }
            });

            // ---- Marvelous Mycelium (1): Discover a Choose One card, shuffle it into your deck with both effects combined. x3
            r.Add(new ContentEntry
            {
                Id = MarvelousMycelium, Kind = "Signature",
                Notes = "Three Discovers (queued, each of 3 different collectible Choose One cards of the hero's class or neutral). The chosen card is shuffled into the deck (never the hand) and carries CHOOSE_BOTH, so playing it later casts both options.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = ChooseOneCards(c);
                        for (int round = 0; round < 3 && pool.Count > 0; round++)
                        {
                            var left = new List<Card>(pool);
                            var offers = new List<Card>();
                            while (offers.Count < 3 && left.Count > 0) { int k = TaskRunner.Next(g, left.Count); offers.Add(left[k]); left.RemoveAt(k); }
                            var ctx = new SabberStoneCore.EffectSystem.EffectContext(g, c.Id, s.Id, null, stack);
                            ctx.Discover(offers.ToArray(), ChoiceAction.STACK, new CustomTask((g2, c2, s2, chosen, st) => ShuffleCombined(g2, c2, s2, chosen)));
                        }
                    }) };
                }
            });

            // ---- Awakened Ancient 8/12 (8): Taunt. Battlecry: Draw @ card(s), deal @ damage, and gain @ Armor ----------
            r.Add(new ContentEntry
            {
                Id = AwakenedAncient, Kind = "Signature", ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "cards drawn / damage / Armor",
                Notes = "The damage hits a chosen character (the wiki marks the card 'Targeted'; with no target the damage is skipped). Upgrade values 1..8 by level (levels after 2,4,5,7,9,11,13 completed matches) are the documented SoloStone approximation.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        TaskRunner.Run(new DrawTask(n), g, c, s, null);
                        if (t is ICharacter) TaskRunner.Run(new DamageTask(n, EntityType.TARGET), g, c, s, t);
                        TaskRunner.Run(new ArmorTask(n), g, c, s, null);
                    }) };
                }
            });

            // ---- Zukara the Wild 3/6 (3): After you play a spell that costs (4) or more, cast it again (targets random) --
            r.Add(new ContentEntry
            {
                Id = Zukara, Kind = "Signature",
                Notes = "'Play' = played from hand (AFTER_PLAY_CARD); the recast is a new copy of the same spell cast with random targets (as Yogg-Saron casts), which is not 'played' and never recast again. Cost = the cost it was played for.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var zukara = s as Minion;
                            var spell = t as Spell;
                            if (zukara == null || spell == null || zukara.Zone != c.BoardZone || zukara.IsSilenced || spell[ZukaraCopy] != 0) return;
                            if (PlayedCost(spell) < 4 || MozakiContent.GameOver(g)) return;
                            var copy = TaskRunner.Create(c, spell.Card.Id);
                            copy[ZukaraCopy] = 1;
                            TaskRunner.Run(new CastRandomSpellTask(), g, c, zukara, copy);
                        })
                    } };
                }
            });
        }

        // ---- helpers ---------------------------------------------------------------------------------------------------

        internal static int PlayedCost(IPlayable spell)
        {
            int last = spell[GameTag.TAG_LAST_KNOWN_COST_IN_HAND];
            return last > 0 ? last : spell.Cost;
        }

        internal static List<Card> ChooseOneCards(Controller c)
        {
            return MozakiContent.FormatPool(c.Game).Where(k => k.ChooseOne && (k.Class == CardClass.NEUTRAL || k.Class == c.HeroClass || k.Class == CardClass.DRUID && c.HeroClass == CardClass.DRUID)
                    && OptionsExist(k))
                .GroupBy(k => k.Name).Select(gp => gp.First()).OrderBy(k => k.Id, StringComparer.Ordinal).ToList();
        }

        private static bool OptionsExist(Card k)
        {
            string[] ids;
            if (DuelsEngineHooks.ChooseOne.TryGetValue(k.Id, out ids)) return true;
            try
            {
                var options = typeof(Game).Assembly.GetType("SabberStoneCore.Loader.ChooseOneOptions", true)
                    .GetMethod("Resolve", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                    .Invoke(null, new object[] { k }) as Card[];
                return options != null && options.Length == 2 && options.All(o => o != null && o.Implemented);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Mycelium: the discovered card (still set aside) gets both Choose One effects and is shuffled into the deck.</summary>
        private static void ShuffleCombined(Game g, Controller c, IEntity source, IPlayable chosen)
        {
            if (chosen == null) return;
            chosen[GameTag.CHOOSE_BOTH] = 1;
            if (g.History) g.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.TagChange(chosen.Id, GameTag.CHOOSE_BOTH, 1));
            DuelsFx.SubSpell(g, source, DuelsFx.SpawnToDeck, null, () => Generic.ShuffleIntoDeck(c, source, chosen, true));
        }
    }
}
