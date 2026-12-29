using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // Road to Northrend (January 2020 solo Tavern Brawl, TB_RoadToNR_* + White King chess + boss specials;
    // https://hearthstone.wiki.gg/wiki/Road_to_Northrend).
    // 4 League of Explorers heroes through an 8-boss portal route ending in Gurubashi (Finley or Elise),
    // with Aviator Bob's Tavern (TB_RoadToNR_Bob / TB_RoadToNR_GoHome) as a loss detour.
    public static class RoadToNorthrendCards
    {
        private static readonly string[] PracticePortals =
        {
            "GVG_003", "KAR_073", "KAR_076", "KAR_077", "KAR_091", "KAR_075", "KARA_00_07", "TB_KaraPortal_001",
        };

        private static readonly string[] OrgrimmarCitizens =
        {
            "EX1_393", "EX1_603", "NEW1_021", "CS2_121", "EX1_100", "EX1_007", "EX1_102", "EX1_604", "CS2_181",
            "CS2_122", "EX1_390", "EX1_021", "CS2_124", "NEW1_011", "CS2_179", "CS2_226", "CS2_213", "EX1_414",
        };

        private static readonly string[] WhiteChessPieces =
        {
            "KAR_A10_02", "KAR_A10_04", "KAR_A10_05", "KAR_A10_08", "KAR_A10_09",
        };

        private static readonly string[] BobTavernTake = { "ULDA_912", "DALA_906", "ULDA_605" };
        private static readonly string[] BobTavernRemove = { "DALA_902", "DALA_909", "ULDA_606", "ULDA_608", "ULDA_911" };
        private static readonly string[] BobTavernOther =
        {
            "DALA_912", "DALA_904", "DALA_907", "DALA_905", "DALA_903", "DALA_913", "DALA_908", "DALA_910", "DALA_914",
            "ULDA_601", "ULDA_604", "ULDA_038", "ULDA_603", "ULDA_019", "ULDA_602",
        };

        private static readonly string[] TreasureDiscoverPool =
        {
            "ULDA_001", "ULDA_004", "ULDA_006", "ULDA_008", "ULDA_012", "ULDA_013", "ULDA_034", "ULDA_035",
            "ULDA_036", "ULDA_040", "ULDA_041", "ULDA_043", "ULDA_044", "ULDA_110", "ULDA_111", "ULDA_112",
            "ULDA_113", "ULDA_114", "ULDA_115", "ULDA_118", "ULDA_202", "ULDA_301", "ULDA_306", "ULDA_307",
            "ULDA_403", "ULDA_406", "ULDA_407", "ULDA_503", "DALA_700", "DALA_724",
        };

        private static readonly Dictionary<PlayReq, int> TargetAnyMinion = new()
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
        };

        private static readonly Dictionary<PlayReq, int> TargetFriendlyMinion = new()
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 },
        };

        internal static void Apply(Action<int, string, Action<Card>> register, Func<int, bool> isRegistered)
        {
            // ---------------------------------------------------------------- Playable heroes (4 League of Explorers)
            register(59998, "TB_RoadToNR_Elise", Plain);
            register(60010, "TB_RoadToNR_Brann", Plain);
            register(60009, "TB_RoadToNR_Reno", Plain);
            register(59933, "TB_RoadToNR_Finley", Plain);

            // ---------------------------------------------------------------- Route boss hero cards (9 bosses)
            register(59924, "TB_RoadToNR_RenosJunk", Plain);
            register(59925, "TB_RoadToNR_OrgrimmarGuard", Plain);
            register(59927, "TB_RoadToNR_UngoroDino", Plain);
            register(59926, "TB_RoadToNR_WhiteKing", Plain);
            register(59928, "TB_RoadToNR_Bookmaster", Plain);
            register(59929, "TB_RoadToNR_TakNozwhisker", Plain);
            register(59930, "TB_RoadToNR_Murgatha", Plain);
            register(60965, "TB_RoadToNR_FinleyBoss", Plain);
            register(60966, "TB_RoadToNR_EliseBoss", Plain);

            // ---------------------------------------------------------------- Sir Finley: Power Up! (2)
            // [TB_RoadToNR_Finley_HP] Give a minion Divine Shield & Windfury.
            register(60379, "TB_RoadToNR_Finley_HP", card =>
            {
                card.SetPlayRequirements(TargetAnyMinion);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.Zone?.Type != Zone.PLAY) return;
                        m.HasDivineShield = true;
                        m.HasWindfury = true;
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Reno Jackson: Practice (2)
            // [TB_RoadToNR_RenoHP] Cast a random portal with random targets.
            register(60018, "TB_RoadToNR_RenoHP", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = PracticePortals.Select(Cards.FromId).Where(cd => cd != null && cd.Implemented).ToArray();
                        if (pool.Length == 0) return;
                        var picked = pool[Pick(g, pool.Length)];
                        var spell = Entity.FromCard(c, picked, new EntityData
                        {
                            { GameTag.CREATOR, s.Id }, { GameTag.DISPLAYED_CREATOR, s.Id },
                        });
                        if (spell is IPlayable playable)
                        {
                            c.SetasideZone.Add(playable);
                            AutoPlayRules.Play(playable, s, battlecry: true);
                        }
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Round 1: Reno's Junkpile - Rummaged (Passive)
            // [TB_RoadToNR_JunkHP] When damaged, draw and cast a spell from your deck (Random targets).
            register(59941, "TB_RoadToNR_JunkHP", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var spells = c.DeckZone.OfType<Spell>().Where(sp => sp.Card.Implemented).ToList();
                            if (spells.Count == 0) return;
                            var picked = spells[Pick(g, spells.Count)];
                            c.DeckZone.Remove(picked);
                            c.SetasideZone.Add(picked);
                            AutoPlayRules.Play(picked, s, battlecry: true);
                        })
                    }
                };
                AdventureHeroPowers.Configure(card);
                Plain(card);
            });

            // ---------------------------------------------------------------- Round 2: Orgrimmar Guard - Curious Bystander (2, Auto-cast)
            // [TB_RoadToNR_OrgrimmarHP] Summon a random Orgrimmar citizen.
            register(59951, "TB_RoadToNR_OrgrimmarHP", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var pool = OrgrimmarCitizens.Select(Cards.FromId).Where(cd => cd != null && cd.Implemented).ToArray();
                        if (pool.Length == 0) return;
                        DuelsCards.Summon(c, pool[Pick(g, pool.Length)], s);
                    })
                };
                Plain(card);
            });

            // [TB_RoadToNR_OrgrimmarArmor] Discarded Armor (1, 0/4) — Deathrattle: Current turn player gains 8 armor.
            register(59952, "TB_RoadToNR_OrgrimmarArmor", card =>
            {
                card.Power = new Power
                {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                        new ArmorTask(8).Process(g, g.CurrentPlayer, s, g.CurrentPlayer.Hero, stack))
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Round 3: Primodino - Closer Than It Looks (2, Auto-cast)
            // [TB_RoadToNR_DinoHP] Destroy the left-most enemy minion.
            register(59973, "TB_RoadToNR_DinoHP", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Minion leftMost = c.Opponent.BoardZone.FirstInteractable;
                        if (leftMost == null) return;
                        leftMost.ToBeDestroyed = true;
                        g.DeathProcessingAndAuraUpdate();
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Round 4: White King - Castle (2) + Chess pieces
            // [KAR_A10_22] Discover a chess piece.
            register(39544, "KAR_A10_22", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.IsFull) return;
                        var pool = WhiteChessPieces.Select(Cards.FromId).Where(cd => cd != null && cd.Implemented).ToList();
                        var offers = DuelsCards.PickDistinct(g, pool, 3).ToArray();
                        if (offers.Length == 0) return;
                        if (Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, offers, null) && c.Choice != null)
                            g.Facts.MarkDiscover(c.Choice);
                    })
                };
                Plain(card);
            });

            // [KAR_A10_02/04/09] White Pawn (1), White Rook (2), White Queen (4): Auto-Attack opposite enemies.
            RegisterChessAttacker(register, 39385, "KAR_A10_02", 1);
            RegisterChessAttacker(register, 39386, "KAR_A10_04", 2);
            RegisterChessAttacker(register, 39391, "KAR_A10_09", 4);

            // [KAR_A10_05] White Bishop: Auto-Attack: Restore 2 Health to adjacent minions.
            register(39387, "KAR_A10_05", card =>
            {
                card.Tags[GameTag.AUTOATTACK] = 1;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!(s is Minion self) || self.Zone != c.BoardZone) return;
                            // untouchable-ok: adjacency is positional; each neighbor checks !Untouchable below.
                            var board = c.BoardZone.ToList();
                            int idx = board.IndexOf(self);
                            var targets = new List<IPlayable>();
                            if (idx > 0 && board[idx - 1] is Minion left && !left.Untouchable) targets.Add(left);
                            if (idx >= 0 && idx + 1 < board.Count && board[idx + 1] is Minion right && !right.Untouchable) targets.Add(right);
                            foreach (var target in targets)
                                new HealTask(2, EntityType.TARGET).Process(g, c, self, target, stack);
                        })
                    }
                };
                Plain(card);
            });

            // [KAR_A10_08] White Knight: Charge. Can't Attack Heroes.
            register(39390, "KAR_A10_08", card =>
            {
                card.Tags[GameTag.CHARGE] = 1;
                card.Tags[GameTag.CANNOT_ATTACK_HEROES] = 1;
                Plain(card);
            });

            // ---------------------------------------------------------------- Round 6: Tak Nozwhisker - Make Enemies (Passive)
            // [TB_RoadToNR_TakNozwhiskerHP] Whenever Tak shuffles a card into his deck, add a copy to his hand.
            register(59990, "TB_RoadToNR_TakNozwhiskerHP", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.SHUFFLE_INTO_DECK)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (t?.Card == null || c.HandZone.IsFull) return;
                            Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, t.Card, new EntityData
                            {
                                { GameTag.CREATOR, s.Id }, { GameTag.DISPLAYED_CREATOR, s.Id },
                            }));
                        })
                    }
                };
                AdventureHeroPowers.Configure(card);
                Plain(card);
            });

            // [TB_RoadToNR] Tak's Only Friend (3, 5/1 vanilla)
            register(59991, "TB_RoadToNR", Plain);

            // ---------------------------------------------------------------- Round 7: Murgatha - Mrrgl-ution (0)
            // [TB_RoadToNR_MurgathaHP] Transform a friendly minion into a random murloc that costs (1) more. Max cost: (5)
            register(59992, "TB_RoadToNR_MurgathaHP", card =>
            {
                card.SetPlayRequirements(TargetFriendlyMinion);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.Zone != c.BoardZone || m.Untouchable) return;
                        int desiredCost = Math.Min(5, m.Cost + 1);
                        var exact = Cards.All.Where(cd => cd.Type == CardType.MINION && cd.Collectible && cd.Implemented && cd.IsRace(Race.MURLOC) && cd.Cost == desiredCost).ToArray();
                        var pool = exact.Length > 0
                            ? exact
                            : Cards.All.Where(cd => cd.Type == CardType.MINION && cd.Collectible && cd.Implemented && cd.IsRace(Race.MURLOC) && cd.Cost <= 5).ToArray();
                        if (pool.Length == 0) return;
                        new TransformTask(pool[Pick(g, pool.Length)].Id, EntityType.TARGET).Process(g, c, s, m, stack);
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Loss Detour: Aviator Bob + Go Home
            // [TB_RoadToNR_Bob] Aviator Bob (Tavern host). Deals 4 tavern cards + Go Home (0). Ending turn continues the run.
            register(60313, "TB_RoadToNR_Bob", card =>
            {
                card.Tags[GameTag.HERO_POWER] = 807; // CS2_034 Fireblast (disabled in tavern)
                AdventureTavernRules.DeclareHost(card, 4, _ => true);
                card.Power = new Power
                {
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TURN_START)
                        {
                            EitherTurn = true,
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                if (!(s is Hero host) || g.CurrentPlayer == c || host[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) return;
                                host[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
                                Controller player = c.Opponent;
                                AdventureTavernRules.RefreshTavern(g, player, host);
                                int oldMaximum = player.BaseMana;
                                player.BaseMana = 2;
                                if (player.BaseMana > oldMaximum)
                                    RankedSpellRules.OnMaxManaChanged(player);
                                player.UsedMana = 0;
                                DealBobHand(g, player, host);
                            }),
                        },
                        new Trigger(TriggerType.TURN_START)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                if (!(s is Hero host) || g.CurrentPlayer != c) return;
                                g[GameTag.MISSION_EVENT] = 102;
                                host.ToBeDestroyed = true;
                                g.DeathProcessingAndAuraUpdate();
                            }),
                        })
                };
                Plain(card);
            });

            // [TB_RoadToNR_GoHome] Go Home (0) — End your Dungeon Run.
            register(60312, "TB_RoadToNR_GoHome", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        RunDeckRules.Record(c, RunDeckMutationKind.EndRun);
                        c.Hero.ToBeDestroyed = true;
                        g.DeathProcessingAndAuraUpdate();
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Boss & Portal Special Cards
            // [BCON_004] Polymorph: ??? (5) — Choose a minion. Discover a new minion to transform it into.
            register(49228, "BCON_004", card =>
            {
                card.SetPlayRequirements(TargetAnyMinion);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.Zone?.Type != Zone.PLAY || m.Untouchable) return;
                        var pool = Cards.All.Where(cd => cd.Type == CardType.MINION && cd.Collectible && cd.Implemented && !cd.IsSameCardAs(m.Card)).ToList();
                        var offers = DuelsCards.PickDistinct(g, pool, 3).ToArray();
                        if (offers.Length == 0) return;
                        ISimpleTask transform = new CustomTask((g2, c2, s2, t2, st2) =>
                        {
                            var chosen = st2?.Playables?.FirstOrDefault()?.Card;
                            if (chosen == null || m.Zone?.Type != Zone.PLAY) return;
                            new TransformTask(chosen.Id, EntityType.TARGET).Process(g2, c2, s2, m, st2);
                        });
                        if (Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.STACK, offers, transform) && c.Choice != null)
                            g.Facts.MarkDiscover(c.Choice);
                    })
                };
                Plain(card);
            });

            // [TB_SPT_DPromoCrate1] Weapon Rack (1, 0/4) — Deathrattle: Current turn player gains a random weapon.
            register(42372, "TB_SPT_DPromoCrate1", card =>
            {
                card.Power = new Power
                {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var weapons = Cards.All.Where(w => w.Type == CardType.WEAPON && w.Collectible && w.Implemented).ToArray();
                        if (weapons.Length == 0) return;
                        var picked = weapons[Pick(g, weapons.Length)];
                        new WeaponTask(picked.Id).Process(g, g.CurrentPlayer, s, g.CurrentPlayer.Hero, stack);
                    })
                };
                Plain(card);
            });

            // [TRLA_122] Direhorn Stomper (5, 4/6 Rush) — Overkill: Summon a minion from your deck with the highest Attack.
            register(51225, "TRLA_122", card =>
            {
                card.Power = new Power
                {
                    OverkillTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var deckMinions = c.DeckZone.OfType<Minion>().ToList();
                        if (deckMinions.Count == 0) return;
                        int maxAtk = deckMinions.Max(m => m.AttackDamage);
                        var best = deckMinions.Where(m => m.AttackDamage == maxAtk).ToList();
                        var chosen = best[Pick(g, best.Count)];
                        Generic.RemoveFromZone(c, chosen);
                        Generic.SummonBlock(g, chosen, -1, s);
                    })
                };
                Plain(card);
            });

            // [TRLA_191] Sharktoothed Harpooner (2, 4/3) — Battlecry: If you're holding any cards that didn't start in your deck, reduce their Cost by (4).
            register(53030, "TRLA_191", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var handCard in c.HandZone.OfType<IPlayable>().ToArray())
                        {
                            if (ReferenceEquals(handCard, s)) continue;
                            if (handCard[GameTag.CREATOR] > 0 || handCard[GameTag.DISPLAYED_CREATOR] > 0)
                                handCard.Cost = Math.Max(0, handCard.Cost - 4);
                        }
                    })
                };
                Plain(card);
            });

            // [LOEA10_5H] Mrgl Mrgl Nyah Nyah (3) — Summon 5 Murlocs that died this game.
            register(38618, "LOEA10_5H", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var deadMurlocs = c.GraveyardZone.Concat(c.Opponent.GraveyardZone).OfType<Minion>()
                            .Where(m => m.Card.IsRace(Race.MURLOC) && m.Card.Implemented)
                            .Select(m => m.Card)
                            .ToList();
                        for (int i = 0; i < 5 && !c.BoardZone.IsFull && deadMurlocs.Count > 0; i++)
                        {
                            int idx = Pick(g, deadMurlocs.Count);
                            DuelsCards.Summon(c, deadMurlocs[idx], s);
                            deadMurlocs.RemoveAt(idx);
                        }
                    })
                };
                Plain(card);
            });

            // [TB_KaraPortal_001] Party Portal! (3) — Summon a random Partygoer. + [TB_KaraPortals_003] Party Elemental (3/2)
            register(41125, "TB_KaraPortals_003", Plain);
            register(40847, "TB_KaraPortal_001", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        DuelsCards.Summon(c, Cards.FromId("TB_KaraPortals_003"), s);
                    })
                };
                Plain(card);
            });

            // [TB_TempleOutrun_Treasure_Reno1] Look What I Found! (3) — Discover a Treasure.
            // Guarded against duplicate registration if DoomInTheTombCards (#890) already registered dbfId 59551.
            if (isRegistered == null || !isRegistered(59551))
            {
                register(59551, "TB_TempleOutrun_Treasure_Reno1", card =>
                {
                    card.Power = new Power
                    {
                        PowerTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c.HandZone.IsFull) return;
                            var pool = TreasureDiscoverPool.Select(Cards.FromId).Where(cd => cd != null && cd.Implemented).ToList();
                            var offers = DuelsCards.PickDistinct(g, pool, 3).ToArray();
                            if (offers.Length == 0) return;
                            if (Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, offers, null) && c.Choice != null)
                                g.Facts.MarkDiscover(c.Choice);
                        })
                    };
                    Plain(card);
                });
            }
        }

        private static void RegisterChessAttacker(Action<int, string, Action<Card>> register, int dbfId, string id, int damage)
        {
            register(dbfId, id, card =>
            {
                card.Tags[GameTag.AUTOATTACK] = 1;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!(s is Minion self) || self.Zone != c.BoardZone) return;
                            var targets = OppositeEnemies(c, self);
                            foreach (var target in targets)
                                new DamageTask(damage, EntityType.TARGET).Process(g, c, self, target, stack);
                        })
                    }
                };
                Plain(card);
            });
        }

        private static List<IPlayable> OppositeEnemies(Controller owner, Minion self)
        {
            var friendly = owner.BoardZone.Interactable.ToList();
            var enemy = owner.Opponent.BoardZone.Interactable.ToList();
            if (enemy.Count == 0) return new List<IPlayable> { owner.Opponent.Hero };
            int myIndex = friendly.IndexOf(self);
            if (myIndex < 0) return new List<IPlayable> { owner.Opponent.Hero };
            // Board center alignment: 2*myIndex - (friendly.Count - 1) mapped against enemy positions.
            int myPos2 = 2 * myIndex - (friendly.Count - 1);
            var hits = new List<IPlayable>();
            int bestDist = int.MaxValue;
            foreach (var foe in enemy)
            {
                int foeIdx = enemy.IndexOf(foe);
                int foePos2 = 2 * foeIdx - (enemy.Count - 1);
                int dist = Math.Abs(myPos2 - foePos2);
                if (dist < bestDist) { bestDist = dist; hits.Clear(); hits.Add(foe); }
                else if (dist == bestDist) hits.Add(foe);
            }
            // Chess rule: only hits enemies directly across (dist <= 1); otherwise hits enemy hero.
            return bestDist <= 1 ? hits : new List<IPlayable> { owner.Opponent.Hero };
        }

        private static void DealBobHand(Game g, Controller player, IPlayable host)
        {
            var hand = new List<string>();
            void Take(List<string> from)
            {
                if (from.Count == 0 || hand.Count >= 4) return;
                int idx = Pick(g, from.Count);
                hand.Add(from[idx]);
                from.RemoveAt(idx);
            }
            var take = BobTavernTake.ToList();
            var remove = BobTavernRemove.ToList();
            var others = BobTavernOther.ToList();
            Take(take);
            Take(remove);
            others.AddRange(take);
            others.AddRange(remove);
            while (hand.Count < 4 && others.Count > 0) Take(others);
            foreach (string id in hand)
            {
                if (player.HandZone.IsFull) break;
                Generic.AddHandPhase.Invoke(player, Entity.FromCard(player, Cards.FromId(id), new EntityData
                {
                    [GameTag.CREATOR] = host.Id, [GameTag.COIN_MANA_GEM] = 1,
                }));
            }
            if (!player.HandZone.IsFull)
            {
                Generic.AddHandPhase.Invoke(player, Entity.FromCard(player, Cards.FromId("TB_RoadToNR_GoHome"), new EntityData
                {
                    [GameTag.CREATOR] = host.Id,
                }));
            }
        }

        private static int Pick(Game g, int count) => count <= 1 ? 0 : g.Random.Next(count);

        private static void Plain(Card card) => card.Implemented = true;
    }
}
