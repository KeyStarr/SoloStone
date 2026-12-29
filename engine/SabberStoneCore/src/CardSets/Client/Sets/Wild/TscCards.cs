using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Voyage to the Sunken City (TSC, set 1658) Wild cards. The 122 collectibles scripted here are the TSC cards that are
    /// not part of the Standard (violet-hold) corpus: the set's named Standard legendaries (Colaque, Gaia, The Leviathan,
    /// Bubblebot, Blackwater Behemoth, Xhilag, Glugg, Miracle Growth, Nellie, Crabatoa, Hydralodon, Gigafin, Sir Finley)
    /// are registered elsewhere and deliberately absent here.
    ///
    /// Approximations recorded per card where the engine has no first-class support:
    ///  - Blademaster Okani's "secretly choose to Counter" flow is inert: the engine has no generic counter subsystem a
    ///    non-Secret minion can hook, so the choice is registered but not modelled.
    ///  - "Choose a second target" / "choose an Ancient Relic" / "plunder the enemy" resolve as random picks rather than
    ///    prompts (Barbed Nets, Queen Azshara, Pirate Admiral Hooktusk).
    ///  - TSC_070 Harpoon Gun Dredges automatically (a hero-attack trigger cannot suspend a choice), taking the bottom card.
    ///  - Dozing Kelpkeeper awakens after the controller has spent 5 Mana on spells this game (its dormant-scoped counter is
    ///    approximated by the game-wide spell payments).
    ///  - Urchin Spines composes the shared spell-Poisonous hook (Professor Slate) with a this-turn controller flag.
    ///  - Abyssal Curse escalates by a controller-private counter and persists in the opponent's hand; the printed
    ///    "turns remaining" countdown and Za'qul's healing are honoured approximately.
    /// </summary>
    internal static class TscCards
    {
        private const string Piranha = "TSC_638t";
        private const string MurlocScout = "EX1_506a";

        // Private controller tag used by Urchin Spines / Abyssal Curse; >= 1000 stays out of native packets.
        private const GameTag SpellPoisonousTurn = (GameTag)31300;
        private const GameTag CurseLevel = (GameTag)31301;
        private const GameTag CursePaid = (GameTag)31302;
        private const GameTag AwakenSpellMana = (GameTag)31303;

        internal static readonly string[] CollectibleIds =
        {
            "TSC_001", "TSC_002", "TSC_006", "TSC_007", "TSC_013", "TSC_017", "TSC_020", "TSC_023",
            "TSC_032", "TSC_034", "TSC_039", "TSC_052", "TSC_053", "TSC_054", "TSC_055", "TSC_056",
            "TSC_057", "TSC_058", "TSC_060", "TSC_061", "TSC_064", "TSC_065", "TSC_067", "TSC_069",
            "TSC_070", "TSC_071", "TSC_072", "TSC_073", "TSC_074", "TSC_076", "TSC_079", "TSC_083",
            "TSC_085", "TSC_086", "TSC_087", "TSC_209", "TSC_210", "TSC_211", "TSC_212", "TSC_213",
            "TSC_215", "TSC_217", "TSC_218", "TSC_608", "TSC_609", "TSC_610", "TSC_614", "TSC_620",
            "TSC_630", "TSC_631", "TSC_632", "TSC_633", "TSC_635", "TSC_637", "TSC_638", "TSC_640",
            "TSC_641", "TSC_642", "TSC_643", "TSC_644", "TSC_645", "TSC_646", "TSC_647", "TSC_648",
            "TSC_649", "TSC_650", "TSC_651", "TSC_652", "TSC_653", "TSC_654", "TSC_657", "TSC_658",
            "TSC_659", "TSC_702", "TSC_753", "TSC_772", "TSC_775", "TSC_776", "TSC_823", "TSC_826",
            "TSC_827", "TSC_828", "TSC_829", "TSC_909", "TSC_911", "TSC_912", "TSC_913", "TSC_915",
            "TSC_916", "TSC_917", "TSC_919", "TSC_922", "TSC_923", "TSC_924", "TSC_925", "TSC_926",
            "TSC_927", "TSC_928", "TSC_929", "TSC_932", "TSC_933", "TSC_934", "TSC_935", "TSC_936",
            "TSC_938", "TSC_939", "TSC_940", "TSC_941", "TSC_942", "TSC_943", "TSC_944", "TSC_945",
            "TSC_946", "TSC_947", "TSC_948", "TSC_952", "TSC_955", "TSC_956", "TSC_957", "TSC_959",
            "TSC_960", "TSC_963"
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

            void Enchant(Card card, params IEffect[] effects) =>
                card.Power = new Power { Enchant = new Enchant(effects) };

            void OneTurnEnchant(Card card, IEffect effect) =>
                card.Power = new Power { Enchant = new Enchant(effect) { IsOneTurnEffect = true } };

            // ===================== Enchantments and tokens =====================
            Register(78101, "TSC_006e2", card => OneTurnEnchant(card, Effects.Attack_N(2)));
            Register(73789, "TSC_020e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetCost(0)) { UseScriptTag = true } });
            Register(78674, "TSC_039te", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(72597, "TSC_052t", card => card.Power = new Power());
            Register(78120, "TSC_055e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(77864, "TSC_061e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(4), Effects.Health_N(4),
                    new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1))
            });
            Register(74883, "TSC_071e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Create(
                        new PlayTask(PlayType.SPELL, EntityType.EVENT_TARGET),
                        RemoveEnchantmentTask.Task)
                }
            });
            Register(74882, "TSC_071e2", card => card.Power = new Power());
            Register(80795, "TSC_083e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetAttack(0), Effects.SetMaxHealth(0)) { UseScriptTag = true } });
            Register(77212, "TSC_086e", card => Enchant(card, Effects.Attack_N(2)));
            Register(73776, "TSC_213e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(73907, "TSC_215e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(2)));
            Register(73722, "TSC_217e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(71969, "TSC_614e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(80796, "TSC_632e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(72552, "TSC_638e", card => Enchant(card, Effects.Attack_N(1)));
            Register(80169, "TSC_638t", PiranhaSwarmer);
            Register(80170, "TSC_638t2", PiranhaSwarmer);
            Register(80171, "TSC_638t3", PiranhaSwarmer);
            Register(80172, "TSC_638t4", PiranhaSwarmer);

            // Ancient Relics (Queen Azshara).
            Register(73732, "TSC_641ta", card => card.Power = new Power()); // Ring of Tides (transform gimmick not modelled)
            Register(73803, "TSC_641tae", card => card.Power = new Power());
            Register(73734, "TSC_641tb", card => card.Power = new Power { PowerTask = new CustomTask(AddColossalToHand) });
            Register(73735, "TSC_641tc", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(XalAtathStrike)
                }
            });
            Register(73736, "TSC_641td", card => card.Power = new Power { PowerTask = new CustomTask(TidestoneOfGolganneth) });
            Register(73731, "TSC_641tde", card => Enchant(card, Effects.ReduceCost(1)));

            Register(74957, "TSC_644t", card =>
            {
                card.Tags[GameTag.DIVINE_SHIELD] = 1;
                card.Power = new Power { PowerTask = new SummonCopyTask(EntityType.SOURCE) };
            });
            Register(72934, "TSC_646t", card => card.Power = new Power());
            Register(73579, "TSC_648t", card => card.Power = new Power());
            Register(89289, "TSC_649e2", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Rush, Effects.Windfury,
                    new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1))
            });
            Register(79736, "TSC_651e", card => OneTurnEnchant(card, Effects.Attack_N(4)));
            Register(73717, "TSC_657e", card => card.Power = new Power());
            Register(80051, "TSC_753e", card => card.Power = new Power());

            // Casts When Drawn tokens.
            Register(72112, "TSC_912t", card => card.Power = new Power
            {
                PowerTask = new SummonTask("TSC_912t2", 2),
                TopdeckTask = ComplexTask.DrawAfter(new SummonTask("TSC_912t2", 2))
            });
            Register(72118, "TSC_912t2", card => card.Power = new Power());
            Register(72579, "TSC_912t3", card => card.Power = new Power());
            Register(77211, "TSC_772t", card => card.Power = new Power
            {
                PowerTask = new CustomTask(AddSchoolSpellsToHand),
                TopdeckTask = ComplexTask.DrawAfter(new CustomTask(AddSchoolSpellsToHand))
            });
            Register(77378, "TSC_775t", card => card.Power = new Power
            {
                PowerTask = new CustomTask(SunkenRitual),
                TopdeckTask = ComplexTask.DrawAfter(new CustomTask(SunkenRitual))
            });
            Register(72337, "TSC_927t", card => card.Power = new Power
            {
                PowerTask = new CustomTask(SunkenGardens),
                TopdeckTask = ComplexTask.DrawAfter(new CustomTask(SunkenGardens))
            });
            Register(77017, "TSC_776t", card => card.Power = new Power { PowerTask = new CustomTask(AddMechsToHand) });

            // Normal Sunken cards.
            Register(78672, "TSC_039t", card => card.Power = new Power { PowerTask = new CustomTask(BuffOtherMurlocs) });
            Register(75064, "TSC_057t", card =>
            {
                card.Tags[GameTag.CHARGE] = 1;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                            if (enemies.Length == 0) return;
                            g.OnRandomHappened(true);
                            Generic.DamageCharFunc((IPlayable)s, enemies[g.Random.Next(enemies.Length)], 5, false);
                        })
                    }
                };
            });
            Register(72114, "TSC_913t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new DamageTask(2, EntityType.OP_MINIONS)
                }
            });
            Register(87697, "TSC_917t", card => card.Power = new Power());
            Register(72213, "TSC_919t", card =>
            {
                card.Tags[GameTag.DIVINE_SHIELD] = 1;
                card.Tags[GameTag.TAUNT] = 1;
                card.Tags[(GameTag)685] = 1; // LIFESTEAL
                card.Power = new Power();
            });
            Register(78159, "TSC_945t", card =>
            {
                card.Tags[GameTag.RUSH] = 1;
                card.Power = new Power { DeathrattleTask = new CustomTask(DrawBeastFromDeck) };
            });
            Register(72532, "TSC_932t", card => card.Power = new Power());
            Register(73733, "TSC_925t", card => card.Power = new Power());
            Register(74675, "TSC_941t", card => card.Power = new Power());
            Register(86800, "TSC_947t", card => card.Power = new Power());

            Register(72599, "TSC_922e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(1)));
            Register(73825, "TSC_923e", card => card.Power = new Power
                { Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)) });
            Register(74878, "TSC_946e", card => card.Power = new Power());
            Register(74877, "TSC_946e2", card => card.Power = new Power());
            Register(75465, "TSC_927e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(72887, "TSC_928e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(77245, "TSC_929t", card => card.Power = new Power()); // alternate secret print (summon two copies)
            Register(74747, "TSC_940e2", card => Enchant(card, Effects.ReduceCost(3)));
            Register(72593, "TSC_942e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(72595, "TSC_943e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(74893, "TSC_944e", card => Enchant(card, Effects.SetCost(5)));
            Register(74880, "TSC_947e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(73444, "TSC_957e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(89022, "TSC_959e", card => card.Power = new Power());
            Register(89023, "TSC_959e2", card => card.Power = new Power());
            Register(75175, "TSC_827e", card => OneTurnEnchant(card, Effects.Attack_N(1)));
            Register(71918, "TSC_823e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(80119, "TSC_702e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetMaxHealth(0)) { UseScriptTag = true } });
            Register(74927, "TSC_955t", AbyssalCurse);
            Register(77381, "TSC_934t", card => card.Power = new Power());
            Register(77503, "TSC_934t2", card => card.Power = new Power());
            Register(77504, "TSC_934t3", card => card.Power = new Power());

            // ===================== NEUTRAL =====================
            // Naval Mine: Deathrattle deal 4 to the enemy hero.
            Register(71688, "TSC_001", card => card.Power = new Power
                { DeathrattleTask = new DamageTask(4, EntityType.OP_HERO) });

            // Pufferfist: After your hero attacks, deal 1 to all enemies.
            Register(71690, "TSC_002", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new DamageTask(1, EntityType.ENEMIES)
                }
            });

            // Gangplank Diver / Slimescale Diver / Pelican Diver: Dormant one turn (keywords from data).
            Register(71695, "TSC_007", card => card.Dormant = new DormantDefinition(1, null));
            Register(71729, "TSC_013", card => card.Dormant = new DormantDefinition(1, null));
            Register(72938, "TSC_647", card => card.Dormant = new DormantDefinition(1, null));

            // Baba Naga: Battlecry: if you've cast a spell while holding this, deal 3 damage.
            Register(71701, "TSC_017", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!HoldingCast((IPlayable)s)) return;
                        if (t is ICharacter target && !target.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, target, 3, false);
                    })
                };
            });

            // Barbaric Sorceress: Taunt. Battlecry: swap the Cost of a random spell in each hand.
            Register(71705, "TSC_020", card => card.Power = new Power
            { PowerTask = new CustomTask(SwapRandomSpellCosts) });

            // Blademaster Okani: counter choice not modelled (see class note).
            Register(72007, "TSC_032", card => card.Power = new Power());

            // Gorloc Ravager: Battlecry: Draw 3 Murlocs.
            Register(72021, "TSC_034", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => DrawByRace(c, Race.MURLOC, 3)) });

            // Azsharan Scavenger: Battlecry: put a Sunken Scavenger on the bottom of your deck.
            Register(72254, "TSC_039", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_039t", s)) });

            // School Teacher: Battlecry: add a 1/1 Nagaling; Discover a spell that costs (3) or less.
            Register(72598, "TSC_052", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new AddCardTo("TSC_052t", EntityType.HAND),
                    new DiscoverTask(CardType.SPELL, tagValueCriteria: (GameTag.COST, RelaSign.LEQ, 3)))
            });

            // Rainbow Glowscale: Spell Damage +1 (from data).
            Register(72648, "TSC_053", card => card.Power = new Power());

            // Slithering Deathscale: Battlecry: if you've cast three spells while holding this, deal 3 to all enemies.
            Register(73792, "TSC_064", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (WindowCasts((IPlayable)s) >= 3)
                        new DamageTask(3, EntityType.ENEMIES).Process(g, c, s, null, new TaskStack());
                })
            });

            // Helmet Hermit: Can't attack.
            Register(73799, "TSC_065", card =>
            {
                card.Tags[GameTag.CANT_ATTACK] = 1;
                card.Power = new Power();
            });

            // Ambassador Faelin: Battlecry: Put 3 Colossal minions on the bottom of your deck.
            Register(74907, "TSC_067", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => PutColossalOnBottom(g, c, s, 3)) });

            // Amalgam of the Deep: Battlecry: choose a friendly minion; Discover a minion of the same type.
            Register(73906, "TSC_069", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion minion) || minion.IsDead) return;
                        var race = minion.Card.Races.FirstOrDefault();
                        if (race == Race.INVALID)
                            new DiscoverTask(CardType.MINION).Process(g, c, s, null, new TaskStack());
                        else
                            new DiscoverTask(CardType.MINION,
                                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)race)).Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Conch's Call: Draw a Naga and a spell.
            Register(74884, "TSC_072", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => { DrawByRace(c, Race.NAGA, 1); DrawFirst(c, p => p is Spell); }) });

            // Immortalized in Stone: Summon a 4/8, 2/4, and 1/2 Elemental with Taunt (tokens registered as Standard).
            Register(80112, "TSC_076", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new SummonTask("TSC_076t3"), new SummonTask("TSC_076t2"), new SummonTask("TSC_076t"))
            });

            // Commander Sivara: Battlecry: if you've cast three spells while holding this, add those spells back.
            Register(77609, "TSC_087", card => card.Power = new Power
            { PowerTask = new CustomTask(AddWindowSpellsToHand) });

            // Whirlpool: Destroy all minions and all copies of them (wherever they are).
            Register(72481, "TSC_209", card => card.Power = new Power { PowerTask = new CustomTask(Whirlpool) });

            // Illuminate: Dredge. If it's a spell, reduce its Cost by (3).
            Register(72482, "TSC_210", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/TSC_210/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen is Spell) ReduceCostEffect(chosen, 3);
                    }))
            });

            // Whispers of the Deep: Silence a friendly minion, then deal damage equal to its Attack randomly split among all enemy minions.
            Register(72483, "TSC_211", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        int attack = m.AttackDamage;
                        new SilenceTask(EntityType.TARGET).Process(g, c, s, m, new TaskStack());
                        if (attack > 0)
                            SplitHits.Inline(g, c, s, attack, ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 1), true);
                    })
                };
            });

            // Serpent Wig: Give a minion +1/+2. If you played a Naga while holding this, add a Serpent Wig to your hand.
            Register(72487, "TSC_215", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_215e"), (IPlayable)s, m);
                        if (PlayedNagaWhileHolding((IPlayable)s) && !c.HandZone.IsFull)
                            new AddCardTo("TSC_215", EntityType.HAND).Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Handmaiden: Battlecry: if you've cast three spells while holding this, draw 3.
            Register(72484, "TSC_212", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (WindowCasts((IPlayable)s) >= 3)
                        new DrawTask(count: 3).Process(g, c, s, null, new TaskStack());
                })
            });

            // Queensguard: Battlecry: gain +1/+1 for each spell cast this turn.
            Register(72485, "TSC_213", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int spells = g.HistoryFacts.Query.PlayerCastsThisTurn(c.Id).Count();
                    for (int i = 0; i < spells; i++)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_213e"), (IPlayable)s, (IPlayable)s);
                })
            });

            // Wayward Sage: Outcast: reduce Cost of left and right-most cards in hand by (1).
            Register(73721, "TSC_217", card => card.Power = new Power
            { PowerTask = new CustomTask(WaywardSage) });

            // Abyssal Depths: Draw your two lowest Cost minions.
            Register(71922, "TSC_608", card => card.Power = new Power { PowerTask = new CustomTask(DrawTwoCheapestMinions) });

            // Smothering Starfish: Battlecry: Silence ALL other minions.
            Register(72333, "TSC_926", card => card.Power = new Power
            { PowerTask = new SilenceTask(EntityType.ALLMINIONS_NOSOURCE) });

            // Selfish Shellfish: Deathrattle: your opponent draws 2 cards.
            Register(72504, "TSC_935", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, stack) => { Generic.Draw(c.Opponent); Generic.Draw(c.Opponent); }) });

            // Treasure Guard: Taunt (data). Deathrattle: Draw a card.
            Register(72583, "TSC_938", card => card.Power = new Power { DeathrattleTask = new DrawTask() });

            // Twin-fin Fin Twin: Rush (data). Battlecry: Summon a copy of this.
            Register(74652, "TSC_960", card => card.Power = new Power
            { PowerTask = new SummonCopyTask(EntityType.SOURCE) });

            // Filletfighter: Battlecry: Deal 1 damage.
            Register(74890, "TSC_963", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter target && !target.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, target, 1, false);
                    })
                };
            });

            // ===================== DEMON HUNTER =====================
            // Multi-Strike: Give your hero +2 Attack this turn; it may attack an additional enemy minion.
            Register(71694, "TSC_006", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new AddEnchantmentTask("TSC_006e2", EntityType.HERO),
                    ComplexTask.ExtraAttacksThisTurn(EntityType.HERO))
            });

            // Azsharan Defector: Rush (data). Deathrattle: put a Sunken Defector on the bottom of your deck.
            Register(72657, "TSC_057", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_057t", s)) });

            // Predation: Deal 2 damage. Costs (0) if you played a Naga while holding this.
            Register(72984, "TSC_058", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter target && !target.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, target, 2, true);
                    }),
                    Aura = new AdaptiveCostEffect(p => PlayedNagaWhileHolding(p) ? 2 : 0, EffectOperator.SUB)
                };
            });

            // Coilskar Commander: Taunt. Battlecry: if three spells while holding, summon two copies of this.
            Register(71921, "TSC_609", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (WindowCasts((IPlayable)s) < 3) return;
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                        new SummonCopyTask(EntityType.SOURCE).Process(g, c, s, t, stack);
                })
            });

            // Glaiveshark: Battlecry: if your hero attacked this turn, deal 2 to all enemies.
            Register(71919, "TSC_610", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (SelfCondition.HasMyHeroAttackedThisTurn.Eval((IPlayable)s))
                        new DamageTask(2, EntityType.ENEMIES).Process(g, c, s, null, new TaskStack());
                })
            });

            // Lady S'theno: Immune while attacking (data). After you cast a spell, attack the lowest Health enemy.
            Register(73723, "TSC_218", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                            .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                        if (targets.Length == 0) return;
                        var victim = targets.OrderBy(x => x.Health).First();
                        BlackTemple.BlackTempleCards.ForceAttack(g, self, victim);
                    })
                }
            });

            // ===================== HUNTER =====================
            // Barbed Nets: Deal 2 damage to an enemy. If you played a Naga while holding this, choose a second target.
            // Closest-correct: the second target is picked at random.
            Register(71709, "TSC_023", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter target && !target.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, target, 2, true);
                        if (!PlayedNagaWhileHolding((IPlayable)s)) return;
                        var second = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && m != t).Cast<ICharacter>()
                            .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                        if (second.Length == 0) return;
                        g.OnRandomHappened(true);
                        Generic.DamageCharFunc((IPlayable)s, second[g.Random.Next(second.Length)], 2, true);
                    })
                };
            });

            // Harpoon Gun: After your hero attacks, Dredge. If it's a Beast, reduce its Cost by (2).
            // A hero-attack trigger cannot suspend the Dredge choice, so this dredges automatically (bottom card).
            Register(74755, "TSC_070", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask(AutoDredgeBeast)
                }
            });

            // Twinbow Terrorcoil: Battlecry: if you've cast a spell while holding this, your next spell casts twice.
            Register(74881, "TSC_071", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!HoldingCast((IPlayable)s)) return;
                    var e = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("TSC_071e"));
                    e.Power.Trigger.Activate(e);
                })
            });

            // Raj Naz'jan: After you cast a spell, deal damage equal to its Cost to the enemy hero.
            Register(74886, "TSC_073", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int cost = (g.CurrentEventData?.EventSource as Spell)?.Cost ?? 0;
                        if (cost > 0) c.Opponent.Hero.TakeDamage((IPlayable)s, cost);
                    })
                }
            });

            // Kotori Lightblade: After you cast a Holy spell on this, cast it again on another friendly minion.
            Register(78113, "TSC_074", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.CAST_SPELL)
                {
                    TriggerSource = TriggerSource.FRIENDLY_SPELL_CASTED_ON_THE_OWNER,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(g.CurrentEventData?.EventSource is Spell original)) return;
                        if (original.Card[GameTag.SPELL_SCHOOL] != 5) return;
                        var others = c.BoardZone.Interactable.Where(m => m != s && !m.IsDead).ToArray();
                        if (others.Length == 0) return;
                        var copy = (Spell)Entity.FromCard(c, original.Card);
                        Generic.CastAutomaticSpell(c, g, copy, others[g.Random.Next(others.Length)], 0);
                    })
                }
            });

            // Radar Detector: Scan the bottom 5 cards; draw any Mechs found this way, then shuffle your deck.
            Register(76250, "TSC_079", card => card.Power = new Power { PowerTask = new CustomTask(RadarDetector) });

            // Azsharan Mooncatcher: Divine Shield (data). Battlecry: put a Sunken Mooncatcher on the bottom of your deck.
            Register(72926, "TSC_644", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_644t", s)) });

            // Azsharan Saber: Rush (data). Deathrattle: put a Sunken Saber on the bottom of your deck.
            Register(72896, "TSC_945", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_945t", s)) });

            // Urchin Spines: Your spells this turn are Poisonous.
            Register(72897, "TSC_946", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => c[SpellPoisonousTurn] = g.Turn) });

            // Naga's Pride: Summon two 2/2 Lionfish; if played a Naga while holding, give them +1/+1.
            Register(72928, "TSC_947", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    bool buff = PlayedNagaWhileHolding((IPlayable)s);
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                    {
                        var fish = (Minion)Entity.FromCard(c, Cards.FromId("TSC_947t"));
                        Generic.SummonBlock(g, fish, -1, s);
                        if (buff && fish.Zone == c.BoardZone)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_947e"), (IPlayable)s, fish);
                    }
                })
            });

            // Gifts of Azshara: Draw a card. If you played a Naga while holding this, do it again.
            Register(72929, "TSC_948", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.Draw(c);
                    if (PlayedNagaWhileHolding((IPlayable)s)) Generic.Draw(c);
                })
            });

            // ===================== MAGE =====================
            // Mecha-Shark: After you summon a Mech, deal 3 damage randomly split among all enemies.
            Register(72649, "TSC_054", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.MECHANICAL)),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                        SplitHits.Inline(g, c, s, 3, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), true))
                }
            });

            // Seafloor Gateway: Draw a Mech. Reduce the Cost of Mechs in your hand by (1).
            Register(72650, "TSC_055", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    DrawByRace(c, Race.MECHANICAL, 1);
                    foreach (var mech in c.HandZone.Where(p => p.Card.IsRace(Race.MECHANICAL)).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_055e"), (IPlayable)s, mech);
                })
            });

            // Volcanomancy: Choose a minion. When it dies, deal 3 damage to all other minions.
            Register(72651, "TSC_056", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        var mark = Enchantment.GetInstance(c, (IPlayable)s, m, Cards.FromId("TSC_056e"));
                        mark.Power.Trigger.Activate(mark);
                    })
                };
            });
            Register(78671, "TSC_056e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment owner)
                            new DamageTask(3, EntityType.ALLMINIONS_NOSOURCE).Process(g, c, owner.Creator, null, new TaskStack());
                    })
                }
            });

            // Commander Sivara already; here: Spitelash Siren.
            // Spitelash Siren: After you play a Naga / cast a spell, refresh two Mana Crystals (switch approximated).
            Register(71996, "TSC_620", card => card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.NAGA)),
                        SingleTask = new ManaCrystalFullTask(2)
                    },
                    new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new ManaCrystalFullTask(2)
                    })
            });

            // Trench Surveyor: Battlecry: Dredge. If it's a Mech, draw it.
            Register(72925, "TSC_642", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_642/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen != null && chosen.Card.IsRace(Race.MECHANICAL)) Generic.Draw(c, chosen);
                    }))
            });

            // Spellcoiler: Battlecry: if you've cast a spell while holding this, Discover a spell.
            Register(72924, "TSC_643", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (HoldingCast((IPlayable)s))
                        new DiscoverTask(CardType.SPELL).Process(g, c, s, null, new TaskStack());
                })
            });

            // Azsharan Sweeper: Battlecry: put a Sunken Sweeper on the bottom of your deck.
            Register(77016, "TSC_776", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_776t", s)) });

            // ===================== PALADIN =====================
            // Shimmering Sunfish: Battlecry: if you're holding a Holy spell, gain Taunt and Divine Shield.
            Register(73431, "TSC_060", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.HandZone.Any(p => p is Spell sp && sp.Card[GameTag.SPELL_SCHOOL] == 5)) return;
                    new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo((IPlayable)s);
                    new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo((IPlayable)s);
                    s.Game.DeathProcessingAndAuraUpdate();
                })
            });

            // The Garden's Grace: Give a minion +4/+4 and Divine Shield. Costs (1) less per Mana spent on Holy spells.
            Register(73434, "TSC_061", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_061e"), (IPlayable)s, m);
                    }),
                    Aura = new AdaptiveCostEffect(p => HolySpellMana(p.Controller), EffectOperator.SUB)
                };
            });

            // Kotori already. Immortalized already. Radar already. Seafloor Savior:
            // Battlecry: Dredge. If it's a minion, give it this minion's Attack and Health.
            Register(77018, "TSC_083", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_083/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen is Minion && s is Minion self)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_083e"), (IPlayable)s, chosen,
                                self.AttackDamage, self.Health);
                    }))
            });

            // ===================== ROGUE =====================
            // Cutlass Courier: After your hero attacks, draw a Pirate.
            Register(77208, "TSC_085", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => DrawByRace(c, Race.PIRATE, 1))
                }
            });

            // Swordfish: Battlecry: Dredge. If it's a Pirate, give this weapon and the Pirate +2 Attack.
            Register(77210, "TSC_086", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_086/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen == null || !chosen.Card.IsRace(Race.PIRATE)) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_086e"), (IPlayable)s, chosen);
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_086e"), (IPlayable)s, (IPlayable)s);
                    }))
            });

            // Azsharan Vessel: Summon two 3/3 Pirates with Stealth. Put a Sunken Vessel on the bottom of your deck.
            Register(72111, "TSC_912", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new SummonTask("TSC_912t2", 2).Process(g, c, s, null, stack);
                    PutOnBottom(g, c, "TSC_912t", s);
                })
            });

            // Bootstrap Sunkeneer: Combo: Put an enemy minion on the bottom of your opponent's deck.
            Register(72480, "TSC_933", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_FOR_COMBO, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    ComboTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        var owner = m.Controller;
                        owner.BoardZone.Remove(m);
                        owner.DeckZone.Add(m, 0);
                    })
                };
            });

            // Swiftscale Trickster: Battlecry: your next spell this turn costs (0).
            Register(72533, "TSC_936", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    CostRules.AddNextCardRule(c, cardType: CardType.SPELL, setCost: 0, expiryTurn: g.Turn))
            });

            // Filletfighter handled. Blood in the Water:
            // Deal 3 damage to an enemy; summon a 5/5 Shark with Rush.
            Register(72473, "TSC_932", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter target && !target.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, target, 3, true);
                        if (!c.BoardZone.IsFull)
                            new SummonTask("TSC_932t").Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Pirate Admiral Hooktusk: Battlecry: if you've summoned 7 other Pirates this game, plunder the enemy!
            // Closest-correct: one plunder chosen at random.
            Register(72495, "TSC_934", card => card.Power = new Power
            { PowerTask = new CustomTask(PirateAdmiralHooktusk) });

            // ===================== SHAMAN =====================
            // Wrathspine Enchanter: Battlecry: Cast a copy of a Fire, Frost, and Nature spell in your hand (random targets).
            Register(72415, "TSC_630", card => card.Power = new Power { PowerTask = new CustomTask(WrathspineEnchanter) });

            // Schooling: Add three 1/1 Piranha Swarmers to your hand.
            Register(72416, "TSC_631", card => card.Power = new Power
            { PowerTask = new AddCardTo(Piranha, EntityType.HAND, 3) });

            // Click-Clocker: Divine Shield (data). Battlecry: give a random Mech in your hand +1/+1.
            Register(72417, "TSC_632", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var mechs = c.HandZone.Where(p => p.Card.IsRace(Race.MECHANICAL)).ToArray();
                    if (mechs.Length == 0) return;
                    g.OnRandomHappened(true);
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_632e"), (IPlayable)s, mechs[g.Random.Next(mechs.Length)]);
                })
            });

            // Piranha Poacher: At the end of your turn, add a 1/1 Piranha Swarmer to your hand.
            Register(72418, "TSC_633", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddCardTo(Piranha, EntityType.HAND)
                }
            });

            // Radiance of Azshara: Your Nature spells cost (1) less; after you cast a Frost spell, gain 3 Armor.
            // Fire Spell Damage +2 is not modelled (no per-school spell-damage channel).
            Register(72423, "TSC_635", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p is Spell sp && sp.Card[GameTag.SPELL_SCHOOL] == 3),
                        SingleTask = new ArmorTask(3)
                    },
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                    { Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 4) }
                };
            });

            // Scalding Geyser: Deal 2 damage. Dredge.
            Register(72508, "TSC_637", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new DecisionSpellTask("wild/TSC_637/v1",
                        DredgeRules.Choose(), DredgeRules.PutOnTop(),
                        new CustomTask((g, c, s, t, stack) =>
                        {
                            if (t is ICharacter target && !target.IsDead)
                                Generic.DamageCharFunc((IPlayable)s, target, 2, true);
                        }))
                };
            });

            // Piranha Swarmer: Rush (data). After you summon a Piranha Swarmer, gain +1 Attack.
            Register(72509, "TSC_638", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p is Minion m && m.Card.Name == "Piranha Swarmer"),
                    SingleTask = new AddEnchantmentTask("TSC_638e", EntityType.SOURCE)
                }
            });

            // Reefwalker: Battlecry and Deathrattle: Summon a 1/1 Piranha Swarmer.
            Register(72586, "TSC_640", card => card.Power = new Power
            {
                PowerTask = new SummonTask(Piranha),
                DeathrattleTask = new SummonTask(Piranha)
            });

            // Queen Azshara: Battlecry: if you've cast three spells while holding this, choose an Ancient Relic.
            // Closest-correct: a random Relic is added to hand.
            Register(72923, "TSC_641", card => card.Power = new Power
            { PowerTask = new CustomTask(QueenAzshara) });

            // Coral Keeper: Battlecry: summon a 3/3 Elemental for each spell school you've cast this game.
            Register(72973, "TSC_648", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => SummonCoralKeepers(g, c, s)) });

            // Bioluminescence: Give your minions Spell Damage +1.
            Register(72316, "TSC_923", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_923e"), (IPlayable)s, m);
                })
            });

            // Rock Bottom: Summon a 1/1 Murloc, then Dredge. If it's also a Murloc, summon one more.
            Register(72320, "TSC_925", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/TSC_925/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!c.BoardZone.IsFull) new SummonTask("TSC_925t").Process(g, c, s, null, new TaskStack());
                        var chosen = Chosen(g, stack);
                        if (chosen != null && chosen.Card.IsRace(Race.MURLOC) && !c.BoardZone.IsFull)
                            new SummonTask("TSC_925t").Process(g, c, s, null, new TaskStack());
                    }))
            });

            // Anchored Totem: After you summon a 1-Cost minion, give it +2/+1.
            Register(72314, "TSC_922", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p is Minion m && m.Cost == 1),
                    SingleTask = new AddEnchantmentTask("TSC_922e", EntityType.TARGET)
                }
            });

            // Azsharan Scroll: Discover a Fire, Frost or Nature spell. Put a Sunken Scroll on the bottom of your deck.
            Register(77209, "TSC_772", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c)
                        .Where(x => x[GameTag.SPELL_SCHOOL] is 2 or 3 or 4).ToArray();
                    if (pool.Length > 0)
                    {
                        g.OnRandomHappened(true);
                        int school = pool[g.Random.Next(pool.Length)][GameTag.SPELL_SCHOOL];
                        new DiscoverTask(CardType.SPELL,
                            tagValueCriteria: (GameTag.SPELL_SCHOOL, RelaSign.EQ, school))
                            .Process(g, c, s, null, new TaskStack());
                    }
                    PutOnBottom(g, c, "TSC_772t", s);
                })
            });

            // Azsharan Sentinels etc. handled below in Warrior/Neutral grouping; Azsharan Sentinel (Taunt + Deathrattle bottom).
            Register(72212, "TSC_919", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_919t", s)) });

            // ===================== WARLOCK =====================
            // Voidgill: Deathrattle: give all Murlocs in your hand +1/+1.
            Register(71924, "TSC_614", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.HandZone.Where(p => p.Card.IsRace(Race.MURLOC)).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_614e"), (IPlayable)s, m);
                })
            });

            // Abyssal Wave: Deal 4 damage to all minions. Give your opponent an Abyssal Curse.
            Register(72318, "TSC_924", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new DamageTask(4, EntityType.ALLMINIONS, true).Process(g, c, s, null, new TaskStack());
                    GiveOpponentCurse(g, c, s);
                })
            });

            // Bloodscent Vilefin: Battlecry: Dredge. If it's a Murloc, change its Cost to Health instead of Mana.
            Register(76926, "TSC_753", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_753/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack) as Playable;
                        if (chosen == null || !chosen.Card.IsRace(Race.MURLOC)) return;
                        var actor = Enchantment.GetInstance(c, (IPlayable)s, chosen, Cards.FromId("TSC_753e"));
                        CostRules.AddPaymentOverride(chosen, CostPaymentKind.Health, enchantmentId: actor.Id);
                    }))
            });

            // Sira'kess Cultist: Battlecry: give your opponent an Abyssal Curse.
            Register(73436, "TSC_955", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => GiveOpponentCurse(g, c, s)) });

            // Dragged Below: Deal 4 damage to a minion. Give your opponent an Abyssal Curse.
            Register(73442, "TSC_956", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, m, 4, true);
                        GiveOpponentCurse(g, c, s);
                    })
                };
            });

            // Chum Bucket: Give all Murlocs in your hand +1/+1. Repeat for each Murloc you control.
            Register(73443, "TSC_957", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int repeats = 1 + c.BoardZone.Interactable.Count(m => !m.IsDead && m.IsRace(Race.MURLOC));
                    for (int r = 0; r < repeats; r++)
                        foreach (var m in c.HandZone.Where(p => p.Card.IsRace(Race.MURLOC)).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_957e"), (IPlayable)s, m);
                })
            });

            // Za'qul: Battlecry: give your opponent an Abyssal Curse. (Healing passive handled in AbyssalCurse.)
            Register(73446, "TSC_959", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => GiveOpponentCurse(g, c, s)) });

            // ===================== WARRIOR =====================
            // Azsharan Trident (weapon): Deathrattle: put a Sunken Trident on the bottom of your deck.
            Register(72113, "TSC_913", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, stack) => PutOnBottom(g, c, "TSC_913t", s)) });

            // Bone Glaive (weapon): Battlecry: Dredge.
            Register(72117, "TSC_915", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_915/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop())
            });

            // Blackscale Brute: Taunt. Battlecry: if you have a weapon equipped, summon a 5/6 Naga with Rush.
            Register(72120, "TSC_917", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Hero.Weapon != null && !c.BoardZone.IsFull)
                        new SummonTask("TSC_917t").Process(g, c, s, null, new TaskStack());
                })
            });

            // Forged in Flame: Destroy your weapon, then draw cards equal to its Attack.
            Register(72587, "TSC_939", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var weapon = c.Hero.Weapon;
                    if (weapon == null) return;
                    int attack = weapon.AttackDamage;
                    weapon.Destroy();
                    for (int i = 0; i < attack; i++) Generic.Draw(c);
                })
            });

            // From the Depths: Reduce the Cost of the bottom five cards in your deck by (3), then Dredge.
            Register(72588, "TSC_940", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/TSC_940/v1",
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var card in c.DeckZone.Take(5).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_940e2"), (IPlayable)s, card);
                    }),
                    DredgeRules.Choose(), DredgeRules.PutOnTop())
            });

            // Guard the City: Gain 3 Armor. Summon a 2/3 Naga with Taunt.
            Register(72590, "TSC_941", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(new ArmorTask(3), new SummonTask("TSC_941t"))
            });

            // Obsidiansmith: Battlecry: Dredge. If it's a minion or a weapon, give it +1/+1.
            Register(72592, "TSC_942", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_942/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen != null && (chosen is Minion || chosen is Weapon))
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_942e"), (IPlayable)s, chosen);
                    }))
            });

            // Lady Ashvane: Battlecry: Give all weapons in your hand, deck, and battlefield +1/+1.
            Register(72594, "TSC_943", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var w in c.HandZone.OfType<Weapon>().Concat(c.DeckZone.OfType<Weapon>()).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_943e"), (IPlayable)s, w);
                    if (c.Hero.Weapon != null)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_943e"), (IPlayable)s, c.Hero.Weapon);
                })
            });

            // The Fires of Zin-Azshari: Replace your deck with minions that cost (5) or more. They cost (5).
            Register(72632, "TSC_944", card => card.Power = new Power { PowerTask = new CustomTask(FiresOfZinAzshari) });

            // Holy Maki Roll: Restore 2 Health. Repeatable this turn. (Echo.)
            Register(73424, "TSC_952", card =>
            {
                card.Tags[GameTag.NON_KEYWORD_ECHO] = 1;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = new HealTask(2, EntityType.TARGET) };
            });

            // ===================== DRUID =====================
            // Flipper Friends: Choose One (branches registered as Standard tokens TSC_650a/TSC_650d).
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["TSC_650"] = new[] { "TSC_650a", "TSC_650d" };
            Register(73462, "TSC_650", card => card.Power = new Power());

            // Seaweed Strike: Deal 4 damage to a minion. If you played a Naga while holding this, also give your hero +4 Attack this turn.
            Register(73464, "TSC_651", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.DamageCharFunc((IPlayable)s, m, 4, true);
                        if (PlayedNagaWhileHolding((IPlayable)s))
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_651e"), (IPlayable)s, c.Hero);
                    })
                };
            });

            // Green-Thumb Gardener: Battlecry: Refresh empty Mana Crystals equal to the Cost of the highest Cost spell in your hand.
            Register(73465, "TSC_652", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var spells = c.HandZone.Where(p => p is Spell).ToArray();
                    int cost = spells.Length == 0 ? 0 : spells.Max(p => p.Cost);
                    if (cost > 0) new ManaCrystalFullTask(cost).Process(g, c, s, t, stack);
                })
            });

            // Bottomfeeder: Deathrattle: Add a Bottomfeeder to the bottom of your deck with permanent +2/+2.
            Register(73466, "TSC_653", card => card.Power = new Power
            { DeathrattleTask = new CustomTask(BottomfeederDeathrattle) });

            // Aquatic Form: Dredge. If you have the Mana to play the card this turn, draw it.
            Register(73774, "TSC_654", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/TSC_654/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen != null && c.RemainingMana >= Math.Max(0, chosen.Cost)) Generic.Draw(c, chosen);
                    }))
            });

            // Dozing Kelpkeeper: Rush (data). Starts Dormant; awaken after 5 Mana worth of spells.
            Register(73712, "TSC_657", card =>
            {
                card.Dormant = new DormantDefinition(new SelfCondition(FiveSpellMana));
                card.Power = new Power();
            });

            // Hedra the Heretic: Battlecry: for each spell you've cast while holding this, summon a minion of that spell's Cost.
            Register(73713, "TSC_658", card => card.Power = new Power
            { PowerTask = new CustomTask(HedraTheHeretic) });

            // Trenchstalker: Battlecry: Attack three different random enemies.
            Register(74672, "TSC_659", card => card.Power = new Power
            { PowerTask = new CustomTask(Trenchstalker) });

            // Switcheroo: Draw 2 minions. Swap their Health.
            Register(80118, "TSC_702", card => card.Power = new Power { PowerTask = new CustomTask(Switcheroo) });

            // Azsharan Ritual: Silence a minion and summon a copy of it. Put a Sunken Ritual on the bottom of your deck.
            Register(77374, "TSC_775", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                        {
                            new SilenceTask(EntityType.TARGET).Process(g, c, s, m, new TaskStack());
                            if (!c.BoardZone.IsFull) Generic.Copy(c, (IPlayable)s, m, Zone.PLAY, preserveBoardMinionState: true);
                        }
                        PutOnBottom(g, c, "TSC_775t", s);
                    })
                };
            });

            // Azsharan Gardens: Give all minions in your hand +1/+1. Put a Sunken Gardens on the bottom of your deck.
            Register(72336, "TSC_927", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.HandZone.OfType<Minion>().ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_927e"), (IPlayable)s, m);
                    PutOnBottom(g, c, "TSC_927t", s);
                })
            });

            // Stormcoil etc handled below.
            // Tuskarrrr Trawler: Battlecry: Dredge.
            Register(72105, "TSC_909", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_909/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop())
            });

            // Excavation Specialist: Battlecry: Dredge. Reduce its Cost by (1).
            Register(72109, "TSC_911", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/TSC_911/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Chosen(g, stack);
                        if (chosen != null) ReduceCostEffect(chosen, 1);
                    }))
            });

            // Gone Fishin': Dredge. Combo: Draw a card.
            Register(72119, "TSC_916", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/TSC_916/v1",
                    DredgeRules.Choose(), DredgeRules.PutOnTop(),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.IsComboActive) Generic.Draw(c);
                    }))
            });

            // Rustbo... no. Azsharan Scroll already.
            // Murkwater Scribe: Battlecry: the next spell you play costs (1) less.
            Register(71917, "TSC_823", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    CostRules.AddNextCardRule(c, cardType: CardType.SPELL, reduction: 1))
            });

            // Crushclaw Enforcer: Battlecry: if you've cast a spell while holding this, draw a Naga.
            Register(71940, "TSC_826", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (HoldingCast((IPlayable)s)) DrawByRace(c, Race.NAGA, 1);
                })
            });

            // Vicious Slitherspear: After you cast a spell, gain +1 Attack until your next turn.
            Register(71944, "TSC_827", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddEnchantmentTask("TSC_827e", EntityType.SOURCE)
                }
            });

            // Priestess Valishj: Battlecry: Refresh an empty Mana Crystal for each spell you've cast this turn.
            Register(71945, "TSC_828", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int spells = g.HistoryFacts.Query.PlayerCastsThisTurn(c.Id).Count();
                    if (spells > 0) new ManaCrystalFullTask(spells).Process(g, c, s, t, stack);
                })
            });

            // Naga Giant: Costs (1) less for each Mana you've spent on spells this game.
            Register(71949, "TSC_829", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => ManaSpentOnSpells(p.Controller), EffectOperator.SUB)
            });

            // ===================== DRUID (continued) / remaining neutral & class =====================
            // Azsharan Sweeper handled. Azsharan Vessel handled. Azsharan Sentinel handled.
            // Bogbeam? no.

            // Azsharan Defector handled.

            // Stormcoil Mothership: Rush (data). Deathrattle: summon two random Mechs that cost (3) or less.
            Register(72931, "TSC_645", card => card.Power = new Power
            { DeathrattleTask = new CustomTask(StormcoilMothership) });

            // Seascout Operator: Battlecry: if you control a Mech, summon two 2/1 Mechafish.
            Register(72932, "TSC_646", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.Interactable.Any(m => !m.IsDead && m.IsRace(Race.MECHANICAL)))
                        new SummonTask("TSC_646t", 2).Process(g, c, s, null, new TaskStack());
                })
            });

            // Ini Stormcoil: Battlecry: choose a friendly Mech; summon a copy with Rush, Windfury, Divine Shield.
            Register(73068, "TSC_649", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion mech) || mech.IsDead || c.BoardZone.IsFull) return;
                        var copy = Generic.Copy(c, (IPlayable)s, mech, Zone.PLAY, preserveBoardMinionState: true);
                        if (copy != null)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_649e2"), (IPlayable)s, copy);
                    })
                };
            });

            // Wrathspine handled. Azsharan Scroll handled.

            // Security Automaton: After you summon a Mech, gain +1/+1.
            Register(72338, "TSC_928", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.MECHANICAL)),
                    SingleTask = new AddEnchantmentTask("TSC_928e", EntityType.SOURCE)
                }
            });

            // Emergency Maneuvers: Secret: when a friendly minion dies, summon a copy of it (Dormant delay approximated away).
            Register(72340, "TSC_929", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion dead && !c.BoardZone.IsFull)
                        {
                            var copy = (Minion)Entity.FromCard(c, dead.Card);
                            Generic.SummonBlock(g, copy, -1, s);
                        }
                    }))
                }
            });
            // Urchin Spines: compose the shared spell-Poisonous hook with a this-turn controller flag.
            var priorPoisonous = SabberStoneCore.CardSets.Client.WildEffectHooks.PoisonousSpells;
            SabberStoneCore.CardSets.Client.WildEffectHooks.PoisonousSpells = ctrl =>
                (priorPoisonous?.Invoke(ctrl) ?? false) || ctrl[SpellPoisonousTurn] == ctrl.Game.Turn;
        }

        private static int WindowCasts(IPlayable source)
        {
            var q = source.Game.HistoryFacts.Query;
            var window = q.Residence(source.Id, Zone.HAND);
            return q.Casts(window).Count(f => f.ControllerId == source.Controller.Id
                && f.CasterKind == HistoryCastKind.Player && f.Outcome == HistoryCastOutcome.Completed);
        }

        private static bool HoldingCast(IPlayable source) => WindowCasts(source) >= 1;

        private static bool PlayedNagaWhileHolding(IPlayable source)
        {
            var q = source.Game.HistoryFacts.Query;
            var window = q.Residence(source.Id, Zone.HAND);
            return q.Plays(window).Any(f => f.ControllerId == source.Controller.Id && f.DefinitionKnown
                && f.Definition.ReadDefinition().IsRace(Race.NAGA));
        }

        private static void PutOnBottom(Game g, Controller c, string id, IEntity source)
        {
            if (c.DeckZone.IsFull) return;
            var entity = Entity.FromCard(c, Cards.FromId(id));
            entity[GameTag.CREATOR] = source.Id;
            entity[GameTag.DISPLAYED_CREATOR] = source.Id;
            c.DeckZone.Add(entity, 0);
        }

        private static void PutColossalOnBottom(Game g, Controller c, IEntity source, int count)
        {
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c)
                .Where(card => ColossalRules.AppendagesFor(card.Id) != null).ToArray();
            if (pool.Length == 0)
                pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c).ToArray();
            for (int i = 0; i < count && !c.DeckZone.IsFull && pool.Length > 0; i++)
            {
                g.OnRandomHappened(true);
                var entity = Entity.FromCard(c, pool[g.Random.Next(pool.Length)]);
                entity[GameTag.CREATOR] = source.Id;
                entity[GameTag.DISPLAYED_CREATOR] = source.Id;
                c.DeckZone.Add(entity, 0);
            }
        }

        private static IPlayable Chosen(Game game, TaskStack stack)
        {
            IPlayable offer = stack?.Playables?.LastOrDefault();
            return offer != null && game.IdEntityDic.TryGetValue(offer[DiscoverRealRules.BoundEntity], out IPlayable chosen)
                ? chosen
                : null;
        }

        private static void ReduceCostEffect(IPlayable target, int n) =>
            new Effect(GameTag.COST, EffectOperator.SUB, n).ApplyTo(target);

        private static void DrawFirst(Controller c, Func<IPlayable, bool> predicate)
        {
            var pick = c.DeckZone.FirstOrDefault(predicate);
            if (pick != null) Generic.Draw(c, pick);
        }

        private static void DrawByRace(Controller c, Race race, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var pick = c.DeckZone.FirstOrDefault(p => p.Card.IsRace(race));
                if (pick == null) return;
                Generic.Draw(c, pick);
            }
        }

        private static int ManaSpentOnSpells(Controller c) =>
            c.Game.HistoryFacts.Query.Plays()
                .Where(p => p.ControllerId == c.Id && p.CardType == CardType.SPELL)
                .Sum(p => Math.Max(0, p.PaidCost));

        private static int HolySpellMana(Controller c)
        {
            var q = c.Game.HistoryFacts.Query;
            return q.Casts().Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool == 5)
                .Sum(f => f.DefinitionKnown ? Math.Max(0, f.Definition.ReadDefinition().Cost) : 0);
        }

        private static bool FiveSpellMana(IPlayable source) => ManaSpentOnSpells(source.Controller) >= 5;

        // ---- card effect bodies ----

        private static void PiranhaSwarmer(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.AFTER_SUMMON)
            {
                TriggerSource = TriggerSource.MINIONS,
                Condition = new SelfCondition(p => p is Minion m && m.Card.Name == "Piranha Swarmer"),
                SingleTask = new AddEnchantmentTask("TSC_638e", EntityType.SOURCE)
            }
        };

        private static void SwapRandomSpellCosts(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var mine = c.HandZone.Where(p => p is Spell).ToArray();
            var theirs = c.Opponent.HandZone.Where(p => p is Spell).ToArray();
            if (mine.Length == 0 || theirs.Length == 0) return;
            g.OnRandomHappened(true);
            var a = mine[g.Random.Next(mine.Length)];
            g.OnRandomHappened(true);
            var b = theirs[g.Random.Next(theirs.Length)];
            int ca = a.Cost, cb = b.Cost;
            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_020e"), (IPlayable)s, a, cb);
            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_020e"), (IPlayable)s, b, ca);
        }

        private static void AddColossalToHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                .Where(card => ColossalRules.AppendagesFor(card.Id) != null).ToArray();
            if (pool.Length == 0) return;
            g.OnRandomHappened(true);
            var entity = Entity.FromCard(c, pool[g.Random.Next(pool.Length)]);
            entity[GameTag.DISPLAYED_CREATOR] = s.Id;
            Generic.AddHandPhase(c, entity);
            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_641tde"), (IPlayable)s, entity);
        }

        private static void XalAtathStrike(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            c.Opponent.Hero.TakeDamage((IPlayable)s, 2);
            if (s is Weapon w && !w.ToBeDestroyed) w.Damage = w.Damage + 1;
        }

        private static void TidestoneOfGolganneth(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c).ToArray();
            if (pool.Length == 0) return;
            for (int i = 0; i < 5 && !c.DeckZone.IsFull; i++)
            {
                g.OnRandomHappened(true);
                var e = Entity.FromCard(c, pool[g.Random.Next(pool.Length)]);
                e[GameTag.CREATOR] = s.Id;
                e[GameTag.DISPLAYED_CREATOR] = s.Id;
                c.DeckZone.AddAtRandomPosition(e);
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_641tde"), (IPlayable)s, e);
            }
            Generic.Draw(c);
            Generic.Draw(c);
        }

        private static void AddSchoolSpellsToHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (int school in new[] { 2, 3, 4 }) // Fire, Frost, Nature
            {
                if (c.HandZone.IsFull) return;
                var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c)
                    .Where(card => card[GameTag.SPELL_SCHOOL] == school).ToArray();
                if (pool.Length == 0) continue;
                g.OnRandomHappened(true);
                var e = Entity.FromCard(c, pool[g.Random.Next(pool.Length)]);
                e[GameTag.DISPLAYED_CREATOR] = s.Id;
                Generic.AddHandPhase(c, e);
            }
        }

        private static void SunkenRitual(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var targets = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead).ToArray();
            if (targets.Length == 0) return;
            g.OnRandomHappened(true);
            var victim = targets[g.Random.Next(targets.Length)];
            var owner = victim.Controller;
            new SilenceTask(EntityType.TARGET).Process(g, c, s, victim, new TaskStack());
            for (int i = 0; i < 2 && !owner.BoardZone.IsFull; i++)
                Generic.Copy(owner, (IPlayable)s, victim, Zone.PLAY, preserveBoardMinionState: true);
        }

        private static void SunkenGardens(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>()).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_927e"), (IPlayable)s, m);
            foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_927e"), (IPlayable)s, m);
        }

        private static void AddMechsToHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.MECHANICAL, controller: c).ToArray();
            if (pool.Length == 0) return;
            for (int i = 0; i < 3 && !c.HandZone.IsFull; i++)
            {
                g.OnRandomHappened(true);
                var e = Entity.FromCard(c, pool[g.Random.Next(pool.Length)]);
                e[GameTag.DISPLAYED_CREATOR] = s.Id;
                Generic.AddHandPhase(c, e);
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_055e"), (IPlayable)s, e);
            }
        }

        private static void BuffOtherMurlocs(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.HandZone.Where(p => p.Card.IsRace(Race.MURLOC) && p.Id != s.Id).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_039te"), (IPlayable)s, m);
            foreach (var m in c.DeckZone.Where(p => p.Card.IsRace(Race.MURLOC)).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_039te"), (IPlayable)s, m);
            foreach (var m in c.BoardZone.Interactable.Where(x => x.Id != s.Id && !x.IsDead && x.IsRace(Race.MURLOC)).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_039te"), (IPlayable)s, m);
        }

        private static void DrawBeastFromDeck(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var beasts = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0 || c.BoardZone.IsFull) return;
            g.OnRandomHappened(true);
            var pick = beasts[g.Random.Next(beasts.Length)];
            c.DeckZone.Remove(pick);
            Generic.SummonBlock(g, pick, -1, s);
        }

        private static void AutoDredgeBeast(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // Take the bottom card (no interaction from a hero-attack trigger).
            var card = c.DeckZone.FirstOrDefault();
            if (card == null) return;
            c.DeckZone.PutOnTop(card);
            if (card.Card.IsRace(Race.BEAST)) ReduceCostEffect(card, 2);
        }

        private static void RadarDetector(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var bottom = c.DeckZone.Take(5).ToArray();
            foreach (var card in bottom)
                if (card.Card.IsRace(Race.MECHANICAL)) Generic.Draw(c, card);
            c.DeckZone.Shuffle();
        }

        private static void AddWindowSpellsToHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (WindowCasts((IPlayable)s) < 3) return;
            var q = g.HistoryFacts.Query;
            var window = q.Residence(s.Id, Zone.HAND);
            foreach (var cast in q.Casts(window).Where(f => f.ControllerId == c.Id
                && f.CasterKind == HistoryCastKind.Player && f.Outcome == HistoryCastOutcome.Completed).ToArray())
            {
                if (c.HandZone.IsFull) break;
                if (!cast.DefinitionKnown) continue;
                Generic.DrawCard(c, cast.Definition.ReadDefinition());
            }
        }

        private static void Whirlpool(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var all = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead).ToArray();
            var cards = all.Select(m => m.Card).ToArray();
            foreach (var m in all) m.Destroy();
            g.DeathProcessingAndAuraUpdate();
            foreach (var owner in new[] { c, c.Opponent })
            {
                foreach (var p in owner.HandZone.Where(p => p is Minion && cards.Any(k => p.Card.IsSameCardAs(k))).ToArray())
                    owner.GraveyardZone.Add(owner.HandZone.Remove(p));
                foreach (var p in owner.DeckZone.Where(p => p is Minion && cards.Any(k => p.Card.IsSameCardAs(k))).ToArray())
                    owner.GraveyardZone.Add(owner.DeckZone.Remove(p));
            }
        }

        private static void WaywardSage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!OutcastRules.PlayedFromEdge((IPlayable)s)) return;
            var hand = c.HandZone.ToArray();
            if (hand.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_217e"), (IPlayable)s, hand[0]);
            if (hand.Length > 1)
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_217e"), (IPlayable)s, hand[hand.Length - 1]);
        }

        private static void DrawTwoCheapestMinions(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.DeckZone.OfType<Minion>().OrderBy(x => x.Cost).Take(2).ToArray())
            {
                if (c.HandZone.IsFull) break;
                Generic.Draw(c, m);
            }
        }

        private static void QueenAzshara(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (WindowCasts((IPlayable)s) < 3 || c.HandZone.IsFull) return;
            string[] relics = { "TSC_641ta", "TSC_641tb", "TSC_641tc", "TSC_641td" };
            g.OnRandomHappened(true);
            var e = Entity.FromCard(c, Cards.FromId(relics[g.Random.Next(relics.Length)]));
            e[GameTag.DISPLAYED_CREATOR] = s.Id;
            Generic.AddHandPhase(c, e);
        }

        private static void SummonCoralKeepers(Game g, Controller c, IEntity s)
        {
            int schools = g.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                    && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool != 0)
                .Select(f => f.SpellSchool).Distinct().Count();
            for (int i = 0; i < schools && !c.BoardZone.IsFull; i++)
                new SummonTask("TSC_648t").Process(g, c, s, null, new TaskStack());
        }

        private static void GiveOpponentCurse(Game g, Controller c, IEntity s)
        {
            new AddCardTo("TSC_955t", EntityType.OP_HAND).Process(g, c, s, null, new TaskStack());
        }

        private static void AbyssalCurse(Card card)
        {
            card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int level = c[CurseLevel];
                        int damage = 1 + level;
                        c[CurseLevel] = level + 1;
                        c.Hero.TakeDamage((IPlayable)s, damage);
                        // Za'qul: the opponent of the cursed player heals for the damage.
                        if (c.Opponent.BoardZone.Interactable.Any(m => !m.IsDead && m.Card.Id == "TSC_959"))
                            c.Opponent.Hero.TakeHeal((IPlayable)s, damage);
                    })
                }
            };
        }

        private static void FiresOfZinAzshari(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                .Where(card => card.Cost >= 5).ToArray();
            if (pool.Length == 0) return;
            foreach (var card in c.DeckZone.ToArray())
            {
                g.OnRandomHappened(true);
                Generic.ChangeEntityBlock(c, card, pool[g.Random.Next(pool.Length)], true);
                Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_944e"), (IPlayable)s, card);
            }
        }

        private static void BottomfeederDeathrattle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.DeckZone.IsFull) return;
            int atk = (s as Minion)?.AttackDamage + 2 ?? 3;
            int hp = (s as Minion)?.Health + 2 ?? 5;
            var data = new EntityData { [GameTag.ATK] = atk, [GameTag.HEALTH] = hp, [GameTag.CREATOR] = s.Id };
            var copy = Entity.FromCard(c, Cards.FromId("TSC_653"), data);
            c.DeckZone.Add(copy, 0);
        }

        private static void HedraTheHeretic(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var q = g.HistoryFacts.Query;
            var window = q.Residence(s.Id, Zone.HAND);
            foreach (var cast in q.Casts(window).Where(f => f.ControllerId == c.Id
                && f.CasterKind == HistoryCastKind.Player && f.Outcome == HistoryCastOutcome.Completed).ToArray())
            {
                if (c.BoardZone.IsFull) break;
                int cost = cast.DefinitionKnown ? Math.Min(10, Math.Max(0, cast.Definition.ReadDefinition().Cost)) : 0;
                new RandomMinionTask(GameTag.COST, cost).Process(g, c, s, t, new TaskStack());
                new SummonTask().Process(g, c, s, t, new TaskStack());
            }
        }

        private static void Trenchstalker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            var hit = new HashSet<int>();
            for (int i = 0; i < 3; i++)
            {
                if (self.IsDead || self.Zone != c.BoardZone) break;
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !hit.Contains(m.Id))
                    .Cast<ICharacter>().Concat(new ICharacter[] { c.Opponent.Hero })
                    .Where(x => !x.IsDead && !hit.Contains(x.Id)).ToArray();
                if (enemies.Length == 0) break;
                g.OnRandomHappened(true);
                var victim = enemies[g.Random.Next(enemies.Length)];
                hit.Add(victim.Id);
                BlackTemple.BlackTempleCards.ForceAttack(g, self, victim);
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void Switcheroo(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var drawn = new List<Minion>();
            for (int i = 0; i < 2 && !c.HandZone.IsFull; i++)
            {
                var pick = c.DeckZone.OfType<Minion>().FirstOrDefault();
                if (pick == null) break;
                var d = Generic.Draw(c, pick) as Minion;
                if (d != null && d.Zone == c.HandZone) drawn.Add(d);
            }
            if (drawn.Count < 2) return;
            int a = drawn[0].Health, b = drawn[1].Health;
            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_702e"), (IPlayable)s, drawn[0], b);
            Generic.AddEnchantmentBlock(g, Cards.FromId("TSC_702e"), (IPlayable)s, drawn[1], a);
        }

        private static void StormcoilMothership(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                .Where(card => card.IsRace(Race.MECHANICAL) && card.Cost <= 3).ToArray();
            for (int i = 0; i < 2 && !c.BoardZone.IsFull && pool.Length > 0; i++)
            {
                g.OnRandomHappened(true);
                new SummonTask(pool[g.Random.Next(pool.Length)].Id).Process(g, c, s, null, new TaskStack());
            }
        }

        private static void WrathspineEnchanter(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (int school in new[] { 2, 3, 4 })
            {
                var spell = c.HandZone.FirstOrDefault(p => p is Spell sp && sp.Card[GameTag.SPELL_SCHOOL] == school) as Spell;
                if (spell == null) continue;
                var copy = (Spell)Entity.FromCard(c, spell.Card);
                Generic.CastAutomaticSpell(c, g, copy, null, 0);
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void PirateAdmiralHooktusk(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int pirates = g.HistoryFacts.Query.Summons().Count(f => f.ControllerId == c.Id && f.DefinitionKnown
                && f.Definition.ReadDefinition().IsRace(Race.PIRATE) && f.EntityId != s.Id);
            if (pirates < 7) return;
            g.OnRandomHappened(true);
            switch (g.Random.Next(3))
            {
                case 0: // Take their Supplies: steal 5 cards from the opponent's deck.
                    for (int i = 0; i < 5 && !c.Opponent.DeckZone.IsEmpty && !c.HandZone.IsFull; i++)
                    {
                        var card = c.Opponent.DeckZone.FirstOrDefault();
                        if (card == null) break;
                        c.Opponent.DeckZone.Remove(card);
                        c.DeckZone.AddAtRandomPosition(card);
                    }
                    break;
                case 1: // Take their Gold: steal 2 cards from the opponent's hand.
                    for (int i = 0; i < 2 && !c.Opponent.HandZone.IsEmpty && !c.HandZone.IsFull; i++)
                    {
                        var card = c.Opponent.HandZone[0];
                        c.Opponent.HandZone.Remove(card);
                        Generic.AddHandPhase(c, card);
                    }
                    break;
                default: // Take their Ship: take control of the opponent's highest-Attack minion.
                    var best = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead)
                        .OrderByDescending(m => m.AttackDamage).FirstOrDefault();
                    if (best != null) new ControlTask(EntityType.TARGET).Process(g, c, s, best, new TaskStack());
                    break;
            }
        }
    }
}
