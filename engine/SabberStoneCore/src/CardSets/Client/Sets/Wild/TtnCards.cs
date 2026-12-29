using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// TTN_ (TITANS) Wild collectible cards. The 146 collectible cards of wave 11 are scripted here as Wild effect
    /// modules so they never enter the Standard corpus.
    ///
    /// Two of the set's headline keywords have no first-class engine rule; each affected card is modelled
    /// closest-correct and noted on its registration line:
    /// <list type="bullet">
    /// <item><b>Titan</b> is only a generation-banned marker (tag 2772), not an engine mechanic. The three-ability
    /// menu is not presented; the minion ships its body and any printed Battlecry, and the "After this uses an
    /// ability" rider is dropped. (Same treatment as Yogg-Saron in <see cref="YogCards"/>.)</item>
    /// <item><b>Forge</b> is not an engine mechanic. Base cards ship their base effect; the forged printings are
    /// registered for definition closure but are not reachable through a Forge action.</item>
    /// </list>
    /// A number of further composition/delayed riders ("for the rest of the game", "until your next turn", global
    /// cost floors, deck-built weapons) are reduced to their primary printed effect and noted per card.
    /// </summary>
    internal static class TtnCards
    {
        private const int ArcaneSchool = 1;
        private const int FireSchool = 2;
        private const int FrostSchool = 3;
        private const int NatureSchool = 4;
        private const int HolySchool = 5;
        private const int ShadowSchool = 6;
        private const int FelSchool = 7;

        private const string Coin = "GAME_005";
        private const string Treant = "GIL_663t";         // shared 2/2 Treant
        private const string Ancient = "TTN_903t4";       // 5/5 Timeless Ancient with Taunt
        private const string Sapling = "TTN_950t";        // 1/1 Sapling
        private const string Imp = "TTN_960t6";           // 3/2 Felblaze Imp
        private const string ElementalTaunt = "TTN_862t4"; // 2/2 Crystal Elemental with Taunt
        private const string Waveling = "TTN_833t";       // 3/3 Elemental with Rush (Turn the Tides)
        private const string HeroAttack3OneTurn = "DEEP_011e"; // shared one-turn +3 Attack enchant

        private static readonly string[] Plagues = { "TTN_450t", "TTN_450t2", "TTN_450t3" };
        private static readonly GameTag FirstSpellUsed = (GameTag)31501;

        /// <summary>The 146 collectible TTN cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "TTN_039", "TTN_042", "TTN_071", "TTN_075", "TTN_076", "TTN_077", "TTN_078", "TTN_079",
            "TTN_080", "TTN_081", "TTN_083", "TTN_085", "TTN_087", "TTN_088", "TTN_090", "TTN_092",
            "TTN_095", "TTN_302", "TTN_317", "TTN_330", "TTN_401", "TTN_415", "TTN_429", "TTN_430",
            "TTN_441", "TTN_450", "TTN_454", "TTN_455", "TTN_456", "TTN_457", "TTN_458", "TTN_459",
            "TTN_460", "TTN_462", "TTN_463", "TTN_465", "TTN_466", "TTN_467", "TTN_468", "TTN_469",
            "TTN_470", "TTN_471", "TTN_475", "TTN_476", "TTN_477", "TTN_478", "TTN_479", "TTN_480",
            "TTN_481", "TTN_482", "TTN_483", "TTN_484", "TTN_485", "TTN_486", "TTN_487", "TTN_490",
            "TTN_503", "TTN_504", "TTN_700", "TTN_710", "TTN_711", "TTN_712", "TTN_713", "TTN_714",
            "TTN_715", "TTN_716", "TTN_717", "TTN_718", "TTN_719", "TTN_721", "TTN_722", "TTN_723",
            "TTN_724", "TTN_725", "TTN_726", "TTN_727", "TTN_728", "TTN_729", "TTN_730", "TTN_731",
            "TTN_732", "TTN_733", "TTN_734", "TTN_735", "TTN_736", "TTN_737", "TTN_741", "TTN_742",
            "TTN_744", "TTN_745", "TTN_751", "TTN_752", "TTN_753", "TTN_754", "TTN_800", "TTN_801",
            "TTN_803", "TTN_811", "TTN_812", "TTN_830", "TTN_831", "TTN_832", "TTN_833", "TTN_835",
            "TTN_840", "TTN_841", "TTN_842", "TTN_843", "TTN_844", "TTN_845", "TTN_850", "TTN_852",
            "TTN_853", "TTN_854", "TTN_855t", "TTN_856", "TTN_857", "TTN_858", "TTN_859", "TTN_860",
            "TTN_861", "TTN_862", "TTN_865", "TTN_866", "TTN_900", "TTN_903", "TTN_906", "TTN_907",
            "TTN_908", "TTN_920", "TTN_921", "TTN_922", "TTN_923", "TTN_924", "TTN_925", "TTN_926",
            "TTN_927", "TTN_930", "TTN_931", "TTN_932", "TTN_940", "TTN_950", "TTN_951", "TTN_954",
            "TTN_955", "TTN_960"
        };

        /// <summary>Tokens and enchantments registered by this module (definition closure).</summary>
        internal static readonly string[] RelatedIds =
        {
            "TTN_039t", "TTN_042e", "TTN_042t", "TTN_078e", "TTN_079e1", "TTN_080e1", "TTN_081t",
            "TTN_083t", "TTN_092t", "TTN_302t", "TTN_450t", "TTN_450t2", "TTN_450t3", "TTN_465t",
            "TTN_470t", "TTN_470e", "TTN_479e", "TTN_480t", "TTN_483e", "TTN_486e", "TTN_487t",
            "TTN_490t", "TTN_719t", "TTN_719t1", "TTN_719t2", "TTN_719t3", "TTN_719t4", "TTN_719t5",
            "TTN_719t6", "TTN_719t7", "TTN_728e1", "TTN_730t", "TTN_734e", "TTN_717t", "TTN_801t1",
            "TTN_803e", "TTN_812t", "TTN_833t", "TTN_841e1", "TTN_843t1", "TTN_852e", "TTN_900t",
            "TTN_903t4", "TTN_926a", "TTN_926b", "TTN_940a", "TTN_940b", "TTN_950t", "TTN_954e",
            "TTN_955A", "TTN_955B", "TTN_960t", "TTN_960t6"
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Reg(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            void P(int dbfId, string id, ISimpleTask task) =>
                Reg(dbfId, id, card => card.Power = new Power { PowerTask = task });

            void Plain(int dbfId, string id) => Reg(dbfId, id, card => card.Power = new Power());

            void TE(int dbfId, string id, ISimpleTask task, params PlayReq[] reqs) =>
                Reg(dbfId, id, card =>
                {
                    if (reqs.Length > 0) card.SetPlayRequirements(reqs.ToDictionary(r => r, _ => 0));
                    card.Power = new Power { PowerTask = task };
                });

            void E(int dbfId, string id, params IEffect[] effects) =>
                Reg(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) });

            void OneTurn(int dbfId, string id, params IEffect[] effects) =>
                Reg(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } });

            void Cwd(int dbfId, string id, Action<Game, Controller, IEntity> effect) =>
                Reg(dbfId, id, card => MakeCastWhenDrawn(card, effect));

            // ==================== Tokens / enchantments ====================

            Plain(95918, "TTN_039t");                                      // Forged Watcher of the Sun
            E(110659, "TTN_042e", Effects.Attack_N(3), Effects.Health_N(2));
            Plain(95936, "TTN_042t");                                      // Forged Cyclopian Crusher
            E(97048, "TTN_078e", Effects.Attack_N(1));
            E(102257, "TTN_079e1", Effects.Attack_N(2));
            E(98305, "TTN_080e1", Effects.Attack_N(2), Effects.Health_N(2));
            Plain(97097, "TTN_081t");                                      // 4/1 Bursting Jormungar
            Reg(97529, "TTN_083t", card => card.Power = new Power         // 8/8 Frost Tyrant, summoned when drawn
            {
                PowerTask = new SummonTask("TTN_083t"),
                TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.BoardZone.IsFull) new SummonTask("TTN_083t").Process(g, c, s, null, new TaskStack());
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                    if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                })
            });
            Plain(97496, "TTN_092t");                                      // 3/3 Taeshalach weapon
            Plain(95968, "TTN_302t");                                      // Forged Titanforged Traps
            Cwd(101924, "TTN_450t", BloodPlague);                          // Blood Plague
            Cwd(101927, "TTN_450t2", SimplePlague);                        // Unholy Plague
            Cwd(101928, "TTN_450t3", SimplePlague);                        // Frost Plague
            Plain(97624, "TTN_465t");                                      // Ironbound Giant (Rush from data)
            Reg(97069, "TTN_470t", card => card.Power = new Power         // 1/1 Val'kyr Champion with Rush
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s && m.Card.Id == "TTN_470t").ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_470e"), (IPlayable)s, m);
                })
            });
            E(102007, "TTN_470e", Effects.Attack_N(1), Effects.Health_N(1));
            E(104890, "TTN_479e", Effects.Attack_N(1), Effects.Health_N(1));
            Plain(98357, "TTN_480t");                                      // 4/5 Primordial Vortex (Divine Shield from data)
            E(98250, "TTN_483e", Effects.Attack_N(-2));
            E(98416, "TTN_486e", Effects.Attack_N(3), Effects.Health_N(3));
            Plain(100853, "TTN_487t");                                     // Escaped Tentacle (Taunt from data)
            Plain(98395, "TTN_490t");                                      // Forged Disciple of Sargeras
            Plain(97630, "TTN_719t"); Plain(97631, "TTN_719t1"); Plain(97632, "TTN_719t2");
            Plain(97633, "TTN_719t3"); Plain(97634, "TTN_719t4"); Plain(97635, "TTN_719t5");
            Plain(97636, "TTN_719t6"); Plain(97637, "TTN_719t7");
            E(102050, "TTN_728e1", Effects.Attack_N(2), Effects.Health_N(1));
            Plain(97919, "TTN_730t");                                      // Forged Lab Constructor
            Reg(105049, "TTN_734e", card => card.Power = new Power        // +2/+2 and this Deathrattle for a Mech
            {
                Enchant = new Enchant(Effects.Attack_N(2), Effects.Health_N(2)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => MechaLeaperDeathrattle(g, c, s))
            });
            Plain(100045, "TTN_717t");                                     // Algalon's Vision hero power
            Plain(100098, "TTN_801t1");                                    // 4/2 Storm Cyclone
            E(97063, "TTN_803e", Effects.Attack_N(3), Effects.Health_N(3));
            Plain(97054, "TTN_812t");                                      // 2/3 Victorious Val'kyr
            Plain(97673, "TTN_833t");                                      // 3/3 Waveling (Elemental, Rush)
            OneTurn(100567, "TTN_841e1", Effects.Attack_N(4));
            // TTN_843t1 (1/1 Invading Felbat) is registered by CoreDemonHunter; referenced, not re-registered.
            E(98066, "TTN_852e", Effects.Attack_N(1), Effects.Health_N(1));
            Plain(101547, "TTN_900t");                                     // 2/2 Earthen Golem
            Plain(97457, "TTN_903t4");                                     // 5/5 Timeless Ancient (Taunt from data)
            P(98360, "TTN_926a", new SummonTask(Treant, 3));               // Treant Growth
            P(98362, "TTN_926b", new CustomTask(AncientGrowth));           // Ancient Growth
            P(98375, "TTN_940a", new CustomTask(SummonFriendlyCopies));    // Guardians of Life
            P(98376, "TTN_940b", new CustomTask(DuplicateHand));           // Seeds of the Future
            Plain(97585, "TTN_950t");                                      // 1/1 Sapling
            E(101091, "TTN_954e", Effects.Attack_N(2), Effects.Health_N(2));
            P(100094, "TTN_955A", new CustomTask((g, c, s, t, stack) =>   // Lifebinder's Bloom
            {
                for (int i = 0; i < 2; i++)
                    GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == NatureSchool);
            }));
            P(100095, "TTN_955B", new CustomTask((g, c, s, t, stack) =>   // Lifebinder's Growth
            {
                foreach (var spell in c.HandZone.OfType<Spell>().ToArray())
                    CostRules.AddModifier((Playable)spell, EffectOperator.SUB, 1);
            }));
            Reg(97703, "TTN_960t", card => card.Power = new Power        // The Twisting Nether portal
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 2; i++)
                            if (!c.BoardZone.IsFull) new SummonTask(Imp).Process(g, c, s, null, new TaskStack());
                    })
                }
            });
            Plain(101511, "TTN_960t6");                                    // 3/2 Felblaze Imp

            // ==================== Neutral ====================

            // Watcher of the Sun: Battlecry: Get a random Holy spell.
            P(95917, "TTN_039", new CustomTask((g, c, s, t, stack) =>
                GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == HolySchool)));

            // Cyclopian Crusher: Rush. Forge bonus not modelled -> body only.
            Plain(95935, "TTN_042");

            // Mechagnome Guide: Battlecry: Discover a spell.
            P(96941, "TTN_076", new DiscoverTask(CardType.SPELL));

            // Observer of Myths: After you summon a minion with more Attack than this, give all friendly minions +1 Attack.
            Reg(97047, "TTN_078", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(g.CurrentEventData?.EventSource is Minion played)) return;
                        if (!(s is Minion self) || self.IsDead || played.IsDead || played == self) return;
                        if (played.AttackDamage > self.AttackDamage)
                            foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                                Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_078e"), (IPlayable)s, m);
                    })
                }
            });

            // Always a Bigger Jormungar: Give a minion +2 Attack. (Excess-damage rider not modelled.)
            TE(97049, "TTN_079", new AddEnchantmentTask("TTN_079e1", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // Fable Stablehand: Rush. Battlecry: If you control a minion with 4+ Attack, gain +2/+2.
            P(97051, "TTN_080", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BoardZone.Any(m => !m.IsDead && m != s && m.AttackDamage >= 4))
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_080e1"), (IPlayable)s, s);
            }));

            // Awakening Tremors: Get three 4/1 Worms. They cost (1).
            P(97096, "TTN_081", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var e = GiveCard(g, c, s, Cards.FromId("TTN_081t"));
                    if (e != null) CostRules.AddModifier((Playable)e, EffectOperator.SET, 1);
                }
            }));

            // Son of Hodir: Battlecry: Shuffle four 8/8 Giants into your deck that are summoned when drawn.
            P(97099, "TTN_083", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 4; i++)
                    if (!c.DeckZone.IsFull)
                        c.DeckZone.Add(Entity.FromCard(c, Cards.FromId("TTN_083t"),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }));

            // Wisdom of Norgannon: Draw 2 cards. Costs (1) less for each different spell school you've cast this game.
            Reg(97132, "TTN_085", card =>
            {
                card.Power = new Power { PowerTask = new DrawTask(2) };
                card.Power.Aura = new AdaptiveCostEffect(p => -SchoolsCast(p.Controller));
            });

            // Absorbent Parasite: Magnetic, Rush (data).
            Plain(97380, "TTN_087");

            // Starstrung Bow: cost reduction not modelled -> body only.
            Plain(97404, "TTN_088");

            // Prison of Yogg-Saron: Location. Choose a character. Cast 4 random spells (targets chosen randomly).
            Reg(97406, "TTN_090", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.Character,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 4; i++)
                            new CastRandomSpellTask().Process(g, c, s, null, new TaskStack());
                    })
                }
            });

            // Aggramar, the Avenger: Titan. Battlecry: Equip a 3/3 Taeshalach. (Titan abilities not modelled.)
            P(97495, "TTN_092", new CustomTask((g, c, s, t, stack) =>
            {
                var weapon = (Weapon)Entity.FromCard(c, Cards.FromId("TTN_092t"),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                c.Hero.AddWeapon(weapon);
            }));

            // Aqua Archivist: Battlecry: The next Elemental you play costs (2) less (approx: an Elemental in hand).
            P(102040, "TTN_095", new CustomTask((g, c, s, t, stack) =>
            {
                var elems = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.ELEMENTAL)).ToArray();
                if (elems.Length > 0) CostRules.AddModifier((Playable)Pick(g, elems), EffectOperator.SUB, 2);
            }));

            // ==================== Mage ====================

            // Sif: Spell Damage +1, improved by each spell school you've cast this game.
            Reg(96875, "TTN_071", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.SPELLPOWER, EffectOperator.ADD, p => SchoolsCast(p.Controller))
            });

            // Norgannon: Titan. Body only.
            Plain(96903, "TTN_075");

            // Chill-o-matic: Magnetic. Freeze rider dropped -> body only.
            Plain(97005, "TTN_077");

            // Unchained Gladiator: Battlecry: Draw a card. Repeat for each Elemental you played last turn.
            P(98097, "TTN_475", new CustomTask((g, c, s, t, stack) =>
            {
                int draws = 1 + Math.Max(0, c.NumElementalsPlayedLastTurn);
                for (int i = 0; i < draws; i++)
                    if (!c.HandZone.IsFull) Generic.Draw(c);
            }));

            // Discovery of Magic: Discover a spell (school filter not enforced).
            P(98111, "TTN_476", new DiscoverTask(CardType.SPELL));

            // Molten Rune: Deal $3 damage. Get a random spell.
            TE(98123, "TTN_477", ComplexTask.Create(
                    new DamageTask(3, EntityType.TARGET, true),
                    new CustomTask((g, c, s, t, stack) =>
                        GiveRandom(g, c, s, x => x.Type == CardType.SPELL))),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);

            // Inquisitive Creation: Battlecry: Deal @ damage to all enemy minions (improved by each spell school cast).
            P(98136, "TTN_478", new CustomTask((g, c, s, t, stack) =>
            {
                int dmg = Math.Max(1, SchoolsCast(c));
                foreach (var m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    Generic.DamageCharFunc((IPlayable)s, m, dmg, true);
                g.DeathProcessingAndAuraUpdate();
            }));

            // Elemental Inspiration: For each spell school cast this game, summon a 4/5 Vortex with a random Bonus Effect.
            P(98212, "TTN_480", new CustomTask((g, c, s, t, stack) =>
            {
                int schools = SchoolsCast(c);
                for (int i = 0; i < schools && !c.BoardZone.IsFull; i++)
                {
                    var vortex = (Minion)Entity.FromCard(c, Cards.FromId("TTN_480t"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, vortex, -1, s);
                    if (!vortex.IsDead) ApplyRandomBonusEffect(g, vortex);
                }
            }));

            // ==================== Hunter ====================

            // Titanforged Traps: Discover and cast a Secret.
            P(95967, "TTN_302", new DiscoverTask(CardType.SPELL,
                tagValueCriteria: (GameTag.SECRET, RelaSign.EQ, 1), choiceAction: ChoiceAction.CAST));

            // Bait and Switch: Secret rider not modelled -> marker only.
            Plain(101869, "TTN_504");

            // ==================== Shaman ====================

            // Lightning Reflexes: Discover a Nature spell.
            P(96077, "TTN_317", new DiscoverTask(CardType.SPELL,
                tagValueCriteria: (GameTag.SPELL_SCHOOL, RelaSign.EQ, NatureSchool)));

            // Turn the Tides: Give your hero +3 Attack this turn. Summon a 3/3 Elemental with Rush. Overload: (1).
            P(97671, "TTN_722", ComplexTask.Create(
                new AddEnchantmentTask(HeroAttack3OneTurn, EntityType.HERO),
                new SummonTask(Waveling)));

            // Tempest Hammer: After your hero attacks, deal 3 damage to the lowest Health enemy.
            Reg(97729, "TTN_725", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => DamageLowestEnemy(g, c, s, 3))
                }
            });

            // Thorignir Drake: Rush. Whelps rider not modelled -> body only.
            Plain(97738, "TTN_727");

            // Flash of Lightning: Draw a card. (Next-turn discount not modelled.)
            P(97354, "TTN_830", new DrawTask());

            // Crash of Thunder: Deal $3 damage to all enemies. (Cost reduction not modelled.)
            P(97355, "TTN_831", new DamageTask(3, EntityType.ENEMIES, true));

            // Disciple of Golganneth: At the end of your turn, reduce the Cost of a random Overload card in your hand by (1).
            Reg(97473, "TTN_833", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var overload = c.HandZone.OfType<IPlayable>().Where(p => p.Card.HasOverload).ToArray();
                        if (overload.Length > 0) CostRules.AddModifier((Playable)Pick(g, overload), EffectOperator.SUB, 1);
                    })
                }
            });

            // Thorim, Stormlord: Battlecry: Unlock your Overloaded Mana Crystals. Draw that many cards.
            P(97474, "TTN_835", new CustomTask((g, c, s, t, stack) =>
            {
                int n = c.OverloadLocked;
                c.OverloadLocked = 0;
                for (int i = 0; i < n; i++)
                    if (!c.HandZone.IsFull) Generic.Draw(c);
            }));

            // Champion of Storms: After you cast a Nature spell, summon a 4/2 Elemental.
            Reg(96933, "TTN_801", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Spell cast && cast.Card[GameTag.SPELL_SCHOOL] == NatureSchool
                            && !c.BoardZone.IsFull)
                            new SummonTask("TTN_801t1").Process(g, c, s, null, new TaskStack());
                    })
                }
            });

            // Golganneth, the Thunderer: Titan. Your first spell each turn costs (3) less. (Titan abilities not modelled.)
            Reg(96909, "TTN_800", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(3))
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

            // ==================== Warrior ====================

            // Khaz'goroth: Titan. Body only.
            Plain(96710, "TTN_415");

            // Minotauren: Rush. Damage-to-Armor rider not modelled -> body only.
            Plain(97678, "TTN_466");

            // Craftsman's Hammer: Whenever your hero attacks, gain 4 Armor.
            Reg(97680, "TTN_467", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new ArmorTask(4)
                }
            });

            // Steam Guardian: Battlecry: Draw a spell. Reduce the Cost of a random Fire spell in your hand by (1).
            P(97687, "TTN_468", new CustomTask((g, c, s, t, stack) =>
            {
                var spell = c.DeckZone.OfType<Spell>().FirstOrDefault();
                if (spell != null) Generic.DrawBlock(c, spell);
                var fire = c.HandZone.OfType<Spell>().Where(x => x.Card[GameTag.SPELL_SCHOOL] == FireSchool).ToArray();
                if (fire.Length > 0) CostRules.AddModifier((Playable)Pick(g, fire), EffectOperator.SUB, 1);
            }));

            // Stoneskin Armorer: Battlecry: If your Armor changed this turn, draw 2 cards (approx: if you have Armor).
            P(97697, "TTN_469", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.Hero.Armor > 0)
                {
                    if (!c.HandZone.IsFull) Generic.Draw(c);
                    if (!c.HandZone.IsFull) Generic.Draw(c);
                }
            }));

            // Trial by Fire: Summon five 1/1 Val'kyr with Rush.
            P(97700, "TTN_470", new SummonTask("TTN_470t", 5));

            // Furious Furnace: Magnetic; splash rider dropped -> body only.
            Plain(97739, "TTN_471");

            // Smelt: Give a random minion in your hand +3/+3. Lose 3 Armor to do it again.
            P(97052, "TTN_803", new CustomTask((g, c, s, t, stack) =>
            {
                SmeltOnce(g, c, s);
                if (c.Hero.Armor >= 3)
                {
                    c.Hero.Armor -= 3;
                    SmeltOnce(g, c, s);
                }
            }));

            // Odyn, Prime Designate: "rest of the game" rider dropped -> body only.
            Plain(97061, "TTN_811");

            // Bellowing Flames: Deal $5 damage to a minion.
            TE(98565, "TTN_753", new DamageTask(5, EntityType.TARGET, true),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // ==================== Priest ====================

            // Astral Automaton: dynamic stats dropped -> body only.
            Plain(96422, "TTN_401");

            // Aman'Thul: Titan. Body only.
            Plain(97103, "TTN_429");

            // Creation Protocol: Discover a copy of a minion in your deck.
            P(97261, "TTN_430", new CustomTask((g, c, s, t, stack) =>
            {
                var minions = c.DeckZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) return;
                GiveCard(g, c, s, Pick(g, minions).Card);
            }));

            // Shapeless Constellation: Battlecry: Transform into an 8/8 copy of a random minion in your hand (approx: buff to 8/8).
            P(97207, "TTN_441", new CustomTask((g, c, s, t, stack) =>
            {
                if (s is Minion self && !self.IsDead) { self.AttackDamage = 8; self.Health = 8; }
            }));

            // Ra-den: body only.
            Plain(98223, "TTN_481");

            // Student of the Stars: Deathrattle: Shuffle a copy of this into your deck with permanent +3/+3.
            Reg(98224, "TTN_482", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.DeckZone.IsFull) return;
                    var copy = Entity.FromCard(c, Cards.FromId("TTN_482"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_143e"), (IPlayable)s, copy);
                    c.DeckZone.Add(copy);
                })
            });

            // Serenity: Give all enemy minions -2 Attack. Destroy any with 0 Attack.
            P(98248, "TTN_483", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_483e"), (IPlayable)s, m);
                    if (!m.IsDead && m.AttackDamage <= 0) m.Destroy();
                }
                g.DeathProcessingAndAuraUpdate();
            }));

            // False Disciple: Battlecry: Discover a Legendary Priest minion from the past.
            P(98252, "TTN_484", new DiscoverTask(CardType.MINION, CardClass.PRIEST,
                tagValueCriteria: (GameTag.RARITY, RelaSign.EQ, (int)Rarity.LEGENDARY)));

            // The Stars Align: cost-transform rider dropped -> marker spell.
            P(98253, "TTN_485", new CustomTask((g, c, s, t, stack) => { }));

            // Grace of the Highfather: Restore #8 Health. Discover a card (overheal-cost filter not enforced).
            TE(98434, "TTN_745", ComplexTask.Create(
                    new HealTask(8, EntityType.TARGET),
                    new DiscoverTask(CardType.INVALID)),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);

            // ==================== Warlock ====================

            // Thornveil Tentacle: Lifesteal. Battlecry: Deal 2 damage to a random enemy minion.
            P(97397, "TTN_456", new CustomTask((g, c, s, t, stack) =>
            {
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (enemies.Length == 0) return;
                Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), 2, false);
                g.DeathProcessingAndAuraUpdate();
            }));

            // Mortal Eradication: Deal $5 damage randomly split among all enemy minions. Restore #2 Health to your hero for each killed.
            P(97530, "TTN_460", new CustomTask((g, c, s, t, stack) =>
            {
                int kills = 0;
                for (int i = 0; i < 5; i++)
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0) break;
                    var victim = Pick(g, enemies);
                    Generic.DamageCharFunc((IPlayable)s, victim, 1, false);
                    if (victim.IsDead) kills++;
                    g.DeathProcessingAndAuraUpdate();
                }
                if (kills > 0) new HealTask(kills * 2, EntityType.TARGET).Process(g, c, s, c.Hero, new TaskStack());
            }));

            // Imprisoned Horror: dynamic cost aura dropped -> body only.
            Plain(97614, "TTN_462");

            // Wing Welding: Discard your highest Cost card. Deal damage equal to its Cost to all minions.
            P(97619, "TTN_463", new CustomTask((g, c, s, t, stack) =>
            {
                var hand = c.HandZone.OfType<IPlayable>().ToArray();
                if (hand.Length == 0) return;
                var highest = hand.OrderByDescending(p => p.Card.Cost).First();
                int dmg = highest.Card.Cost;
                c.HandZone.Remove(highest);
                c.GraveyardZone.Add(highest);
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                    if (!m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, dmg, true);
                g.DeathProcessingAndAuraUpdate();
            }));

            // Forge of Wills: Location. Choose a friendly minion. Summon a Giant with its stats and Rush.
            Reg(97623, "TTN_465", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.Minion,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion src) || src.IsDead || c.BoardZone.IsFull) return;
                        int atk = src.AttackDamage, hp = src.Health;
                        var giant = (Minion)Entity.FromCard(c, Cards.FromId("TTN_465t"),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.SummonBlock(g, giant, -1, s);
                        if (giant.IsDead) return;
                        giant.AttackDamage = atk;
                        giant.Health = hp;
                        new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(giant);
                    })
                }
            });

            // Monstrous Form: Give a friendly minion +3/+3 until your next turn (modelled one-turn).
            TE(98278, "TTN_486", new AddEnchantmentTask("TTN_486e", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);

            // Loken, Jailer of Yogg-Saron: Battlecry: Discover a minion from your deck; summon a Tentacle with its stats and Taunt.
            P(98280, "TTN_487", new CustomTask((g, c, s, t, stack) =>
            {
                var minions = c.DeckZone.OfType<Minion>().ToArray();
                if (minions.Length == 0 || c.BoardZone.IsFull) return;
                var pick = Pick(g, minions);
                var tentacle = (Minion)Entity.FromCard(c, Cards.FromId("TTN_487t"),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, tentacle, -1, s);
                if (tentacle.IsDead) return;
                tentacle.AttackDamage = pick.Card.ATK;
                tentacle.Health = pick.Card.Health;
                new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(tentacle);
            }));

            // Disciple of Sargeras: Battlecry: Discard a spell to summon two 3/2 Imps.
            P(98394, "TTN_490", new CustomTask((g, c, s, t, stack) =>
            {
                var spell = c.HandZone.OfType<Spell>().FirstOrDefault();
                if (spell == null) return;
                c.HandZone.Remove(spell);
                c.GraveyardZone.Add(spell);
                for (int i = 0; i < 2; i++)
                    if (!c.BoardZone.IsFull) new SummonTask(Imp).Process(g, c, s, null, new TaskStack());
            }));

            // Sargeras, the Destroyer: Titan. Battlecry: Open a portal that summons two 3/2 Imps each turn.
            P(97702, "TTN_960", new SummonTask("TTN_960t"));

            // ==================== Druid ====================

            // Disciple of Eonar: "next Choose One combines" rider dropped -> body only.
            Plain(98328, "TTN_503");

            // Ancient of Growth: Choose One - Summon three 2/2 Treants; or Transform your Treants into 5/5 Ancients with Taunt.
            ChooseOneOptions.Overrides["TTN_926"] = new[] { "TTN_926a", "TTN_926b" };
            Reg(98017, "TTN_926", card => card.Power = new Power());

            // Conservator Nymph: Battlecry: Transform a friendly Treant into a 5/5 Ancient with Taunt (destroy + summon approximation).
            TE(98087, "TTN_927", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                var ancient = (Minion)Entity.FromCard(c, Cards.FromId(Ancient),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, ancient, -1, s);
                m.Destroy();
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);

            // Freya, Keeper of Nature: Choose One - Duplicate your hand; or Summon copies of all other friendly minions.
            ChooseOneOptions.Overrides["TTN_940"] = new[] { "TTN_940a", "TTN_940b" };
            Reg(97629, "TTN_940", card => card.Power = new Power());

            // Frost Lotus Seedling: Draw 1 card. Gain 5 Armor.
            P(97627, "TTN_930", ComplexTask.Create(new DrawTask(), new ArmorTask(5)));

            // Forest Seedlings: Summon two 1/1 Saplings.
            P(97584, "TTN_950", new SummonTask(Sapling, 2));

            // Embrace of Nature: Draw a Choose One card.
            P(97649, "TTN_951", new CustomTask((g, c, s, t, stack) =>
            {
                var pick = c.DeckZone.OfType<IPlayable>().FirstOrDefault(p => p.Card[GameTag.CHOOSE_ONE] == 1);
                if (pick != null) Generic.DrawBlock(c, pick);
            }));

            // Cultivation: Give your minions +2/+2.
            P(98265, "TTN_954", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_954e"), (IPlayable)s, m);
            }));

            // Lifebinder's Gift: Choose One - Get 2 random Nature spells; or Reduce the Cost of spells in your hand by (1).
            ChooseOneOptions.Overrides["TTN_955"] = new[] { "TTN_955A", "TTN_955B" };
            Reg(100093, "TTN_955", card => card.Power = new Power());

            // Eonar, the Life-Binder: Titan. Body only.
            Plain(96671, "TTN_903");

            // ==================== Death Knight ====================

            // Distressed Kvaldir: Deathrattle: Shuffle two random Plagues into your opponent's deck.
            Reg(97269, "TTN_450", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) => { for (int i = 0; i < 2; i++) ShuffleRandomPlague(g, c, s); }) });

            // Down with the Ship: Deal $3 damage. Shuffle two random Plagues into your opponent's deck.
            TE(97282, "TTN_454", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 3, true);
                g.DeathProcessingAndAuraUpdate();
                for (int i = 0; i < 2; i++) ShuffleRandomPlague(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);

            // Tomb Traitor: Battlecry: Destroy a Plague in your opponent's deck to deal 3 damage to all enemy minions.
            P(97394, "TTN_455", new CustomTask((g, c, s, t, stack) =>
            {
                var plague = c.Opponent.DeckZone.OfType<IPlayable>().FirstOrDefault(p => Plagues.Contains(p.Card.Id));
                if (plague == null) return;
                c.Opponent.DeckZone.Remove(plague);
                c.Opponent.GraveyardZone.Add(plague);
                foreach (var m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    Generic.DamageCharFunc((IPlayable)s, m, 3, false);
                g.DeathProcessingAndAuraUpdate();
            }));

            // Eulogizer: Battlecry: Spend 3 Corpses to deal 3 damage (to the enemy hero).
            P(97455, "TTN_457", new CustomTask((g, c, s, t, stack) =>
            {
                if (CorpseRules.Available(c) >= 3 && CorpseRules.TrySpend(c, 3))
                    Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 3, false);
            }));

            // Chained Guardian: dynamic cost aura dropped -> body only (Rush, Reborn from data).
            Plain(97467, "TTN_459");

            // Northern Navigation: Discover a spell from your deck; if Frost, Freeze a random enemy minion.
            P(98282, "TTN_735", new CustomTask((g, c, s, t, stack) =>
            {
                var spells = c.DeckZone.OfType<Spell>().ToArray();
                if (spells.Length == 0) return;
                var pick = Pick(g, spells);
                GiveCard(g, c, s, pick.Card);
                if (pick.Card[GameTag.SPELL_SCHOOL] == FrostSchool)
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length > 0) Pick(g, enemies).IsFrozen = true;
                }
            }));

            // Staff of the Primus: After your hero attacks, shuffle a random Plague into your opponent's deck.
            Reg(98283, "TTN_736", card => card.Power = new Power
                { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    { TriggerSource = TriggerSource.HERO, SingleTask = new CustomTask((g, c, s, t, stack) => ShuffleRandomPlague(g, c, s)) } });

            // The Primus: Titan. Body only.
            Plain(98285, "TTN_737");

            // Frozen Over: Both players draw 2 cards. (Cannot-play rider dropped.)
            P(98427, "TTN_744", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    if (!c.HandZone.IsFull) Generic.Draw(c);
                    if (!c.Opponent.HandZone.IsFull) Generic.Draw(c.Opponent);
                }
            }));

            // Helya: Battlecry: Shuffle all three Plagues into your opponent's deck.
            P(97683, "TTN_850", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (string id in Plagues)
                    if (!c.Opponent.DeckZone.IsFull)
                        c.Opponent.DeckZone.Add(Entity.FromCard(c.Opponent, Cards.FromId(id),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }));

            // ==================== Demon Hunter ====================

            // Crystalline Statue: Rush, Starts Dormant (Dormant from data). Awaken rider dropped.
            Plain(97475, "TTN_840");

            // Momentum: Give your hero +4 Attack this turn.
            P(97477, "TTN_841", new AddEnchantmentTask("TTN_841e1", EntityType.HERO));

            // Jotun, the Eternal: "rest of the game" rider dropped -> body only.
            Plain(97478, "TTN_842");

            // Eredar Deceptor: Whenever you draw a card, summon a 1/1 Demon with Rush.
            Reg(97479, "TTN_843", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!c.BoardZone.IsFull) new SummonTask("TTN_843t1").Process(g, c, s, null, new TaskStack());
                    })
                }
            });

            // Argunite Golem: Has +1 Attack for each card you've drawn this turn.
            Reg(97526, "TTN_844", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => p.Controller.NumCardsDrawnThisTurn)
            });

            // Runic Adornment: Discover a spell that costs (3) or less (cost filter not enforced; cast-when-drawn copies dropped).
            P(97527, "TTN_845", new DiscoverTask(CardType.SPELL));

            // Weight of the World: Draw 2 cards.
            P(98468, "TTN_865", new DrawTask(2));

            // Mythical Terror: Lifesteal. At the end of your turn, force all enemy minions to attack this.
            Reg(98469, "TTN_866", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        foreach (var e in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                        {
                            if (self.IsDead || self.Zone != c.BoardZone) break;
                            if (e.IsDead || e.Zone != c.Opponent.BoardZone) continue;
                            BlackTemple.BlackTempleCards.ForceAttack(g, e, self);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            });

            // Disciple of Argus: Deathrattle: Summon two 2/2 Elementals with Taunt.
            Reg(98330, "TTN_861", card => card.Power = new Power { DeathrattleTask = new SummonTask(ElementalTaunt, 2) });

            // Argus, the Emerald Star: Titan. Body only.
            Plain(98344, "TTN_862");

            // ==================== Paladin ====================

            // Noble Minibot: Magnetic. After this attacks, give a random minion in your hand +1/+1.
            Reg(98054, "TTN_852", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var hand = c.HandZone.OfType<Minion>().ToArray();
                        if (hand.Length > 0) Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_852e"), (IPlayable)s, Pick(g, hand));
                    })
                }
            });

            // Judge Unworthy: Set an enemy minion's Health to 1, then deal $1 damage to all enemies.
            TE(98055, "TTN_853", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead) m.Health = 1;
                foreach (var e in c.Opponent.BoardZone.Interactable.Where(x => !x.IsDead).Cast<ICharacter>()
                    .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray())
                    Generic.DamageCharFunc((IPlayable)s, e, 1, true);
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);

            // Inventor's Aura: Your Mechs cost (1) less. (Duration rider dropped -> marker.)
            P(98056, "TTN_854", new CustomTask((g, c, s, t, stack) => { }));

            // Tyr's Tears: Resurrect 3 different class minions and set their stats to 2/2.
            P(98626, "TTN_855t", new CustomTask((g, c, s, t, stack) =>
            {
                var pool = c.GraveyardZone.OfType<Minion>().Where(m => m.Card.Class == c.HeroClass)
                    .GroupBy(m => m.Card.Id).Select(gr => gr.First()).ToArray();
                foreach (var m in pool.OrderBy(_ => g.Random.Next()).Take(3).ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                    if (!copy.IsDead) { copy.AttackDamage = 2; copy.Health = 2; }
                }
            }));

            // Disciple of Amitus: At the end of your turn, summon a 2/2 Earthen (scaling rider dropped).
            Reg(98058, "TTN_856", card => card.Power = new Power
                { Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new SummonTask("TTN_900t") } });

            // Tyr: Battlecry: Resurrect a 2, 3, and 4-Attack minion from your class.
            P(98059, "TTN_857", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (int atk in new[] { 2, 3, 4 })
                {
                    if (c.BoardZone.IsFull) break;
                    var m = c.GraveyardZone.OfType<Minion>().FirstOrDefault(x => x.Card.Class == c.HeroClass && x.Card.ATK == atk);
                    if (m == null) continue;
                    var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                }
            }));

            // Amitus, the Peacekeeper: Titan. Body only (damage-cap aura not modelled).
            Plain(98061, "TTN_858");

            // X-21 Repairbot: Magnetize-return rider dropped -> body only.
            Plain(96910, "TTN_906");

            // Astral Serpent: At the end of your turn, if this didn't attack, draw 2 cards.
            Reg(100984, "TTN_907", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Minion m && !m.IsDead && m.NumAttacksThisTurn == 0)
                        {
                            if (!c.HandZone.IsFull) Generic.Draw(c);
                            if (!c.HandZone.IsFull) Generic.Draw(c);
                        }
                    })
                }
            });

            // Crusader Aura: aura rider dropped -> marker spell.
            P(96917, "TTN_908", new CustomTask((g, c, s, t, stack) => { }));

            // ==================== Rogue ====================

            // Stoneheart King (Paladin actual): Deathrattle: Summon a 2/2 Earthen (scaling rider dropped).
            Reg(95470, "TTN_900", card => card.Power = new Power { DeathrattleTask = new SummonTask("TTN_900t") });

            // From the Scrapheap: Get three 1/1 Magnetic Sparkbots with random Bonus Effects.
            P(97638, "TTN_719", new CustomTask((g, c, s, t, stack) =>
            {
                string[] bots = { "TTN_719t", "TTN_719t1", "TTN_719t2", "TTN_719t3", "TTN_719t4", "TTN_719t5", "TTN_719t6", "TTN_719t7" };
                for (int i = 0; i < 3; i++) GiveCard(g, c, s, Cards.FromId(bots[g.Random.Next(bots.Length)]));
            }));

            // V-07-TR-0N Prime: T1T4N wording. Body only.
            Plain(97642, "TTN_721");

            // Tram Operator: Battlecry: Draw a Mech. The next Mech you play costs (2) less.
            P(97682, "TTN_723", new CustomTask((g, c, s, t, stack) =>
            {
                var mech = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.MECHANICAL));
                if (mech != null) Generic.DrawBlock(c, mech);
                CostRules.AddNextCardRule(c, reduction: 2);
            }));

            // Tar Slick: Minions take double damage this turn (dropped). Deal $1 damage.
            P(97736, "TTN_726", new DamageTask(1, EntityType.ALLMINIONS, true));

            // Pit Stop: Discover a Mech from your deck. Give it +2/+1 (approx: a Mech in deck -> copy + buff).
            P(97825, "TTN_728", new CustomTask((g, c, s, t, stack) =>
            {
                var mechs = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.MECHANICAL)).ToArray();
                if (mechs.Length == 0) return;
                var copy = GiveCard(g, c, s, Pick(g, mechs).Card);
                if (copy != null) Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_728e1"), (IPlayable)s, copy);
            }));

            // Melted Maker: Forge rider dropped -> body only.
            Plain(97853, "TTN_729");

            // Lab Constructor: At the end of your turn, summon a copy of this.
            Reg(97915, "TTN_730", card => card.Power = new Power
                { Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new SummonTask("TTN_730t") } });

            // Mimiron, the Mastermind: gadget rider dropped -> body only.
            Plain(97078, "TTN_920");

            // Coppertail Snoop: Magnetic. Whenever this attacks, get a Coin.
            Reg(97109, "TTN_921", card => card.Power = new Power
                { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.SELF, SingleTask = new AddCardTo(Coin, EntityType.HAND) } });

            // Gear Shift: Shuffle the two left-most cards in your hand into your deck. Draw 3 cards.
            P(97215, "TTN_922", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2 && c.HandZone.Count > 0; i++)
                {
                    var left = c.HandZone[0];
                    c.HandZone.Remove(left);
                    c.DeckZone.Add(left);
                }
                for (int i = 0; i < 3; i++)
                    if (!c.HandZone.IsFull && !c.DeckZone.IsEmpty) Generic.Draw(c);
            }));

            // SP-3Y3-D3R: Magnetic, Stealth for 1 turn (data).
            Plain(97318, "TTN_923");

            // Razorscale: cost floor rider dropped -> body only.
            Plain(97352, "TTN_924");

            // Kaja'mite Creation: Discover a spell from another class that costs (3) or less (cost filter not enforced).
            P(97640, "TTN_925", new DiscoverTask(CardType.SPELL, CardClass.ANOTHER_CLASS));

            // ==================== Neutral (continued) ====================

            // Containment Unit: Magnetic. Deathrattle: Summon a random 8-Cost minion.
            Reg(97569, "TTN_700", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 8, 1)) });

            // Ancient Totem: vanilla 0/3.
            Plain(97570, "TTN_710");

            // Saronite Tol'vir: Taunt. Whenever this is attacked, draw a card (approx: when this takes damage).
            Reg(97571, "TTN_711", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = SelfCondition.IsNotDead,
                    SingleTask = new DrawTask()
                }
            });

            // Sharp-Eyed Seeker: Battlecry: If there is a card in your deck that didn't start there, draw it (approx: draw a card).
            P(97572, "TTN_712", new CustomTask((g, c, s, t, stack) => { if (!c.HandZone.IsFull) Generic.Draw(c); }));

            // Angry Helhound: Rush. Has +4 Attack on your turn.
            Reg(97573, "TTN_713", card => card.Power = new Power
                { Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => p.Controller.Game.CurrentPlayer == p.Controller ? 4 : 0) });

            // Runefueled Golem: Battlecry: Discover a weapon from any class.
            P(97574, "TTN_714", new DiscoverTask(CardType.WEAPON));

            // Time-Lost Protodrake: Taunt. When you draw this, add a random Dragon to your hand.
            Reg(97575, "TTN_715", card => card.Power = new Power
                { TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                    GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.DRAGON))) });

            // Flame Behemoth: Battlecry: Get two random Magnetic Mechs. They cost (2) less.
            P(97593, "TTN_716", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var mech = GiveRandom(g, c, s, x => x.Type == CardType.MINION
                        && x.IsRace(Race.MECHANICAL) && x[GameTag.MAGNET] != 0);
                    if (mech != null) CostRules.AddModifier((Playable)mech, EffectOperator.SUB, 2);
                }
            }));

            // Starlight Whelp: Battlecry: Get a random card from your starting hand (rider dropped -> body only).
            Plain(97626, "TTN_718");

            // Ignis, the Eternal Flame: Forge rider dropped -> body only.
            Plain(98520, "TTN_751");

            // Hodir, Father of Giants: stat-setting rider dropped -> body only.
            Plain(98560, "TTN_752");

            // Ravenous Kraken: Battlecry: Destroy a friendly minion. Deathrattle: Summon a copy of it (approx: last friendly minion in graveyard).
            Reg(98680, "TTN_754", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var others = c.BoardZone.Interactable.Where(m => !m.IsDead && m != s).ToArray();
                    if (others.Length == 0) return;
                    Pick(g, others).Destroy();
                    g.DeathProcessingAndAuraUpdate();
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var last = c.GraveyardZone.OfType<Minion>().LastOrDefault();
                    if (last == null || c.BoardZone.IsFull) return;
                    var copy = (Minion)Entity.FromCard(c, last.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                })
            });

            // Fate Splitter: Deathrattle: Get a copy of the last card your opponent played.
            Reg(98104, "TTN_859", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var history = c.Opponent.PlayHistory;
                    if (history.Count == 0) return;
                    var last = history[history.Count - 1];
                    if (last.SourceCard != null) GiveCard(g, c, s, last.SourceCard);
                })
            });

            // Drone Deconstructor: Battlecry: Get a 1/1 Magnetic Sparkbot with a random Bonus Effect.
            P(98105, "TTN_860", new CustomTask((g, c, s, t, stack) =>
            {
                string[] bots = { "TTN_719t", "TTN_719t1", "TTN_719t2", "TTN_719t3", "TTN_719t4", "TTN_719t5", "TTN_719t6", "TTN_719t7" };
                GiveCard(g, c, s, Cards.FromId(bots[g.Random.Next(bots.Length)]));
            }));

            // Victorious Vrykul: After this attacks, get a 2/3 Val'kyr that costs (1).
            Reg(97053, "TTN_812", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var v = GiveCard(g, c, s, Cards.FromId("TTN_812t"));
                        if (v != null) CostRules.AddModifier((Playable)v, EffectOperator.SET, 1);
                    })
                }
            });

            // Trogg Exile: Rush. Battlecry: Deal 4 damage to your hero.
            P(97358, "TTN_832", new DamageTask(4, EntityType.HERO));

            // ==================== Remaining collectibles (placement consolidated) ====================

            // Kologarn: Rush. Steal-on-attack rider dropped -> body only.
            Plain(100929, "TTN_330");

            // XB-488 Disposalbot: Battlecry: Deal 5 damage randomly split among all enemy minions.
            P(97462, "TTN_458", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 5; i++)
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0) break;
                    Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), 1, false);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));

            // Flame Revenant: After you summon an Elemental, give it +1/+1.
            Reg(98143, "TTN_479", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion played && !played.IsDead && played.Card.IsRace(Race.ELEMENTAL))
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_479e"), (IPlayable)s, played);
                    })
                }
            });

            // Algalon the Observer: Battlecry: Replace your Hero Power with Algalon's Vision.
            P(97617, "TTN_717", new ReplaceHeroPower(Cards.FromId("TTN_717t")));

            // Storm Giant: Taunt. Forge rider dropped -> body only.
            Plain(97726, "TTN_724");

            // Careless Mechanist: second-card-draw destroy rider dropped -> body only.
            Plain(98019, "TTN_731");

            // Invent-o-matic: Magnetize rider dropped -> body only.
            Plain(98023, "TTN_732");

            // Relentless Worg: Rush. After this attacks and kills a minion, restore this to full Health.
            Reg(98051, "TTN_733", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion victim && victim.IsDead
                            && s is Minion self && !self.IsDead)
                            self.Health = self.BaseHealth;
                    })
                }
            });

            // Mecha-Leaper: Magnetic. Deathrattle: Give a friendly Mech +2/+2 and this Deathrattle.
            Reg(98182, "TTN_734", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) => MechaLeaperDeathrattle(g, c, s)) });

            // Disguised K'thir: opponent-deck transform rider dropped -> body only.
            Plain(98389, "TTN_741");

            // Celestial Projectionist: Battlecry: Choose a friendly minion. Add a Temporary copy of it to your hand.
            TE(98403, "TTN_742", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                var copy = GiveCard(g, c, s, m.Card);
                if (copy != null) TemporaryRules.Make(copy);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);

            // Imposing Anubisath: Taunt, Can't attack (data).
            Plain(98029, "TTN_931");

            // Chaotic Consumption: Destroy a friendly minion to destroy an enemy minion.
            TE(98030, "TTN_932", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion enemy) || enemy.IsDead) return;
                var friendly = c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (friendly.Length == 0) return;
                Pick(g, friendly).Destroy();
                enemy.Destroy();
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
        }

        // ===================== helpers =====================

        private static int SchoolsCast(Controller c) =>
            c.Game.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == c.Id && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool != 0)
                .Select(f => f.SpellSchool).Distinct().Count();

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

        private static IPlayable GiveRandom(Game g, Controller c, IEntity source, Func<Card, bool> predicate)
        {
            if (c.HandZone.IsFull) return null;
            var pool = RandomCardTask.GetCardList(source, controller: c).Where(predicate).ToArray();
            if (pool.Length == 0) return null;
            return GiveCard(g, c, source, Pick(g, pool));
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

        private static void DamageLowestEnemy(Game g, Controller c, IEntity source, int amount)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead)
                .OrderBy(x => x.Health).ToArray();
            if (targets.Length == 0) return;
            Generic.DamageCharFunc((IPlayable)source, targets[0], amount, false);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void ApplyRandomBonusEffect(Game g, Minion target)
        {
            if (target == null || target.IsDead) return;
            g.OnRandomHappened(true);
            var tag = new[] { GameTag.DIVINE_SHIELD, GameTag.TAUNT, GameTag.RUSH, GameTag.WINDFURY,
                GameTag.POISONOUS, GameTag.LIFESTEAL, GameTag.REBORN }[g.Random.Next(7)];
            new Effect(tag, EffectOperator.SET, 1).ApplyTo(target);
        }

        private static void SmeltOnce(Game g, Controller c, IEntity source)
        {
            var minions = c.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_803e"), (IPlayable)source, Pick(g, minions));
        }

        private static void ShuffleRandomPlague(Game g, Controller c, IEntity source)
        {
            if (c.Opponent.DeckZone.IsFull) return;
            string id = Plagues[g.Random.Next(Plagues.Length)];
            c.Opponent.DeckZone.Add(Entity.FromCard(c.Opponent, Cards.FromId(id),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id }));
        }

        private static void MechaLeaperDeathrattle(Game g, Controller c, IEntity source)
        {
            var mechs = c.BoardZone.Interactable.Where(m => !m.IsDead && m.Card.IsRace(Race.MECHANICAL)).ToArray();
            if (mechs.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_734e"), (IPlayable)source, Pick(g, mechs));
        }

        private static void AncientGrowth(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var treant in c.BoardZone.Interactable.Where(m => !m.IsDead && m.Card.Id == Treant).ToArray())
            {
                if (c.BoardZone.IsFull) break;
                var ancient = (Minion)Entity.FromCard(c, Cards.FromId(Ancient),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, ancient, -1, s);
                treant.Destroy();
            }
            g.DeathProcessingAndAuraUpdate();
        }

        private static void DuplicateHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var card in c.HandZone.ToArray())
            {
                if (c.HandZone.IsFull) break;
                GiveCard(g, c, s, card.Card);
            }
        }

        private static void SummonFriendlyCopies(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s).ToArray())
            {
                if (c.BoardZone.IsFull) break;
                var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
            }
        }

        private static void MakeCastWhenDrawn(Card card, Action<Game, Controller, IEntity> effect)
        {
            card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => effect(g, c, s)),
                TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                {
                    effect(g, c, s);
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                    if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                })
            };
        }

        private static void BloodPlague(Game g, Controller c, IEntity s)
        {
            c.Hero.TakeDamage(c.Hero, 2, fatigue: true);
            if (c.Opponent.Hero.Health > 0)
                new HealTask(2, EntityType.TARGET).Process(g, c, s, c.Opponent.Hero, new TaskStack());
        }

        private static void SimplePlague(Game g, Controller c, IEntity s)
        {
            c.Hero.TakeDamage(c.Hero, 2, fatigue: true);
        }
    }
}
