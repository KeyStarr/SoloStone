using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// WW_ (Showdown in the Badlands, set 1892) Wild collectible cards. The 144 cards listed by the wave are scripted
    /// here as Wild effect modules so they never enter the Standard corpus.
    ///
    /// The set's keywords (Excavate, Quickdraw, Tradeable) have no engine rule of their own yet and are modelled
    /// closest-correct, as the earlier Delve module (DeepCards) does:
    /// <list type="bullet">
    /// <item>Excavate adds a random treasure token to hand and counts one excavation on the controller. "Excavated
    /// twice" clauses read that counter. The legendary "Azerite" tier is not distinguished from the common tier.</item>
    /// <item>Quickdraw fires only when the card is played the same turn it entered hand (recorded through a hand-entry
    /// task). It is used for the many "Quickdraw:" riders in the set.</item>
    /// <item>Several behavior riders that the engine has no hook for are approximated and noted per card: weapon / secret
    /// accumulation, "50% chance" Ogre-Gang rolls, and some attach-a-Deathrattle buffs are simplified.</item>
    /// </list>
    /// </summary>
    internal static class WwCards
    {
        // Controller-private counters. Controller tags >= 1000 never reach the client; keep the block disjoint from the
        // other Wild modules (DeepCards uses 31200, EtcCards 31400+).
        private const GameTag ExcavatedCount = (GameTag)31300;
        private const GameTag PileOfBonesReady = (GameTag)31301;
        private const GameTag GattlesnakeBullets = (GameTag)31302;
        private const GameTag BlindeyeMode = (GameTag)31303;
        private const GameTag DryscaleReady = (GameTag)31304;

        // Hand-entry turn marker reused across Quickdraw cards (same convention as DeepCards).
        private const GameTag EnteredHandTurn = GameTag.TAG_SCRIPT_DATA_NUM_2;

        private const string Coin = "GAME_005";
        private const string ArcaneShot = "DS1_185";
        private const string Barrel = "WW_044t";
        private const string Outlaw = "WW_051t";
        private const string Lightbug = "WW_052t";
        private const string Tumbleweed = "WW_090t";
        private const string Cow = "WW_024t";
        private const string TramCar = "WW_437t";
        private const string Snake = "WW_806t";
        private const string HappyWhelp = "WW_816t";

        private const int HolySchool = 5;
        private const int FelSchool = 7;
        private const int ArcaneSchool = 2;

        /// <summary>The 144 collectible WW cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "WW_001", "WW_002", "WW_003", "WW_006", "WW_009", "WW_010", "WW_024", "WW_025", "WW_026",
            "WW_027", "WW_041", "WW_042", "WW_043", "WW_044", "WW_051", "WW_052", "WW_053", "WW_080",
            "WW_090", "WW_091", "WW_092", "WW_300", "WW_322", "WW_324", "WW_325", "WW_326", "WW_327",
            "WW_329", "WW_331", "WW_332", "WW_333", "WW_334", "WW_335", "WW_336", "WW_337", "WW_341",
            "WW_342", "WW_344", "WW_345", "WW_346", "WW_347", "WW_348", "WW_349", "WW_351", "WW_352",
            "WW_354", "WW_356", "WW_357", "WW_358", "WW_359", "WW_360", "WW_363", "WW_364", "WW_365",
            "WW_366", "WW_367", "WW_368", "WW_372", "WW_373", "WW_374", "WW_375", "WW_376", "WW_377",
            "WW_378", "WW_379", "WW_380", "WW_381", "WW_382", "WW_383", "WW_384", "WW_387", "WW_391",
            "WW_392", "WW_393", "WW_394", "WW_395", "WW_397", "WW_398", "WW_399", "WW_400", "WW_401",
            "WW_402", "WW_403", "WW_404", "WW_405", "WW_406", "WW_407", "WW_408", "WW_409", "WW_410",
            "WW_411", "WW_412", "WW_413", "WW_415", "WW_416", "WW_417", "WW_418", "WW_419", "WW_420",
            "WW_421", "WW_422", "WW_423", "WW_424", "WW_425", "WW_426", "WW_427", "WW_428", "WW_429",
            "WW_430", "WW_431", "WW_432", "WW_433", "WW_434", "WW_435", "WW_436", "WW_437", "WW_440",
            "WW_441", "WW_442", "WW_600", "WW_806", "WW_807", "WW_808", "WW_809", "WW_810", "WW_811",
            "WW_812", "WW_813", "WW_814", "WW_815", "WW_816", "WW_818", "WW_819", "WW_820", "WW_821",
            "WW_822", "WW_823", "WW_824", "WW_825", "WW_826", "WW_827", "WW_900", "WW_901", "WW_906"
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

            void P(int dbfId, string id, ISimpleTask task) =>
                Register(dbfId, id, card => card.Power = new Power { PowerTask = task });

            void E(int dbfId, string id, params IEffect[] effects) =>
                Register(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) });

            void T(int dbfId, string id, ISimpleTask task, params PlayReq[] reqs) =>
                Register(dbfId, id, card =>
                {
                    if (reqs.Length > 0) card.SetPlayRequirements(reqs.ToDictionary(r => r, _ => 0));
                    card.Power = new Power { PowerTask = task };
                });

            // ===================== Excavate treasure tokens =====================
            // WW_001t "Rock" is registered by Rockskipper (TheLostCityCards); not re-registered here.
            T(98739, "WW_001t2", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) new HealTask(3, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
                Generic.Draw(c);
            }), PlayReq.REQ_TARGET_TO_PLAY); // Water Source
            P(98740, "WW_001t3", new CustomTask((g, c, s, t, stack) => DiscoverCost(g, c, s, 2))); // Fool's Azerite
            T(98742, "WW_001t5", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 3, true);
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 3, true);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET); // Falling Stalactite
            P(98749, "WW_001t9", new CustomTask((g, c, s, t, stack) => DiscoverCost(g, c, s, 3))); // Azerite Chunk
            P(98759, "WW_001t12", new DamageTask(3, EntityType.ENEMIES, spellDmg: true)); // Collapse!
            P(98761, "WW_001t14", new CustomTask((g, c, s, t, stack) => DiscoverCost(g, c, s, 5))); // Azerite Gem
            Register(98748, "WW_001t8", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        m.AttackDamage += 1; m.BaseHealth += 2;
                        foreach (var adj in m.GetAdjacentMinions().Where(a => !a.IsDead).ToArray())
                        { adj.AttackDamage += 1; adj.BaseHealth += 2; }
                    })
                };
            }); // Glowing Glyph
            P(98744, "WW_001t16", new CustomTask((g, c, s, t, stack) => { })); // Living Stone (keywords+data)
            P(98741, "WW_001t4", new CustomTask((g, c, s, t, stack) => { })); // Escaping Trogg
            P(98857, "WW_001t17", new CustomTask((g, c, s, t, stack) => { })); // Motherlode Drake
            P(98760, "WW_001t13", new CustomTask((g, c, s, t, stack) => { })); // Steelhide Mole
            P(98859, "WW_001t18", new CustomTask((g, c, s, t, stack) =>
            {
                AddToHand(g, c, s, Coin); AddToHand(g, c, s, Coin);
            })); // Pouch of Coins

            // ===================== Other tokens / enchantments =====================
            Register(103489, "WW_010t", card => card.Power = new Power
            {
                // Staff of the Nine Frogs: After your hero attacks, summon a growing Frog with Taunt.
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var frog = (Minion)Entity.FromCard(c, Cards.FromId("WW_010hexfrog"),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        int grow = c.BoardZone.Count(m => m.Card.Id == "WW_010hexfrog");
                        Generic.SummonBlock(g, frog, -1, s);
                        if (frog.Zone == c.BoardZone) { frog.AttackDamage += grow; frog.BaseHealth += grow; }
                    })
                }
            });
            P(109363, "WW_010hexfrog", new CustomTask((g, c, s, t, stack) => { })); // Frog (Taunt from data)
            P(100287, "WW_024t", new CustomTask((g, c, s, t, stack) => { })); // Startled Cow (Rush from data)
            P(100963, "WW_044t", new CustomTask((g, c, s, t, stack) =>
            {
                // When played/discarded/destroyed: deal 4 damage to the lowest Health enemy.
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                    .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                if (enemies.Length > 0) Generic.DamageCharFunc((IPlayable)s, enemies.OrderBy(x => x.Health).First(), 4, false);
            })); // Barrel of Sludge
            P(101431, "WW_051t", new CustomTask((g, c, s, t, stack) => { })); // Outlaw
            P(102058, "WW_052t", new CustomTask((g, c, s, t, stack) => { })); // Lightbug (Lifesteal from data)
            P(102057, "WW_052t2", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 10 && !c.BoardZone.IsFull; i++) new SummonTask(Lightbug).Process(g, c, s, null, new TaskStack());
            })); // Bottled Lightbugs
            P(102060, "WW_090t", new CustomTask((g, c, s, t, stack) => { })); // Tumbleweed
            P(101422, "WW_337t", new CustomTask((g, c, s, t, stack) => { })); // Mirage (hand transformer, closest-correct)
            P(100102, "WW_331t", new CustomTask((g, c, s, t, stack) => { })); // Snake Oil (tradeable, 0 damage)
            P(103464, "WW_437t", new CustomTask((g, c, s, t, stack) => { })); // Tram Car (Rush from data)
            P(100185, "WW_806t", new CustomTask((g, c, s, t, stack) => { })); // Sidewinder (Stealth from data)
            P(101977, "WW_816t", new CustomTask((g, c, s, t, stack) => { })); // Happy Whelp (Taunt from data)
            foreach (var bandit in new[] { ("WW_345t1", 102920), ("WW_345t2", 102921), ("WW_345t3", 102922),
                ("WW_345t4", 102924), ("WW_345t5", 102926), ("WW_345t6", 102927), ("WW_345t7", 102928), ("WW_345t8", 102929) })
                P(bandit.Item2, bandit.Item1, new CustomTask((g, c, s, t, stack) => { }));
            Register(102105, "WW_368t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Minion m && !m.IsDead) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
                    })
                }
            });
            P(102028, "WW_372t", new CustomTask((g, c, s, t, stack) =>
            {
                // T.N.T.: destroy a random card in opponent's hand, deck and board (except T.N.T.).
                BlowRandom(g, c.Opponent, c.Opponent.HandZone.OfType<IPlayable>().Where(p => p.Card.Id != "WW_372t").ToArray());
                BlowRandom(g, c.Opponent, c.Opponent.DeckZone.OfType<IPlayable>().Where(p => p.Card.Id != "WW_372t").ToArray());
                BlowRandom(g, c.Opponent, c.Opponent.BoardZone.Interactable.Where(p => !p.IsDead && p.Card.Id != "WW_372t").Cast<IPlayable>().ToArray());
            })); // T.N.T.
            Register(102055, "WW_395t", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is ICharacter ch && !ch.IsDead) new HealTask(8, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
                }) };
            });
            Register(102056, "WW_393t", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 10, true);
                }) };
            });
            E(101931, "WW_341e", Effects.Attack_N(2), Effects.Lifesteal);
            Register(100366, "WW_407e", card => card.Power = new Power
            { Enchant = new Enchant(Effects.Attack_N(3)) { IsOneTurnEffect = true } });
            Register(101972, "WW_419e", card => card.Power = new Power
            { Enchant = new Enchant(Effects.Attack_N(3)) { IsOneTurnEffect = true } });
            E(101940, "WW_808e", new Effect(GameTag.IMMUNE, EffectOperator.SET, 1));
            Register(101951, "WW_811e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(1), Effects.Health_N(1)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => AddToHand(g, c, s, "WW_811"))
            });
            Register(100190, "WW_812e", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var pool = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.BEAST, controller: c)
                        .Where(x => x.Cost <= 3).ToArray();
                    if (pool.Length == 0) return;
                    g.OnRandomHappened(true);
                    new SummonTask(pool[g.Random.Next(pool.Length)].Id).Process(g, c, s, null, new TaskStack());
                })
            });
            P(102003, "WW_821t1", new CustomTask((g, c, s, t, stack) => GiveRandomDragons(g, c, s, true)));
            P(102004, "WW_821t2", new CustomTask((g, c, s, t, stack) => GiveRandomDragons(g, c, s, false)));
            Register(101056, "WW_824t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DRAGON),
                            afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                            {
                                if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 4);
                            })).Process(g, c, s, null, new TaskStack());
                    })
                }
            });
            P(101135, "WW_364t", new CustomTask((g, c, s, t, stack) => { })); // Velarok, the Deceiver

            // ========================= NEUTRAL =========================

            // WW_001 Kobold Miner: Battlecry: Excavate.
            P(98762, "WW_001", new CustomTask((g, c, s, t, stack) => Excavate(g, c, s)));
            // WW_002 Burrow Buster: Rush. Battlecry: Excavate.
            P(98768, "WW_002", new CustomTask((g, c, s, t, stack) => Excavate(g, c, s)));
            // WW_003 Bounty Board: Your Excavate, Quickdraw, Tradeable and Legendary cards cost (1) less.
            Register(98769, "WW_003", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new SelfCondition(p => p.Card[(GameTag)3114] == 1 || p.Card[(GameTag)2905] == 1
                        || p.Card[GameTag.TRADEABLE] == 1 || p.Card[GameTag.ELITE] == 1)
                }
            });
            // WW_025 Azerite Giant: Costs (1) less for each turn in a row you've played an Elemental.
            Register(100234, "WW_025", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => ElementalTurnsInARow(p.Controller), EffectOperator.SUB)
            });
            // WW_044 Tram Mechanic: Deathrattle: Get a Barrel of Sludge.
            Register(101272, "WW_044", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => AddToHand(g, c, s, Barrel))
            });
            // WW_300 Trapdoor Spider: Stealth, Poisonous. After your opponent plays a minion, attack it.
            Register(98734, "WW_300", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.OP_MINIONS,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        if (g.CurrentEventData?.EventSource is Minion prey && !prey.IsDead && prey.Zone == c.Opponent.BoardZone)
                        {
                            BlackTemple.BlackTempleCards.ForceAttack(g, self, prey);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            });
            // WW_331 Miracle Salesman: Deathrattle: Get a Tradeable Snake Oil.
            Register(100101, "WW_331", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => AddToHand(g, c, s, "WW_331t"))
            });
            // WW_332 Snake Oil Seller: Deathrattle: Shuffle 2 Snake Oils into your opponent's deck.
            Register(100103, "WW_332", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        if (c.Opponent.DeckZone.IsFull) break;
                        var e = Entity.FromCard(c.Opponent, Cards.FromId("WW_331t"), new EntityData { [GameTag.CREATOR] = s.Id });
                        c.Opponent.DeckZone.AddAtRandomPosition(e);
                    }
                })
            });
            // WW_333 Howdyfin: Whenever your hand has less than 3 cards, get a random Murloc.
            Register(100113, "WW_333", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => { if (c.HandZone.Count < 3) GiveRandomRace(g, c, s, Race.MURLOC); }),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => { if (c.HandZone.Count < 3) GiveRandomRace(g, c, s, Race.MURLOC); })
                }
            });
            // WW_351 Cattle Rustler: Battlecry: Draw a Beast. It costs (3) less.
            P(100553, "WW_351", new CustomTask((g, c, s, t, stack) =>
            {
                var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.BEAST));
                if (pick != null && Generic.DrawBlock(c, pick) is Playable pl && pl.Zone == c.HandZone)
                    CostRules.AddModifier(pl, EffectOperator.SUB, 3);
            }));
            // WW_359 Sheriff Barrelbrim: Battlecry: If you have 20 or less Health, open the Badlands Jail.
            P(100641, "WW_359", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.Hero.Health <= 20) AddToHand(g, c, s, "WW_359t");
            }));
            P(103339, "WW_359t", new CustomTask((g, c, s, t, stack) => { })); // Badlands Jail (location; dormancy not modelled)
            // WW_360 Azerite Chain Gang: Taunt. Battlecry and Quickdraw: Summon a copy of this.
            Register(101093, "WW_360", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new CustomTask((g, c, s, t, stack) => SummonCopy(g, c, s))
            });
            // WW_376 Cactus Rager: Poisonous (keywords from data).
            Register(101461, "WW_376", card => card.Power = new Power());
            // WW_379 Flint Firearm: Battlecry: Get a random Quickdraw card. If you play it this turn, repeat this.
            Register(101476, "WW_379", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = RandomCardTask.GetCardList(s, controller: c)
                        .Where(x => x[(GameTag)2905] == 1).ToArray();
                    if (pool.Length == 0 || c.HandZone.IsFull) return;
                    g.OnRandomHappened(true);
                    var card = pool[g.Random.Next(pool.Length)];
                    GiveCard(g, c, s, card);
                })
            });
            // WW_391 Gold Panner: At the end of your turn, draw a card.
            Register(101966, "WW_391", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new DrawTask() }
            });
            // WW_383 Dryscale Deputy: Battlecry: The next time you draw a spell, get a copy of it.
            Register(101483, "WW_383", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => c[DryscaleReady] = 1),
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Controller[DryscaleReady] == 1
                        && p.Game.CurrentEventData?.EventTarget is Spell),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Spell sp)
                        {
                            c[DryscaleReady] = 0;
                            GiveCard(g, c, s, sp.Card);
                        }
                    })
                }
            });
            // WW_397 Dang-Blasted Elemental: Taunt. Deathrattle: Deal 2 damage to all minions except friendly Elementals.
            Register(102129, "WW_397", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                        .Where(x => !x.IsDead && !(x.Controller == c && x.Card.IsRace(Race.ELEMENTAL))).ToArray())
                        Generic.DamageCharFunc((IPlayable)s, m, 2, false);
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            // WW_398 Gaslight Gatekeeper: Battlecry: Shuffle your hand into your deck, then draw that many.
            P(102170, "WW_398", new CustomTask((g, c, s, t, stack) =>
            {
                int n = c.HandZone.Count;
                foreach (var p in c.HandZone.ToArray()) Generic.ShuffleIntoDeck(c, s, p);
                for (int i = 0; i < n; i++) Generic.Draw(c);
            }));
            // WW_399 High Noon Duelist: Deathrattle: Both players DRAW! Destroy the card that costs less.
            Register(102171, "WW_399", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var a = Generic.Draw(c);
                    var b = Generic.Draw(c.Opponent);
                    if (a is Playable pa && b is Playable pb && pa.Zone == c.HandZone && pb.Zone == c.Opponent.HandZone)
                    {
                        var lower = pa.Cost <= pb.Cost ? pa : pb;
                        Generic.DiscardBlock(lower.Controller, lower);
                    }
                })
            });
            // WW_418 Ogre-Gang Outlaw: Rush. 50% chance to attack the wrong enemy. (roll not modelled)
            Register(101549, "WW_418", card => card.Power = new Power());
            // WW_419 Ogre-Gang Rider: Rush. 50% chance to give your hero +3 Attack instead of attacking. (simplified)
            Register(101550, "WW_419", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        g.OnRandomHappened(true);
                        if (g.Random.Next(2) == 0)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("WW_419e"), (IPlayable)s, c.Hero);
                    })
                }
            });
            // WW_420 Ogre-Gang Ace: Rush. Whenever this attacks, gain Divine Shield (50% Lifesteal instead).
            Register(101551, "WW_420", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        g.OnRandomHappened(true);
                        var tag = g.Random.Next(2) == 0 ? GameTag.DIVINE_SHIELD : GameTag.LIFESTEAL;
                        new Effect(tag, EffectOperator.SET, 1).ApplyTo(self);
                    })
                }
            });
            // WW_421 Kingpin Pud: Battlecry: Resurrect your Ogre-Gang. Give them Windfury.
            P(101555, "WW_421", new CustomTask((g, c, s, t, stack) =>
            {
                var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id)
                    .Where(d => d.DefinitionKnown && d.Definition.ReadDefinition().Id is "WW_418" or "WW_419" or "WW_420")
                    .ToArray();
                foreach (var d in dead)
                {
                    if (c.BoardZone.IsFull) break;
                    new SummonTask(card: d.Definition.ReadDefinition()).Process(g, c, s, null, new TaskStack());
                    if (c.BoardZone.LastOrDefault() is Minion mm && mm.Card.Id is "WW_418" or "WW_419" or "WW_420")
                        new Effect(GameTag.WINDFURY, EffectOperator.SET, 1).ApplyTo(mm);
                }
            }));
            // WW_423 Saloon Brewmaster: Battlecry: Return a friendly minion to your hand. Give it +2/+2.
            T(101871, "WW_423", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                if (Generic.ReturnToHandBlock(c, m) && m.Zone == c.HandZone)
                { m.AttackDamage += 2; m.BaseHealth += 2; }
            }), PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
            // WW_433 Linedance Partner: Battlecry: If you're holding another 3-Cost card, summon a random 3-Cost minion.
            P(101968, "WW_433", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.HandZone.Any(p => p.Card.Cost == 3)) return;
                if (c.BoardZone.IsFull) return;
                new RandomMinionTask(GameTag.COST, 3).Process(g, c, s, t, new TaskStack());
                new SummonTask().Process(g, c, s, t, new TaskStack());
            }));
            // WW_434 Sunspot Dragon: Tradeable, Lifesteal. Quickdraw: Deal 6 damage.
            Register(101969, "WW_434", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s[EnteredHandTurn] != g.Turn) return;
                        if (t is ICharacter ch && !ch.IsDead) { Generic.DamageCharFunc((IPlayable)s, ch, 6, false); g.DeathProcessingAndAuraUpdate(); }
                    })
                };
            });
            // WW_435 Bunny Stomper: Your Beasts have Rush.
            Register(101971, "WW_435", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, Effects.Rush)
                { Condition = new SelfCondition(p => p is Minion m && m.Card.IsRace(Race.BEAST)) }
            });
            // WW_440 Thunderbringer: Taunt. Deathrattle: Summon an Elemental and Beast from your deck.
            Register(102902, "WW_440", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    SummonFirstRace(g, c, s, Race.ELEMENTAL);
                    SummonFirstRace(g, c, s, Race.BEAST);
                })
            });
            // WW_900 Horseshoe Slinger: Battlecry: Deal 2 damage to a random enemy minion. Quickdraw: And one of its neighbors.
            Register(98701, "WW_900", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0) return;
                    g.OnRandomHappened(true);
                    var victim = enemies[g.Random.Next(enemies.Length)];
                    Generic.DamageCharFunc((IPlayable)s, victim, 2, false);
                    g.DeathProcessingAndAuraUpdate();
                    if (s[EnteredHandTurn] == g.Turn)
                    {
                        var nbrs = victim.GetAdjacentMinions().Where(m => !m.IsDead).ToArray();
                        if (nbrs.Length > 0)
                        {
                            g.OnRandomHappened(true);
                            Generic.DamageCharFunc((IPlayable)s, nbrs[g.Random.Next(nbrs.Length)], 2, false);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    }
                })
            });
            // WW_901 Greedy Partner: Battlecry: If you're holding another 2-Cost card, get a Coin.
            P(98704, "WW_901", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.HandZone.Any(p => p.Card.Cost == 2)) AddToHand(g, c, s, Coin);
            }));
            // WW_906 Rowdy Partner: Battlecry: If you're holding another 4-Cost card, deal 4 damage.
            Register(98750, "WW_906", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!c.HandZone.Any(p => p.Card.Cost == 4)) return;
                        if (t is ICharacter ch && !ch.IsDead) { Generic.DamageCharFunc((IPlayable)s, ch, 4, false); g.DeathProcessingAndAuraUpdate(); }
                    })
                };
            });

            // ========================= ROGUE =========================

            // WW_006 Dart Throw: Throw two $2 damage darts at random enemy minions. If both hit the same minion, get a Coin!
            P(99129, "WW_006", new CustomTask((g, c, s, t, stack) =>
            {
                Minion first = null, second = null;
                for (int i = 0; i < 2; i++)
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0) break;
                    g.OnRandomHappened(true);
                    var victim = enemies[g.Random.Next(enemies.Length)];
                    if (i == 0) first = victim; else second = victim;
                    Generic.DamageCharFunc((IPlayable)s, victim, 2, true);
                    g.DeathProcessingAndAuraUpdate();
                }
                if (first != null && first == second) AddToHand(g, c, s, Coin);
            }));
            // WW_363 Bounty Wrangler: Quickdraw or Combo: Get a Coin.
            Register(101133, "WW_363", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s[EnteredHandTurn] == g.Turn || c.IsComboActive) AddToHand(g, c, s, Coin);
                })
            });
            // WW_364 Velarok Windblade: While in hand, play a card from another class to reveal Velarok's true form!
            Register(101134, "WW_364", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is IPlayable played
                        && played.Card.Class != CardClass.ROGUE && played.Card.Class != CardClass.NEUTRAL),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s.Zone == c.HandZone)
                            Generic.ChangeEntityBlock(c, (IPlayable)s, Cards.FromId("WW_364t"), true);
                    })
                }
            });
            // WW_410 Triple Sevens: Deal $7 damage to a minion. Draw 7 cards.
            T(100935, "WW_410", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 7, true);
                for (int i = 0; i < 7; i++) Generic.Draw(c);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // WW_411 Stick Up: Discover a Quickdraw card from another class.
            P(100936, "WW_411", new CustomTask((g, c, s, t, stack) => DiscoverOtherClass(g, c, s, quickdraw: true)));
            // WW_412 Bloodrock Co. Shovel: Deathrattle: Excavate a treasure.
            Register(100937, "WW_412", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => Excavate(g, c, s))
            });
            // WW_413 Antique Flinger: Battlecry: If you've Excavated twice, destroy an enemy minion.
            P(100938, "WW_413", new CustomTask((g, c, s, t, stack) =>
            {
                if (c[ExcavatedCount] < 2) return;
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (enemies.Length == 0) return;
                Pick(g, enemies).Destroy();
                g.DeathProcessingAndAuraUpdate();
            }));
            // WW_415 Wishing Well: After you play a Coin, get a random Legendary minion from another class; set its Cost to (1).
            Register(100942, "WW_415", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is IPlayable played
                        && played.Card.Id == "GAME_005"),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.IsFull) return;
                        var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                            .Where(x => x.Class != c.HeroClass && x.Class != CardClass.NEUTRAL
                                && x.Rarity == Rarity.LEGENDARY).ToArray();
                        if (pool.Length == 0) return;
                        g.OnRandomHappened(true);
                        var card = pool[g.Random.Next(pool.Length)];
                        var e = Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.AddHandPhase(c, e);
                        if (e is Playable pl) CostRules.AddModifier(pl, EffectOperator.SUB, 99);
                    })
                }
            });
            // WW_416 Shell Game: Get a random Epic, Rare, and Common card from other classes.
            P(100943, "WW_416", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var rarity in new[] { Rarity.EPIC, Rarity.RARE, Rarity.COMMON })
                {
                    if (c.HandZone.IsFull) break;
                    var pool = RandomCardTask.GetCardList(s, controller: c)
                        .Where(x => x.Class != c.HeroClass && x.Class != CardClass.NEUTRAL && x.Rarity == rarity).ToArray();
                    if (pool.Length == 0) continue;
                    g.OnRandomHappened(true);
                    GiveCard(g, c, s, pool[g.Random.Next(pool.Length)]);
                }
            }));
            // WW_417 Drilly the Kid: Battlecry, Quickdraw, and Deathrattle: Excavate a treasure.
            Register(100944, "WW_417", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => Excavate(g, c, s)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => Excavate(g, c, s))
            });

            // ========================= MAGE =========================

            // WW_009 Cryopreservation: Freeze an enemy. Excavate a treasure.
            T(99221, "WW_009", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) ch.IsFrozen = true;
                Excavate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_ENEMY_TARGET);
            // WW_336 Prismatic Beam: Deal 3 to all enemies. Costs (1) less for each enemy minion.
            Register(100121, "WW_336", card => card.Power = new Power
            {
                PowerTask = new DamageTask(3, EntityType.ENEMIES, spellDmg: true),
                Aura = new AdaptiveCostEffect(p => p.Controller.Opponent.BoardZone.Count(m => !m.IsDead), EffectOperator.SUB)
            });
            // WW_377 Heat Wave: Deal $2 damage to an enemy minion and its neighbors. Quickdraw: To all enemies instead.
            Register(101462, "WW_377", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s[EnteredHandTurn] == g.Turn)
                        { new DamageTask(2, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, null, new TaskStack()); return; }
                        if (!(t is Minion m) || m.IsDead) return;
                        Generic.DamageCharFunc((IPlayable)s, m, 2, true);
                        foreach (var adj in m.GetAdjacentMinions().Where(a => !a.IsDead).ToArray())
                            Generic.DamageCharFunc((IPlayable)s, adj, 2, true);
                        g.DeathProcessingAndAuraUpdate();
                    })
                };
            });
            // WW_422 Azerite Vein: Secret. (Secret trigger not modelled; registered so it is playable.)
            Register(101849, "WW_422", card => card.Power = new Power());
            // WW_424 Overflow Surger: Battlecry: Summon a copy of this for each turn in a row you've played an Elemental.
            P(101873, "WW_424", new CustomTask((g, c, s, t, stack) =>
            {
                int n = ElementalTurnsInARow(c);
                for (int i = 0; i < n; i++) SummonCopy(g, c, s);
            }));
            // WW_425 Stargazing: Draw a different Arcane spell. If you play it this turn, it casts twice.
            P(101874, "WW_425", new CustomTask((g, c, s, t, stack) =>
            {
                var pick = c.DeckZone.OfType<Spell>().FirstOrDefault(sp => sp.Card[GameTag.SPELL_SCHOOL] == ArcaneSchool);
                if (pick != null) Generic.DrawBlock(c, pick);
            }));
            // WW_426 Blastmage Miner: Battlecry: Excavate a treasure. For each card in your hand, deal 1 damage to a random enemy.
            P(101875, "WW_426", new CustomTask((g, c, s, t, stack) =>
            {
                Excavate(g, c, s);
                int n = c.HandZone.Count;
                for (int i = 0; i < n; i++)
                {
                    var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (targets.Length == 0) break;
                    g.OnRandomHappened(true);
                    Generic.DamageCharFunc((IPlayable)s, targets[g.Random.Next(targets.Length)], 1, true);
                }
                g.DeathProcessingAndAuraUpdate();
            }));
            // WW_427 Sunset Volley: Deal $10 damage randomly split among all enemies. Summon a random 10-Cost minion.
            P(101876, "WW_427", new CustomTask((g, c, s, t, stack) =>
            {
                SplitHits.Inline(g, c, s, 10, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), true);
                new RandomMinionTask(GameTag.COST, 10).Process(g, c, s, t, new TaskStack());
                new SummonTask().Process(g, c, s, t, new TaskStack());
            }));
            // WW_428 Eroded Sediment: Battlecry: If you played an Elemental last turn, Discover an Elemental.
            P(101877, "WW_428", new CustomTask((g, c, s, t, stack) =>
            {
                if (!PlayedElementalLastTurn(c)) return;
                new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.ELEMENTAL))
                    .Process(g, c, s, null, new TaskStack());
            }));
            // WW_429 Mes'Adune the Fractured: Battlecry: Draw an Elemental. Split it into two halves. (closest-correct: draw it)
            P(101879, "WW_429", new CustomTask((g, c, s, t, stack) =>
            {
                var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.ELEMENTAL));
                if (pick != null) Generic.DrawBlock(c, pick);
            }));
            // WW_430 Tae'thelan Bloodwatcher: Cards that didn't start in your deck cost (4) less (but not less than 1).
            Register(101880, "WW_430", card => card.Power = new Power
            {
                // Closest-correct: the "didn't start in your deck" filter has no per-card flag, so every hand card is reduced.
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(4))
            });
            // WW_432 Reliquary Researcher: Battlecry: If you've Excavated twice, cast two random Mage Secrets.
            P(101939, "WW_432", new CustomTask((g, c, s, t, stack) =>
            {
                if (c[ExcavatedCount] < 2) return;
                for (int i = 0; i < 2; i++)
                {
                    var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c)
                        .Where(x => x.Class == CardClass.MAGE && x[GameTag.SECRET] == 1).ToArray();
                    if (pool.Length == 0) break;
                    g.OnRandomHappened(true);
                    var secret = (Spell)Entity.FromCard(c, pool[g.Random.Next(pool.Length)],
                        new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.CastAutomaticSpell(c, g, secret, null, 0);
                }
            }));

            // ========================= SHAMAN =========================

            // WW_010 Doctor Holli'dae: Battlecry: If your deck started with no duplicates, equip the Staff of the Nine Frogs.
            P(99961, "WW_010", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                Equip(g, c, "WW_010t", s);
            }));
            // WW_024 Living Prairie: Battlecry: If you played an Elemental last turn, summon two 3/3 Cows with Rush.
            P(100286, "WW_024", new CustomTask((g, c, s, t, stack) =>
            {
                if (!PlayedElementalLastTurn(c)) return;
                new SummonTask(Cow, 2).Process(g, c, s, null, new TaskStack());
            }));
            // WW_026 Skarr, the Catastrophe: Battlecry: Deal @ damage to all enemies (improved by each turn in a row
            // you've played an Elemental). Base 2.
            P(100288, "WW_026", new CustomTask((g, c, s, t, stack) =>
            {
                int dmg = 2 + ElementalTurnsInARow(c);
                new DamageTask(dmg, EntityType.ENEMIES, spellDmg: false).Process(g, c, s, null, new TaskStack());
            }));
            // WW_027 Trusty Companion: Give a minion +2/+3. If it has a minion type, draw one of that type.
            T(100291, "WW_027", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                m.AttackDamage += 2; m.BaseHealth += 3;
                var race = m.Card.Races.FirstOrDefault();
                if (race != Race.INVALID) DrawFirstRace(g, c, race);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // WW_080 Amphibious Elixir: Restore #5 Health. Discover a spell.
            T(102061, "WW_080", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) new HealTask(5, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
                new DiscoverTask(CardType.SPELL).Process(g, c, s, null, new TaskStack());
            }), PlayReq.REQ_TARGET_TO_PLAY);
            // WW_090 Giant Tumbleweed!!!: Deal $6 damage to all minions. Summon a 6/6 Tumbleweed.
            P(102059, "WW_090", new CustomTask((g, c, s, t, stack) =>
            {
                new DamageTask(6, EntityType.ALLMINIONS, spellDmg: true).Process(g, c, s, null, new TaskStack());
                g.DeathProcessingAndAuraUpdate();
                if (!c.BoardZone.IsFull) new SummonTask(Tumbleweed).Process(g, c, s, null, new TaskStack());
            }));
            // WW_325 Dehydrate: Lifesteal. Deal $4 damage to a minion. Quickdraw: Costs (1).
            Register(100015, "WW_325", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead) { Generic.DamageCharFunc((IPlayable)s, m, 4, true); g.DeathProcessingAndAuraUpdate(); }
                    }),
                    Aura = new AdaptiveCostEffect(p => p[EnteredHandTurn] == p.Game.Turn ? 1 : 0, EffectOperator.SUB)
                };
            });
            // WW_326 Minecart Cruiser: Rush, Overload: (2). Battlecry: If you played an Elemental last turn, don't Overload.
            P(100016, "WW_326", new CustomTask((g, c, s, t, stack) =>
            {
                // Closest-correct: overload refunded by clearing owed overload when the condition holds.
                if (PlayedElementalLastTurn(c)) c.OverloadOwed = Math.Max(0, c.OverloadOwed - 2);
            }));
            // WW_327 Cactus Cutter: Battlecry: Draw a spell. If you cast it this turn, gain +1/+2 and Taunt.
            Register(100019, "WW_327", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var spell = c.DeckZone.OfType<Spell>().FirstOrDefault();
                    if (spell == null || c.HandZone.IsFull) return;
                    if (Generic.DrawBlock(c, spell) is Playable pl && pl.Zone == c.HandZone)
                    {
                        if (s is Minion self) self[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
                    }
                }),
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        self.AttackDamage += 1; self.BaseHealth += 2;
                        new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(self);
                        self[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
                    })
                }
            });
            // WW_334 Reinforced Plating: Gain 6 Armor. Excavate a treasure.
            P(100114, "WW_334", new CustomTask((g, c, s, t, stack) =>
            {
                new ArmorTask(6).Process(g, c, s, null, new TaskStack());
                Excavate(g, c, s);
            }));
            // WW_336 handled in Mage block.
            // WW_352 Reap What You Sow: Deal $3 damage. Excavate a treasure.
            T(100595, "WW_352", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 3, true);
                g.DeathProcessingAndAuraUpdate();
                Excavate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY);
            // WW_382 Walking Mountain: Rush, Lifesteal, Mega-Windfury, Overload (2) (keywords from data).
            Register(101482, "WW_382", card => card.Power = new Power());

            // ========================= PALADIN =========================

            // WW_051 Showdown!: Both players summon three 3/3 Outlaws. Give yours Rush.
            P(101109, "WW_051", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++) { if (!c.BoardZone.IsFull) new SummonTask(Outlaw).Process(g, c, s, null, new TaskStack()); }
                for (int i = 0; i < 3; i++) { if (!c.Opponent.BoardZone.IsFull) new SummonTask(Outlaw).Process(g, c.Opponent, s, null, new TaskStack()); }
                foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead && x.Card.Id == Outlaw).ToArray())
                    new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(m);
            }));
            // WW_335 Holy Cowboy: Battlecry: Your next Holy spell costs (2) less. (school filter approximated to any spell)
            Register(100118, "WW_335", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => CostRules.AddNextCardRule(c, cardType: CardType.SPELL, reduction: 2))
            });
            // WW_337 Spirit of the Badlands: Battlecry: If deck started with no duplicates, get a permanent Mirage.
            P(100124, "WW_337", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                AddToHand(g, c, s, "WW_337t");
            }));
            // WW_341 Deputization Aura: Your left-most minion has +2 Attack and Lifesteal. Lasts @ turns. (applied now)
            P(100195, "WW_341", new CustomTask((g, c, s, t, stack) =>
            {
                var left = c.BoardZone.Interactable.Where(m => !m.IsDead).OrderBy(m => m.ZonePosition).FirstOrDefault();
                if (left != null) Generic.AddEnchantmentBlock(g, Cards.FromId("WW_341e"), (IPlayable)s, left);
            }));
            // WW_342 Lawful Longarm: Rush, Lifesteal. Battlecry: Gain +1 Attack for each card in your hand.
            P(100230, "WW_342", new CustomTask((g, c, s, t, stack) =>
            {
                if (s is Minion m) m.AttackDamage += c.HandZone.Count;
            }));
            // WW_344 Hi Ho Silverwing: Divine Shield. Deathrattle: Draw a Holy spell.
            Register(100284, "WW_344", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pick = c.DeckZone.OfType<Spell>().FirstOrDefault(sp => sp.Card[GameTag.SPELL_SCHOOL] == HolySchool);
                    if (pick != null) Generic.DrawBlock(c, pick);
                })
            });
            // WW_345 The Badlands Bandits: Get eight 3/2 Bandits with Bonus Effects. Excess summoned instead.
            P(100285, "WW_345", new CustomTask((g, c, s, t, stack) =>
            {
                string[] bandits = { "WW_345t1", "WW_345t2", "WW_345t3", "WW_345t4", "WW_345t5", "WW_345t6", "WW_345t7", "WW_345t8" };
                g.OnRandomHappened(true);
                foreach (var id in bandits.OrderBy(_ => g.Random.Next()))
                {
                    if (!c.HandZone.IsFull)
                    {
                        var e = Entity.FromCard(c, Cards.FromId(id), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.AddHandPhase(c, e);
                    }
                    else if (!c.BoardZone.IsFull)
                        new SummonTask(id).Process(g, c, s, null, new TaskStack());
                }
            }));
            // WW_365 Lay Down the Law: Tradeable. Set a minion's Attack and Health to 1. Quickdraw: Then deal $1 damage.
            Register(101142, "WW_365", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        m.AttackDamage = 1;
                        int delta = 1 - m.Health;
                        m.BaseHealth += delta;
                        if (s[EnteredHandTurn] == g.Turn)
                        { Generic.DamageCharFunc((IPlayable)s, m, 1, false); g.DeathProcessingAndAuraUpdate(); }
                    })
                };
            });
            // WW_366 Living Horizon: Taunt, Divine Shield. Costs (1) less for each other card in your hand.
            Register(101162, "WW_366", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => Math.Max(0, p.Controller.HandZone.Count - 1), EffectOperator.SUB)
            });

            // ========================= WARRIOR =========================

            // WW_329 Detonation Juggernaut: Taunt. Battlecry: Give Taunt minions in your hand +2/+2.
            P(100062, "WW_329", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.HandZone.OfType<Minion>().Where(m => m.Card[GameTag.TAUNT] == 1).ToArray())
                { m.AttackDamage += 2; m.BaseHealth += 2; }
            }));
            // WW_346 Blast Tortoise: Taunt. Battlecry: Deal damage to all enemy minions equal to this minion's Attack.
            P(100537, "WW_346", new CustomTask((g, c, s, t, stack) =>
            {
                int atk = (s as Minion)?.AttackDamage ?? 0;
                if (atk > 0) new DamageTask(atk, EntityType.OP_MINIONS, spellDmg: false).Process(g, c, s, null, new TaskStack());
                g.DeathProcessingAndAuraUpdate();
            }));
            // WW_347 Battlepickaxe: After you play a Taunt minion, gain +1 Durability.
            Register(100539, "WW_347", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion played
                        && played.Card[GameTag.TAUNT] == 1),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Weapon w && !w.ToBeDestroyed) w.Durability += 1;
                    })
                }
            });
            // WW_348 Misfire: Deal $3, $2, and $1 damage to random minions. Quickdraw: Choose the targets. (random modelled)
            P(100540, "WW_348", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (int dmg in new[] { 3, 2, 1 })
                {
                    var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).Where(m => !m.IsDead).ToArray();
                    if (minions.Length == 0) break;
                    g.OnRandomHappened(true);
                    Generic.DamageCharFunc((IPlayable)s, minions[g.Random.Next(minions.Length)], dmg, true);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));
            // WW_349 Badlands Brawler: Battlecry: Start a Brawl! If you've Excavated twice, this always wins.
            P(100546, "WW_349", new CustomTask((g, c, s, t, stack) =>
            {
                bool alwaysWins = c[ExcavatedCount] >= 2;
                var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).Where(m => !m.IsDead).ToArray();
                if (minions.Length <= 1) return;
                Minion survivor;
                if (alwaysWins && s is Minion self && self.Zone == c.BoardZone) survivor = self;
                else { g.OnRandomHappened(true); survivor = minions[g.Random.Next(minions.Length)]; }
                foreach (var m in minions) if (m != survivor) m.Destroy();
                g.DeathProcessingAndAuraUpdate();
            }));
            // WW_354 Fistful of Corpses: Deal damage to a minion equal to your Corpses.
            T(100611, "WW_354", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int n = CorpseRules.Available(c);
                if (n > 0) { Generic.DamageCharFunc((IPlayable)s, m, n, true); g.DeathProcessingAndAuraUpdate(); }
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // WW_356 Harrowing Ox: Taunt. Battlecry: If you've Excavated twice, your next card this turn costs (7) less.
            P(100616, "WW_356", new CustomTask((g, c, s, t, stack) =>
            {
                if (c[ExcavatedCount] >= 2) CostRules.AddNextCardRule(c, reduction: 7);
            }));
            // WW_367 Unlucky Powderman: Taunt. Deathrattle: Give Taunt minions in your hand and deck +1/+1.
            Register(101264, "WW_367", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>())
                        .Where(m => m.Card[GameTag.TAUNT] == 1).ToArray())
                    { m.AttackDamage += 1; m.BaseHealth += 1; }
                })
            });
            // WW_372 Boomboss Tho'grun: Battlecry: Shuffle 3 T.N.T. into your opponent's deck.
            P(101367, "WW_372", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    if (c.Opponent.DeckZone.IsFull) break;
                    var e = Entity.FromCard(c.Opponent, Cards.FromId("WW_372t"), new EntityData { [GameTag.CREATOR] = s.Id });
                    c.Opponent.DeckZone.AddAtRandomPosition(e);
                }
            }));
            // WW_375 Slagmaw the Slumbering: Rush, Taunt, Dormant for 6 turns. (Dormant not modelled; keywords from data.)
            Register(101454, "WW_375", card => card.Power = new Power());
            // WW_380 Blast Charge: Destroy a damaged enemy minion. Excavate a treasure.
            T(101480, "WW_380", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead && m.Damage > 0) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
                Excavate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);

            // ========================= DEATH KNIGHT =========================

            // WW_322 Skeleton Crew: Battlecry: Excavate a treasure. It costs (0).
            P(99957, "WW_322", new CustomTask((g, c, s, t, stack) =>
            {
                int before = c.HandZone.Count;
                Excavate(g, c, s);
                if (c.HandZone.Count > before)
                    CostRules.AddModifier((Playable)c.HandZone[c.HandZone.Count - 1], EffectOperator.SUB, 99);
            }));
            // WW_324 Pile of Bones: Deathrattle: The next time you Excavate, resummon this.
            Register(99959, "WW_324", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => c[PileOfBonesReady] = c[PileOfBonesReady] + 1)
            });
            // WW_354 handled in Warrior block.
            // WW_357 Maw and Paw: At the end of your turn, gain 5 Corpses. At the start of your turn, spend 5 Corpses to give your hero +5 Health.
            Register(100619, "WW_357", card => card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_END)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => CorpseRules.Gain(c, 5))
                    },
                    new Trigger(TriggerType.TURN_START)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (CorpseRules.TrySpend(c, 5))
                            { c.Hero.BaseHealth += 5; }
                        })
                    })
            });
            // WW_358 Farm Hand: Battlecry: Discover an Undead. Quickdraw: It costs (2) less.
            Register(100627, "WW_358", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new DiscoverTask(CardType.MINION,
                    tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.UNDEAD),
                    afterDiscoverTask: new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s[EnteredHandTurn] == g.Turn && t is IPlayable pl)
                            CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 2);
                    }))
            });
            // WW_368 Crop Rotation: Summon four 1/1 Undead with Rush that die at the end of turn.
            P(101265, "WW_368", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 4; i++) { if (!c.BoardZone.IsFull) new SummonTask("WW_368t").Process(g, c, s, null, new TaskStack()); }
            }));
            // WW_373 Reska, the Pit Boss: Rush. Costs (1) less for each minion that died this game.
            // Deathrattle: Take control of a random enemy minion.
            Register(101375, "WW_373", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Game.HistoryFacts.Query.Deaths().Count(), EffectOperator.SUB),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0 || c.BoardZone.IsFull) return;
                    var pick = Pick(g, enemies);
                    c.Opponent.BoardZone.Remove(pick);
                    c.BoardZone.Add(pick);
                })
            });
            // WW_374 Corpse Farm: Spend up to 8 Corpses to summon a random minion of that Cost.
            P(101376, "WW_374", new CustomTask((g, c, s, t, stack) =>
            {
                int spent = CorpseRules.SpendUpTo(c, 8);
                if (spent <= 0) return;
                if (c.BoardZone.IsFull) return;
                new RandomMinionTask(GameTag.COST, Math.Min(10, spent)).Process(g, c, s, t, new TaskStack());
                new SummonTask().Process(g, c, s, t, new TaskStack());
            }));
            // WW_381 Injured Hauler: Battlecry: Deal 4 damage to this minion. Overheal: Deal 2 damage to all enemy minions.
            Register(101481, "WW_381", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s is Minion self && !self.IsDead) { Generic.DamageCharFunc((IPlayable)s, self, 4, false); g.DeathProcessingAndAuraUpdate(); }
                }),
                Trigger = new Trigger(TriggerType.HEAL_INTENT)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData != null
                        && p is Character ch && p.Game.CurrentEventData.EventNumber > ch.Damage),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                        new DamageTask(2, EntityType.OP_MINIONS, spellDmg: false).Process(g, c, s, null, new TaskStack()))
                }
            });
            // WW_442 Mo'arg Drillfist: Taunt. Deathrattle: Excavate a treasure.
            Register(102904, "WW_442", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => Excavate(g, c, s))
            });

            // ========================= WARLOCK =========================

            // WW_041 Disposal Assistant: Battlecry and Deathrattle: Put a Barrel of Sludge on the bottom of your deck.
            Register(101269, "WW_041", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => AddToBottom(c, s, Barrel)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => AddToBottom(c, s, Barrel))
            });
            // WW_042 Waste Remover: At the end of your turn, destroy the bottom 3 cards of your deck.
            Register(101270, "WW_042", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 3 && !c.DeckZone.IsEmpty; i++)
                            c.GraveyardZone.Add(c.DeckZone.Remove(0));
                    })
                }
            });
            // WW_043 Sludge on Wheels: Rush. Whenever this takes damage, get a Barrel of Sludge and add one to the bottom of your deck.
            Register(101271, "WW_043", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Minion self && self.IsDead) return;
                        AddToHand(g, c, s, Barrel);
                        AddToBottom(c, s, Barrel);
                    })
                }
            });
            // WW_091 Pop'gar the Putrid: Your Fel spells cost (2) less and have Lifesteal. Battlecry: Get two Barrels of Sludge.
            Register(102144, "WW_091", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => { AddToHand(g, c, s, Barrel); AddToHand(g, c, s, Barrel); }),
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2))
                { Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == FelSchool) }
            });
            // WW_092 Fracking: Look at the bottom 3 cards of your deck. Draw one and destroy the others.
            P(102148, "WW_092", new CustomTask((g, c, s, t, stack) =>
            {
                var bottom = Enumerable.Range(0, Math.Min(3, c.DeckZone.Count)).Select(i => c.DeckZone[i]).ToArray();
                if (bottom.Length == 0) return;
                g.OnRandomHappened(true);
                var draw = bottom[g.Random.Next(bottom.Length)];
                foreach (var card in bottom.ToArray())
                {
                    if (card == draw) Generic.DrawBlock(c, card);
                    else if (card.Zone == c.DeckZone) c.GraveyardZone.Add(c.DeckZone.Remove(card));
                }
            }));
            // WW_378 Smokestack: Deal $1 damage to a minion. If it dies, Excavate a treasure.
            T(101464, "WW_378", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, m, 1, true);
                g.DeathProcessingAndAuraUpdate();
                if (m.IsDead) Excavate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // WW_436 Trolley Problem: Discard your lowest Cost spell. Summon two 3/3 Tram Cars with Rush.
            // Quickdraw: Don't discard.
            Register(103462, "WW_436", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s[EnteredHandTurn] != g.Turn)
                    {
                        var spell = c.HandZone.OfType<Spell>().OrderBy(p => p.Cost).FirstOrDefault();
                        if (spell != null) Generic.DiscardBlock(c, spell);
                    }
                    new SummonTask(TramCar, 2).Process(g, c, s, null, new TaskStack());
                })
            });
            // WW_437 Tram Conductor Gerry: Battlecry: If you've Excavated twice, summon six 3/3 Tram Cars with Rush.
            P(103463, "WW_437", new CustomTask((g, c, s, t, stack) =>
            {
                if (c[ExcavatedCount] < 2) return;
                new SummonTask(TramCar, 6).Process(g, c, s, null, new TaskStack());
            }));
            // WW_441 Furnace Fuel: When this is played, discarded, or destroyed, draw 2 cards. (draw on play modelled)
            P(102903, "WW_441", new DrawTask(count: 2));

            // ========================= PRIEST =========================

            // WW_052 Swarm of Lightbugs: Summon 10 1/1 Lightbugs with Lifesteal. Save any excess in a 1-Cost Bottle.
            P(101110, "WW_052", new CustomTask((g, c, s, t, stack) =>
            {
                int summoned = 0;
                for (int i = 0; i < 10; i++)
                {
                    if (c.BoardZone.IsFull) break;
                    new SummonTask(Lightbug).Process(g, c, s, null, new TaskStack());
                    summoned++;
                }
                if (summoned < 10) AddToHand(g, c, s, "WW_052t2");
            }));
            // WW_053 Tram Heist: Get a copy of each card your opponent played last turn.
            P(101382, "WW_053", new CustomTask((g, c, s, t, stack) =>
            {
                var q = g.HistoryFacts.Query;
                var played = q.Plays(q.PreviousTurnOf(c.Opponent.Id))
                    .Where(f => f.ControllerId == c.Opponent.Id && f.DefinitionKnown).ToArray();
                foreach (var f in played)
                {
                    if (c.HandZone.IsFull) break;
                    GiveCard(g, c, s, f.Definition.ReadDefinition());
                }
            }));
            // WW_384 Benevolent Banker: Battlecry: Discover a spell from your deck. Quickdraw: Enemy deck instead.
            Register(101955, "WW_384", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var deck = s[EnteredHandTurn] == g.Turn ? c.Opponent.DeckZone : c.DeckZone;
                    var spells = deck.OfType<Spell>().ToArray();
                    if (spells.Length == 0 || c.HandZone.IsFull) return;
                    g.OnRandomHappened(true);
                    GiveCard(g, c, s, spells[g.Random.Next(spells.Length)].Card);
                })
            });
            // WW_387 Thirsty Drifter: Taunt. Costs (1) less for each 1-Cost card you've played this game.
            Register(101958, "WW_387", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Game.HistoryFacts.Query.Plays()
                    .Count(f => f.ControllerId == p.Controller.Id && f.DefinitionKnown && f.Definition.ReadDefinition().Cost == 1),
                    EffectOperator.SUB)
            });
            // WW_392 Elise, Badlands Savior: Battlecry: If deck started with no duplicates, summon 5/5 copies of 4 random minions in your deck.
            P(101989, "WW_392", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                var minions = c.DeckZone.OfType<Minion>().ToArray();
                g.OnRandomHappened(true);
                foreach (var m in minions.OrderBy(_ => g.Random.Next()).Take(4))
                {
                    if (c.BoardZone.IsFull) break;
                    var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                    if (copy.Zone == c.BoardZone) { copy.AttackDamage = 5; copy.BaseHealth = 5; }
                }
            }));
            // WW_393 Invasive Shadeleaf: Deal $10 damage to an enemy minion. Save any excess in a 1-Cost Bottle.
            T(102051, "WW_393", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int excess = Math.Max(0, 10 - m.Health);
                Generic.DamageCharFunc((IPlayable)s, m, 10, true);
                g.DeathProcessingAndAuraUpdate();
                if (excess > 0) AddToHand(g, c, s, "WW_393t");
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
            // WW_394 Pip the Potent: Battlecry: Copy each 1-Cost card in your hand.
            P(102052, "WW_394", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var p in c.HandZone.Where(p => p != s && p.Card.Cost == 1).ToArray())
                {
                    if (c.HandZone.IsFull) break;
                    GiveCard(g, c, s, p.Card);
                }
            }));
            // WW_395 Holy Springwater: Restore #8 Health to a damaged character. Save any excess in a 1-Cost Bottle.
            Register(102054, "WW_395", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is ICharacter ch) || ch.IsDead) return;
                        int excess = Math.Max(0, 8 - ch.Damage);
                        new HealTask(8, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
                        if (excess > 0) AddToHand(g, c, s, "WW_395t");
                    })
                };
            });
            // WW_600 Posse Possession: Summon a 4/4 copy of a random minion in your opponent's hand.
            P(104999, "WW_600", new CustomTask((g, c, s, t, stack) =>
            {
                var minions = c.Opponent.HandZone.OfType<Minion>().ToArray();
                if (minions.Length == 0 || c.BoardZone.IsFull) return;
                g.OnRandomHappened(true);
                var copy = (Minion)Entity.FromCard(c, minions[g.Random.Next(minions.Length)].Card,
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
                if (copy.Zone == c.BoardZone) { copy.AttackDamage = 4; copy.BaseHealth = 4; }
            }));

            // ========================= WILDLOCK/TIME extras =========================
            // WW_431 Gattlesnake: At the end of your turn, load two bullets (1 damage each). Deathrattle: Fire at random enemies!
            Register(101881, "WW_431", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => s[GattlesnakeBullets] = s[GattlesnakeBullets] + 2)
                },
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int bullets = s[GattlesnakeBullets];
                    for (int i = 0; i < bullets; i++)
                    {
                        var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                            .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                        if (enemies.Length == 0) break;
                        g.OnRandomHappened(true);
                        Generic.DamageCharFunc((IPlayable)s, enemies[g.Random.Next(enemies.Length)], 1, false);
                    }
                    g.DeathProcessingAndAuraUpdate();
                })
            });

            // ========================= DEMON HUNTER =========================

            // WW_400 Snake Eyes: Battlecry: Roll two dice, then Discover two cards of those Costs. (Doubles get an extra Discover!)
            P(100296, "WW_400", new CustomTask((g, c, s, t, stack) =>
            {
                g.OnRandomHappened(true);
                int a = g.Random.Next(1, 7);
                g.OnRandomHappened(true);
                int b = g.Random.Next(1, 7);
                DiscoverCost(g, c, s, a);
                DiscoverCost(g, c, s, b);
                if (a == b) DiscoverCost(g, c, s, a);
            }));
            // WW_401 Gunslinger Kurtrus: Battlecry: If deck started with no duplicates, fire six 2-damage shots at minions in the enemy's hand.
            P(98652, "WW_401", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                for (int i = 0; i < 6; i++)
                {
                    var minions = c.Opponent.HandZone.OfType<Minion>().Where(m => !m.IsDead).ToArray();
                    if (minions.Length == 0) break;
                    g.OnRandomHappened(true);
                    var victim = minions[g.Random.Next(minions.Length)];
                    victim.TakeDamage((IPlayable)s, 2);
                }
            }));
            // WW_402 Blindeye Sharpshooter: After you play a Naga, deal 2 damage to a random enemy and draw a spell. (Then switch!)
            // After you cast a spell, deal 2 damage to a random enemy and draw a Naga. (Then switch!)
            Register(100358, "WW_402", card => card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.AFTER_PLAY_MINION)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p[BlindeyeMode] == 0
                            && p.Game.CurrentEventData?.EventSource is Minion m && m.Card.IsRace(Race.NAGA)),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            DamageRandomEnemy(g, c, s, 2);
                            DrawFirstSpell(g, c);
                            s[BlindeyeMode] = 1;
                        })
                    },
                    new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p[BlindeyeMode] == 1),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            DamageRandomEnemy(g, c, s, 2);
                            DrawFirstRace(g, c, Race.NAGA);
                            s[BlindeyeMode] = 0;
                        })
                    })
            });
            // WW_403 Pocket Sand: Deal $3 damage. Quickdraw: Your opponent's next card costs (1) more.
            Register(100359, "WW_403", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter ch && !ch.IsDead) { Generic.DamageCharFunc((IPlayable)s, ch, 3, true); g.DeathProcessingAndAuraUpdate(); }
                        // (Quickdraw cost increase not modelled.)
                    })
                };
            });
            // WW_404 Oasis Outlaws: Discover a Naga. If you've played a Naga while holding this, reduce its Cost by (1).
            P(100361, "WW_404", new CustomTask((g, c, s, t, stack) =>
            {
                new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.NAGA),
                    afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                    {
                        if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 1);
                    })).Process(g, c, s, null, new TaskStack());
            }));
            // WW_405 Fan the Hammer: Deal $6 damage split among the lowest Health enemies.
            P(100362, "WW_405", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 6; i++)
                {
                    var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (targets.Length == 0) break;
                    Generic.DamageCharFunc((IPlayable)s, targets.OrderBy(x => x.Health).First(), 1, true);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));
            // WW_406 Midnight Wolf: Rush. Outcast: Summon a copy of this.
            P(100363, "WW_406", new CustomTask((g, c, s, t, stack) =>
            {
                if (OutcastRules.PlayedFromEdge((IPlayable)s)) SummonCopy(g, c, s);
            }));
            // WW_407 Parched Desperado: Battlecry: If you've cast a spell while holding this, give your hero +3 Attack this turn.
            Register(100365, "WW_407", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("WW_407e"), (IPlayable)s, c.Hero);
                }),
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => s[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1)
                }
            });
            // WW_408 Bartend-O-Bot: Battlecry: Draw an Outcast card and slide it to the left side of your hand.
            P(100367, "WW_408", new CustomTask((g, c, s, t, stack) =>
            {
                var pick = c.DeckZone.FirstOrDefault(p => p.Card.Type == CardType.MINION && p.Card[GameTag.OUTCAST] == 1)
                    ?? c.DeckZone.FirstOrDefault(p => p.Card[GameTag.OUTCAST] == 1);
                if (pick == null) return;
                if (Generic.DrawBlock(c, pick) is Playable pl && pl.Zone == c.HandZone)
                {
                    c.HandZone.Remove(pl);
                    c.HandZone.Add(pl, 0);
                }
            }));
            // WW_409 Load the Chamber: Deal $2 damage. Your next Naga, Fel spell, and weapon cost (1) less.
            Register(100369, "WW_409", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter ch && !ch.IsDead) { Generic.DamageCharFunc((IPlayable)s, ch, 2, true); g.DeathProcessingAndAuraUpdate(); }
                        CostRules.AddNextCardRule(c, cardType: CardType.MINION, race: Race.NAGA, reduction: 1);
                        CostRules.AddNextCardRule(c, cardType: CardType.WEAPON, reduction: 1);
                        CostRules.AddNextCardRule(c, cardType: CardType.SPELL, reduction: 1);
                    })
                };
            });
            // WW_422 handled in Mage block.

            // ========================= HUNTER =========================

            // WW_806 Sneaky Snakes: Summon two 1/1 Snakes with Stealth.
            P(100171, "WW_806", new SummonTask(Snake, 2));
            // WW_807 Messenger Buzzard: Deathrattle: Draw a Beast. Give minions in your hand +1/+1.
            Register(100191, "WW_807", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var beast = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.BEAST));
                    if (beast != null) Generic.DrawBlock(c, beast);
                    foreach (var m in c.HandZone.OfType<Minion>().ToArray()) { m.AttackDamage += 1; m.BaseHealth += 1; }
                })
            });
            // WW_808 Silver Serpent: Rush, Poisonous. Quickdraw: Gain Immune this turn.
            Register(100172, "WW_808", card => card.Power = new Power
            {
                HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s[EnteredHandTurn] == g.Turn && s is Minion self)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("WW_808e"), (IPlayable)s, self);
                })
            });
            // WW_809 Bovine Skeleton: Deathrattle: If this has 4 or more Attack, summon a Bovine Skeleton.
            Register(100173, "WW_809", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if ((s as Minion)?.AttackDamage >= 4 && !c.BoardZone.IsFull)
                        new SummonTask("WW_809").Process(g, c, s, null, new TaskStack());
                })
            });
            // WW_810 Camouflage Mount: Give a minion +3/+3 and a random Bonus Effect. When it dies, summon a Chameleon. (bonus only modelled)
            T(100174, "WW_810", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                m.AttackDamage += 3; m.BaseHealth += 3;
                g.OnRandomHappened(true);
                ApplyRandomBonusEffect(g, m);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // WW_811 Ten Gallon Hat: Draw a minion. Give it +1/+1 and "Deathrattle: Get a Ten Gallon Hat."
            P(101950, "WW_811", new CustomTask((g, c, s, t, stack) =>
            {
                var beast = c.DeckZone.OfType<Minion>().FirstOrDefault();
                if (beast == null || c.HandZone.IsFull) return;
                if (Generic.DrawBlock(c, beast) is Minion pm && pm.Zone == c.HandZone)
                {
                    pm.AttackDamage += 1; pm.BaseHealth += 1;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("WW_811e"), (IPlayable)s, pm);
                }
            }));
            // WW_812 Saddle Up!: Give your minions "Deathrattle: Summon a random Beast that costs (3) or less."
            P(100178, "WW_812", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("WW_812e"), (IPlayable)s, m);
            }));
            // WW_813 Starshooter: After your hero attacks, get an Arcane Shot.
            Register(101953, "WW_813", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => AddToHand(g, c, s, ArcaneShot))
                }
            });
            // WW_814 Spurfang: Battlecry and Deathrattle: Summon a random Beast with Cost equal to this minion's Attack.
            Register(100179, "WW_814", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => SummonBeastOfAttack(g, c, s)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => SummonBeastOfAttack(g, c, s))
            });
            // WW_815 Theldurin the Lost: Battlecry: If deck started with no duplicates, gain Immune this turn and attack all enemies.
            P(100180, "WW_815", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates || !(s is Minion self)) return;
                new Effect(GameTag.IMMUNE, EffectOperator.SET, 1).ApplyTo(self);
                foreach (var enemy in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                {
                    if (self.IsDead) break;
                    BlackTemple.BlackTempleCards.ForceAttack(g, self, enemy);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));

            // ========================= DRUID =========================

            // WW_816 Take to the Skies: Draw two Dragons. Give them +1/+1.
            P(101975, "WW_816", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var dragon = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.DRAGON));
                    if (dragon == null || c.HandZone.IsFull) break;
                    if (Generic.DrawBlock(c, dragon) is Minion pm && pm.Zone == c.HandZone)
                    { pm.AttackDamage += 1; pm.BaseHealth += 1; }
                }
            }));
            // WW_818 Cactus Construct: Discover a 2-Cost minion. Summon a 1/2 copy of it.
            P(101976, "WW_818", new CustomTask((g, c, s, t, stack) =>
            {
                new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.COST, RelaSign.EQ, 2),
                    afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                    {
                        if (t2 is IPlayable pl && !c2.BoardZone.IsFull)
                        {
                            var copy = (Minion)Entity.FromCard(c2, pl.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s2.Id });
                            Generic.SummonBlock(g2, copy, -1, s2);
                            if (copy.Zone == c2.BoardZone) { copy.AttackDamage = 1; copy.BaseHealth = 2; }
                        }
                    })).Process(g, c, s, null, new TaskStack());
            }));
            // WW_819 Splish-Splash Whelp: Battlecry: If you're holding a Dragon, gain an empty Mana Crystal.
            P(101051, "WW_819", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.HandZone.OfType<Minion>().Any(m => m.Card.IsRace(Race.DRAGON))) return;
                Generic.ChangeManaCrystal(c, 1, false);
            }));
            // WW_820 Spinetail Drake: Battlecry: If you're holding a Dragon, deal 5 damage to an enemy minion.
            Register(101052, "WW_820", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!c.HandZone.OfType<Minion>().Any(m => m.Card.IsRace(Race.DRAGON))) return;
                        if (t is Minion m && !m.IsDead) { Generic.DamageCharFunc((IPlayable)s, m, 5, false); g.DeathProcessingAndAuraUpdate(); }
                    })
                };
            });
            // WW_821 Dragon Tales: Choose One - Get two random Dragons <=5; or two >5.
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["WW_821"] = new[] { "WW_821t1", "WW_821t2" };
            Register(101369, "WW_821", card => card.Power = new Power());
            // WW_822 Dragon Golem: Taunt. Battlecry: Summon a copy of this for each Dragon in your hand.
            P(101053, "WW_822", new CustomTask((g, c, s, t, stack) =>
            {
                int n = c.HandZone.OfType<Minion>().Count(m => m.Card.IsRace(Race.DRAGON));
                for (int i = 0; i < n; i++) SummonCopy(g, c, s);
            }));
            // WW_823 Rehydrate: Restore #7 Health. Quickdraw: Refresh 2 Mana Crystals.
            Register(101054, "WW_823", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter ch && !ch.IsDead) new HealTask(7, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
                        if (s[EnteredHandTurn] == g.Turn) new ManaCrystalFullTask(2).Process(g, c, s, null, new TaskStack());
                    })
                };
            });
            // WW_824 Rheastrasza: Battlecry: If deck started with no duplicates, summon the Purified Dragon Nest.
            P(101055, "WW_824", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                if (!c.BoardZone.IsFull) new SummonTask("WW_824t").Process(g, c, s, null, new TaskStack());
            }));
            // WW_825 Fye, the Setting Sun: Rush, Lifesteal, Taunt. Costs (1) less for each Dragon you've summoned this game.
            Register(101057, "WW_825", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Game.HistoryFacts.Query.Summons()
                    .Count(f => f.ControllerId == p.Controller.Id && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.DRAGON)),
                    EffectOperator.SUB)
            });
            // WW_826 Desert Nestmatron: Taunt. Battlecry: If you're holding a Dragon, refresh 4 Mana Crystals.
            P(101978, "WW_826", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.HandZone.OfType<Minion>().Any(m => m.Card.IsRace(Race.DRAGON))) return;
                new ManaCrystalFullTask(4).Process(g, c, s, null, new TaskStack());
            }));
            // WW_827 Whelp Wrangler: At the end of your turn, get a 1/2 Whelp with Taunt.
            Register(102001, "WW_827", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => AddToHand(g, c, s, HappyWhelp))
                }
            });
        }

        // ---- shared helpers ----

        private static bool Finale(Controller c) => c.RemainingMana == 0;

        private static T Pick<T>(Game g, IReadOnlyList<T> options)
        {
            if (options.Count > 1) g.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[g.Random.Next(options.Count)];
        }

        private static void GiveCard(Game g, Controller c, IEntity source, Card card)
        {
            if (card == null || c.HandZone.IsFull) return;
            var e = Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.AddHandPhase(c, e);
        }

        private static void AddToHand(Game g, Controller c, IEntity source, string id) => GiveCard(g, c, source, Cards.FromId(id));

        private static void AddToBottom(Controller c, IEntity source, string id)
        {
            if (c.DeckZone.IsFull) return;
            var e = Entity.FromCard(c, Cards.FromId(id), new EntityData { [GameTag.CREATOR] = source.Id });
            c.DeckZone.Add(e, 0);
        }

        private static void SummonCopy(Game g, Controller c, IEntity source)
        {
            if (!(source is Minion self) || self.IsDead || c.BoardZone.IsFull) return;
            var copy = (Minion)Entity.FromCard(c, self.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.SummonBlock(g, copy, -1, source);
        }

        private static void Equip(Game g, Controller c, string weaponId, IEntity source)
        {
            var weapon = (Weapon)Entity.FromCard(c, Cards.FromId(weaponId),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            c.Hero.AddWeapon(weapon);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void BlowRandom(Game g, Controller victim, IPlayable[] pool)
        {
            if (pool.Length == 0) return;
            g.OnRandomHappened(true);
            var card = pool[g.Random.Next(pool.Length)];
            if (card.Zone == victim.HandZone) Generic.DiscardBlock(victim, card);
            else if (card is Minion m) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
            else { card.Zone?.Remove(card); victim.GraveyardZone.Add(card); }
        }

        // Excavate: hand the controller a random treasure and count one excavation.
        private static void Excavate(Game g, Controller c, IEntity source)
        {
            if (!c.HandZone.IsFull)
            {
                string[] treasure = { "WW_001t", "WW_001t2", "WW_001t3", "WW_001t5", "WW_001t8", "WW_001t9", "WW_001t12", "WW_001t14", "WW_001t18" };
                g.OnRandomHappened(true);
                var card = Entity.FromCard(c, Cards.FromId(treasure[g.Random.Next(treasure.Length)]),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.AddHandPhase(c, card);
            }
            c[ExcavatedCount] = c[ExcavatedCount] + 1;
            if (c[PileOfBonesReady] > 0 && !c.BoardZone.IsFull)
            {
                c[PileOfBonesReady] = c[PileOfBonesReady] - 1;
                new SummonTask("WW_324").Process(g, c, source, null, new TaskStack());
            }
        }

        private static void DiscoverCost(Game g, Controller c, IEntity source, int cost)
        {
            new DiscoverTask(CardType.INVALID, tagValueCriteria: (GameTag.COST, RelaSign.EQ, cost),
                afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                {
                    if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 99);
                })).Process(g, c, source, null, new TaskStack());
        }

        private static bool PlayedElementalLastTurn(Controller c)
        {
            var q = c.Game.HistoryFacts.Query;
            return q.Plays(q.PreviousTurnOf(c.Id)).Any(f => f.ControllerId == c.Id
                && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.ELEMENTAL));
        }

        private static int ElementalTurnsInARow(Controller c)
        {
            var q = c.Game.HistoryFacts.Query;
            var turns = q.Events<TurnStartedFact>().Where(f => f.ControllerId == c.Id).Select(f => f.Turn).ToList();
            if (turns.Count == 0) return 0;
            var eleTurns = new HashSet<int>(q.Plays()
                .Where(f => f.ControllerId == c.Id && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.ELEMENTAL))
                .Select(f => f.Turn));
            int idx = turns.Count - 1;
            if (turns[idx] == c.Game.Turn && !eleTurns.Contains(turns[idx])) idx--;
            int streak = 0;
            for (int i = idx; i >= 0; i--)
            {
                if (eleTurns.Contains(turns[i])) streak++;
                else break;
            }
            return streak;
        }

        private static void GiveRandomRace(Game g, Controller c, IEntity source, Race race)
        {
            if (c.HandZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, race: race, controller: c).ToArray();
            if (pool.Length == 0) return;
            g.OnRandomHappened(true);
            GiveCard(g, c, source, pool[g.Random.Next(pool.Length)]);
        }

        private static void DrawFirstRace(Game g, Controller c, Race race)
        {
            var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(race));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void DrawFirstSpell(Game g, Controller c)
        {
            var pick = c.DeckZone.OfType<Spell>().FirstOrDefault();
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void SummonFirstRace(Game g, Controller c, IEntity source, Race race)
        {
            if (c.BoardZone.IsFull) return;
            var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(race));
            if (pick == null) return;
            c.DeckZone.Remove(pick);
            Generic.SummonBlock(g, pick, -1, source);
        }

        private static void SummonBeastOfAttack(Game g, Controller c, IEntity source)
        {
            if (c.BoardZone.IsFull || !(source is Minion self)) return;
            int atk = self.AttackDamage;
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, race: Race.BEAST, controller: c)
                .Where(x => x.Cost == atk).ToArray();
            if (pool.Length == 0) return;
            g.OnRandomHappened(true);
            new SummonTask(pool[g.Random.Next(pool.Length)].Id).Process(g, c, source, null, new TaskStack());
        }

        private static void DamageRandomEnemy(Game g, Controller c, IEntity source, int amount)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (targets.Length == 0) return;
            g.OnRandomHappened(true);
            Generic.DamageCharFunc((IPlayable)source, targets[g.Random.Next(targets.Length)], amount, false);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void GiveRandomDragons(Game g, Controller c, IEntity source, bool small)
        {
            for (int i = 0; i < 2; i++)
            {
                if (c.HandZone.IsFull) break;
                var pool = RandomCardTask.GetCardList(source, CardType.MINION, race: Race.DRAGON, controller: c)
                    .Where(x => small ? x.Cost <= 5 : x.Cost > 5).ToArray();
                if (pool.Length == 0) continue;
                g.OnRandomHappened(true);
                GiveCard(g, c, source, pool[g.Random.Next(pool.Length)]);
            }
        }

        private static void DiscoverOtherClass(Game g, Controller c, IEntity source, bool quickdraw)
        {
            var pool = RandomCardTask.GetCardList(source, controller: c)
                .Where(x => x.Class != c.HeroClass && x.Class != CardClass.NEUTRAL
                    && (!quickdraw || x[(GameTag)2905] == 1)).ToArray();
            if (pool.Length == 0 || c.HandZone.IsFull) return;
            g.OnRandomHappened(true);
            GiveCard(g, c, source, pool[g.Random.Next(pool.Length)]);
        }

        private static void ApplyRandomBonusEffect(Game g, Minion target)
        {
            if (target == null || target.IsDead) return;
            g.OnRandomHappened(true);
            var tag = new[] { GameTag.DIVINE_SHIELD, GameTag.TAUNT, GameTag.RUSH, GameTag.WINDFURY,
                GameTag.POISONOUS, GameTag.LIFESTEAL, GameTag.REBORN }[g.Random.Next(7)];
            new Effect(tag, EffectOperator.SET, 1).ApplyTo(target);
        }
    }
}
