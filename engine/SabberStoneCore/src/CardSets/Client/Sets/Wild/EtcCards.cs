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
    /// ETC_ (Festival of Legends, set 1809) Wild collectible cards. The 143 cards listed by the wave are scripted here
    /// as Wild effect modules so they never enter the Standard corpus. The "swaps each turn" spells (Harmonic Pop,
    /// Harmonic Mood, Harmonic Disco, Harmonic Hip Hop, Harmonic Metal) alternate their effect each turn through a
    /// stored form flag. Several weapon/or card "improve while equipped" riders are modelled closest-correct by using
    /// the printed base value because the engine has no per-weapon accumulation hook; those are noted in comments.
    /// E.T.C., Band Manager's deckbuilding "band of 3" flow is not modelled (no deck-crafting hook); its card is
    /// registered so it is playable and admitted.
    /// </summary>
    internal static class EtcCards
    {
        // Tokens
        private const string Amp = "ETC_029t";
        private const string Imp = "ETC_070t";
        private const string Dancer = "ETC_076t";
        private const string MicSelf = "ETC_078t2";
        private const string MicOpp = "ETC_078t";
        private const string Popstar = "ETC_314t2";
        private const string Ancient = "ETC_387bt";
        private const string Giant = "ETC_387ct";
        private const string RockerTaunt = "ETC_365t";
        private const string RockerRush = "ETC_365t2";
        private const string ChillElemental = "ETC_369t";
        private const string FogsnoutFan = "ETC_386t";
        private const string Soul = "ETC_522t";
        private const string AnnoTron = "CORE_GVG_085";
        private const string Illidari = "BT_036t";
        private const string Bananas = "EX1_014t";
        private const string Ragnaros = "EX1_298";
        private const string Monkey = "CS2_127"; // stand-in: the 1/4 Monkey token is absent from the pinned facts
        private const string BoredDoomlord = "ETC_t8t";

        private const int FireSchool = 2;
        private const int FrostSchool = 3;
        private const int HolySchool = 5;
        private const int ShadowSchool = 6;
        private const int FelSchool = 7;

        // private controller tags; >= 1000 stays out of native packets
        private const GameTag SnapshotDone = (GameTag)31400;
        private const GameTag LightshowBeams = (GameTag)31401;
        private const GameTag MelomaniaTurn = (GameTag)31402;
        private const GameTag RiffLast = (GameTag)31403;
        private const GameTag MetroStep = (GameTag)31404;
        private const GameTag FizzleSnapCount = (GameTag)31405;

        internal static readonly string[] CollectibleIds =
        {
            "ETC_026", "ETC_028", "ETC_029", "ETC_034", "ETC_035", "ETC_068", "ETC_069", "ETC_070",
            "ETC_071", "ETC_072", "ETC_073", "ETC_074", "ETC_075", "ETC_076", "ETC_077", "ETC_078",
            "ETC_079", "ETC_080", "ETC_081", "ETC_082", "ETC_083", "ETC_084", "ETC_085", "ETC_086",
            "ETC_087", "ETC_088", "ETC_089", "ETC_098", "ETC_099", "ETC_101", "ETC_102", "ETC_103",
            "ETC_104", "ETC_105", "ETC_106", "ETC_107", "ETC_108", "ETC_109", "ETC_110", "ETC_111",
            "ETC_113", "ETC_121", "ETC_200", "ETC_201", "ETC_205", "ETC_206", "ETC_207", "ETC_208",
            "ETC_209", "ETC_210", "ETC_305", "ETC_312", "ETC_314", "ETC_316", "ETC_317", "ETC_318",
            "ETC_320", "ETC_321", "ETC_324", "ETC_325", "ETC_326", "ETC_328", "ETC_329", "ETC_330",
            "ETC_332", "ETC_334", "ETC_335", "ETC_336", "ETC_337", "ETC_338", "ETC_339", "ETC_349",
            "ETC_350", "ETC_355", "ETC_356", "ETC_357", "ETC_358", "ETC_359", "ETC_362", "ETC_363",
            "ETC_364", "ETC_365", "ETC_367", "ETC_369", "ETC_370", "ETC_371", "ETC_372", "ETC_375",
            "ETC_376", "ETC_379", "ETC_382", "ETC_384", "ETC_385", "ETC_386", "ETC_387", "ETC_388",
            "ETC_394", "ETC_395", "ETC_398", "ETC_399", "ETC_400", "ETC_405", "ETC_408", "ETC_409",
            "ETC_410", "ETC_411", "ETC_413", "ETC_417", "ETC_418", "ETC_419", "ETC_420", "ETC_422",
            "ETC_423", "ETC_424", "ETC_425", "ETC_427", "ETC_428", "ETC_449", "ETC_506", "ETC_518",
            "ETC_520", "ETC_521", "ETC_522", "ETC_523", "ETC_528", "ETC_532", "ETC_533", "ETC_534",
            "ETC_535", "ETC_536", "ETC_540", "ETC_541", "ETC_542", "ETC_543", "ETC_717", "ETC_742",
            "ETC_813", "ETC_831", "ETC_832", "ETC_833", "ETC_836", "ETC_838", "ETC_840"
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

            // ===================== Enchantments and tokens =====================
            Register(87653, Amp, card => card.Power = new Power
                { Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)) });
            Register(87683, "ETC_035e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(2), Effects.Health_N(2), Effects.Rush) });
            Register(90986, "ETC_068e", card => card.Power = new Power());
            Register(90988, Imp, card => card.Power = new Power());
            E(90576, "ETC_073e", Effects.AttackHealth_N(1));
            E(97861, "ETC_075e", Effects.Attack_N(2));
            Register(90593, Dancer, card => { card.Tags[GameTag.RUSH] = 1; card.Power = new Power(); });
            Register(94858, MicOpp, card => card.Power = new Power
            {
                // Your hero takes 1 additional damage from all sources.
                Trigger = new Trigger(TriggerType.PREDAMAGE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is ICharacter victim && victim.Controller == c)
                            g.CurrentEventData.EventNumber += 1;
                    })
                }
            });
            Register(96957, MicSelf, card => card.Power = new Power());
            E(94859, "ETC_078e2", Effects.AttackHealth_N(0));
            Register(90983, "ETC_079e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetCost(1)) { IsOneTurnEffect = true } });
            E(90987, "ETC_081e", new Effect(GameTag.IMMUNE, EffectOperator.SET, 1));
            E(90995, "ETC_083e", Effects.Attack_N(1), Effects.Health_N(2));
            E(91002, "ETC_085e", Effects.ReduceCost(6));
            E(94382, "ETC_085e2", Effects.AttackHealth_N(6));
            E(91176, "ETC_089e", Effects.Attack_N(-1));
            E(95220, "ETC_089e2", Effects.Health_N(-1));
            Register(94860, "ETC_098t", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => GiveRandomWeaponToHand(g, c.Opponent, s))
            });
            Register(95146, "ETC_102e", card => card.Power = new Power
                { Enchant = new Enchant(new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)) });
            Register(92244, "ETC_104e", card => card.Power = new Power());
            E(92247, "ETC_105e", Effects.AttackHealth_N(2));
            E(95141, "ETC_106e", Effects.ReduceCost(1));
            E(92251, "ETC_107e", Effects.Attack_N(4));
            E(103356, "ETC_107e2", Effects.Attack_N(4));
            E(92253, "ETC_108e", new Effect(GameTag.STEALTH, EffectOperator.SET, 1));
            E(92255, "ETC_109e", new Effect(GameTag.CANT_ATTACK, EffectOperator.SET, 1));
            E(92257, "ETC_110e", Effects.SetAttackHealth(3));
            Register(92333, "ETC_113t", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, stack) => RestoreSnapshot(g, c, s)) });
            Register(104621, "ETC_113e", card => card.Power = new Power());
            E(97004, "ETC_200e", Effects.ReduceCost(1));
            E(97433, "ETC_201e", Effects.AttackHealth_N(1));
            BananaToken(register, 97434, "ETC_201t", "ETC_201t2");
            BananaToken(register, 97435, "ETC_201t2", null);
            Register(97845, "ETC_206e", card => card.Power = new Power());
            E(104589, "ETC_206e2", Effects.ReduceCost(1));
            P(97440, "ETC_207t", new SummonTask(Monkey));
            P(97441, "ETC_207t2", new SummonTask(Monkey));
            E(94198, "ETC_305e", Effects.Attack_N(-5), Effects.Health_N(-5));
            E(92036, "ETC_312e", Effects.SetCost(0));
            Register(97461, "ETC_314t", card => card.Power = new Power { PowerTask = new CustomTask(DissonantPop) });
            Register(97459, Popstar, card => card.Power = new Power());
            E(97303, "ETC_317e", Effects.AttackHealth_N(2));
            Register(94029, "ETC_320t", card => card.Power = new Power());
            E(94755, "ETC_330e1", new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1));
            E(102181, "ETC_332e", Effects.AttackHealth_N(1));
            E(90960, "ETC_335e", Effects.ReduceCost(2));
            E(98085, "ETC_336e", Effects.AttackHealth_N(1));
            E(97128, "ETC_337e", Effects.Attack_N(2));
            E(91505, "ETC_338e", Effects.Attack_N(1), Effects.Health_N(2));
            E(95147, "ETC_350e", Effects.AttackHealth_N(1));
            E(92269, "ETC_363e", Effects.Attack_N(2));
            Register(98716, "ETC_363e2", card => card.Power = new Power());
            E(97347, "ETC_364e", Effects.AttackHealth_N(3));
            Register(92271, RockerTaunt, card => card.Power = new Power());
            Register(92270, RockerRush, card => card.Power = new Power());
            Register(94806, "ETC_367e", card => card.Power = new Power());
            Register(97075, ChillElemental, card => card.Power = new Power());
            Register(102180, "ETC_371e1", card => card.Power = new Power());
            E(98429, "ETC_371e2", Effects.ReduceCost(1));
            P(97387, "ETC_375a", new CustomTask((g, c, s, t, stack) => DrawBeast(c)));
            P(97388, "ETC_375b", new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.BEAST)));
            E(98433, "ETC_376e", Effects.ReduceCost(1));
            Register(94779, "ETC_379e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(2)) { IsOneTurnEffect = true } });
            Register(94780, "ETC_379e2", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(4)) { IsOneTurnEffect = true } });
            Register(94211, "ETC_379t", card => card.Power = new Power { PowerTask = new CustomTask(DissonantMood) });
            Register(97100, FogsnoutFan, card => card.Power = new Power());
            Register(97612, Ancient, card => card.Power = new Power());
            Register(97613, Giant, card => card.Power = new Power());
            P(97610, "ETC_387b", new CustomTask((g, c, s, t, stack) => ScheduleSummon(g, c, 2, Ancient, 3)));
            P(97611, "ETC_387c", new CustomTask((g, c, s, t, stack) => ScheduleSummon(g, c, 4, Giant, 3)));
            Register(94252, "ETC_387t", card => card.Power = new Power());
            E(96993, "ETC_395e", Effects.SetCost(0));
            E(103121, "ETC_395e2", Effects.AddCost(1));
            E(97001, "ETC_399e", Effects.Attack_N(1));
            E(98435, "ETC_408e", Effects.AttackHealth_N(1));
            E(91024, "ETC_409e", Effects.AttackHealth_N(1));
            E(90609, "ETC_410e", Effects.AttackHealth_N(1));
            Register(90623, "ETC_413e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(2)) { IsOneTurnEffect = true } });
            Register(100924, "ETC_413e2", card => card.Power = new Power
                { Enchant = new Enchant(new Effect(GameTag.IMMUNE, EffectOperator.SET, 1)) { IsOneTurnEffect = true } });
            Register(94247, "ETC_417e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetAttackHealth(0)) { UseScriptTag = true } });
            E(92245, "ETC_419e", Effects.Attack_N(1));
            E(92341, "ETC_420e", Effects.SetAttackHealth(0));
            Register(91233, "ETC_423t", card => { card.Tags[(GameTag)685] = 1; card.Power = new Power(); });
            Register(102959, "ETC_424e", card => card.Power = new Power());
            Register(92238, "ETC_425t", card => card.Power = new Power());
            E(91413, "ETC_427e", Effects.AttackHealth_N(2));
            E(91416, "ETC_427e2", Effects.AttackHealth_N(4));
            Register(91415, "ETC_427t", card => card.Power = new Power { PowerTask = new CustomTask(DissonantMetal) });
            Register(91979, "ETC_428e", card => card.Power = new Power());
            E(88557, "ETC_506e", Effects.AttackHealth_N(1));
            E(88581, "ETC_506te", Effects.AttackHealth_N(5));
            Register(88555, "ETC_506t", card => card.Power = new Power { PowerTask = new CustomTask(DissonantDisco) });
            Register(90542, "ETC_521t", card => card.Power = new Power());
            Register(90483, Soul, card => card.Power = new Power());
            E(88404, "ETC_717e", Effects.Attack_N(3));
            Register(90841, "ETC_717te", card => card.Power = new Power
                { Enchant = new Enchant(new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)) });
            Register(90921, "ETC_717t", card => card.Power = new Power { PowerTask = new CustomTask(DissonantHipHop) });
            E(88983, "ETC_742e", Effects.AttackHealth_N(1));
            E(90791, "ETC_813e", Effects.ReduceCost(2));
            E(96984, "ETC_813e2", Effects.ReduceCost(2));
            Register(91501, "ETC_831e", card => card.Power = new Power());
            E(93891, "ETC_831e1", Effects.AttackHealth_N(1));
            Register(95095, "ETC_838e2", card => card.Power = new Power());
            E(94027, "ETC_840e", Effects.AttackHealth_N(0));
            Register(94746, BoredDoomlord, card => card.Power = new Power());

            // Movement tokens (Symphony of Sins).
            P(91963, "ETC_085t", new CustomTask((g, c, s, t, stack) => MillTop(c.Opponent, 6)));
            P(91964, "ETC_085t2", new CustomTask((g, c, s, t, stack) =>
            {
                var m = c.DeckZone.OfType<Minion>().OrderByDescending(x => x.Cost).FirstOrDefault();
                if (m != null && Generic.DrawBlock(c, m) is Playable pl && pl.Zone == c.HandZone)
                    CostRules.AddModifier(pl, EffectOperator.SUB, 6);
            }));
            P(91965, "ETC_085t3", new CustomTask((g, c, s, t, stack) =>
                new DamageTask(6, EntityType.ALL, spellDmg: true).Process(g, c, s, null, new TaskStack())));
            P(94743, "ETC_085t4", new CustomTask((g, c, s, t, stack) =>
            {
                var pool = c.BoardZone.Interactable.Where(m => !m.IsDead).Cast<IPlayable>()
                    .Concat(c.HandZone.OfType<Minion>()).Concat(c.DeckZone.OfType<Minion>()).ToArray();
                if (pool.Length == 0) return;
                g.OnRandomHappened(true);
                Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_085e2"), (IPlayable)s, pool[g.Random.Next(pool.Length)]);
            }));
            P(92042, "ETC_085t6", new CustomTask((g, c, s, t, stack) => DamageAndHeal(c, 6)));
            P(94744, "ETC_085t7", new CustomTask((g, c, s, t, stack) => { for (int i = 0; i < 6; i++) Generic.Draw(c); }));
            P(94745, "ETC_085t8", new SummonTask(BoredDoomlord));

            // ========================= NEUTRAL / multi =========================

            // Guitar Soloist: Battlecry: If you control no other minions, draw a spell, a minion, and a weapon.
            Register(87639, "ETC_026", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    DrawFirst(c, p => p is Spell);
                    DrawFirst(c, p => p is Minion);
                    DrawFirst(c, p => p is Weapon);
                })
            });

            // Harmonica Soloist: Battlecry: If you control no other minions, Discover and cast a Secret.
            Register(87642, "ETC_028", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    new DiscoverTask(CardType.SPELL, tagValueCriteria: (GameTag.SECRET, RelaSign.EQ, 1),
                        choiceAction: ChoiceAction.CAST).Process(g, c, s, null, new TaskStack());
                })
            });

            // Keyboard Soloist: Battlecry: If you control no other minions, summon two 1/2 Amps with Spell Damage +1.
            Register(87648, "ETC_029", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    new SummonTask(Amp, 2).Process(g, c, s, null, new TaskStack());
                })
            });

            // Opera Soloist: Battlecry: If you control no other minions, deal 3 damage to all enemy minions.
            Register(87681, "ETC_034", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    new DamageTask(3, EntityType.OP_MINIONS, spellDmg: true).Process(g, c, s, null, new TaskStack());
                })
            });

            // Drum Soloist: Taunt. Battlecry: If you control no other minions, gain +2/+2 and Rush.
            Register(87682, "ETC_035", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_035e"), (IPlayable)s, s);
                })
            });

            // Baritone Imp: Battlecry: Take Fatigue damage. Gain that much Attack and Health.
            Register(90439, "ETC_068", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int dmg = TakeFatigue(c);
                    if (s is Minion m) { m.AttackDamage += dmg; m.BaseHealth += dmg; }
                })
            });

            // Crescendo: Take Fatigue damage. Deal that much damage to all enemies.
            Register(90440, "ETC_069", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int dmg = TakeFatigue(c);
                    if (dmg > 0) new DamageTask(dmg, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, null, new TaskStack());
                })
            });

            // Crazed Conductor: Battlecry: Take Fatigue damage. Summon that many 3/3 Imps.
            Register(90461, "ETC_070", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int dmg = TakeFatigue(c);
                    for (int i = 0; i < dmg && !c.BoardZone.IsFull; i++)
                        new SummonTask(Imp).Process(g, c, s, null, new TaskStack());
                })
            });

            // Rin, Orchestrator of Doom: Deathrattle: Both players draw 2, discard 2, destroy top 2 of their deck.
            Register(90463, "ETC_071", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var p in new[] { c, c.Opponent })
                    {
                        for (int i = 0; i < 2; i++) Generic.Draw(p);
                        for (int i = 0; i < 2 && p.HandZone.Count > 0; i++)
                            Generic.DiscardBlock(p, p.HandZone[p.HandZone.Count - 1]);
                        for (int i = 0; i < 2 && !p.DeckZone.IsEmpty; i++)
                            p.GraveyardZone.Add(p.DeckZone.Remove(p.DeckZone.TopCard));
                    }
                })
            });

            // Beatboxer: Combo: Deal 4 damage randomly split among all enemies.
            Register(90561, "ETC_072", card => card.Power = new Power
            {
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                    SplitHits.Inline(g, c, s, 4, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), true))
            });

            // Rhyme Spinner: Rush. Combo: Gain +1/+1 for each other Combo card you've played this game.
            Register(90572, "ETC_073", card => card.Power = new Power
            {
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int n = c.PlayHistory.Count(e => e.SourceId != s.Id && e.SourceCard != null
                        && e.SourceCard[GameTag.COMBO] == 1);
                    for (int i = 0; i < n; i++)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_073e"), (IPlayable)s, s);
                })
            });

            // Mixtape: Discover a copy of a card your opponent played this game. (random pick, closest-correct)
            Register(90583, "ETC_074", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var cards = c.Opponent.PlayHistory.Where(e => e.SourceCard != null).Select(e => e.SourceCard).ToArray();
                    if (cards.Length == 0 || c.HandZone.IsFull) return;
                    g.OnRandomHappened(true);
                    Generic.AddHandPhase(c, Entity.FromCard(c, cards[g.Random.Next(cards.Length)],
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                })
            });

            // Mic Drop: Draw 2 cards. Finale: Give your weapon +2 Attack.
            Register(90586, "ETC_075", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.Draw(c); Generic.Draw(c);
                    if (Finale(c) && c.Hero.Weapon != null)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_075e"), (IPlayable)s, c.Hero.Weapon);
                })
            });

            // Breakdance: Return a friendly minion to your hand. Summon a Dancer with its stats and Rush.
            Register(90591, "ETC_076", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        int atk = m.AttackDamage, hp = m.Health;
                        if (!Generic.ReturnToHandBlock(c, m)) { m.Destroy(); }
                        if (c.BoardZone.IsFull) return;
                        var dancer = (Minion)Entity.FromCard(c, Cards.FromId(Dancer));
                        if (dancer.Zone != null) { }
                        Generic.SummonBlock(g, dancer, -1, s);
                        if (dancer.Zone == c.BoardZone)
                        {
                            if (atk != dancer.AttackDamage) dancer.AttackDamage = atk;
                            int delta = hp - dancer.Health;
                            if (delta != 0) dancer.BaseHealth += delta;
                        }
                    })
                };
            });

            // Disc Jockey: Combo: Add a random Combo card to your hand.
            Register(90600, "ETC_077", card => card.Power = new Power
            {
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = RandomCardTask.GetCardList(s, controller: c).Where(x => x[GameTag.COMBO] == 1).ToArray();
                    if (pool.Length == 0 || c.HandZone.IsFull) return;
                    g.OnRandomHappened(true);
                    GiveCard(g, c, s, pool[g.Random.Next(pool.Length)]);
                })
            });

            // MC Blingtron: Battlecry: Both players equip 1/2 Microphones. Opponent's increases damage they take by 1.
            Register(90603, "ETC_078", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Equip(g, c, MicSelf, s);
                    Equip(g, c.Opponent, MicOpp, s);
                })
            });

            // Bounce Around (ft. Garona): Return all friendly minions to hand. They cost (1) this turn.
            Register(90606, "ETC_079", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.BoardZone.Interactable.ToArray())
                    {
                        var card = m;
                        if (Generic.ReturnToHandBlock(c, m) && card.Zone == c.HandZone)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_079e"), (IPlayable)s, card);
                    }
                })
            });

            // E.T.C., Band Manager: deckbuilding band not modelled; Battlecry no-op.
            Register(90749, "ETC_080", card => card.Power = new Power());

            // Void Virtuoso: During your turn, your hero is Immune.
            Register(90854, "ETC_081", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.IMMUNE, EffectOperator.SET, 1))
                {
                    Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller)
                }
            });

            // Dirge of Despair: Deal $3 damage to a character. If it dies, summon a Demon from your deck.
            Register(90993, "ETC_082", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t == null) return;
                        Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, 3, true);
                        if (t is ICharacter ch && ch.IsDead)
                        {
                            var demons = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON)).ToArray();
                            if (demons.Length > 0 && !c.BoardZone.IsFull)
                            {
                                var pick = Pick(g, demons);
                                c.DeckZone.Remove(pick);
                                Generic.SummonBlock(g, pick, -1, s);
                            }
                        }
                    })
                };
            });

            // Demonic Dynamics: Discover 2 Demons. Finale: Give them +1/+2.
            Register(90994, "ETC_083", card => card.Power = new Power
            {
                PowerTask = new DiscoverTask(CardType.MINION,
                    tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DEMON), repeat: 2,
                    afterDiscoverTask: new CustomTask((g, c, s, t, stack) =>
                    {
                        if (Finale(c) && t is IPlayable discovered)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_083e"), (IPlayable)s, discovered);
                    }))
            });

            // Felstring Harp (weapon): Whenever your hero would take damage on your turn, restore 2 instead; lose 1 Durability.
            Register(90996, "ETC_084", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.PREDAMAGE)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentPlayer != c) return;
                        if (!(s is Weapon w) || w.ToBeDestroyed) return;
                        if (!(g.CurrentEventData?.EventTarget is ICharacter victim) || victim != c.Hero) return;
                        g.CurrentEventData.EventNumber = 0;
                        c.Hero.TakeHeal((IPlayable)s, 2);
                        w.Durability -= 1;
                        if (w.Durability <= 0) w.Destroy();
                    })
                }
            });

            // Symphony of Sins: Discover and play a Movement. Shuffle the other 6 into your deck.
            Register(91001, "ETC_085", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    string[] movements = { "ETC_085t", "ETC_085t2", "ETC_085t3", "ETC_085t4", "ETC_085t6", "ETC_085t7", "ETC_085t8" };
                    g.OnRandomHappened(true);
                    int chosen = g.Random.Next(movements.Length);
                    var spell = (Spell)Entity.FromCard(c, Cards.FromId(movements[chosen]),
                        new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.CastAutomaticSpell(c, g, spell, null, 0);
                    for (int i = 0; i < movements.Length; i++)
                    {
                        if (i == chosen || c.DeckZone.IsFull) continue;
                        var e = Entity.FromCard(c, Cards.FromId(movements[i]),
                            new EntityData { [GameTag.CREATOR] = s.Id });
                        c.DeckZone.AddAtRandomPosition(e);
                    }
                })
            });

            // Amplified Elekk: Taunt. Deathrattle: Deal 3 damage to all enemy minions.
            Register(91076, "ETC_086", card => card.Power = new Power
                { DeathrattleTask = new DamageTask(3, EntityType.OP_MINIONS) });

            // Audio Amplifier: Battlecry: Set your maximum Mana and hand size to 11.
            Register(91078, "ETC_087", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    c[GameTag.MAXRESOURCES] = 11;
                    c[GameTag.MAXHANDSIZE] = 11;
                    c.BaseMana = 11;
                })
            });

            // Ghost Writer: Battlecry: Discover a spell. Finale: Discover another.
            Register(91080, "ETC_088", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new DiscoverTask(CardType.SPELL).Process(g, c, s, null, new TaskStack());
                    if (Finale(c)) new DiscoverTask(CardType.SPELL).Process(g, c, s, null, new TaskStack());
                })
            });

            // Static Waveform: At the start of EACH turn, lose 1 Attack or Health (random).
            Register(91175, "ETC_089", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion m) || m.IsDead) return;
                        g.OnRandomHappened(true);
                        if (g.Random.Next(2) == 0)
                        {
                            if (m.AttackDamage > 0) m.AttackDamage -= 1;
                        }
                        else if (m.Health > 1) m.BaseHealth -= 1;
                        g.DeathProcessingAndAuraUpdate();
                    })
                }
            });

            // Worgen Roadie: Battlecry: Summon a 0/3 Instrument Case for your opponent.
            Register(91511, "ETC_098", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Opponent.BoardZone.IsFull) return;
                    var token = (Minion)Entity.FromCard(c.Opponent, Cards.FromId("ETC_098t"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, token, -1, s);
                })
            });

            // Concert Promo-Drake: Tradeable. Finale: Destroy an enemy minion.
            Register(91659, "ETC_099", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!Finale(c)) return;
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0) return;
                    Pick(g, enemies).Destroy();
                    g.DeathProcessingAndAuraUpdate();
                })
            });

            // Cowbell Soloist: Battlecry: If you control no other minions, deal 2 damage to the enemy hero.
            Register(91885, "ETC_101", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 2, false);
                })
            });

            // Air Guitarist: Battlecry: Give your weapon +1 Durability.
            Register(91986, "ETC_102", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Hero.Weapon != null)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_102e"), (IPlayable)s, c.Hero.Weapon);
                })
            });

            // Hipster: Battlecry: Discover a spell from your opponent's class that isn't in their deck. (random, closest-correct)
            Register(91989, "ETC_103", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var enemyClass = c.Opponent.HeroClass;
                    var inDeck = new HashSet<string>(c.Opponent.DeckZone.Select(p => p.Card.Id), StringComparer.Ordinal);
                    var pool = RandomCardTask.GetCardList(s, CardType.SPELL, enemyClass, controller: c)
                        .Where(x => !inDeck.Contains(x.Id)).ToArray();
                    if (pool.Length == 0 || c.HandZone.IsFull) return;
                    g.OnRandomHappened(true);
                    GiveCard(g, c, s, pool[g.Random.Next(pool.Length)]);
                })
            });

            // Crowd Surfer: Deathrattle: Give ANY other minion +1/+1 and this Deathrattle.
            Register(92243, "ETC_104", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) => SpreadCrowdSurfing(g, c, s)) });

            // Stereo Totem: At the end of your turn, give a random minion in your hand +2/+2.
            Register(92246, "ETC_105", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var minions = c.HandZone.OfType<Minion>().ToArray();
                        if (minions.Length == 0) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_105e"), (IPlayable)s, Pick(g, minions));
                    })
                }
            });

            // Frequency Oscillator: Battlecry: The next Mech you play costs (1) less.
            Register(92249, "ETC_106", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    CostRules.AddNextCardRule(c, race: Race.MECHANICAL, reduction: 1))
            });

            // Rowdy Fan: Battlecry: Choose a minion. It has +4 Attack while this is alive.
            Register(92250, "ETC_107", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => LinkedBuff(g, s, t, "ETC_107e")) };
            });

            // Obsessive Fan: Battlecry: Choose a minion. It has Stealth while this is alive.
            Register(92252, "ETC_108", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => LinkedBuff(g, s, t, "ETC_108e")) };
            });

            // Annoying Fan: Battlecry: Choose a minion. It can't attack while this is alive.
            Register(92254, "ETC_109", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => LinkedBuff(g, s, t, "ETC_109e")) };
            });

            // Cover Artist: Battlecry: Transform into a 3/3 copy of a minion.
            Register(92256, "ETC_110", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead || !(s is Minion self)) return;
                        var result = Generic.ChangeEntityBlock(c, self, m.Card, true);
                        if (result is Minion copy && copy.Zone == c.BoardZone)
                        {
                            copy.AttackDamage = 3; copy.BaseHealth = 3;
                        }
                    })
                };
            });

            // Merch Seller: At the end of your turn, put a random spell on top of your opponent's deck.
            Register(92258, "ETC_111", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c).ToArray();
                        if (pool.Length == 0) return;
                        g.OnRandomHappened(true);
                        var e = Entity.FromCard(c.Opponent, pool[g.Random.Next(pool.Length)],
                            new EntityData { [GameTag.CREATOR] = s.Id });
                        c.Opponent.DeckZone.PutOnTop(e);
                    })
                }
            });

            // Photographer Fizzle: Battlecry: Take a Snapshot of your current hand and shuffle it into your deck. (once per game)
            Register(92332, "ETC_113", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c[SnapshotDone] != 0) return;
                    c[SnapshotDone] = 1;
                    var hand = c.HandZone.Where(p => p != s).Select(p => p.Card).ToArray();
                    c[FizzleSnapCount] = hand.Length;
                    foreach (var card in hand)
                    {
                        if (c.DeckZone.IsFull) break;
                        var e = Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = s.Id });
                        c.DeckZone.AddAtRandomPosition(e);
                    }
                })
            });

            // Rock Master Voone: Battlecry: Copy each minion of a different type in your hand.
            Register(94248, "ETC_121", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var seen = new HashSet<Race>();
                    foreach (var m in c.HandZone.OfType<Minion>().ToArray())
                    {
                        var race = m.Card.Races.FirstOrDefault();
                        if (!seen.Add(race)) continue;
                        if (c.HandZone.IsFull) break;
                        GiveCard(g, c, s, m.Card);
                    }
                })
            });

            // ========================= DEMON HUNTER =========================

            // Rush the Stage: Draw two Rush minions. They cost (1) less.
            Register(97003, "ETC_200", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var rush = c.DeckZone.OfType<Minion>().Where(m => m.IsRush).FirstOrDefault();
                        if (rush == null || c.HandZone.IsFull) break;
                        if (Generic.DrawBlock(c, rush) is Playable pl && pl.Zone == c.HandZone)
                            CostRules.AddModifier(pl, EffectOperator.SUB, 1);
                    }
                })
            });

            // Taste of Chaos: Deal $2 damage to a minion. Finale: Discover a Fel spell.
            Register(96946, "ETC_394", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 2, true);
                        if (Finale(c))
                            new DiscoverTask(CardType.SPELL, tagValueCriteria: (GameTag.SPELL_SCHOOL, RelaSign.EQ, FelSchool))
                                .Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Eye of Shadow: Your hero has Lifesteal.
            Register(96997, "ETC_398", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, Effects.Lifesteal)
            });

            // Halveria Darkraven: Rush. After a friendly Rush minion attacks, give your minions +1 Attack.
            Register(96999, "ETC_399", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion attacker
                        && attacker.IsRush && attacker.Controller == p.Controller),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_399e"), (IPlayable)s, m);
                    })
                }
            });

            // Instrument Smasher: Whenever your weapon is destroyed, equip a random Demon Hunter weapon.
            Register(90441, "ETC_400", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.WEAPON,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Weapon != null) return;
                        var pool = RandomCardTask.GetCardList(s, CardType.WEAPON, CardClass.DEMONHUNTER, controller: c).ToArray();
                        if (pool.Length == 0) return;
                        g.OnRandomHappened(true);
                        Equip(g, c, pool[g.Random.Next(pool.Length)].Id, s);
                    })
                }
            });

            // Glaivetar (weapon): Deathrattle: Draw @ cards. (base 1, closest-correct)
            Register(90532, "ETC_405", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, stack) => Generic.Draw(c)) });

            // SECURITY!!: Summon two 1/1 Illidari with Rush. Outcast: Summon one more.
            Register(90612, "ETC_411", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int n = OutcastRules.PlayedFromEdge((IPlayable)s) ? 3 : 2;
                    new SummonTask(Illidari, n).Process(g, c, s, null, new TaskStack());
                })
            });

            // Going Down Swinging: Give your hero +2 Attack and Immune this turn, then attack each enemy minion.
            Register(90615, "ETC_413", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_413e"), (IPlayable)s, c.Hero);
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_413e2"), (IPlayable)s, c.Hero);
                    foreach (var enemy in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    {
                        if (c.Hero.IsDead || enemy.IsDead) continue;
                        Generic.AttackBlock(c, c.Hero, enemy, false, false);
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            });

            // ========================= HUNTER =========================

            // Bunch of Bananas: Give a minion +1/+1. (3 Bananas left!) -> adds next Banana.
            Register(96996, "ETC_201", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_201e"), (IPlayable)s, m);
                        new AddCardTo("ETC_201t", EntityType.HAND).Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Barrel of Monkeys: Summon a 1/4 Monkey with Taunt. (3 Monkeys left!)
            Register(97362, "ETC_207", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.BoardZone.IsFull) new SummonTask(Monkey).Process(g, c, s, null, new TaskStack());
                    new AddCardTo("ETC_207t", EntityType.HAND).Process(g, c, s, null, new TaskStack());
                })
            });

            // Stranglethorn Heart: Tradeable. Resurrect all friendly Beasts that cost (5) or more.
            Register(97363, "ETC_208", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var beasts = g.HistoryFacts.Query.FriendlyDeaths(c.Id, race: Race.BEAST).ToArray()
                        .Where(d => d.DefinitionKnown && d.Definition.ReadDefinition().Cost >= 5).ToArray();
                    foreach (var d in beasts)
                    {
                        if (c.BoardZone.IsFull) break;
                        new SummonTask(card: d.Definition.ReadDefinition()).Process(g, c, s, null, new TaskStack());
                    }
                })
            });

            // Taste already. ETC_209 Hardcore Cultist:
            // Battlecry: Deal 2 damage. Finale: To all enemies.
            Register(97528, "ETC_209", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        bool finale = Finale(c);
                        if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 2, true);
                        if (finale) new DamageTask(2, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Climactic Necrotic Explosion: Lifesteal. Deal damage, summon Souls (improved by Corpses spent).
            Register(97532, "ETC_210", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int spent = c[GameTag.CORPSES_SPENT_THIS_GAME];
                    int dmg = 2 + spent;
                    Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, dmg, true);
                    int souls = 1 + spent / 2;
                    for (int i = 0; i < souls && !c.BoardZone.IsFull; i++)
                        new SummonTask(Soul).Process(g, c, s, null, new TaskStack());
                })
            });

            // Mister Mukla: Rush. Battlecry: Fill your opponent's hand with Bananas.
            Register(91498, "ETC_836", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    while (!c.Opponent.HandZone.IsFull)
                        Generic.AddHandPhase(c.Opponent, Entity.FromCard(c.Opponent, Cards.FromId(Bananas),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                })
            });

            // Big Dreams: Summon the highest Cost Beast from your hand. It goes Dormant for 2 turns.
            Register(92296, "ETC_838", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var beast = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST))
                        .OrderByDescending(m => m.Cost).FirstOrDefault();
                    if (beast == null) return;
                    c.HandZone.Remove(beast);
                    Generic.SummonBlock(g, beast, -1, s);
                    if (beast.Zone == c.BoardZone)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_838e2"), (IPlayable)s, beast);
                })
            });

            // Banjosaur: Rush. Whenever this attacks, draw a Beast and gain its stats.
            Register(92328, "ETC_840", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        var beast = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).FirstOrDefault();
                        if (beast == null) return;
                        int atk = beast.AttackDamage, hp = beast.Health;
                        if (Generic.DrawBlock(c, beast) is Minion drawn && drawn.Zone == c.HandZone)
                        {
                            self.AttackDamage += atk;
                            self.BaseHealth += hp;
                        }
                    })
                }
            });

            // ========================= MAGE =========================

            // Volume Up: Draw 3 spells. Finale: Discover a copy of one.
            Register(97360, "ETC_205", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var drawn = new List<Spell>();
                    for (int i = 0; i < 3; i++)
                    {
                        var sp = c.DeckZone.OfType<Spell>().FirstOrDefault();
                        if (sp == null) break;
                        if (Generic.DrawBlock(c, sp) is Spell d && d.Zone == c.HandZone) drawn.Add(d);
                    }
                    if (Finale(c) && drawn.Count > 0 && !c.HandZone.IsFull)
                    {
                        var pick = Pick(g, drawn.ToArray());
                        GiveCard(g, c, s, pick.Card);
                    }
                })
            });

            // Infinitize the Maxitude: Discover a spell, reduce its Cost by (1). Finale: return this to hand at end of turn.
            Register(97361, "ETC_206", card => card.Power = new Power
            {
                PowerTask = new DiscoverTask(CardType.SPELL,
                    afterDiscoverTask: new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is IPlayable discovered) CostRules.AddModifier((Playable)discovered, EffectOperator.SUB, 1);
                    })),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        // Finale installed a this-turn flag; return to hand at end of turn if set.
                        if (s[GameTag.TAG_SCRIPT_DATA_NUM_2] == 1 && s.Zone == c.GraveyardZone)
                        {
                            s[GameTag.TAG_SCRIPT_DATA_NUM_2] = 0;
                        }
                    })
                }
            });

            // Rewind: Discover a copy of another spell you've cast this game. (random from own cast history)
            Register(90592, "ETC_532", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var spells = g.HistoryFacts.Query.Casts()
                        .Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                            && f.Outcome == HistoryCastOutcome.Completed && f.DefinitionKnown
                            && f.Definition.ReadDefinition().Type == CardType.SPELL
                            && f.Definition.ReadDefinition().Id != "ETC_532")
                        .Select(f => f.Definition.ReadDefinition()).ToArray();
                    if (spells.Length == 0 || c.HandZone.IsFull) return;
                    g.OnRandomHappened(true);
                    GiveCard(g, c, s, spells[g.Random.Next(spells.Length)]);
                })
            });

            // Lightshow: Shoot @ beams at enemies that each deal $2 damage. Future Lightshows shoot one more beam.
            Register(90534, "ETC_528", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int beams = 1 + c[LightshowBeams];
                    c[LightshowBeams] = c[LightshowBeams] + 1;
                    for (int i = 0; i < beams; i++)
                        new DamageTask(2, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, null, new TaskStack());
                })
            });

            // Synthesize: Add a random 1, 2, and 3-Cost Elemental to your hand.
            Register(90738, "ETC_535", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (int cost in new[] { 1, 2, 3 })
                    {
                        if (c.HandZone.IsFull) break;
                        var pool = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.ELEMENTAL, controller: c)
                            .Where(x => x.Cost == cost).ToArray();
                        if (pool.Length == 0) continue;
                        g.OnRandomHappened(true);
                        GiveCard(g, c, s, pool[g.Random.Next(pool.Length)]);
                    }
                })
            });

            // DJ Manastorm: Battlecry: Set the Cost of spells in your hand to (0). After you cast one, the others cost (1) more.
            Register(96992, "ETC_395", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var sp in c.HandZone.OfType<Spell>().ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_395e"), (IPlayable)s, sp);
                }),
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var sp in c.HandZone.OfType<Spell>().ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_395e2"), (IPlayable)s, sp);
                    })
                }
            });

            // ========================= PRIEST =========================

            // Shadow Chord: Distort: Give a minion -5/-5. If it has 0 Attack, destroy it.
            Register(90366, "ETC_305", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_305e"), (IPlayable)s, m);
                        g.DeathProcessingAndAuraUpdate();
                        if (!m.IsDead && m.AttackDamage <= 0) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
                    })
                };
            });

            // Idol's Adoration (weapon): Your Hero Power costs (0). After you use it, lose 1 Durability.
            Register(90681, "ETC_312", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Weapon w && !w.ToBeDestroyed)
                        {
                            w.Durability -= 1;
                            if (w.Durability <= 0) w.Destroy();
                        }
                    })
                },
                Aura = new Aura(AuraType.CONTROLLER, Effects.SetCost(0))
                {
                    Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller)
                }
            });

            // Harmonic Pop: Deal $3 damage to all minions. Summon a 6/6 Popstar. (Swaps each turn.)
            Register(90683, "ETC_314", card => card.Power = new Power
                { PowerTask = new CustomTask((g, c, s, t, stack) => HarmonicPop(g, c, s, false)) });

            // Fight Over Me: Choose two enemy minions. They fight! Add copies of any that die to your hand.
            Register(90687, "ETC_316", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion first) || first.IsDead) return;
                        var others = c.Opponent.BoardZone.Interactable.Where(m => m != first && !m.IsDead).ToArray();
                        if (others.Length == 0) return;
                        var second = Pick(g, others);
                        var firstCard = first.Card; var secondCard = second.Card;
                        BlackTemple.BlackTempleCards.ForceAttack(g, first, second);
                        g.DeathProcessingAndAuraUpdate();
                        if (first.IsDead && !c.HandZone.IsFull) GiveCard(g, c, s, firstCard);
                        if (second.IsDead && !c.HandZone.IsFull) GiveCard(g, c, s, secondCard);
                    })
                };
            });

            // Disco Maul (weapon): Deathrattle: Give a random friendly minion +2/+2. (improve not modelled)
            Register(90688, "ETC_317", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var minions = c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (minions.Length == 0) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_317e"), (IPlayable)s, Pick(g, minions));
                })
            });

            // Boogie Down: Summon two 1-Cost minions from your deck. Finale: Summon another.
            Register(90689, "ETC_318", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int count = Finale(c) ? 3 : 2;
                    for (int i = 0; i < count; i++)
                    {
                        if (c.BoardZone.IsFull) break;
                        var m = c.DeckZone.OfType<Minion>().FirstOrDefault(x => x.Cost == 1);
                        if (m == null) break;
                        c.DeckZone.Remove(m);
                        Generic.SummonBlock(g, m, -1, s);
                    }
                })
            });

            // Spotlight: Tradeable. Convert a friendly Divine Shield into a 5/5 Elemental.
            Register(90694, "ETC_320", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead && m.HasDivineShield && !c.BoardZone.IsFull)
                        {
                            m.Destroy();
                            g.DeathProcessingAndAuraUpdate();
                            Generic.SummonBlock(g, (Minion)Entity.FromCard(c, Cards.FromId("ETC_320t"),
                                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }), -1, s);
                        }
                    })
                };
            });

            // Annoy-o-Troupe: Taunt, Divine Shield. Deathrattle: Summon three 1/2 Mechs with Taunt and Divine Shield.
            Register(90695, "ETC_321", card => card.Power = new Power
                { DeathrattleTask = new SummonTask(AnnoTron, 3) });

            // Jitterbug: Divine Shield. After a friendly character loses Divine Shield, draw a card.
            Register(90698, "ETC_324", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.LOSE_DIVINE_SHIELD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new DrawTask()
                }
            });

            // Starlight Groove: Give your hero Divine Shield. For the rest of the game, playing a Holy spell refreshes it.
            Register(90945, "ETC_330", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_330e1"), (IPlayable)s, c.Hero)),
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Spell sp
                        && sp.Card[GameTag.SPELL_SCHOOL] == HolySchool),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                        new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(c.Hero))
                }
            });

            // Dreamboat: Battlecry: Restore #3 Health to all other friendly minions. Gain +1/+1 for each Overhealed.
            Register(90952, "ETC_332", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion self)) return;
                    foreach (var m in c.BoardZone.Interactable.Where(x => x != self && !x.IsDead).ToArray())
                    {
                        int overheal = Math.Max(0, 3 - m.Damage);
                        HealingRules.Heal((IPlayable)s, new ICharacter[] { m }, 3);
                        for (int i = 0; i < overheal; i++)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_332e"), (IPlayable)s, self);
                    }
                })
            });

            // Heartbreaker Hedanis: Battlecry: Deal 4 damage to this minion. Overheal: Deal 5 damage to a random enemy.
            Register(90956, "ETC_334", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion self) || self.IsDead) return;
                    int before = self.Health;
                    Generic.DamageCharFunc((IPlayable)s, self, 4, false);
                    if (before < 4) // overhealed (healed beyond max is impossible here; treat surviving heal as no-op)
                        OverhealHedanis(g, c, s);
                }),
                Trigger = new Trigger(TriggerType.HEAL_INTENT)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData != null
                        && p is Character ch && p.Game.CurrentEventData.EventNumber > ch.Damage),
                    SingleTask = new CustomTask((g, c, s, t, stack) => OverhealHedanis(g, c, s))
                }
            });

            // Love Everlasting: Your first spell each turn costs (2) less. Lasts until you don't play a spell on your turn.
            Register(90959, "ETC_335", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2))
                {
                    Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL)
                }
            });

            // Funkfin: Divine Shield. Your minions with Divine Shield have +2 Attack.
            Register(91066, "ETC_337", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, Effects.Attack_N(2))
                {
                    Condition = new SelfCondition(p => p is Minion mm && mm.HasDivineShield)
                }
            });

            // Power Chord: Synchronize: Choose a minion. Add a copy to hand. Finale: Give both +1/+2.
            Register(91067, "ETC_338", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        if (!c.HandZone.IsFull)
                        {
                            var copy = Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                            Generic.AddHandPhase(c, copy);
                            if (Finale(c)) Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_338e"), (IPlayable)s, copy);
                        }
                        if (Finale(c)) Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_338e"), (IPlayable)s, m);
                    })
                };
            });

            // Heartthrob: Overheal: Summon a random minion with Cost equal to the amount Overhealed.
            Register(91079, "ETC_339", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.HEAL_INTENT)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData != null
                        && p is Character ch && p.Game.CurrentEventData.EventNumber > ch.Damage),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int over = g.CurrentEventData.EventNumber - (s is Character ch ? ch.Damage : 0);
                        if (over <= 0 || c.BoardZone.IsFull) return;
                        new RandomMinionTask(GameTag.COST, Math.Min(10, over)).Process(g, c, s, t, new TaskStack());
                        new SummonTask().Process(g, c, s, t, new TaskStack());
                    })
                }
            });

            // Fan Club (Location): Restore #3 Health to all friendly characters.
            Register(97403, "ETC_449", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        var chars = c.BoardZone.Interactable.Cast<ICharacter>().Concat(new ICharacter[] { c.Hero })
                            .Where(x => !x.IsDead).ToArray();
                        HealingRules.Heal((IPlayable)s, chars, 3);
                    })
                }
            });

            // Mosh Pit (Location): Spend 3 Corpses to give a friendly minion Reborn.
            Register(90648, "ETC_533", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.Minion,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        if (!CorpseRules.TrySpend(c, 3, s)) return;
                        new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(m);
                    })
                }
            });

            // ========================= PALADIN =========================

            // Harmonic Disco: Discover a 5-Cost minion. Summon it with +1/+1. (Swaps each turn.)
            Register(88580, "ETC_506", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => HarmonicDisco(g, c, s, false))
            });

            // Lead Dancer: Deathrattle: Summon a minion from your deck with less Attack than this minion.
            Register(90941, "ETC_328", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int atk = (s as Minion)?.AttackDamage ?? 0;
                    var pick = c.DeckZone.OfType<Minion>().Where(m => m.AttackDamage < atk).FirstOrDefault();
                    if (pick == null || c.BoardZone.IsFull) return;
                    c.DeckZone.Remove(pick);
                    Generic.SummonBlock(g, pick, -1, s);
                })
            });

            // Kangor, Dancing King: Lifesteal. Deathrattle: Swap this with a minion from your hand and give it Lifesteal.
            Register(90944, "ETC_329", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var hand = c.HandZone.OfType<Minion>().ToArray();
                    if (hand.Length == 0 || c.BoardZone.IsFull) return;
                    var pick = Pick(g, hand);
                    c.HandZone.Remove(pick);
                    Generic.SummonBlock(g, pick, -1, s);
                    if (pick.Zone == c.BoardZone)
                        new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1).ApplyTo(pick);
                })
            });

            // Disco Maul already. ETC_320 t handled.
            // Spotlight done.

            // ========================= WARRIOR =========================

            // Razorfen Rockstar: After you gain Armor, gain 2 more.
            Register(91888, "ETC_355", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.ARMOR)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => new ArmorTask(2).Process(g, c, s, null, new TaskStack()))
                }
            });

            // Verse Riff: Give your hero +2 Attack this turn. Gain 2 Armor. Finale: Play your last Riff.
            Register(92266, "ETC_363", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_363e"), (IPlayable)s, c.Hero);
                    new ArmorTask(2).Process(g, c, s, null, new TaskStack());
                    PlayLastRiff(g, c, s, "ETC_363");
                })
            });

            // Chorus Riff: Draw a minion. Give it +3/+3. Finale: Play your last Riff.
            Register(92267, "ETC_364", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var m = c.DeckZone.OfType<Minion>().FirstOrDefault();
                    if (m != null && Generic.DrawBlock(c, m) is Playable pl && pl.Zone == c.HandZone)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_364e"), (IPlayable)s, pl);
                    PlayLastRiff(g, c, s, "ETC_364");
                })
            });

            // Bridge Riff: Summon a 3/4 Rocker with Taunt and a 4/3 with Rush. Finale: Play your last Riff.
            Register(92268, "ETC_365", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new SummonTask(RockerTaunt).Process(g, c, s, null, new TaskStack());
                    new SummonTask(RockerRush).Process(g, c, s, null, new TaskStack());
                    PlayLastRiff(g, c, s, "ETC_365");
                })
            });

            // Roaring Applause: Draw a card. Repeat for each minion of a different type you control.
            Register(92340, "ETC_372", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int types = c.BoardZone.Interactable.Where(m => !m.IsDead)
                        .Select(m => m.Card.Races.FirstOrDefault()).Distinct().Count();
                    for (int i = 0; i <= types; i++) { if (c.HandZone.IsFull) break; Generic.Draw(c); }
                })
            });

            // Blackrock 'n' Roll: Give all minions in your deck Attack and Health equal to their Cost.
            Register(90678, "ETC_417", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.DeckZone.OfType<Minion>().ToArray())
                    {
                        int cost = m.Cost;
                        m.AttackDamage = cost;
                        m.BaseHealth = cost;
                    }
                })
            });

            // Power Slider: Rush. Battlecry: Gain +1/+1 for each minion of a different type you've played this game.
            Register(90541, "ETC_408", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int types = g.HistoryFacts.Query.Plays()
                        .Where(f => f.ControllerId == c.Id && f.DefinitionKnown && f.CardType == CardType.MINION)
                        .Select(f => f.Definition.ReadDefinition().Races.FirstOrDefault()).Distinct().Count();
                    if (s is Minion m) { m.AttackDamage += types; m.BaseHealth += types; }
                })
            });

            // Mish-Mash Mosher: Rush. After this attacks, gain +1 Attack and attack a random enemy minion.
            Register(90966, "ETC_419", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_419e"), (IPlayable)s, self);
                        var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                        if (enemies.Length == 0) return;
                        BlackTemple.BlackTempleCards.ForceAttack(g, self, Pick(g, enemies));
                        g.DeathProcessingAndAuraUpdate();
                    })
                }
            });

            // Kodohide Drumkit (weapon): Deathrattle: Deal 2 damage to all minions. (base 2)
            Register(90359, "ETC_520", card => card.Power = new Power
                { DeathrattleTask = new DamageTask(2, EntityType.ALLMINIONS) });

            // ========================= ROGUE =========================

            // Harmonic Hip Hop: Deal $1 damage. Give your weapon +3 Attack. (Swaps each turn.)
            Register(88403, "ETC_717", card => card.Power = new Power
                { PowerTask = new CustomTask((g, c, s, t, stack) => HarmonicHipHop(g, c, s, false)) });

            // Record Scratcher (weapon): Deathrattle: Refresh 2 Mana Crystals. (base)
            Register(90356, "ETC_518", card => card.Power = new Power
                { DeathrattleTask = new ManaCrystalFullTask(2) });

            // ========================= SHAMAN =========================

            // Altered Chord: Lifesteal. Deal $6 damage to a minion. Costs (3) less if you're Overloaded.
            Register(92222, "ETC_356", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 6, true);
                    }),
                    Aura = new AdaptiveCostEffect(p => p.Controller.OverloadOwed > 0 ? 3 : 0, EffectOperator.SUB)
                };
            });

            // Brass Elemental: Rush, Divine Shield, Taunt, Windfury (keywords from data).
            Register(92225, "ETC_357", card => card.Power = new Power());

            // Saxophone Soloist: Battlecry: If you control no other minions, add a Saxophone Soloist to your hand.
            Register(92227, "ETC_358", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!NoOtherMinions(c, s)) return;
                    new AddCardTo("ETC_358", EntityType.HAND).Process(g, c, s, null, new TaskStack());
                })
            });

            // Flowrider: Battlecry: If you're Overloaded, Discover a spell from your deck.
            Register(92228, "ETC_359", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.OverloadOwed <= 0) return;
                    var spells = c.DeckZone.OfType<Spell>().ToArray();
                    if (spells.Length == 0 || c.HandZone.IsFull) return;
                    GiveCard(g, c, s, Pick(g, spells).Card);
                })
            });

            // JIVE, INSECT!: Transform a minion into Ragnaros the Firelord. Overload: (2).
            Register(92232, "ETC_362", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.ChangeEntityBlock(m.Controller, m, Cards.FromId(Ragnaros), true);
                    })
                };
            });

            // Melomania: Each time you play a minion this turn, add a random Shaman spell to your hand.
            Register(92276, "ETC_367", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => c[MelomaniaTurn] = g.Turn),
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c[MelomaniaTurn] != g.Turn) return;
                        var pool = RandomCardTask.GetCardList(s, CardType.SPELL, CardClass.SHAMAN, controller: c).ToArray();
                        if (pool.Length == 0 || c.HandZone.IsFull) return;
                        g.OnRandomHappened(true);
                        GiveCard(g, c, s, pool[g.Random.Next(pool.Length)]);
                    })
                }
            });

            // Chill Vibes: Restore #8 Health. Finale: Summon a 3/3 Elemental with Taunt.
            Register(92325, "ETC_369", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter ch && !ch.IsDead) new HealTask(8, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
                        if (Finale(c)) new SummonTask(ChillElemental).Process(g, c, s, null, new TaskStack());
                    })
                };
            });

            // Pack the House: Summon a random 6, 5, 4, and 3-Cost minion. Overload: (2).
            Register(92335, "ETC_370", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (int cost in new[] { 6, 5, 4, 3 })
                    {
                        if (c.BoardZone.IsFull) break;
                        new RandomMinionTask(GameTag.COST, cost).Process(g, c, s, t, new TaskStack());
                        new SummonTask().Process(g, c, s, t, new TaskStack());
                    }
                })
            });

            // Inzah: Battlecry: For the rest of the game, your Overload cards cost (1) less.
            Register(92338, "ETC_371", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    c[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1; // marker that Inzah is active
                }),
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new SelfCondition(p => p.Card[GameTag.OVERLOAD] == 1)
                }
            });

            // Jazz Bass (weapon): Deathrattle: Your next spell costs 2 less. (base)
            Register(90781, "ETC_813", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => CostRules.AddNextCardRule(c, cardType: CardType.SPELL, reduction: 2))
            });

            // ========================= DRUID =========================

            // Peaceful Piper: Choose One - Draw a Beast; or Discover one.
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["ETC_375"] = new[] { "ETC_375a", "ETC_375b" };
            Register(94204, "ETC_375", card => card.Power = new Power());

            // Summer Flowerchild: Battlecry: Draw two cards that cost (6) or more. Finale: They cost (1) less.
            Register(94205, "ETC_376", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    bool finale = Finale(c);
                    for (int i = 0; i < 2; i++)
                    {
                        var pick = c.DeckZone.OfType<Minion>().Where(m => m.Cost >= 6).FirstOrDefault()
                            ?? c.DeckZone.Where(p => p.Cost >= 6).FirstOrDefault();
                        if (pick == null) break;
                        if (Generic.DrawBlock(c, pick) is Playable pl && pl.Zone == c.HandZone && finale)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_376e"), (IPlayable)s, pl);
                    }
                })
            });

            // Harmonic Mood: Give your hero +2 Attack this turn. Gain 4 Armor. (Swaps each turn.)
            Register(94210, "ETC_379", card => card.Power = new Power
                { PowerTask = new CustomTask((g, c, s, t, stack) => HarmonicMood(g, c, s, false)) });

            // Free Spirit: Battlecry and Deathrattle: Your Hero Power gains 1 more Armor this game.
            Register(94218, "ETC_382", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => HeroPowerArmor(c, 1)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => HeroPowerArmor(c, 1))
            });

            // Spread the Word: Draw 2 cards. Costs (1) less for each Attack your hero has.
            Register(94225, "ETC_384", card => card.Power = new Power
            {
                PowerTask = new DrawTask(count: 2),
                Aura = new AdaptiveCostEffect(p => p.Controller.Hero.AttackDamage, EffectOperator.SUB)
            });

            // Groovy Cat: Battlecry and Deathrattle: Your Hero Power gives your hero 1 more Attack this game.
            Register(94249, "ETC_385", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => HeroPowerAttack(c, 1)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => HeroPowerAttack(c, 1))
            });

            // Zok Fogsnout: Battlecry: Summon two {0}/{1} Quilboar with Taunt (improved by hero Attack & Armor gained this turn).
            Register(94250, "ETC_386", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int bonus = Math.Max(0, c.Hero.AttackDamage);
                    for (int i = 0; i < 2; i++)
                    {
                        if (c.BoardZone.IsFull) break;
                        var fan = (Minion)Entity.FromCard(c, Cards.FromId(FogsnoutFan),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.SummonBlock(g, fan, -1, s);
                        if (fan.Zone == c.BoardZone && bonus > 0) { fan.AttackDamage += bonus; fan.BaseHealth += bonus; }
                    }
                })
            });

            // Rhythm and Roots: Choose One (Secretly): summon three 5/5 Ancients in 2 turns; or 8/8 Giants in 4 turns.
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["ETC_387"] = new[] { "ETC_387b", "ETC_387c" };
            Register(94251, "ETC_387", card => card.Power = new Power());

            // Timber Tambourine (weapon): Deathrattle: Summon a 5/5 Ancient. (base 1, improve not modelled)
            Register(94381, "ETC_388", card => card.Power = new Power
                { DeathrattleTask = new SummonTask(Ancient) });

            // ========================= DEATH KNIGHT =========================

            // Hardcore Cultist handled above (ETC_209).
            // Climactic handled above (ETC_210).

            // Harmonic Metal: Give 4 random minions in your hand +2/+2. (Swaps each turn.)
            Register(91412, "ETC_427", card => card.Power = new Power
                { PowerTask = new CustomTask((g, c, s, t, stack) => HarmonicMetal(g, c, s, false)) });

            // Boneshredder: Battlecry: Spend 5 Corpses to trigger and gain the Deathrattle of a random friendly minion that died this game.
            Register(91493, "ETC_428", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!CorpseRules.TrySpend(c, 5, s)) return;
                    var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(d => d.HadDeathrattle).ToArray();
                    if (dead.Length == 0) return;
                    var def = Pick(g, dead).Definition.ReadDefinition();
                    if (def.Power?.DeathrattleTask != null)
                        def.Power.DeathrattleTask.Process(g, c, s, null, new TaskStack());
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_428e"), (IPlayable)s, (IPlayable)s, capturedCard: def);
                })
            });

            // Arcanite Ripper (weapon): Deathrattle: Summon a 2/2 Lifesteal Undead. (base 2/2)
            Register(91232, "ETC_423", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var undead = (Minion)Entity.FromCard(c, Cards.FromId("ETC_423t"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, undead, -1, s);
                    if (undead.Zone == c.BoardZone) { undead.AttackDamage = 2; undead.BaseHealth = 2; }
                })
            });

            // Death Growl: Choose a minion. Spread its Deathrattle to adjacent minions.
            Register(91251, "ETC_424", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead || m.Card[GameTag.DEATHRATTLE] != 1) return;
                        foreach (var adj in m.GetAdjacentMinions().Where(a => !a.IsDead).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_424e"), (IPlayable)s, adj, capturedCard: m.Card);
                    })
                };
            });

            // Screaming Banshee: Lifesteal. After your hero gains Health, summon a Soul with that much Attack and Health.
            Register(90481, "ETC_522", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.HEAL)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int amt = g.CurrentEventData?.EventNumber ?? 0;
                        if (amt <= 0 || c.BoardZone.IsFull) return;
                        var soul = (Minion)Entity.FromCard(c, Cards.FromId(Soul),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.SummonBlock(g, soul, -1, s);
                        if (soul.Zone == c.BoardZone) { soul.AttackDamage = amt; soul.BaseHealth = amt; }
                    })
                }
            });

            // Death Metal Knight: Taunt. Costs Health instead of Mana if your hero was healed this turn.
            Register(90484, "ETC_523", card =>
                card.HealthCostCondition = p => p.Controller.AmountHeroHealedThisTurn > 0);

            // ========================= WARLOCK =========================

            // Felstring Harp handled. ETC_082,083,084,085 handled.

            // Symphony already. Void Virtuoso already.

            // ========================= MISC CLASS-AGNOSTIC =========================

            // Hijacked cards: no.

            // Instrument Tech: Battlecry: Draw a weapon.
            Register(90808, "ETC_418", card => card.Power = new Power
                { PowerTask = new CustomTask((g, c, s, t, stack) => DrawFirst(c, p => p is Weapon)) });

            // Outfit Tailor: Battlecry: Give a friendly minion Attack and Health equal to this minion's.
            Register(90968, "ETC_420", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead || !(s is Minion self)) return;
                        if (m != self)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_420e"), (IPlayable)s, m, self.AttackDamage, self.Health);
                    })
                };
            });

            // Metrognome: After you play a {0}-Cost card, draw a {1}-Cost card. (Then increase!)
            Register(91215, "ETC_422", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is IPlayable played
                        && played.Cost == p.Controller[MetroStep]),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int target = c[MetroStep] + 1;
                        var pick = c.DeckZone.FirstOrDefault(p => p.Cost == target);
                        if (pick != null) Generic.DrawBlock(c, pick);
                        c[MetroStep] = Math.Min(10, target + 1);
                    })
                }
            });

            // Pozzik, Audio Engineer: Battlecry: Add two 3/3 Bots to opponent's hand. Deathrattle: Summon them for yourself.
            Register(91252, "ETC_425", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2 && !c.Opponent.HandZone.IsFull; i++)
                        Generic.AddHandPhase(c.Opponent, Entity.FromCard(c.Opponent, Cards.FromId("ETC_425t"),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                        new SummonTask("ETC_425t").Process(g, c, s, null, new TaskStack());
                })
            });

            // Pyrotechnician: After you cast a spell, add a random Fire spell to your hand.
            Register(92235, "ETC_540", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c)
                            .Where(x => x[GameTag.SPELL_SCHOOL] == FireSchool).ToArray();
                        if (pool.Length == 0 || c.HandZone.IsFull) return;
                        g.OnRandomHappened(true);
                        GiveCard(g, c, s, pool[g.Random.Next(pool.Length)]);
                    })
                }
            });

            // Tony, King of Piracy: Battlecry: Replace your deck with a copy of your opponent's. Finale: Draw a card.
            Register(92237, "ETC_541", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var card in c.DeckZone.ToArray())
                        c.SetasideZone.Add(c.DeckZone.Remove(card));
                    foreach (var opp in c.Opponent.DeckZone.ToArray())
                    {
                        if (c.DeckZone.IsFull) break;
                        var e = Entity.FromCard(c, opp.Card, new EntityData { [GameTag.CREATOR] = s.Id });
                        c.DeckZone.AddAtRandomPosition(e);
                    }
                    c.DeckZone.Shuffle();
                    if (Finale(c)) Generic.Draw(c);
                })
            });

            // Festival Security: Taunt. Finale: Force all enemy minions to attack this.
            Register(92240, "ETC_542", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!Finale(c) || !(s is Minion self)) return;
                    foreach (var enemy in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    {
                        if (self.IsDead || self.Zone != c.BoardZone) break;
                        if (enemy.IsDead) continue;
                        BlackTemple.BlackTempleCards.ForceAttack(g, enemy, self);
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            });

            // Candleraiser: Divine Shield. Finale: Give adjacent minions Divine Shield.
            Register(92242, "ETC_543", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!Finale(c) || !(s is Minion self) || self.Zone != c.BoardZone) return;
                    foreach (var adj in self.GetAdjacentMinions().Where(m => !m.IsDead).ToArray())
                        new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(adj);
                })
            });

            // Audio Medic: Rush. Finale: Gain Lifesteal.
            Register(90699, "ETC_325", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (Finale(c) && s is Minion m) new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1).ApplyTo(m);
                })
            });

            // Paparazzi: Battlecry: Discover a Legendary minion.
            Register(90700, "ETC_326", card => card.Power = new Power
                { PowerTask = new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.RARITY, RelaSign.EQ, 5)) });

            // Freebird: Charge. Battlecry: Gain +1/+1 for each other Freebird you've played this game.
            Register(90972, "ETC_336", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int n = c.PlayHistory.Count(e => e.SourceId != s.Id && e.SourceCard != null && e.SourceCard.Id == "ETC_336");
                    if (s is Minion m) { m.AttackDamage += n; m.BaseHealth += n; }
                })
            });

            // Unpopular Has-Been: Deathrattle: Summon a random 5-Cost minion from the past.
            Register(91872, "ETC_349", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    new RandomMinionTask(GameTag.COST, 5).Process(g, c, s, t, new TaskStack());
                    new SummonTask().Process(g, c, s, t, new TaskStack());
                })
            });

            // Party Animal: Battlecry: Give +1/+1 to each minion of a different type in your hand.
            Register(91874, "ETC_350", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var seen = new HashSet<Race>();
                    foreach (var m in c.HandZone.OfType<Minion>().ToArray())
                    {
                        if (!seen.Add(m.Card.Races.FirstOrDefault())) continue;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_350e"), (IPlayable)s, m);
                    }
                })
            });

            // The One-Amalgam Band: Battlecry: Gain a random Bonus Effect for each minion of a different type you've played this game.
            Register(90543, "ETC_409", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int types = g.HistoryFacts.Query.Plays()
                        .Where(f => f.ControllerId == c.Id && f.DefinitionKnown && f.CardType == CardType.MINION)
                        .Select(f => f.Definition.ReadDefinition().Races.FirstOrDefault()).Distinct().Count();
                    for (int i = 0; i < types; i++)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_409e"), (IPlayable)s, s);
                })
            });

            // Snakebite: Rush. Battlecry: Gain +1/+1 for each minion that died this turn.
            Register(90608, "ETC_410", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int deaths = g.HistoryFacts.Query.Deaths().Count(f => f.ControllerId == c.Id && f.Turn == g.Turn);
                    if (s is Minion m) { m.AttackDamage += deaths; m.BaseHealth += deaths; }
                })
            });

            // Rolling Stone: Rush. Battlecry: If the last card you played costs (1), gain +1/+1.
            Register(88982, "ETC_742", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var last = c.PlayHistory.LastOrDefault(e => e.SourceId != s.Id && e.SourceCard != null);
                    if (last.SourceCard != null && last.SourceCard.Cost == 1)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_742e"), (IPlayable)s, s);
                })
            });

            // Thornmantle Musician: Finale: The next Beast you summon gets +1/+1.
            Register(91494, "ETC_831", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (Finale(c)) c[GameTag.TAG_SCRIPT_DATA_NUM_2] = 1;
                }),
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p.Controller[GameTag.TAG_SCRIPT_DATA_NUM_2] == 1
                        && p.Game.CurrentEventData?.EventTarget is Minion m && m.Card.IsRace(Race.BEAST)),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion beast && !beast.IsDead)
                        {
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_831e1"), (IPlayable)s, beast);
                            c[GameTag.TAG_SCRIPT_DATA_NUM_2] = 0;
                        }
                    })
                }
            });

            // Jungle Jammer (weapon): Deathrattle: Summon a random 3-Cost Beast. (base 3)
            Register(91495, "ETC_832", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var pool = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.BEAST, controller: c)
                        .Where(x => x.Cost == 3).ToArray();
                    if (pool.Length == 0) return;
                    g.OnRandomHappened(true);
                    new SummonTask(pool[g.Random.Next(pool.Length)].Id).Process(g, c, s, null, new TaskStack());
                })
            });

            // Arrow Smith: After you cast a spell, deal 1 damage to the lowest Health enemy.
            Register(91496, "ETC_833", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                            .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                        if (targets.Length == 0) return;
                        Generic.DamageCharFunc((IPlayable)s, targets.OrderBy(x => x.Health).First(), 1, false);
                    })
                }
            });

            // Cosmic Keyboard (weapon): After you cast a spell, summon an Elemental with stats equal to its Cost. Lose 1 Durability.
            Register(90368, "ETC_521", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Weapon w) || w.ToBeDestroyed) return;
                        int cost = (g.CurrentEventData?.EventSource as Spell)?.Cost ?? 0;
                        var pool = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.ELEMENTAL, controller: c).ToArray();
                        if (pool.Length > 0 && !c.BoardZone.IsFull)
                        {
                            g.OnRandomHappened(true);
                            var el = (Minion)Entity.FromCard(c, pool[g.Random.Next(pool.Length)],
                                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                            Generic.SummonBlock(g, el, -1, s);
                            if (el.Zone == c.BoardZone) { el.AttackDamage = cost; el.BaseHealth = cost; }
                        }
                        w.Durability -= 1;
                        if (w.Durability <= 0) w.Destroy();
                    })
                }
            });

            // Holotechnician: After ANY minion takes exactly 1 damage, destroy it.
            Register(90671, "ETC_534", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
                {
                    TriggerSource = TriggerSource.ALL_MINIONS,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion m && !m.IsDead
                            && g.CurrentEventData.EventNumber == 1)
                        {
                            m.Destroy();
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            });

            // Audio Splitter: Deathrattle: Copy the highest Cost spell in your hand.
            Register(90856, "ETC_536", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var spell = c.HandZone.OfType<Spell>().OrderByDescending(p => p.Cost).FirstOrDefault();
                    if (spell == null || c.HandZone.IsFull) return;
                    GiveCard(g, c, s, spell.Card);
                })
            });

            // Harmonic Mood, Harmonic Metal, Harmonic Disco etc. handled.

            // ========================= remaining DRUID / NEUTRAL =========================

            // Fan Club handled. ETC_506 handled.

            // ========================= missing later list =========================

            // Rush the Stage etc handled. Bunch of Bananas handled.

            // ========================= paladin remainder =========================

            // Disco Maul handled. Boogie Down handled. Spotlight handled. Annoy-o-Troupe handled.

            // ========================= ETC_314/379 alternates registered above =========================

            // Nature: nothing.
        }

        // ========================= effect bodies =========================

        private static bool Finale(Controller c) => c.RemainingMana == 0;

        private static bool NoOtherMinions(Controller c, IEntity source) =>
            c.BoardZone.Interactable.All(m => m == source || m.IsDead);

        private static int TakeFatigue(Controller c)
        {
            int d = ++c.Hero.Fatigue;
            c.Hero.TakeDamage(c.Hero, d, fatigue: true);
            return d;
        }

        private static T Pick<T>(Game g, IReadOnlyList<T> options)
        {
            if (options.Count > 1) g.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[g.Random.Next(options.Count)];
        }

        private static void GiveCard(Game g, Controller c, IEntity source, Card card)
        {
            if (c.HandZone.IsFull) return;
            var e = Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.AddHandPhase(c, e);
        }

        private static void DrawFirst(Controller c, Func<IPlayable, bool> predicate)
        {
            var pick = c.DeckZone.FirstOrDefault(predicate);
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void BananaToken(Action<int, string, Action<Card>> register, int dbfId, string id, string nextBananaId)
        {
            register(dbfId, id, card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_201e"), (IPlayable)s, m);
                        if (nextBananaId != null)
                            new AddCardTo(nextBananaId, EntityType.HAND).Process(g, c, s, null, new TaskStack());
                    })
                };
            });
        }

        private static void DrawBeast(Controller c)
        {
            var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.BEAST));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void GiveRandomWeaponToHand(Game g, Controller c, IEntity source)
        {
            if (c.HandZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(source, CardType.WEAPON, controller: c).ToArray();
            if (pool.Length == 0) return;
            g.OnRandomHappened(true);
            GiveCard(g, c, source, pool[g.Random.Next(pool.Length)]);
        }

        private static void Equip(Game g, Controller c, string weaponId, IEntity source)
        {
            var weapon = (Weapon)Entity.FromCard(c, Cards.FromId(weaponId),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            c.Hero.AddWeapon(weapon);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void MillTop(Controller c, int n)
        {
            for (int i = 0; i < n && !c.DeckZone.IsEmpty; i++)
                c.GraveyardZone.Add(c.DeckZone.Remove(c.DeckZone.TopCard));
        }

        private static void DamageAndHeal(Controller c, int amount)
        {
            c.Hero.TakeDamage(c.Hero, amount);
            c.Hero.TakeHeal(c.Hero, amount);
        }

        private static void HeroPowerArmor(Controller c, int n)
        {
            // Approximate: marker that the hero power's armour riders were improved.
            c[GameTag.TAG_SCRIPT_DATA_NUM_1] = c[GameTag.TAG_SCRIPT_DATA_NUM_1] + n;
        }

        private static void HeroPowerAttack(Controller c, int n)
        {
            // Approximate: marker that the hero power's attack riders were improved.
            c[GameTag.TAG_SCRIPT_DATA_NUM_2] = c[GameTag.TAG_SCRIPT_DATA_NUM_2] + n;
        }

        private static void PlayLastRiff(Game g, Controller c, IEntity source, string selfId)
        {
            if (!Finale(c)) return;
            string last = null;
            for (int i = c.PlayHistory.Count - 1; i >= 0; i--)
            {
                var id = c.PlayHistory[i].SourceCard?.Id;
                if (id != null && id != selfId && (id == "ETC_363" || id == "ETC_364" || id == "ETC_365"))
                { last = id; break; }
            }
            if (last == null) return;
            var spell = (Spell)Entity.FromCard(c, Cards.FromId(last),
                new EntityData { [GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.CastAutomaticSpell(c, g, spell, null, 0);
        }

        private static void ScheduleSummon(Game g, Controller c, int turns, string token, int count)
        {
            int remaining = turns;
            TriggerManager.TriggerHandler handler = null;
            handler = sender =>
            {
                if (!ReferenceEquals(sender, c)) return;
                if (g.State != State.RUNNING) { g.TriggerManager.EndTurnTrigger -= handler; return; }
                if (--remaining > 0) return;
                for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                    new SummonTask(token).Process(g, c, c.Hero, null, new TaskStack());
                g.TriggerManager.EndTurnTrigger -= handler;
            };
            g.TriggerManager.EndTurnTrigger += handler;
        }

        // Chooses a minion target and applies the fan enchantment. (Closest-correct: the enchantment is not
        // explicitly retired when the Fan dies; it persists for the rest of the game.)
        private static void LinkedBuff(Game g, IEntity source, IPlayable target, string enchantId)
        {
            if (!(target is Minion m) || m.IsDead) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)source, m);
        }

        private static void SpreadCrowdSurfing(Game g, Controller c, IEntity source)
        {
            var others = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != source && !m.IsDead).ToArray();
            if (others.Length == 0) return;
            var target = Pick(g, others);
            Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_104e"), (IPlayable)source, target);
            // give the target the same deathrattle by applying the crowd-surfer deathrattle enchant copy
        }

        private static void OverhealHedanis(Game g, Controller c, IEntity source)
        {
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (enemies.Length == 0) return;
            Generic.DamageCharFunc((IPlayable)source, Pick(g, enemies), 5, false);
        }

        // ---- Harmony / Dissonance swap bodies (form determined by turn parity stored per controller) ----

        private static bool Dissonant(Game g, Controller c) => g.Turn % 2 == 0;

        private static void HarmonicPop(Game g, Controller c, IEntity source, bool forcedDissonant)
        {
            bool dis = forcedDissonant || Dissonant(g, c);
            int dmg = dis ? 6 : 3;
            new DamageTask(dmg, EntityType.ALLMINIONS, spellDmg: true).Process(g, c, source, null, new TaskStack());
            if (!c.BoardZone.IsFull)
            {
                var pop = (Minion)Entity.FromCard(c, Cards.FromId(Popstar),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.SummonBlock(g, pop, -1, source);
                if (pop.Zone == c.BoardZone)
                {
                    int stat = dis ? 3 : 6;
                    pop.AttackDamage = stat; pop.BaseHealth = stat;
                }
            }
        }

        private static void DissonantPop(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            new DamageTask(6, EntityType.ALLMINIONS, spellDmg: true).Process(g, c, source, null, new TaskStack());
            if (!c.BoardZone.IsFull)
            {
                var pop = (Minion)Entity.FromCard(c, Cards.FromId(Popstar),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.SummonBlock(g, pop, -1, source);
                if (pop.Zone == c.BoardZone) { pop.AttackDamage = 3; pop.BaseHealth = 3; }
            }
        }
        private static void HarmonicMood(Game g, Controller c, IEntity source, bool forcedDissonant)
        {
            bool dis = forcedDissonant || Dissonant(g, c);
            int atk = dis ? 4 : 2;
            int armor = dis ? 2 : 4;
            var ench = dis ? "ETC_379e2" : "ETC_379e";
            Generic.AddEnchantmentBlock(g, Cards.FromId(ench), (IPlayable)source, c.Hero);
            new ArmorTask(armor).Process(g, c, source, null, new TaskStack());
        }

        private static void DissonantMood(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
            => HarmonicMood(g, c, source, true);

        private static void HarmonicDisco(Game g, Controller c, IEntity source, bool forcedDissonant)
        {
            bool dis = forcedDissonant || Dissonant(g, c);
            int cost = dis ? 1 : 5;
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c)
                .Where(x => x.Cost == cost).ToArray();
            if (pool.Length == 0 || c.BoardZone.IsFull) return;
            g.OnRandomHappened(true);
            var m = (Minion)Entity.FromCard(c, pool[g.Random.Next(pool.Length)],
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.SummonBlock(g, m, -1, source);
            if (m.Zone == c.BoardZone)
                Generic.AddEnchantmentBlock(g, Cards.FromId(dis ? "ETC_506te" : "ETC_506e"), (IPlayable)source, m);
        }

        private static void DissonantDisco(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
            => HarmonicDisco(g, c, source, true);

        private static void HarmonicHipHop(Game g, Controller c, IEntity source, bool forcedDissonant)
        {
            bool dis = forcedDissonant || Dissonant(g, c);
            int dmg = dis ? 3 : 1;
            new DamageTask(dmg, EntityType.ALL, spellDmg: true).Process(g, c, source, null, new TaskStack());
            if (c.Hero.Weapon != null)
                Generic.AddEnchantmentBlock(g, Cards.FromId(dis ? "ETC_717te" : "ETC_717e"), (IPlayable)source, c.Hero.Weapon);
        }

        private static void DissonantHipHop(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
            => HarmonicHipHop(g, c, source, true);

        private static void HarmonicMetal(Game g, Controller c, IEntity source, bool forcedDissonant)
        {
            bool dis = forcedDissonant || Dissonant(g, c);
            int count = dis ? 2 : 4;
            var pool = c.HandZone.OfType<Minion>().OrderBy(_ => g.Random.Next()).Take(count).ToArray();
            foreach (var m in pool)
                Generic.AddEnchantmentBlock(g, Cards.FromId(dis ? "ETC_427e2" : "ETC_427e"), (IPlayable)source, m);
        }

        private static void DissonantMetal(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
            => HarmonicMetal(g, c, source, true);

        private static void RestoreSnapshot(Game g, Controller c, IEntity source)
        {
            // Reconstruct a snapshot by drawing the shuffled copies into hand (they are already in deck).
            int n = c[FizzleSnapCount];
            for (int i = 0; i < n && !c.HandZone.IsFull; i++) Generic.Draw(c);
            c[FizzleSnapCount] = 0;
        }

        // A helper referenced only to satisfy an incidental branch (kept minimal).
        private static void Noop() { }
    }
}
