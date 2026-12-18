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
    /// Archwitch Willow (Warlock), final-season Duels hero (guest hero 123), 0.13. Card ids, costs, stats and texts are the
    /// client's own (data\duels-catalog.json); tokens are the engine's own client cards (Imp-formant CAP_400t2t with its
    /// engine "Summoned When Drawn (for your opponent)" script; Felscreamer/Felraptor/Felhorn TLC_446t2-t4).
    ///
    /// SOLOSTONE-CUSTOM (user rulings 2026-11-14):
    ///  - Forbidden Bargain replaces Soulcial Studies (which stays in the catalog as an inactive historical power). It needs
    ///    its own client card for the Hero Power screen, so it is shown on the client card EVIL Grasp
    ///    (TB_LEAGUE_REVIVAL_TekahnAIHp: Warlock Hero Power, 2 Mana like Forbidden Bargain) with a custom name and text;
    ///  - Demonology 101 (0.13.1): "Destroy ALL minions. Shuffle an Imp-formant into your opponent's deck for each minion
    ///    destroyed." (was: Soul Fragments; 0.13: one per 2 enemy minions, max 3);
    ///  - Gift of the Old Gods: "Summon a random Fel Beast. If you've played a Temporary card this turn, summon another."
    ///    (was: Discover 2 Corrupt cards).
    /// </summary>
    internal static class WillowContent
    {
        internal const string Hero = "PVPDR_Hero_Willow";
        // Hero Powers
        internal const string DemonBlood = "PVPDR_DMF_Warlockp1", DemonBloodE = "PVPDR_DMF_Warlockp1e";
        internal const string DarkArts = "PVPDR_SCH_Warlockp2";
        internal const string ForbiddenBargain = "TB_LEAGUE_REVIVAL_TekahnAIHp", CostZero = "GBL_009e";
        internal const string SoulcialStudies = "PVPDR_SCH_Warlockp3";          // original, inactive
        // Signature Treasures
        internal const string JorasThuldoom = IlluciaContent.JorasThuldoom;
        internal const string Demonology101 = "PVPDR_SCH_Warlockt4", ImpFormant = "CAP_400t2t";
        internal const string Demonizer = "PVPDR_SCH_Warlockt5", Demonized = "PVPDR_SCH_Warlockt5e1";
        internal const string Killmox = "PVPDR_SCH_Warlockt2", Unstoppable = "PVPDR_SCH_Warlockt2e";
        /// <summary>Private tags: a Dark Arts offer's hand card; the discard count a Killmox's Unstoppable already holds.</summary>
        internal const GameTag DarkArtsOriginal = (GameTag)32970, KillmoxApplied = (GameTag)32971;
        internal const string GiftOfTheOldGods = "PVPDR_DMF_Warlockt3";
        internal const string ImpishAid = "PVPDR_022", ImpAided = "PVPDR_022e";
        internal static readonly string[] FelBeasts = { "TLC_446t2", "TLC_446t3", "TLC_446t4" };   // Felscreamer, Felraptor, Felhorn

        internal static readonly string[] Powers = { DarkArts, DemonBlood, ForbiddenBargain };
        internal static readonly string[] Treasures = { ImpishAid, GiftOfTheOldGods, Killmox, Demonology101, Demonizer, JorasThuldoom };

        // ---- SoloStone-custom texts ---------------------------------------------------------------------------------
        internal const string ForbiddenBargainName = "Forbidden Bargain";
        internal const string ForbiddenBargainText = "Add a random Warlock card that costs (3) or less to your hand. It costs (0) and is Temporary.";
        internal const string Demonology101Text = "Destroy ALL minions. Shuffle an Imp-formant into your opponent's deck for each minion destroyed.";
        internal const string GiftText = "Summon a random Fel Beast. If you've played a Temporary card this turn, summon another.";
        /// <summary>0.13.1 (user ruling 2026-11-14): one Imp-formant per minion destroyed, either side; 0 = no cap.</summary>
        internal static int ImpFormantMax = 0;

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        internal static void Add(ContentRegistry r)
        {
            HookDiscards();
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- Demon Blood (1): Give a random Demon in your hand +3/+2. -----------------------------------------------
            Support(r, DemonBloodE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 3), Fx("Health_N", 2)) }; });
            r.Add(new ContentEntry
            {
                Id = DemonBlood, Kind = "HeroPower", Requires = new[] { DemonBloodE },
                Notes = "Final +3/+2 version (not +2/+2). A random Demon MINION card in your hand; permanent enchantment that stays when played. Usable only with a Demon in hand (SoloStone rule; undocumented). Effect: retail shadow hand-buff on the card.",
                Configure = card =>
                {
                    EngineCards.AddPlayAvailability(card, (c, k) => DemonsInHand(c).Count > 0);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var list = DemonsInHand(c);
                        if (list.Count == 0) return;
                        var pick = list[TaskRunner.Next(g, list.Count)];
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowHandBuff, new IEntity[] { pick },
                            () => TaskRunner.Run(new AddEnchantmentTask(DemonBloodE, EntityType.TARGET), g, c, (IPlayable)s, pick));
                    }) };
                }
            });

            // ---- Dark Arts (1): Look at 3 cards in your hand. Discard one, then draw a card. ----------------------------
            r.Add(new ContentEntry
            {
                Id = DarkArts, Kind = "HeroPower",
                Notes = "0.13.1: the choice shows COPIES of up to 3 random cards of your hand (the client does not let a choice pick a card that is in your hand: 0.13 clicks never reached the server); each copy names its hand card (private tag), and the chosen one's hand card is discarded by the engine's discard (triggers, Killmox's count), then a draw. Empty hand: just the draw (undocumented).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var left = c.HandZone.ToList();
                        if (left.Count == 0) { TaskRunner.Run(new DrawTask(), g, c, s, null); return; }
                        var picks = new List<IPlayable>();
                        while (picks.Count < 3 && left.Count > 0)
                        {
                            int i = TaskRunner.Next(g, left.Count);
                            picks.Add(left[i]);
                            left.RemoveAt(i);
                        }
                        var after = new CustomTask((g2, c2, s2, chosen, st) =>
                        {
                            IPlayable original = null;
                            if (chosen != null && chosen[DarkArtsOriginal] != 0) g2.IdEntityDic.TryGetValue(chosen[DarkArtsOriginal], out original);
                            if (original != null && original.Zone == c2.HandZone) Generic.DiscardBlock(c2, original);
                            TaskRunner.Run(new DrawTask(), g2, c2, s2, null);
                        });
                        if (!Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.STACK, picks.Select(p => p.Card).ToArray(), after)) return;
                        var choice = c.Choice;
                        while (choice.NextChoice != null) choice = choice.NextChoice;
                        // the offers are created in the order of the cards given: link each copy to its hand card
                        for (int i = 0; i < choice.Choices.Count && i < picks.Count; i++)
                        {
                            var copy = g.IdEntityDic[choice.Choices[i]];
                            copy[DarkArtsOriginal] = picks[i].Id;
                            DarkArtsCopies++;
                        }
                    }) };
                }
            });

            // ---- Forbidden Bargain (2, SoloStone custom on the client card EVIL Grasp): Add a random Warlock card that
            // costs (3) or less to your hand. It costs (0) and is Temporary. ---------------------------------------------
            Support(r, CostZero, card => { card.Power = new Power { Enchant = new Enchant(Fx("SetCost", 0)) }; });
            r.Add(new ContentEntry
            {
                Id = ForbiddenBargain, Kind = "HeroPower", Requires = new[] { CostZero },
                CustomName = ForbiddenBargainName, CustomText = ForbiddenBargainText, CustomCost = 2,
                ReplacesPower = SoulcialStudies, ForHero = Hero,
                Notes = "SOLOSTONE CUSTOM (user ruling 2026-11-14) replacing Soulcial Studies (kept inactive). Pool: collectible WARLOCK cards with printed cost <= 3 (minion, spell, weapon, location) from the Duels Standard generation pool. The card gets the engine's own Temporary (GBL_999e) and the client enchantment 'Cost = 0' (GBL_009e, card-specific). In Duels its end-of-turn expiry is not a discard (DuelsTemporary).",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_HAND_NOT_FULL, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.IsFull) return;
                        var pick = DuelsGenerationPool.Pick(g, BargainPool());
                        if (pick == null) return;
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowSpawnToHand, null, () => AddTemporaryFree(g, c, (IPlayable)s, pick.Id));
                    }) };
                }
            });

            // ---- Impish Aid 4/3 Demon (3): Whenever you summon a Demon, give it +2/+2. ----------------------------------
            Support(r, ImpAided, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2), Fx("Health_N", 2)) }; });
            r.Add(new ContentEntry
            {
                Id = ImpishAid, Kind = "Signature", Requires = new[] { ImpAided },
                Notes = "Final 3 Mana 4/3 Demon. Friendly Demons summoned while it is on the board (played, summoned by cards, Imp-formants summoned for you), not itself. Fel Beasts are Beast + Demon (engine card data), so they get it too. Trigger effect: its own CardDef (shadow buff impact).",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.SUMMON)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = SelfCondition.IsRace(Race.DEMON),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var m = (t as Minion) ?? (TaskRunner.EventTarget(g) as Minion);
                            if (m == null || m == s || m.Controller != c || !m.IsRace(Race.DEMON)) return;
                            TaskRunner.Run(new AddEnchantmentTask(ImpAided, EntityType.TARGET), g, c, (IPlayable)s, m);
                        })
                    } };
                }
            });

            // ---- Gift of the Old Gods (3, SoloStone custom): Summon a random Fel Beast. If you've played a Temporary card
            // this turn, summon another. --------------------------------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = GiftOfTheOldGods, Kind = "Signature", CustomText = GiftText,
                Notes = "SOLOSTONE CUSTOM (user ruling 2026-11-14; original: Discover 2 Corrupt cards). Pool = exactly Felscreamer TLC_446t2 (5/3 Rush Lifesteal), Felraptor TLC_446t3 (4/4 Charge Elusive), Felhorn TLC_446t4 (3/5 Taunt Reborn). Second Fel Beast if you PLAYED a Temporary card from hand earlier this turn (DuelsTemporary; any source). Board limit respected.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = DuelsTemporary.PlayedThisTurn(c, (IPlayable)s) > 0 ? 2 : 1;
                        for (int i = 0; i < n && !c.BoardZone.IsFull; i++)
                        {
                            var id = FelBeasts[TaskRunner.Next(g, FelBeasts.Length)];
                            DuelsFx.SubSpell(g, s, DuelsFx.FelRuneCircleSpawn, null, () => MozakiContent.SummonOne(g, c, id, (IPlayable)s));
                        }
                    }) };
                }
            });

            // ---- Killmox, the Banished One 3/3 Demon (7): Rush. Lifesteal. +1/+1 per card you discarded this game. If this
            // minion is discarded, return it to your hand. --------------------------------------------------------------
            Support(r, Unstoppable, card => { card.Power = new Power { Enchant = ScriptEnchant(Fx("Attack_N", 0), Fx("Health_N", 0)) }; });
            r.Add(new ContentEntry
            {
                Id = Killmox, Kind = "Signature", Requires = new[] { Unstoppable },
                Notes = "Rush and Lifesteal from its client tags. 0.13.1: +1/+1 per card its owner discarded this match as the client enchantment Unstoppable on every Killmox in hand, deck and board (so the stats show in hand), topped up after each real discard (DuelsTemporary.RealDiscard; Temporary expiries are not discards). Discarded: a new Killmox is added to your hand with the current bonus (0.13 moved the discarded card back from the graveyard, which the client did not show).",
                Configure = card =>
                {
                    card.Power = new Power
                    {
                        Trigger = new Trigger(TriggerType.DISCARD)
                        {
                            TriggerActivation = TriggerActivation.HAND,
                            TriggerSource = TriggerSource.SELF,
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                var self = s as IPlayable;
                                if (self == null || self.Zone == c.HandZone || c.HandZone.IsFull) return;
                                DuelsFx.SubSpell(g, s, DuelsFx.ShadowSpawnToHand, null, () =>
                                {
                                    var back = MozakiContent.AddToHand(g, c, Killmox, self);
                                    if (back != null) { KillmoxReturns++; RefreshKillmox(c); }
                                });
                            })
                        }
                    };
                }
            });

            // ---- Demonology 101 (6, SoloStone custom, 0.13.1): Destroy ALL minions. Shuffle an Imp-formant into your
            // opponent's deck for each minion destroyed. ---------------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = Demonology101, Kind = "Signature", CustomText = Demonology101Text,
                Notes = "SOLOSTONE CUSTOM (user ruling 2026-11-14; original: Soul Fragments). The engine's own DestroyTask on all minions; counted = minions of EITHER side on the board before the spell that this destruction marked (later Deathrattle summons never count). One Imp-formant per destroyed minion (0.13.1; 0.13 was 1 per 2 enemy minions, max 3) (CAP_400t2t, Lifesteal, Summoned When Drawn for your opponent = for the caster) into the opponent's deck; the engine's Imp-formant script summons a copy for the caster when the opponent draws it and the opponent draws another card.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var everyone = c.BoardZone.Concat(c.Opponent.BoardZone).ToList();
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowFireFloodBothSides, everyone.Cast<IEntity>(),
                            () => TaskRunner.Run(new DestroyTask(EntityType.ALLMINIONS), g, c, s, null));
                        int killed = everyone.Count(m => m.ToBeDestroyed);
                        int imps = ImpFormantMax > 0 ? Math.Min(ImpFormantMax, killed) : killed;
                        LastDemonologyKilled = killed; LastDemonologyImps = imps;
                        if (imps > 0)
                            DuelsCardMoves.ShuffleIntoOpponentDeck(g, c, (IPlayable)s, ImpFormant, imps);   // 0.19: the shuffle animation lists the Imp-formants
                    }) };
                }
            });

            // ---- Demonizer 4/3 Demon (5): Battlecry: Add @ Demon(s) to your hand. They cost (2) less. (Improves during run)
            Support(r, Demonized, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 2)) }; });
            r.Add(new ContentEntry
            {
                Id = Demonizer, Kind = "Signature", Requires = new[] { Demonized }, ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "Demons added",
                Notes = "Final 5 Mana 4/3 Demon. @ random collectible Demons (any class) from the Duels Standard generation pool, each with the client enchantment Demonized (cost 2 less). Schedule 1/2/3 at 0/4/8 wins is the shared SoloStone APPROXIMATION.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        var pool = DuelsGenerationPool.Query(CardType.MINION, -1, Race.DEMON);
                        if (pool.Count == 0) return;
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowSpawnToHand, null, () =>
                        {
                            for (int i = 0; i < n && !c.HandZone.IsFull; i++)
                            {
                                var added = MozakiContent.AddToHand(g, c, DuelsGenerationPool.Pick(g, pool).Id, (IPlayable)s);
                                if (added != null) TaskRunner.Run(new AddEnchantmentTask(Demonized, EntityType.TARGET), g, c, (IPlayable)s, added);
                            }
                        });
                    }) };
                }
            });

            // Joras Thuldoom: Illucia's script (IlluciaContent), registered there once.
        }

        // ---- helpers --------------------------------------------------------------------------------------------------

        internal static int KillmoxReturns, LastDemonologyKilled, LastDemonologyImps, DarkArtsCopies;

        private static Enchant ScriptEnchant(params IEffect[] effects)
        {
            var e = new Enchant(effects);
            e.UseScriptTag = true;
            return e;
        }

        /// <summary>Every Killmox of this player (hand, deck, board) carries +1/+1 per card discarded this match: the missing
        /// amount is added as one more Unstoppable enchantment (script values), so nothing is ever applied twice.</summary>
        internal static void RefreshKillmox(Controller c)
        {
            if (c == null) return;
            int count = Discarded(c);
            var all = c.HandZone.Cast<IPlayable>().Concat(c.DeckZone.Cast<IPlayable>()).Concat(c.BoardZone.Cast<IPlayable>())
                .Where(p => p.Card.Id == Killmox).ToList();
            foreach (var k in all)
            {
                int missing = count - k[KillmoxApplied];
                if (missing <= 0) continue;
                k[KillmoxApplied] = count;
                TaskRunner.Run(new AddEnchantmentTask(Unstoppable, EntityType.TARGET, true), c.Game, c, k, k, new TaskStack { Number = missing, Number1 = missing });
            }
        }

        /// <summary>Hooked once: after every REAL discard (DuelsTemporary.RealDiscard), Killmox cards of that player catch up.</summary>
        internal static void HookDiscards()
        {
            if (hooked) return;
            hooked = true;
            DuelsTemporary.RealDiscard += card => { try { RefreshKillmox(card == null ? null : card.Controller); } catch (Exception) { } };
        }
        private static bool hooked;

        internal static List<IPlayable> DemonsInHand(Controller c)
        {
            return c.HandZone.Where(p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.DEMON)).ToList();
        }

        /// <summary>Cards discarded by this player this match (Duels Temporary expiries excluded, DuelsTemporary).</summary>
        internal static int Discarded(Controller c) { return c == null ? 0 : c.NumDiscardedThisGame; }

        /// <summary>Forbidden Bargain's pool: collectible Warlock cards of printed cost 0-3 (no hero cards).</summary>
        internal static List<Card> BargainPool()
        {
            return DuelsGenerationPool.All().Where(k => k.Class == CardClass.WARLOCK && k.Cost <= 3
                && (k.Type == CardType.MINION || k.Type == CardType.SPELL || k.Type == CardType.WEAPON || k.Type == CardType.LOCATION)).ToList();
        }

        /// <summary>The engine's own Temporary generation (Frantic Forger): a new entity, made Temporary before it enters the
        /// hand (so the client's FULL_ENTITY already carries TEMPORARY), then the card-specific "Cost = 0" enchantment.</summary>
        internal static IPlayable AddTemporaryFree(Game g, Controller c, IPlayable source, string cardId)
        {
            if (c.HandZone.IsFull) return null;
            var card = TaskRunner.CreateLoose(c, cardId);   // 0.17: not listed in SETASIDE (see TaskRunner.CreateLoose)
            card[GameTag.CREATOR] = source.Id;
            card[GameTag.DISPLAYED_CREATOR] = source.Id;
            TemporaryRules.Make(card);
            Generic.AddHandPhase(c, card);
            if (card.Zone != c.HandZone) return null;
            TaskRunner.Run(new AddEnchantmentTask(CostZero, EntityType.TARGET), g, c, source, card);
            if (g.History) g.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.TagChange(card.Id, GameTag.COST, card.Cost));
            return card;
        }
    }
}
