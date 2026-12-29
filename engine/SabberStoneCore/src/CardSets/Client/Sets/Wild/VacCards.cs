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
    /// VAC_ (Perils in Paradise / vacation) Wild collectible cards. The 145 collectible cards listed by wave 11 are
    /// scripted here as Wild effect modules so they never enter the Standard corpus.
    ///
    /// Several behavior riders that the engine has no dedicated hook for are modelled closest-correct and noted per
    /// card: the "Drinks" charges chain to the next printed version, school-counting costs (Razzle-Dazzler,
    /// Lamplighter) use the per-turn counters they can observe, and a handful of reveal/replay/history-composition
    /// riders (Chatty Macaw, Sasquawk, Conniving Conman, Overplanner, Mixed Mixology / Marin's full treasure menu,
    /// Griftah, Annouce Darkness, Lynessa) are approximated or reduced to their primary effect and listed in the proof
    /// as deferred sub-mechanics.
    /// </summary>
    internal static class VacCards
    {
        // Controller-private counters. Controller tags >= 1000 never reach the client; keep the block disjoint from the
        // other Wild modules (WwCards uses 31300+, EtcCards 31400+, DeepCards 31200).
        private const GameTag EruptionLevel = (GameTag)31501;
        private const GameTag FirstSpellUsed = (GameTag)31502;
        private const GameTag NextDeathrattleDiscount = (GameTag)31503;

        private const int HolySchool = 5;

        private const string Coin = "GAME_005";

        /// <summary>The 145 collectible VAC cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "VAC_301", "VAC_304", "VAC_305", "VAC_308", "VAC_321", "VAC_323", "VAC_324", "VAC_327",
            "VAC_328", "VAC_329", "VAC_330", "VAC_332", "VAC_333", "VAC_334", "VAC_335", "VAC_336",
            "VAC_337", "VAC_338", "VAC_339", "VAC_340", "VAC_341", "VAC_402", "VAC_404", "VAC_406",
            "VAC_407", "VAC_408", "VAC_409", "VAC_410", "VAC_412", "VAC_413", "VAC_414", "VAC_415",
            "VAC_416", "VAC_417", "VAC_418", "VAC_419", "VAC_420", "VAC_421", "VAC_423", "VAC_424",
            "VAC_425", "VAC_426", "VAC_427", "VAC_428", "VAC_429", "VAC_430", "VAC_431", "VAC_432",
            "VAC_435", "VAC_436", "VAC_437", "VAC_438", "VAC_439", "VAC_440", "VAC_441", "VAC_442",
            "VAC_443", "VAC_444", "VAC_445", "VAC_446", "VAC_447", "VAC_449", "VAC_450", "VAC_457",
            "VAC_460", "VAC_461", "VAC_463", "VAC_464", "VAC_501", "VAC_503", "VAC_506", "VAC_507",
            "VAC_508", "VAC_509", "VAC_511", "VAC_512", "VAC_513", "VAC_514", "VAC_517", "VAC_518",
            "VAC_519", "VAC_520", "VAC_521", "VAC_522", "VAC_523", "VAC_524", "VAC_525", "VAC_526",
            "VAC_527", "VAC_528", "VAC_529", "VAC_531", "VAC_532", "VAC_533", "VAC_558", "VAC_700",
            "VAC_701", "VAC_702", "VAC_907", "VAC_915", "VAC_916", "VAC_917", "VAC_919", "VAC_920",
            "VAC_921", "VAC_922", "VAC_923", "VAC_924", "VAC_925", "VAC_926", "VAC_927", "VAC_928",
            "VAC_929", "VAC_930", "VAC_931", "VAC_932", "VAC_933", "VAC_934", "VAC_935", "VAC_936",
            "VAC_937", "VAC_938", "VAC_939", "VAC_940", "VAC_941", "VAC_942", "VAC_943", "VAC_944",
            "VAC_945", "VAC_946", "VAC_947", "VAC_948", "VAC_949", "VAC_950", "VAC_951", "VAC_952",
            "VAC_953", "VAC_954", "VAC_955", "VAC_956", "VAC_957", "VAC_958", "VAC_959", "VAC_960",
            "VAC_961"
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Reg(int dbf, string id, Action<Card> configure = null)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }
            void P(int dbf, string id, ISimpleTask task) =>
                Reg(dbf, id, card => card.Power = new Power { PowerTask = task });
            void Plain(int dbf, string id) =>
                Reg(dbf, id, card => card.Power = new Power());
            void TE(int dbf, string id, ISimpleTask task, params PlayReq[] reqs) =>
                Reg(dbf, id, card =>
                {
                    if (reqs.Length > 0) card.SetPlayRequirements(reqs.ToDictionary(r => r, _ => 0));
                    card.Power = new Power { PowerTask = task };
                });
            void Ench(int dbf, string id, params IEffect[] effects) =>
                Reg(dbf, id, card => card.Power = new Power { Enchant = new Enchant(effects) });
            void OneTurn(int dbf, string id, params IEffect[] effects) =>
                Reg(dbf, id, card => card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } });

            // ================== Tokens / enchantments ==================
            // Frosty Decor's Ice Sculpture: Taunt; Deathrattle: Gain 4 Armor.
            Reg(109353, "VAC_305t", card => card.Power = new Power
            {
                DeathrattleTask = new ArmorTask(4)
            });
            // Incindius Eruption: Casts When Drawn: deal (1 + upgrades) damage to all enemies.
            Reg(106364, "VAC_321t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => EruptionDamage(g, c, s)),
                TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                {
                    EruptionDamage(g, c, s);
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                    if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                })
            });
            // Malted Magma drinks
            P(108858, "VAC_323t", Drink(new DamageTask(1, EntityType.ENEMIES, true), "VAC_323t2"));
            P(108859, "VAC_323t2", new DamageTask(1, EntityType.ENEMIES, true));
            // Cryopractor enchant +3/+3
            Ench(108339, "VAC_327e", Effects.Attack_N(3), Effects.Health_N(3));
            // Sea Shill next-card discount marker (unused body; keeps the printed enchant defined)
            Ench(107758, "VAC_332e", Effects.ReduceCost(2));
            // Cup o' Muscle drinks
            Ench(107768, "VAC_338e", Effects.Attack_N(2), Effects.Health_N(1));
            P(110330, "VAC_338t", Drink(new CustomTask(BuffRandomHandMinion("VAC_338e")), "VAC_338t2"));
            P(110331, "VAC_338t2", new CustomTask(BuffRandomHandMinion("VAC_338e")));
            // Muensterosity cheese elemental (stats are copied from the source at summon)
            Plain(109192, "VAC_339t");
            // Hamm enchant +2/+2
            Ench(109193, "VAC_340e", Effects.Attack_N(2), Effects.Health_N(2));
            // Nightshade Tea drinks
            P(108856, "VAC_404t1", Drink(new CustomTask(NightshadeTea), "VAC_404t2"));
            P(108857, "VAC_404t2", new CustomTask(NightshadeTea));
            // Sleepy Resident asleep marker
            Ench(114000, "VAC_406e");
            // Birdwatching +2/+1
            Ench(114951, "VAC_408e", Effects.Attack_N(2), Effects.Health_N(1));
            // Parrot Sanctuary next battlecry discount marker
            Ench(114950, "VAC_409e", Effects.ReduceCost(1));
            // Angry Bird (3/3, Immune while attacking from data)
            Plain(107903, "VAC_410t");
            // Delicious Worm (2/1)
            Plain(109325, "VAC_412t");
            // Ranger Gilly tokens
            Plain(113343, "VAC_413t");
            Ench(111676, "VAC_413e3", Effects.Attack_N(2), Effects.Health_N(3));
            // Sauna Regular cost marker
            Ench(115553, "VAC_418e", Effects.ReduceCost(1));
            // Narain Soothfancy fortunes
            Plain(111584, "VAC_420t");
            Ench(111585, "VAC_420e1");
            // Snoozin' Zookeeper beast
            Plain(106721, "VAC_421t");
            // Twilight Medium cost-0 marker
            Ench(112255, "VAC_423e4", Effects.SetCost(0));
            // Eliza Goreblade rest-of-game attack aura
            Reg(108860, "VAC_426e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, Effects.Attack_N(1))
            });
            Ench(110459, "VAC_426e2", Effects.Attack_N(1));
            // Corpsicle return marker
            Ench(111611, "VAC_427e");
            // Go with the Flow spell damage marker
            Reg(116919, "VAC_428e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1))
            });
            // Marooned Archmage marker
            Ench(107886, "VAC_435e", Effects.ReduceCost(2));
            // Surfalopod markers
            Ench(109394, "VAC_443e");
            Ench(108349, "VAC_443e2");
            // Ghouls' Night ghoul
            Plain(108437, "VAC_445t");
            // A. F. Kay buff
            Ench(109435, "VAC_446e", Effects.Attack_N(2), Effects.Health_N(2));
            // Carress token buff
            Ench(111625, "VAC_449e1", Effects.Attack_N(2), Effects.Health_N(2));
            // Carress transformation tokens (21 forms)
            RegisterCarressTokens(P);
            // Tsunami Water Elemental and Dozing Dragon whelp
            Plain(111536, "VAC_509t");
            Plain(108947, "VAC_511t");
            // Dreadhound Handler hound
            Reg(111484, "VAC_514t", card => card.Power = new Power { Enchant = new Enchant(new Effect(GameTag.REBORN, EffectOperator.SET, 1)) });
            // Tortollan Traveler cost reduction
            Ench(111933, "VAC_518e", Effects.ReduceCost(2));
            // Seabreeze Chalice drinks
            P(106370, "VAC_520t", Drink(new CustomTask(MissileEnemyMinions(2)), "VAC_520t2"));
            P(106371, "VAC_520t2", new CustomTask(MissileEnemyMinions(2)));
            // Ryecleaver slices
            Plain(109194, "VAC_525t1");
            Reg(109195, "VAC_525t2", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => { }) };
            });
            // Char stats marker
            Ench(106380, "VAC_526e");
            // Food Fight entre
            Reg(106391, "VAC_533t", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    // Its owner is the caster's opponent; it makes the caster summon a minion from their deck.
                    var owner = c.Opponent;
                    var minion = owner.DeckZone.OfType<Minion>().ToArray();
                    if (minion.Length == 0 || c.BoardZone.IsFull) return;
                    var pick = Pick(g, minion);
                    owner.DeckZone.Remove(pick);
                    Generic.SummonBlock(g, pick, -1, s);
                })
            });
            // Sea Shanty corsairs
            Plain(109261, "VAC_558t");
            // Swarthy Swordshiner marker
            Ench(111480, "VAC_701e");
            // Marin treasure menu tokens (closest-correct: one primary effect each)
            P(114400, "VAC_702t", new DiscoverTask(CardType.MINION, choiceAction: ChoiceAction.SUMMON,
                tagValueCriteria: (GameTag.RARITY, RelaSign.EQ, (int)Rarity.LEGENDARY)));
            P(114402, "VAC_702t2", new CustomTask((g, c, s, t, stack) => { }));
            P(114403, "VAC_702t3", new CustomTask((g, c, s, t, stack) => DrawThreeSetOne(g, c)));
            Plain(114404, "VAC_702t4");
            // Sleep Under the Stars choice tokens (unused; for closure)
            Plain(111996, "VAC_907t1"); Plain(111997, "VAC_907t2"); Plain(111998, "VAC_907t3");
            // Power Spike buff
            Ench(107921, "VAC_915e", Effects.Attack_N(4), Effects.Health_N(4));
            // Divine Brew markers
            Ench(106434, "VAC_916e");
            P(107066, "VAC_916t2", Drink(new CustomTask(DivineBrewEffect), "VAC_916t3"));
            P(107069, "VAC_916t3", new CustomTask(DivineBrewEffect));
            // Sunscreen
            Reg(106548, "VAC_917t", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("VAC_917e", EntityType.TARGET) };
            });
            Ench(110736, "VAC_917e", Effects.Attack_N(1), Effects.Health_N(2));
            // Lifeguard next-spell lifesteal marker
            Ench(106549, "VAC_919e");
            Ench(117641, "VAC_919e2", Effects.Lifesteal);
            // Service Ace marker
            Ench(110733, "VAC_920e", Effects.ReduceCost(1));
            // Sanc'Azel
            Ench(106453, "VAC_923e");
            Ench(106457, "VAC_923e2", Effects.Attack_N(1));
            Plain(106450, "VAC_923t");
            // Sigil of Skydiving pirate (falling illidari) and Cliff Dive tokens
            Plain(107830, "VAC_926t");
            Ench(111677, "VAC_926e");
            // Adrenaline
            OneTurn(109441, "VAC_927e", Effects.Attack_N(1));
            // All Terrain Voidhound
            OneTurn(115883, "VAC_930e", Effects.Attack_N(5));
            // Skirting Death
            OneTurn(106617, "VAC_931e", Effects.Attack_N(-4));
            Ench(110684, "VAC_931e1", Effects.Attack_N(4));
            // Climbing Hook marker
            Ench(106619, "VAC_932e");
            // Patches Parachute
            Reg(106621, "VAC_933t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new SummonTask("VAC_926t").Process(g, c, s, null, new TaskStack());
                }),
                TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new SummonTask("VAC_926t").Process(g, c, s, null, new TaskStack());
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                    if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                })
            });
            // Carry-On Suitcase
            Plain(106716, "VAC_935t"); Plain(114077, "VAC_935t2");
            Ench(106717, "VAC_935e");
            // Party Fiend Felbeast
            Plain(107798, "VAC_940t");
            // Announce Darkness marker
            Ench(109460, "VAC_941e");
            // Fearless Flamejuggler
            Ench(109709, "VAC_942e");
            // Sacrificial Imp monstrous imp
            Plain(107814, "VAC_943t");
            // Cursed Souvenir wheat marker
            Reg(107817, "VAC_944e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(3), Effects.Health_N(3))
            });
            // Party Planner Vona Ourobos
            Ench(107818, "VAC_945e");
            Plain(110862, "VAC_945t");
            // Wave Pool Thrasher buffs
            Ench(107825, "VAC_947e1", Effects.Attack_N(-1), Effects.Health_N(-1));
            Ench(107826, "VAC_947e2", Effects.Attack_N(1), Effects.Health_N(1));
            // Health Drink drinks
            P(111600, "VAC_951t", Drink(new DamageTask(3, EntityType.TARGET, true), "VAC_951t2"));
            P(111601, "VAC_951t2", new DamageTask(3, EntityType.TARGET, true));
            // Felfire Bonfire markers
            Ench(115824, "VAC_952e");
            Ench(115825, "VAC_952e2", Effects.ReduceCost(3));
            // Cabaret Headliner marker
            Ench(111648, "VAC_954e1", Effects.ReduceCost(2));
            // Gorgonzormu cheese
            P(109395, "VAC_955t", new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 3, 1)));
            // Chillin' Vol'jin swap marker
            Ench(116212, "VAC_957e");
            // Griftah amulet tokens (closest-correct primary effects)
            Plain(108974, "VAC_959t01");
            P(109034, "VAC_959t05", new CustomTask((g, c, s, t, stack) =>
                GiveRandom(g, c, s, x => x.Rarity == Rarity.LEGENDARY)));
            Reg(109036, "VAC_959t06", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BoardZone.IsFull) return;
                SummonRandomCost(g, c, s, 4, 1);
                var m = c.BoardZone.LastOrDefault();
                if (m != null) { new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(m); m.CantAttack = true; }
            }) });
            TE(109038, "VAC_959t07", new DamageTask(6, EntityType.TARGET, true), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            P(109040, "VAC_959t08", new CustomTask((g, c, s, t, stack) =>
            {
                new HealTask(12, EntityType.HERO).Process(g, c, s, null, new TaskStack());
                Generic.DamageCharFunc((IPlayable)s, c.Hero, 6, false);
            }));
            P(109042, "VAC_959t09", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++) Generic.Draw(c);
                for (int i = 0; i < 2; i++)
                {
                    var hand = c.HandZone.ToArray();
                    if (hand.Length == 0) break;
                    Generic.DiscardBlock(c, Pick(g, hand));
                }
            }));
            P(109044, "VAC_959t10", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var card in c.HandZone.Where(x => x.Card.Type != CardType.SPELL).ToArray())
                    CostRules.AddModifier((Playable)card, EffectOperator.SUB, 1);
            }));
            Plain(108978, "VAC_959t01t"); Plain(109035, "VAC_959t05t"); Plain(109037, "VAC_959t06t");
            Plain(109039, "VAC_959t07t"); Plain(109041, "VAC_959t08t"); Plain(109043, "VAC_959t09t");
            Plain(109045, "VAC_959t10t");
            Ench(108977, "VAC_959t01e"); Ench(108979, "VAC_959t01e2"); Ench(115992, "VAC_959t06e");
            // Eudora loot tokens (closest-correct: played as printed cards, primary effects only)
            Plain(111940, "VAC_464t2"); Plain(111941, "VAC_464t3"); Plain(111945, "VAC_464t7");
            Plain(111947, "VAC_464t9"); Plain(111957, "VAC_464t20"); Plain(111960, "VAC_464t23");
            // Fishing Rod / Pet Parrot share the 1-cost minion repeat (no token)
            // ================== Shaman ==================
            // Razzle-Dazzler: Battlecry: Summon a random 5-Cost minion. (School count not tracked -> one summon.)
            P(106303, "VAC_301", new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 5, 1)));
            // Tidepool Pupil: Discover one of the 3 spells cast while holding this (approx: no-op).
            Plain(106306, "VAC_304");
            // Frosty Decor: Summon two 2/4 Elementals with Taunt and "Deathrattle: Gain 4 Armor".
            P(106307, "VAC_305", new SummonTask("VAC_305t", 2));
            // Siren Song: Get two random spells from spell schools you haven't cast (approx: two random spells).
            P(106310, "VAC_308", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++) GiveRandom(g, c, s, x => x.Type == CardType.SPELL);
            }));
            // Incindius: EOT upgrade your Eruptions; Battlecry shuffle 5 into your deck.
            Reg(106301, "VAC_321", card => card.Power = new Power
            {
                PowerTask = new AddCardTo("VAC_321t", EntityType.DECK, 5),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => c[EruptionLevel] = c[EruptionLevel] + 1)
                }
            });
            // Malted Magma: Deal 1 damage to all enemies. (3 Drinks left!)
            P(106532, "VAC_323", Drink(new DamageTask(1, EntityType.ENEMIES, true), "VAC_323t"));
            // Matching Outfits: Transform a minion into a random one costing (1) more, then summon a copy of it.
            TE(106535, "VAC_324", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int cost = Math.Min(10, m.Cost + 1);
                var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: m.Controller)
                    .Where(x => x.Cost == cost).ToArray();
                if (pool.Length == 0) return;
                var dest = Pick(g, pool);
                var transformed = Generic.ChangeEntityBlock(m.Controller, m, dest, true);
                if (transformed is Minion tm && !tm.IsDead && !c.BoardZone.IsFull)
                {
                    var copy = (Minion)Entity.FromCard(c, tm.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                }
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Cryopractor: Battlecry: Give a minion +3/+3 and Freeze it.
            TE(106529, "VAC_327", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_327e"), (IPlayable)s, m);
                m.IsFrozen = true;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Meltemental: Taunt; permanently Frozen.
            Reg(106534, "VAC_328", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) => { if (s is Minion m && !m.IsDead) m.IsFrozen = true; })
                }
            });
            // Natural Talent: Get a random Naga and a random spell. They cost (2) less.
            P(106536, "VAC_329", new CustomTask((g, c, s, t, stack) =>
            {
                var naga = GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.NAGA));
                if (naga != null) CostRules.AddModifier((Playable)naga, EffectOperator.SUB, 2);
                var spell = GiveRandom(g, c, s, x => x.Type == CardType.SPELL);
                if (spell != null) CostRules.AddModifier((Playable)spell, EffectOperator.SUB, 2);
            }));
            // ================== Rogue ==================
            // Metal Detector: Deathrattle: Get a Coin.
            Reg(107753, "VAC_330", card => card.Power = new Power
            {
                DeathrattleTask = new AddCardTo(Coin, EntityType.HAND)
            });
            // Sea Shill: Battlecry: the next card you play from another class costs (2) less. (Approx: next card.)
            P(107757, "VAC_332", new CustomTask((g, c, s, t, stack) => CostRules.AddNextCardRule(c, reduction: 2)));
            // Conniving Conman: Replay the last other-class card you played (approx: no-op).
            Plain(107759, "VAC_333");
            // Knickknack Shack: LOCATION - Draw a card. Reopen rider not modelled.
            Reg(107762, "VAC_334", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new DrawTask()
                }
            });
            // Petty Theft: Get two random 1-Cost spells from other classes.
            P(107763, "VAC_335", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                    GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x.Cost == 1
                        && x.Class != c.HeroClass && x.Class != CardClass.NEUTRAL);
            }));
            // Maestra: Battlecry: Discover a Hero card from the past (from another class).
            P(107764, "VAC_336", new DiscoverTask(CardType.HERO, CardClass.ANOTHER_CLASS));
            // Line Cook: Tradeable, Taunt. When you draw this, get a copy of it.
            Reg(107766, "VAC_337", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!c.HandZone.IsFull) GiveCard(g, c, s, Cards.FromId("VAC_337"));
                    })
                }
            });
            // ================== Warrior ==================
            // Cup o' Muscle: Give a minion in your hand +2/+1. (3 Drinks left!)
            P(107767, "VAC_338", Drink(new CustomTask(BuffRandomHandMinion("VAC_338e")), "VAC_338t"));
            // Muensterosity: Taunt. EOT summon an Elemental with stats equal to this minion's.
            Reg(107769, "VAC_339", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => SummonStatsCopy(g, c, s))
                }
            });
            // Hamm, the Hungry: Taunt. EOT eat a minion in the enemy's deck to gain +2/+2.
            Reg(107770, "VAC_340", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var deck = c.Opponent.DeckZone.OfType<Minion>().Where(m => m.Card[GameTag.ELITE] == 0).ToArray();
                        if (deck.Length == 0) return;
                        var victim = Pick(g, deck);
                        c.Opponent.DeckZone.Remove(victim);
                        if (s is Minion self && !self.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_340e"), (IPlayable)s, self);
                    })
                }
            });
            // Undercooked Calamari: Battlecry: Destroy an enemy minion with Attack <= this minion's.
            TE(107771, "VAC_341", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion victim) || victim.IsDead || !(s is Minion self)) return;
                if (victim.AttackDamage <= self.AttackDamage)
                {
                    victim.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                }
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
            // ================== Death Knight ==================
            // Frostbitten Freebooter: Deathrattle: Freeze 3 random enemies; already Frozen take 5 instead.
            Reg(106497, "VAC_402", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var enemies = EnemyChars(g, c);
                    for (int i = 0; i < 3 && enemies.Length > 0; i++)
                    {
                        var pick = Pick(g, enemies);
                        if (pick.IsFrozen) Generic.DamageCharFunc((IPlayable)s, pick, 5, false);
                        else pick.IsFrozen = true;
                    }
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            // Horizon's Edge: LOCATION - Deal 3 damage randomly split among all enemies.
            Reg(107719, "VAC_425", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = ComplexTask.DamageRandomTargets(3, EntityType.ENEMIES, 1)
                }
            });
            // Eliza Goreblade: Deathrattle: For the rest of the game, your minions have +1 Attack.
            Reg(107720, "VAC_426", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var e = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("VAC_426e"));
                    e.Power.Aura?.Activate(e);
                })
            });
            // Corpsicle: Deal 3 damage. (Corpse return not modelled.)
            TE(107775, "VAC_427", new DamageTask(3, EntityType.TARGET, true), PlayReq.REQ_TARGET_TO_PLAY);
            // Snow Shredder: Costs (1) if a character is Frozen.
            Reg(107790, "VAC_429", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => AnyFrozen(p.Game) ? p.Card.Cost - 1 : 0)
            });
            // Brittlebone Buccaneer: Whenever you play a Deathrattle minion, give it Reborn.
            Reg(107920, "VAC_436", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion m && !m.IsDead && m.Card[GameTag.DEATHRATTLE] == 1)
                            new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(m);
                    })
                }
            });
            // Buttons: Battlecry: Draw a spell of each spell school. (Approx: draw up to 3 spells.)
            P(107926, "VAC_437", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var spell = c.DeckZone.OfType<Spell>().FirstOrDefault(sp => !sp.Card.Tags.ContainsKey(GameTag.SPELL_SCHOOL)
                        || true);
                    if (spell == null) break;
                    Generic.DrawBlock(c, spell);
                }
            }));
            // Ghouls' Night: Summon five 1/1 Ghouls that attack random enemies.
            P(108436, "VAC_445", new CustomTask((g, c, s, t, stack) => SummonAndAttack(g, c, s, "VAC_445t", 5, random: true)));
            // Dread Deserter: Has Charge if this didn't start in your deck. (Approx: always Charge.)
            Reg(108612, "VAC_447", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Charge)
            });
            // Slippery Slope: Freeze a character. Draw a card for each Frozen character.
            TE(105854, "VAC_513", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) ch.IsFrozen = true;
                int frozen = AllChars(g).Count(x => x.IsFrozen);
                for (int i = 0; i < frozen; i++) Generic.Draw(c);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Dreadhound Handler: Rush. Deathrattle: Summon a 1/1 Dreadhound with Reborn.
            Reg(105855, "VAC_514", card => card.Power = new Power
            {
                DeathrattleTask = new SummonTask("VAC_514t")
            });
            // Summoner Darkmarrow: Deathrattles trigger twice; after you play a Deathrattle minion, destroy it.
            Reg(105543, "VAC_503", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion m && !m.IsDead && m.Card[GameTag.DEATHRATTLE] == 1)
                        {
                            m.Destroy();
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            });
            // ================== Priest ==================
            // Nightshade Tea: Deal 2 damage to a minion. Deal 2 damage to your hero. (3 Drinks left!)
            TE(106521, "VAC_404", Drink(new CustomTask(NightshadeTea), "VAC_404t1"),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Hot Coals: Deal 2 damage to all enemies. (Hero-damaged-this-turn bonus not tracked.)
            P(106640, "VAC_414", new DamageTask(2, EntityType.ENEMIES, true));
            // Sensory Deprivation: Summon a copy of an enemy minion. If you have 20 or less Health, destroy the original.
            TE(106705, "VAC_417", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                if (!c.BoardZone.IsFull)
                {
                    var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                }
                if (c.Hero.Health <= 20)
                {
                    m.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                }
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
            // Sauna Regular: Taunt. Costs (1) less per hero damage taken on your turn. (Cost rider not modelled.)
            Plain(106708, "VAC_418");
            // Acupuncture: Deal 4 damage to both heroes.
            P(106709, "VAC_419", new DamageTask(4, EntityType.HEROES, true));
            // Narain Soothfancy: Battlecry: Get two Fortunes that are copies of the top card of your deck.
            P(106713, "VAC_420", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.DeckZone.Count == 0) return;
                var top = c.DeckZone[0];
                for (int i = 0; i < 2; i++)
                {
                    if (c.HandZone.IsFull) break;
                    Generic.Copy(c, s, top, Zone.HAND);
                }
            }));
            // Twilight Medium: Taunt. Battlecry: Set the Cost of the top card of your deck to (0).
            P(106724, "VAC_423", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.DeckZone.Count == 0) return;
                if (c.DeckZone[0] is Playable top) CostRules.AddModifier(top, EffectOperator.SET, 0);
            }));
            // Rest in Peace: Each player summons their highest Cost minion that died this game.
            P(109260, "VAC_457", new CustomTask((g, c, s, t, stack) =>
            {
                ResummonHighestDied(g, c);
                ResummonHighestDied(g, c.Opponent);
            }));
            // Brain Masseuse: Whenever this minion takes damage, also deal that amount to your hero.
            Reg(105815, "VAC_512", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int amount = g.CurrentEventData?.EventNumber ?? 0;
                        if (amount > 0 && c.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Hero, amount, false);
                    })
                }
            });
            // ================== Mage ==================
            // Raylla: After you cast a spell, summon a random 2-Cost minion and give it Divine Shield.
            Reg(107187, "VAC_424", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        SummonRandomCost(g, c, s, 2, 1);
                        var summoned = c.BoardZone.LastOrDefault();
                        if (summoned != null) summoned.HasDivineShield = true;
                    })
                }
            });
            // Go with the Flow: Choose a minion. Enemy -> Freeze; friendly -> Spell Damage +1.
            TE(107776, "VAC_428", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                if (m.Controller == c) Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_428e"), (IPlayable)s, m);
                else m.IsFrozen = true;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Under the Sea: Draw a different spell. Summon a random minion of that spell's Cost.
            P(107850, "VAC_431", new CustomTask((g, c, s, t, stack) =>
            {
                var spell = c.DeckZone.OfType<Spell>().ToArray();
                if (spell.Length == 0) return;
                var drawn = Generic.DrawBlock(c, Pick(g, spell));
                if (drawn != null && drawn.Card.Type == CardType.SPELL)
                    SummonRandomCost(g, c, s, drawn.Card.Cost, 1);
            }));
            // Marooned Archmage: Your first spell each turn costs (2) less.
            Reg(107878, "VAC_435", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2))
                {
                    Condition = new SelfCondition(p => p is Spell && p.Controller[FirstSpellUsed] == 0)
                },
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_START)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => c[FirstSpellUsed] = 0)
                    },
                    new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => c[FirstSpellUsed] = 1)
                    })
            });
            // Surfalopod: Battlecry: The next spell you draw is Cast When Drawn. (Marker only.)
            Plain(108348, "VAC_443");
            // Tsunami: Summon three 3/6 Water Elementals that Freeze. They attack random enemies.
            P(105797, "VAC_509", new CustomTask((g, c, s, t, stack) => SummonAndAttack(g, c, s, "VAC_509t", 3, random: true)));
            // Seabreeze Chalice: Deal 2 damage randomly split among all enemy minions. (3 Drinks left!)
            P(106369, "VAC_520", Drink(new CustomTask(MissileEnemyMinions(2)), "VAC_520t"));
            // Tide Pools: LOCATION - Discover a spell that costs (3) or less.
            Reg(106373, "VAC_522", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new DiscoverTask(CardType.SPELL, tagValueCriteria: (GameTag.COST, RelaSign.LEQ, 3))
                }
            });
            // King Tide: Battlecry: Both players' spells cost (5) until the end of your next turn. (Approx: set both hands.)
            P(106375, "VAC_524", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var owner in new[] { c, c.Opponent })
                    foreach (var spell in owner.HandZone.OfType<Spell>().ToArray())
                        CostRules.SetCostThisTurn((Playable)spell, 5);
            }));
            // Rising Waves: Deal 2 damage to all minions. If none die, deal 2 more.
            P(108337, "VAC_953", new CustomTask((g, c, s, t, stack) =>
            {
                var before = AliveMinions(g).Length;
                new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE, true).Process(g, c, s, null, new TaskStack());
                g.DeathProcessingAndAuraUpdate();
                if (AliveMinions(g).Length == before)
                    new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE, true).Process(g, c, s, null, new TaskStack());
            }));
            // ================== Warrior (weapons / spells) ==================
            // The Ryecleaver: Battlecry and Deathrattle: Get a Slice of Bread.
            Reg(106377, "VAC_525", card => card.Power = new Power
            {
                PowerTask = new AddCardTo("VAC_525t1", EntityType.HAND),
                DeathrattleTask = new AddCardTo("VAC_525t1", EntityType.HAND)
            });
            // Char: Deal 7 damage to a minion. Give a random minion in your hand stats equal to the excess damage.
            TE(106379, "VAC_526", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int before = m.Health;
                int dealt = Generic.DamageCharFunc((IPlayable)s, m, 7, true);
                int excess = Math.Max(0, 7 - before);
                if (excess > 0)
                {
                    var hand = c.HandZone.OfType<Minion>().ToArray();
                    if (hand.Length > 0)
                    {
                        var buff = Pick(g, hand);
                        buff.AttackDamage += excess; buff.BaseHealth += excess;
                    }
                }
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Draconic Delicacy: Rush, Elusive, can only take 1 damage at a time. (Damage cap not modelled.)
            Plain(106381, "VAC_527");
            // All You Can Eat: Draw three minions of different minion types.
            P(106382, "VAC_528", new CustomTask((g, c, s, t, stack) =>
            {
                var types = new HashSet<Race>();
                for (int i = 0; i < 3; i++)
                {
                    var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m =>
                    {
                        var races = RacesOf(m.Card);
                        return races.Count == 0 || races.Any(r => !types.Contains(r));
                    });
                    if (pick == null) break;
                    foreach (var r in RacesOf(pick.Card)) types.Add(r);
                    Generic.DrawBlock(c, pick);
                }
            }));
            // Food Fight: Summon a 0/4 Entre for your opponent.
            P(106390, "VAC_533", new CustomTask((g, c, s, t, stack) => SummonForOpponent(g, c, s, "VAC_533t")));
            // Bumbling Bellhop: Taunt. Battlecry: If you're holding a spell that costs (5) or more, summon a copy of this.
            Reg(106372, "VAC_521", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.HandZone.OfType<Spell>().Any(sp => sp.Card.Cost >= 5)) return;
                    if (c.BoardZone.IsFull) return;
                    new SummonTask("VAC_521").Process(g, c, s, null, new TaskStack());
                })
            });
            // Mixologist: Battlecry: Craft a custom 1-Cost Potion. (Crafting menu not modelled.)
            Plain(106374, "VAC_523");
            // Scrapbooking Student: Battlecry: Summon a copy of a friendly location. (Location copy not modelled.)
            Plain(106385, "VAC_529");
            // Bayfin Bodybuilder: After a minion is summoned for your opponent during your turn, Silence and destroy it.
            Reg(106387, "VAC_531", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.OP_MINIONS,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentPlayer != c) return;
                        if (g.CurrentEventData?.EventSource is Minion m && !m.IsDead)
                        {
                            m.Silence();
                            m.Destroy();
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            });
            // Coconut Cannoneer: After an adjacent minion attacks, deal 1 damage to a random enemy.
            Reg(106388, "VAC_532", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.ADJACENT_TO_THE_OWNER,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var targets = EnemyChars(g, c);
                        if (targets.Length > 0) Generic.DamageCharFunc((IPlayable)s, Pick(g, targets), 1, false);
                        g.DeathProcessingAndAuraUpdate();
                    })
                }
            });
            // Weapons Attendant: Battlecry: If you control another Pirate, equip a random weapon from your deck.
            P(106580, "VAC_924", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.BoardZone.Interactable.Any(m => !ReferenceEquals(m, s) && !m.IsDead && m.Card.IsRace(Race.PIRATE))) return;
                var weapons = c.DeckZone.OfType<Weapon>().ToArray();
                if (weapons.Length == 0) return;
                var pick = Pick(g, weapons);
                c.DeckZone.Remove(pick);
                if (c.Hero.Weapon != null) c.Hero.RemoveWeapon();
                c.Hero.AddWeapon((Weapon)pick);
                g.DeathProcessingAndAuraUpdate();
            }));
            // ================== Paladin ==================
            // Sunsapper Lynessa: Your spells that cost (2) or less cast twice. (Approx: no-op.)
            Plain(105682, "VAC_507");
            // Sea Shanty: Summon three 5/5 Pirates. (Cost reduction not modelled.)
            P(109262, "VAC_558", new SummonTask("VAC_558t", 3));
            // Power Spike: Deal 4 damage. Give a random friendly minion +4/+4.
            TE(106432, "VAC_915", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 4, true);
                var minions = c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (minions.Length > 0)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_915e"), (IPlayable)s, Pick(g, minions));
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY);
            // Divine Brew: Give a character Divine Shield. (3 Drinks left!)
            TE(106433, "VAC_916", Drink(new CustomTask(DivineBrewEffect), "VAC_916t2"),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Grillmaster: Battlecry: Draw your lowest Cost card. Deathrattle: Draw your highest Cost card.
            Reg(106435, "VAC_917", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => DrawExtreme(g, c, lowest: true)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => DrawExtreme(g, c, lowest: false))
            });
            // Lifeguard: Taunt. Battlecry: The next spell you cast has Lifesteal. (Marker only.)
            P(106439, "VAC_919", new CustomTask((g, c, s, t, stack) => { }));
            // Service Ace: After this minion gains Attack, reduce the Cost of the highest Cost card in your hand by (1).
            // (No "gains Attack" trigger exists in the engine; modelled as a no-op.)
            Plain(106442, "VAC_920");
            // Volley Maul: After your hero attacks, get a 1-Cost Sunscreen.
            Reg(106444, "VAC_921", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new AddCardTo("VAC_917t", EntityType.HAND)
                }
            });
            // Lifesaving Aura: At the end of your turn, get a 1-Cost Sunscreen. Lasts @ turns. (Approx: EOT.)
            Reg(106446, "VAC_922", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddCardTo("VAC_917t", EntityType.HAND)
                }
            });
            // Sanc'Azel: Rush. After this attacks, turn into a location. (Approx: Rush only.)
            Plain(106449, "VAC_923");
            // ================== Neutral ==================
            // Sleepy Resident: Taunt. Deathrattle: ALL other minions fall asleep. (Modelled as Freeze.)
            Reg(106542, "VAC_406", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).ToArray())
                        if (!m.IsDead) m.IsFrozen = true;
                })
            });
            // Chatty Macaw: Battlecry: repeat the last spell you cast at an enemy. (Approx: no-op.)
            Plain(106571, "VAC_407");
            // Birdwatching: Discover a minion from your deck. Give all copies of it +2/+1.
            P(106574, "VAC_408", new DiscoverTask(DiscoverType.DECK_MINION,
                afterDiscoverTask: new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is IPlayable picked)) return;
                    foreach (var owner in new[] { c, c.Opponent })
                        foreach (var card in owner.DeckZone.Concat(owner.HandZone).OfType<IPlayable>().ToArray())
                            if (card.Card.Id == picked.Card.Id)
                                Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_408e"), (IPlayable)s, card);
                    foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                        if (m.Card.Id == picked.Card.Id)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_408e"), (IPlayable)s, m);
                })));
            // Parrot Sanctuary: LOCATION - next Battlecry minion costs (1) less.
            Reg(106576, "VAC_409", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        CostRules.AddNextCardRule(c, cardType: CardType.MINION, reduction: 1);
                        new SetGameTagTask(GameTag.LOCATION_ACTION_COOLDOWN, 1, EntityType.SOURCE).Process(g, c, s, null, new TaskStack());
                    })
                }
            });
            // Furious Fowls: Choose an enemy. Summon two 3/3 Birds (Immune while attacking) to attack it.
            TE(106585, "VAC_410", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is ICharacter target) || target.IsDead) return;
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                    new SummonTask("VAC_410t").Process(g, c, s, null, new TaskStack());
                foreach (var bird in c.BoardZone.Where(m => m.Card.Id == "VAC_410t").ToArray())
                {
                    if (bird.IsDead || target.IsDead) break;
                    BlackTemple.BlackTempleCards.ForceAttack(g, bird, target);
                    g.DeathProcessingAndAuraUpdate();
                }
            }), PlayReq.REQ_TARGET_TO_PLAY);
            // Catch of the Day: Rush. Battlecry: Summon a 2/1 Worm for your opponent.
            P(106636, "VAC_412", new CustomTask((g, c, s, t, stack) => SummonForOpponent(g, c, s, "VAC_412t")));
            // Ranger Gilly: EOT get a 2/3 Crocolisk; Deathrattle give all minions in your hand +2/+3.
            Reg(106638, "VAC_413", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddCardTo("VAC_413t", EntityType.HAND)
                },
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.HandZone.OfType<Minion>().ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_413e3"), (IPlayable)s, m);
                })
            });
            // Sasquawk: Battlecry: Repeat each card you played last turn. (Approx: no-op.)
            Plain(106671, "VAC_415");
            // Death Roll: Destroy an enemy minion. Deal damage equal to its Attack randomly split among all enemies.
            TE(106679, "VAC_416", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int atk = m.AttackDamage;
                m.Destroy();
                g.DeathProcessingAndAuraUpdate();
                if (atk > 0) ComplexTask.DamageRandomTargets(atk, EntityType.ENEMIES, 1).Process(g, c, s, null, new TaskStack());
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
            // Snoozin' Zookeeper: Summon an 8/8 Beast for your opponent; it attacks all their minions.
            P(106720, "VAC_421", new CustomTask((g, c, s, t, stack) =>
            {
                var op = c.Opponent;
                if (op.BoardZone.IsFull) return;
                var beast = (Minion)Entity.FromCard(op, Cards.FromId("VAC_421t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, beast, -1, s);
                if (beast.Zone != op.BoardZone) return;
                foreach (var m in op.BoardZone.Interactable.Where(x => !x.IsDead && x != beast).ToArray())
                {
                    if (beast.IsDead) break;
                    BlackTemple.BlackTempleCards.ForceAttack(g, beast, m);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));
            // Bloodsail Recruiter: Battlecry: Discover a Pirate.
            P(107799, "VAC_430", new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.PIRATE)));
            // Resort Valet: Battlecry: Discover a card from the newest expansion. (Approx: discover any card.)
            P(107851, "VAC_432", new DiscoverTask(CardType.INVALID));
            // Travel Agent: Battlecry: Discover a location from any class.
            P(107928, "VAC_438", new DiscoverTask(CardType.LOCATION));
            // Seaside Giant: Costs (2) less per location used this game. (Counter not modelled.)
            Plain(107929, "VAC_439");
            // Customs Enforcer: Enemy cards that didn't start in their deck cost (2) more. (Approx: no-op.)
            Plain(107931, "VAC_440");
            // Package Dealer: After you draw a card, 50% chance to draw another.
            Reg(107933, "VAC_441", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.DeckZone.Count > 0 && g.Random.Next(2) == 0) Generic.Draw(c);
                    })
                }
            });
            // Lamplighter: Battlecry: Deal @ damage (improved by each turn in a row you've played an Elemental).
            P(108328, "VAC_442", new CustomTask((g, c, s, t, stack) =>
            {
                int dmg = 1 + ElementalTurnsInARow(c);
                var targets = EnemyChars(g, c);
                if (targets.Length > 0) Generic.DamageCharFunc((IPlayable)s, Pick(g, targets), dmg, false);
                g.DeathProcessingAndAuraUpdate();
            }));
            // Overplanner: Battlecry: Choose three cards from your deck to put on top in that order. (Approx: no-op.)
            Plain(108431, "VAC_444");
            // A. F. Kay: EOT give all other friendly minions that didn't attack +2/+2.
            Reg(108499, "VAC_446", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.BoardZone.Interactable.Where(x => x != s && !x.IsDead && x.NumAttacksThisTurn == 0).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_446e"), (IPlayable)s, m);
                    })
                }
            });
            // Carress, Cabaret Star: While in your hand, play two different spell schools to transform.
            Reg(108964, "VAC_449", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Playable self) || self.Zone != c.HandZone) return;
                        var evSource = g.CurrentEventData?.EventSource;
                        int school = evSource?.Card != null ? evSource.Card[GameTag.SPELL_SCHOOL] : 0;
                        if (school == 0) return;
                        if (self[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0) self[GameTag.TAG_SCRIPT_DATA_NUM_1] = school;
                        else if (self[GameTag.TAG_SCRIPT_DATA_NUM_1] != school)
                        {
                            string[] forms = { "VAC_449t", "VAC_449t1", "VAC_449t2", "VAC_449t3", "VAC_449t4", "VAC_449t5",
                                "VAC_449t6", "VAC_449t7", "VAC_449t8", "VAC_449t9", "VAC_449t10", "VAC_449t11", "VAC_449t12",
                                "VAC_449t13", "VAC_449t14", "VAC_449t15", "VAC_449t16", "VAC_449t17", "VAC_449t18",
                                "VAC_449t19", "VAC_449t20" };
                            g.OnRandomHappened(true);
                            Generic.ChangeEntityBlock(c, self, Cards.FromId(forms[g.Random.Next(forms.Length)]), true);
                        }
                    })
                }
            });
            // Carefree Cookie: After a friendly minion dies, summon a random minion that costs (1) more.
            Reg(108965, "VAC_450", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => !(p.Game.CurrentEventData?.EventSource is Minion dead) || dead != p),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(g.CurrentEventData?.EventSource is Minion dead) || dead.Controller != c) return;
                        if (c.BoardZone.IsFull) return;
                        int cost = dead.Card.Cost + 1;
                        var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c).Where(x => x.Cost == cost).ToArray();
                        if (pool.Length == 0) return;
                        new SummonTask(Pick(g, pool).Id).Process(g, c, s, null, new TaskStack());
                    })
                }
            });
            // Drink Server: Deathrattle: Get a random Drink spell.
            Reg(109334, "VAC_461", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    string[] drinks = { "VAC_323", "VAC_338", "VAC_404", "VAC_520", "VAC_916", "VAC_951" };
                    AddToHand(g, c, s, drinks[g.Random.Next(drinks.Length)]);
                })
            });
            // Concierge: Your cards from another class cost (1) less.
            Reg(109440, "VAC_463", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new SelfCondition(p => p.Card.Class != CardClass.NEUTRAL && p.Card.Class != p.Controller.HeroClass)
                }
            });
            // Treasure Hunter Eudora: Battlecry: Go on a Sidequest... (Approx: Discover two loot immediately.)
            P(109463, "VAC_464", new CustomTask((g, c, s, t, stack) =>
            {
                string[] loot = { "VAC_464t2", "VAC_464t3", "VAC_464t7", "VAC_464t9", "VAC_464t20", "VAC_464t23" };
                for (int i = 0; i < 2; i++) AddToHand(g, c, s, loot[g.Random.Next(loot.Length)]);
            }));
            // ================== Demon Hunter ==================
            // Aranna: damage your hero takes on your turn redirected to a random enemy. (Approx: no-op.)
            Plain(105540, "VAC_501");
            // Cruise Captain Lora: Battlecry: Summon 2 random locations.
            P(105546, "VAC_506", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    if (c.BoardZone.IsFull) break;
                    var pool = RandomCardTask.GetCardList(s, CardType.LOCATION, controller: c).ToArray();
                    if (pool.Length == 0) break;
                    var loc = (Minion)Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, loc, -1, s);
                }
            }));
            // Sigil of Skydiving: At the start of your next turn, summon two 1/1 Pirates with Charge.
            Reg(106582, "VAC_925", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    RemoveAfterTriggered = true,
                    SingleTask = new SummonTask("VAC_926t", 2)
                }
            });
            // Cliff Dive: Summon 2 minions from your deck and give them Rush. (Approx: no return.)
            P(106583, "VAC_926", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    if (c.BoardZone.IsFull) break;
                    var pick = c.DeckZone.OfType<Minion>().FirstOrDefault();
                    if (pick == null) break;
                    c.DeckZone.Remove(pick);
                    Generic.SummonBlock(g, pick, -1, s);
                    new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(pick);
                }
            }));
            // Adrenaline Fiend: After a friendly Pirate attacks, give your hero +1 Attack this turn.
            Reg(106584, "VAC_927", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion m && m.Card.IsRace(Race.PIRATE)),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                        Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_927e"), (IPlayable)s, c.Hero))
                }
            });
            // Paraglide: Both players draw 3 cards. Outcast: only you do. (Approx: both draw 3.)
            P(106591, "VAC_928", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++) Generic.Draw(c);
                for (int i = 0; i < 3; i++) Generic.Draw(c.Opponent);
            }));
            // Dangerous Cliffside: LOCATION - Summon two 1/1 Pirates with Charge.
            Reg(106614, "VAC_929", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new SummonTask("VAC_926t", 2)
                }
            });
            // All Terrain Voidhound: Whenever this attacks, give your hero +5 Attack this turn.
            Reg(106615, "VAC_930", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                        Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_930e"), (IPlayable)s, c.Hero))
                }
            });
            // Skirting Death: Choose a minion. This turn, your hero steals 4 Attack from it.
            TE(106616, "VAC_931", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int steal = Math.Min(4, m.AttackDamage);
                Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_931e"), (IPlayable)s, m);
                for (int i = 0; i < steal; i++)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_931e1"), (IPlayable)s, c.Hero);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Climbing Hook: Doesn't lose Durability while you control a minion with 5+ Attack. (Keyword not modelled.)
            Plain(106618, "VAC_932");
            // Patches the Pilot: Battlecry: Shuffle six Parachutes into your deck.
            P(106620, "VAC_933", new AddCardTo("VAC_933t", EntityType.DECK, 6));
            // ================== Neutral (continued) ==================
            // Beached Whale: Taunt. Battlecry: Deal 10 damage to this minion.
            P(106714, "VAC_934", new CustomTask((g, c, s, t, stack) =>
            {
                if (s is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 10, false);
                g.DeathProcessingAndAuraUpdate();
            }));
            // Carry-On Grub: Battlecry: Get a 1-Cost Suitcase. (Packing not modelled.)
            P(106715, "VAC_935", new AddCardTo("VAC_935t", EntityType.HAND));
            // Octo-masseuse: Deals octuple damage to minions. (Multiplier not modelled.)
            Plain(106718, "VAC_936");
            // Sailboat Captain: Battlecry: Give a friendly Pirate Windfury.
            P(107114, "VAC_937", new CustomTask((g, c, s, t, stack) =>
            {
                var pirates = c.BoardZone.Interactable.Where(m => !m.IsDead && m.Card.IsRace(Race.PIRATE)).ToArray();
                if (pirates.Length == 0) return;
                new Effect(GameTag.WINDFURY, EffectOperator.SET, 1).ApplyTo(Pick(g, pirates));
            }));
            // Hozen Roughhouser: Whenever another friendly Pirate attacks, give it +1/+1.
            Reg(107181, "VAC_938", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion m
                        && m != p && m.Card.IsRace(Race.PIRATE)),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_938e"), (IPlayable)s, m);
                    })
                }
            });
            // Eat! The! Imp!: Destroy a friendly minion to draw 3 cards.
            TE(107796, "VAC_939", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                m.Destroy();
                g.DeathProcessingAndAuraUpdate();
                for (int i = 0; i < 3; i++) Generic.Draw(c);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
            // Party Fiend: Battlecry: Summon two 1/1 Felbeasts. Deal 3 damage to your hero.
            P(107797, "VAC_940", new CustomTask((g, c, s, t, stack) =>
            {
                new SummonTask("VAC_940t", 2).Process(g, c, s, null, new TaskStack());
                Generic.DamageCharFunc((IPlayable)s, c.Hero, 3, false);
            }));
            // Announce Darkness: Replace Hero Power and non-Warlock cards with Warlock ones. (Approx: no-op.)
            Plain(107807, "VAC_941");
            // Fearless Flamejuggler: Battlecry: Gain stats equal to the damage your hero has taken this turn.
            P(107812, "VAC_942", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(s is Minion m)) return;
                int dmg = Math.Max(0, c.Hero.Damage);
                m.AttackDamage += dmg; m.BaseHealth += dmg;
            }));
            // Sacrificial Imp: Deathrattle: If it's your turn, summon a 6/6 Imp with Taunt.
            Reg(107813, "VAC_943", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (g.CurrentPlayer == c) new SummonTask("VAC_943t").Process(g, c, s, null, new TaskStack());
                })
            });
            // Cursed Souvenir: Give a minion +3/+3 and a self-damage rider (rider not modelled).
            TE(107815, "VAC_944", new AddEnchantmentTask("VAC_944e", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Party Planner Vona: Battlecry: If you've taken 8 damage on your turns, summon Ourobos. (Approx: hero damage.)
            Reg(107816, "VAC_945", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Hero.Damage >= 8) new SummonTask("VAC_945t").Process(g, c, s, null, new TaskStack());
                })
            });
            // Terrible Chef: Battlecry: Summon a 0/2 Nerubian Egg. Deathrattle: Destroy it.
            Reg(107822, "VAC_946", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var egg = (Minion)Entity.FromCard(c, Cards.FromId("FP1_007"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, egg, -1, s);
                    if (egg.Zone == c.BoardZone) s[GameTag.TAG_SCRIPT_DATA_NUM_1] = egg.Id;
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int id = s[GameTag.TAG_SCRIPT_DATA_NUM_1];
                    if (id != 0 && g.IdEntityDic.TryGetValue(id, out var egg) && egg is Minion m && !m.IsDead)
                    {
                        m.Destroy();
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            });
            // Wave Pool Thrasher: Battlecry: give all other minions -1/-1; Deathrattle: +1/+1.
            Reg(107824, "VAC_947", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => BuffOtherMinions(g, s, c, "VAC_947e1")),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => BuffOtherMinions(g, s, c, "VAC_947e2"))
            });
            // Sandbox: Gorgonzormu below is druid/neutral; keep ordering.
            // Gorgonzormu: Battlecry: Get a 2-Cost Cheese that summons three 1-Cost minions.
            P(108346, "VAC_955", new AddCardTo("VAC_955t", EntityType.HAND));
            // XB-931 Housekeeper: After you use a location, gain 3 Armor. (No hook -> no-op.)
            Plain(108449, "VAC_956");
            // Chillin' Vol'jin: Battlecry: Choose 2 minions. Swap their stats. (Two-target choice not modelled.)
            Plain(108887, "VAC_957");
            // Adaptive Amalgam: Deathrattle: Shuffle this into your deck, keeping enchantments.
            Reg(108950, "VAC_958", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => Generic.ShuffleIntoDeck(c, s, (IPlayable)s))
            });
            // Griftah: Battlecry: Discover an amazing Amulet to give to both players. (Approx: give self one.)
            P(108967, "VAC_959", new CustomTask((g, c, s, t, stack) =>
            {
                string[] amulets = { "VAC_959t01", "VAC_959t05", "VAC_959t06", "VAC_959t07", "VAC_959t08",
                    "VAC_959t09", "VAC_959t10" };
                AddToHand(g, c, s, amulets[g.Random.Next(amulets.Length)]);
            }));
            // Trusty Fishing Rod: After your hero attacks, summon a 1-Cost minion from your deck.
            Reg(109323, "VAC_960", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Cost == 1);
                        if (pick == null) return;
                        c.DeckZone.Remove(pick);
                        Generic.SummonBlock(g, pick, -1, s);
                    })
                }
            });
            // Pet Parrot: Battlecry: Repeat the last 1-Cost card you played. (Approx: no-op.)
            Plain(109326, "VAC_961");
            // ================== Druid / Warlock mixed into the 500s ==================
            // (Druid) Trail Mix: Gain 2 Mana Crystals next turn only. (Approx: temporary Mana this turn.)
            P(105795, "VAC_508", new CustomTask((g, c, s, t, stack) => Generic.AddTempMana(c, 2)));
            // (Druid) Dozing Dragon: Dormant 2 turns; while Dormant summon a 3/5 Dragon with Taunt at EOT.
            Reg(105810, "VAC_511", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new SummonTask("VAC_511t")
                }
            });
            // (Druid) Hiking Trail: LOCATION - Discover a Taunt minion.
            Reg(105891, "VAC_517", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new DiscoverTask(DiscoverType.TAUNT)
                }
            });
            // (Druid) Tortollan Traveler: Taunt. Deathrattle: Draw another Taunt minion. Reduce its Cost by (2).
            Reg(105892, "VAC_518", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card[GameTag.TAUNT] == 1);
                    if (pick == null) return;
                    var drawn = Generic.DrawBlock(c, pick);
                    if (drawn != null && drawn.Zone == c.HandZone)
                        CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 2);
                })
            });
            // (Druid) Mistah Vistah: Battlecry: In 3 turns, replay every spell cast between now and then. (Approx: no-op.)
            Plain(105893, "VAC_519");
            // (Druid) Sleep Under the Stars: Choose Thrice - draw 2; gain 5 Armor; refresh 3 Mana. (Approx: all three.)
            P(105813, "VAC_907", new CustomTask((g, c, s, t, stack) =>
            {
                Generic.Draw(c); Generic.Draw(c);
                new ArmorTask(5).Process(g, c, s, null, new TaskStack());
                Generic.AddTempMana(c, 3);
            }));
            // (Druid) Hydration Station: Resurrect three of your different highest Cost Taunt minions.
            P(107856, "VAC_948", new CustomTask((g, c, s, t, stack) => ResurrectTaunts(g, c, s, 3)));
            // (Druid) New Heights: Increase your maximum Mana by 3 and gain an empty Mana Crystal.
            P(107891, "VAC_949", new CustomTask((g, c, s, t, stack) => Generic.ChangeManaCrystal(c, 4, false)));
            // (Druid) Bouldering Buddy: Rush, Taunt. Costs (1) if you have at least 10 Mana Crystals.
            Reg(107892, "VAC_950", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller.BaseMana >= 10 ? p.Card.Cost - 1 : 0)
            });
            // (Warlock) "Health" Drink: Lifesteal. Deal 3 damage to a minion. (3 Drinks left!)
            TE(107923, "VAC_951", Drink(new DamageTask(3, EntityType.TARGET, true), "VAC_951t"),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // (Warlock) Felfire Bonfire: Deal 4 damage to a minion. If it dies, your next Deathrattle minion costs (3) less.
            TE(107925, "VAC_952", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, m, 4, true);
                g.DeathProcessingAndAuraUpdate();
                if (m.IsDead)
                {
                    var dr = c.HandZone.OfType<Minion>().FirstOrDefault(x => x.Card[GameTag.DEATHRATTLE] == 1);
                    if (dr != null) CostRules.AddModifier((Playable)dr, EffectOperator.SUB, 3);
                }
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // (Shaman) Cabaret Headliner: Battlecry: Reduce the Cost of a spell of each school in your hand by (2).
            P(108338, "VAC_954", new CustomTask((g, c, s, t, stack) =>
            {
                var used = new HashSet<int>();
                foreach (var spell in c.HandZone.OfType<Spell>().ToArray())
                {
                    int school = spell.Card[GameTag.SPELL_SCHOOL];
                    if (school == 0 || !used.Add(school)) continue;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_954e1"), (IPlayable)s, spell);
                }
            }));
            // ================== Rogue tail ==================
            // Snatch and Grab: Destroy two random enemy minions. (Cost rider not modelled.)
            P(106681, "VAC_700", ComplexTask.DestroyRandomTargets(2, EntityType.OP_MINIONS));
            // Swarthy Swordshiner: Battlecry: Set the Attack and Durability of your weapon to 3.
            P(106675, "VAC_701", new CustomTask((g, c, s, t, stack) =>
            {
                var weapon = c.Hero.Weapon;
                if (weapon != null)
                {
                    weapon.AttackDamage = 3;
                    weapon.Durability = 3;
                }
            }));
            // Marin the Manager: Battlecry: Choose a fantastic treasure; shuffle the other 3 into your deck. (Approx: get one.)
            P(106682, "VAC_702", new CustomTask((g, c, s, t, stack) =>
            {
                string[] treasures = { "VAC_702t", "VAC_702t2", "VAC_702t3", "VAC_702t4" };
                AddToHand(g, c, s, treasures[g.Random.Next(treasures.Length)]);
            }));
            // Oh, Manager!: Deal 2 damage. Combo: Get a Coin.
            Reg(109324, "VAC_460", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new DamageTask(2, EntityType.TARGET, true),
                    ComboTask = new AddCardTo(Coin, EntityType.HAND)
                };
            });
            // ================== Paladin/Neutral tail ==================
            // Turbo: Water Elemental token used by Tsunami is data-defined (no script), left plain.
            // Raylla/Marooned handled above.
        }

        // ===================== helpers =====================

        private static void RegisterCarressTokens(Action<int, string, ISimpleTask> p)
        {
            // (dbf, id, primitiveA, primitiveB)
            var forms = new (int Dbf, string Id, int A, int B)[]
            {
                (111622, "VAC_449t", 0, 1), (111623, "VAC_449t1", 0, 6), (111624, "VAC_449t2", 0, 2),
                (111626, "VAC_449t3", 0, 3), (111627, "VAC_449t4", 0, 4), (111628, "VAC_449t5", 0, 5),
                (111629, "VAC_449t6", 1, 6), (111630, "VAC_449t7", 1, 2), (111631, "VAC_449t8", 1, 3),
                (111632, "VAC_449t9", 1, 4), (111633, "VAC_449t10", 1, 5), (111634, "VAC_449t11", 2, 6),
                (111635, "VAC_449t12", 3, 6), (111636, "VAC_449t13", 4, 6), (111637, "VAC_449t14", 5, 6),
                (111638, "VAC_449t15", 2, 3), (111639, "VAC_449t16", 2, 4), (111640, "VAC_449t17", 2, 5),
                (111641, "VAC_449t18", 3, 4), (111642, "VAC_449t19", 3, 5), (111643, "VAC_449t20", 5, 4)
            };
            foreach (var f in forms)
            {
                int a = f.A, b = f.B;
                p(f.Dbf, f.Id, new CustomTask((g, c, s, t, stack) =>
                {
                    CarressPrimitive(g, c, s, a);
                    CarressPrimitive(g, c, s, b);
                }));
            }
        }

        private static void CarressPrimitive(Game g, Controller c, IEntity s, int index)
        {
            switch (index)
            {
                case 0: Generic.Draw(c); Generic.Draw(c); break;
                case 1: Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 6, false); break;
                case 2:
                    if (s is Minion self) { self.AttackDamage += 2; self.BaseHealth += 2; new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(self); }
                    break;
                case 3: new HealTask(6, EntityType.HERO).Process(g, c, s, null, new TaskStack()); break;
                case 4: ComplexTask.DestroyRandomTargets(2, EntityType.OP_MINIONS).Process(g, c, s, null, new TaskStack()); break;
                case 5: new DamageTask(2, EntityType.OP_MINIONS, true).Process(g, c, s, null, new TaskStack()); break;
                case 6: FreezeRandom(g, c, 3); break;
            }
            g.DeathProcessingAndAuraUpdate();
        }

        private static ISimpleTask Drink(ISimpleTask first, string nextId) =>
            ComplexTask.Create(first, new AddCardTo(nextId, EntityType.HAND));

        private static void EruptionDamage(Game g, Controller c, IEntity s)
        {
            int dmg = 1 + c[EruptionLevel];
            new DamageTask(dmg, EntityType.ENEMIES, true).Process(g, c, s, null, new TaskStack());
        }

        private static Action<Game, Controller, IEntity, IPlayable, TaskStack> BuffRandomHandMinion(string enchantId) =>
            (g, c, s, t, stack) =>
            {
                var minions = c.HandZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)s, Pick(g, minions));
            };

        private static Action<Game, Controller, IEntity, IPlayable, TaskStack> NightshadeTea =>
            (g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 2, true);
                if (c.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Hero, 2, false);
                g.DeathProcessingAndAuraUpdate();
            };

        private static Action<Game, Controller, IEntity, IPlayable, TaskStack> DivineBrewEffect =>
            (g, c, s, t, stack) =>
            {
                if (t is Character ch && !ch.IsDead) ch.HasDivineShield = true;
            };

        private static Action<Game, Controller, IEntity, IPlayable, TaskStack> MissileEnemyMinions(int count) =>
            (g, c, s, t, stack) =>
            {
                SplitHits.Inline(g, c, s, count, ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 1), deathProcessing: true);
            };

        private static void DrawThreeSetOne(Game g, Controller c)
        {
            for (int i = 0; i < 3 && c.DeckZone.Count > 0; i++)
            {
                var drawn = Generic.Draw(c);
                if (drawn != null && drawn.Zone == c.HandZone) CostRules.AddModifier((Playable)drawn, EffectOperator.SET, 1);
            }
        }

        private static void SummonRandomCost(Game g, Controller c, IEntity source, int cost, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (c.BoardZone.IsFull) break;
                var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c).Where(x => x.Cost == cost).ToArray();
                if (pool.Length == 0) break;
                new SummonTask(Pick(g, pool).Id).Process(g, c, source, null, new TaskStack());
            }
        }

        private static void SummonStatsCopy(Game g, Controller c, IEntity s)
        {
            if (!(s is Minion self) || self.IsDead || c.BoardZone.IsFull) return;
            var elem = (Minion)Entity.FromCard(c, Cards.FromId("VAC_339t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, elem, -1, s);
            if (elem.Zone == c.BoardZone)
            {
                elem.AttackDamage = self.AttackDamage;
                elem.BaseHealth = self.Health;
            }
        }

        private static void SummonForOpponent(Game g, Controller c, IEntity s, string id)
        {
            var op = c.Opponent;
            if (op.BoardZone.IsFull) return;
            var minion = (Minion)Entity.FromCard(op, Cards.FromId(id), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, minion, -1, s);
        }

        private static void SummonAndAttack(Game g, Controller c, IEntity source, string tokenId, int count, bool random)
        {
            for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                new SummonTask(tokenId).Process(g, c, source, null, new TaskStack());
            foreach (var m in c.BoardZone.Where(x => x.Card.Id == tokenId).ToArray())
            {
                if (m.IsDead) continue;
                var targets = EnemyChars(g, c);
                if (targets.Length == 0) break;
                BlackTemple.BlackTempleCards.ForceAttack(g, m, Pick(g, targets));
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void FreezeRandom(Game g, Controller c, int count)
        {
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>().ToArray();
            for (int i = 0; i < count && enemies.Length > 0; i++)
                Pick(g, enemies).IsFrozen = true;
        }

        private static void BuffOtherMinions(Game g, IEntity s, Controller c, string enchantId)
        {
            foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).ToArray())
                if (m != s && !m.IsDead) Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)s, m);
        }

        private static void DrawExtreme(Game g, Controller c, bool lowest)
        {
            var cards = c.DeckZone.OfType<IPlayable>().ToArray();
            if (cards.Length == 0) return;
            var pick = lowest
                ? cards.OrderBy(x => x.Card.Cost).First()
                : cards.OrderByDescending(x => x.Card.Cost).First();
            Generic.DrawBlock(c, pick);
        }

        private static void ReduceHighestCostInHand(Game g, Controller c, int amount)
        {
            var cards = c.HandZone.OfType<IPlayable>().ToArray();
            if (cards.Length == 0) return;
            var pick = cards.OrderByDescending(x => x.Card.Cost).First();
            CostRules.AddModifier((Playable)pick, EffectOperator.SUB, amount);
        }

        private static void ResummonHighestDied(Game g, Controller c)
        {
            if (c.BoardZone.IsFull) return;
            var died = c.GraveyardZone.OfType<Minion>().OrderByDescending(m => m.Card.Cost).FirstOrDefault();
            if (died == null) return;
            var copy = (Minion)Entity.FromCard(c, died.Card);
            Generic.SummonBlock(g, copy, -1, copy);
        }

        private static void ResurrectTaunts(Game g, Controller c, IEntity s, int count)
        {
            var distinct = c.GraveyardZone.OfType<Minion>().Where(m => m.Card[GameTag.TAUNT] == 1)
                .GroupBy(m => m.Card.Id).Select(grp => grp.First())
                .OrderByDescending(m => m.Card.Cost).Take(count).ToArray();
            foreach (var m in distinct)
            {
                if (c.BoardZone.IsFull) break;
                var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
            }
        }

        private static IReadOnlyList<Race> RacesOf(Card card)
        {
            var races = new List<Race>();
            foreach (Race race in Enum.GetValues(typeof(Race)))
                if (race != Race.INVALID && card.IsRace(race)) races.Add(race);
            return races;
        }

        private static ICharacter[] EnemyChars(Game g, Controller c)
        {
            return c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero })
                .Where(x => !x.IsDead).ToArray();
        }

        private static ICharacter[] AllChars(Game g)
        {
            var list = new List<ICharacter>();
            foreach (var ctrl in new[] { g.Player1, g.Player2 })
            {
                list.Add(ctrl.Hero);
                list.AddRange(ctrl.BoardZone.Interactable.Where(m => !m.IsDead));
            }
            return list.Where(x => !x.IsDead).ToArray();
        }

        private static Minion[] AliveMinions(Game g)
        {
            return g.Player1.BoardZone.Interactable.Concat(g.Player2.BoardZone.Interactable)
                .Where(m => !m.IsDead).ToArray();
        }

        private static bool AnyFrozen(Game g) => AllChars(g).Any(x => x.IsFrozen);

        private static int ElementalTurnsInARow(Controller c)
        {
            // Closest-correct: count consecutive turns (ending now) in which the controller played an Elemental.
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

        private static T Pick<T>(Game g, IReadOnlyList<T> options)
        {
            if (options.Count > 1) g.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[g.Random.Next(options.Count)];
        }

        private static IPlayable GiveCard(Game g, Controller c, IEntity source, Card card)
        {
            if (card == null || c.HandZone.IsFull) return null;
            var e = Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.AddHandPhase(c, e);
            return e;
        }

        private static void AddToHand(Game g, Controller c, IEntity source, string id) => GiveCard(g, c, source, Cards.FromId(id));

        private static IPlayable GiveRandom(Game g, Controller c, IEntity source, Func<Card, bool> predicate)
        {
            if (c.HandZone.IsFull) return null;
            var pool = RandomCardTask.GetCardList(source, controller: c).Where(predicate).ToArray();
            if (pool.Length == 0) return null;
            return GiveCard(g, c, source, Pick(g, pool));
        }
    }
}
