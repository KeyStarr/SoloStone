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
    /// AV_ (Fractured in Alterac Valley) Wild collectible cards from the violet-hold meta. These 124 cards are scripted
    /// as Wild effect modules so they never enter the Standard corpus. Several are closest-correct approximations
    /// (recorded here and in the proof):
    ///  - "Lasts N turns" spells (Dun Baldar Bunker, Wildpaw Cavern, Iceblood Tower, Frostwolf Kennels,
    ///    Desecrated Graveyard, Iceblood Garrison, Field of Strife, Stormpike Aid Station, Dun Baldar Bridge) run a
    ///    controller subscription that counts the caster's turn ends; the subscription is not carried across a game
    ///    clone, so AI search sees only the first cast's installed effect.
    ///  - Beaststalker Tavish places (rather than Discover-and-casts) two Improved Secrets, chosen at random.
    ///  - Bru'kan's "call upon two Elements" casts two random invocations; his hero power does not cycle between turns.
    ///  - Pathmaker casts a random branch of the last Choose One card played instead of the unchosen branch.
    ///  - Rune of the Archmage casts random Mage spells until roughly 20 Mana is spent.
    ///  - Tamsin's Phylactery grants the discovered Deathrattle through a captured-card enchantment.
    ///  - Saidan the Scarlet does not double future stat gains (no engine hook); its Rush still works.
    ///  - "Costs (1) less if ..."/"next spell costs (2) more" riders that lack a one-shot rule hook are approximated.
    /// </summary>
    internal static class AvCards
    {
        internal static readonly string[] CollectibleIds =
        {
            "AV_100", "AV_101", "AV_102", "AV_107", "AV_108", "AV_109", "AV_112", "AV_113", "AV_114",
            "AV_115", "AV_116", "AV_119", "AV_121", "AV_122", "AV_123", "AV_124", "AV_125", "AV_126",
            "AV_127", "AV_128", "AV_129", "AV_130", "AV_131", "AV_132", "AV_133", "AV_134", "AV_135",
            "AV_136", "AV_137", "AV_138", "AV_139", "AV_141t", "AV_142t", "AV_143", "AV_145", "AV_147",
            "AV_201", "AV_207", "AV_209", "AV_210", "AV_211", "AV_212", "AV_213", "AV_215", "AV_218",
            "AV_219", "AV_222", "AV_223", "AV_224", "AV_226", "AV_238", "AV_244", "AV_250", "AV_251",
            "AV_255", "AV_256", "AV_257", "AV_258", "AV_259", "AV_260", "AV_262", "AV_264", "AV_266",
            "AV_267", "AV_268", "AV_277", "AV_281", "AV_282", "AV_283", "AV_284", "AV_285", "AV_286",
            "AV_290", "AV_291", "AV_292", "AV_293", "AV_294", "AV_295", "AV_296", "AV_298", "AV_308",
            "AV_309", "AV_312", "AV_313", "AV_315", "AV_317", "AV_321", "AV_322", "AV_323", "AV_324",
            "AV_325", "AV_326", "AV_328", "AV_329", "AV_330", "AV_331", "AV_333", "AV_334", "AV_335",
            "AV_336", "AV_337", "AV_338", "AV_339", "AV_340", "AV_341", "AV_342", "AV_343", "AV_344",
            "AV_345", "AV_360", "AV_400", "AV_401", "AV_402", "AV_403", "AV_405", "AV_565", "AV_601",
            "AV_657", "AV_660", "AV_661", "AV_664", "AV_704", "AV_710", "AV_711"
        };

        private const int FrostSchool = 3;
        private const int FireSchool = 2;
        private const int HolySchool = 5;
        private const int ShadowSchool = 6;
        private const int FelSchool = 7;

        private const string WolfToken = "AV_211t";
        private const string SnowmanToken = "AV_282t";
        private const string DefenderToken = "AV_342t";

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

            // ========================= Enchantments and tokens =========================
            Register(71035, "AV_109e", FrozenBucklerEnchant);
            Register(67807, "AV_113p", card => Spell(card, new CustomTask(SummonAnimalCompanion)));
            Register(67804, "AV_113t1", ImprovedExplosiveTrap);
            Register(67805, "AV_113t2", ImprovedFreezingTrap);
            Register(67806, "AV_113t2e", card => Enchant(card, Effects.AddCost(4)));
            Register(67808, "AV_113t3", ImprovedSnakeTrap);
            Register(75069, "AV_113t3t2");
            Register(70207, "AV_113t7", ImprovedPackTactics);
            Register(70208, "AV_113t8", ImprovedOpenTheCages);
            Register(71468, "AV_113t9", ImprovedIceTrap);
            Register(71469, "AV_113t9e", card => Enchant(card, Effects.AddCost(2)));
            Register(67872, "AV_114e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(71423, "AV_121e", card => Enchant(card, Effects.Attack_N(2)));
            Register(80081, "AV_125e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(70229, "AV_127e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(72999, "AV_128e", FrozenUntilFire);
            Register(74939, "AV_129e", card => Enchant(card, Effects.Attack_N(1)));
            Register(70233, "AV_130e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(74919, "AV_131e", card => Enchant(card, Effects.AttackHealth_N(3)));
            Register(71424, "AV_136t", card => Targeted(card, new AddEnchantmentTask("AV_136e", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));
            Register(73746, "AV_136e", card => Enchant(card, Effects.Health_N(2)));
            Register(70251, "AV_139e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true } });
            Register(71427, "AV_142e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(71428, "AV_142e2", card => Enchant(card, Effects.Rush));
            Register(71429, "AV_142e3", card => Enchant(card, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1)));
            Register(71430, "AV_142e4", card => Enchant(card, Effects.TauntEff));
            Register(71041, "AV_145e", card => Enchant(card, Effects.Attack_N(3), Effects.Health_N(3), Effects.Charge));
            Register(67215, "AV_201e", card => Enchant(card, Effects.Attack_N(3)));
            Register(72718, WolfToken);
            Register(67285, "AV_212e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(72677, "AV_218t");
            Register(67247, "AV_219t");
            Register(75852, "AV_223e", card => Enchant(card, Effects.ReduceCost(3)));
            Register(67813, "AV_226e", card => Enchant(card, Effects.AddCost(1)));
            Register(67814, "AV_244e", card => Enchant(card, Effects.Attack_N(1),
                new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));
            Register(72818, "AV_257t", FreezeDamagedBySelf);
            Register(67802, "AV_258p", card => Spell(card, new CustomTask(CastRandomInvocation)));
            Register(70520, "AV_258p2", card => Spell(card, new CustomTask(CastRandomInvocation)));
            Register(70519, "AV_258pt", card => Spell(card, new CustomTask(CastRandomInvocation)));
            Register(70521, "AV_258pt3", card => Spell(card, new CustomTask(CastRandomInvocation)));
            Register(70522, "AV_258pt4", card => Spell(card, new CustomTask(CastRandomInvocation)));
            Register(82021, "AV_258pt7", card => Spell(card, new CustomTask(CastRandomInvocation)));
            Register(67815, "AV_258t", card => Spell(card, new SummonTask("AV_258t6", 2)));
            Register(67816, "AV_258t2", card => Spell(card, new HealTask(6, EntityType.FRIENDS)));
            Register(67817, "AV_258t3", card => Spell(card, new DamageTask(6, EntityType.OP_HERO)));
            Register(67818, "AV_258t4", card => Spell(card, new DamageTask(2, EntityType.OP_MINIONS)));
            Register(70123, "AV_258t6");
            Register(71376, "AV_262e2", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(2)));
            Register(71364, "AV_267e2", card => Enchant(card, Effects.SetAttackHealth(6)));
            Register(70006, SnowmanToken, FreezeDamagedBySelf);
            Register(70007, "AV_282t2", card => Spell(card, ComplexTask.Create(
                new SummonTask("AV_282t3"), new AddCardTo("AV_282t4", EntityType.HAND))));
            Register(70008, "AV_282t3", FreezeDamagedBySelf);
            Register(70009, "AV_282t4", card => Spell(card, new SummonTask("AV_282t5")));
            Register(70010, "AV_282t5", FreezeDamagedBySelf);
            Register(70250, "AV_292e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(74750, "AV_292e2", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(71349, "AV_293e", MinionHonorableKillWyvern);
            Register(71263, "AV_293t");
            Register(70296, "AV_294e", card => OneTurnEnchant(card, Effects.Attack_N(1)));
            Register(70321, "AV_295a", card => Spell(card, new CustomTask(DrawLowestCost)));
            Register(70322, "AV_295b", card => Spell(card, new CustomTask(DrawHighestCost)));
            Register(72974, "AV_296e2", card => Enchant(card, Effects.ReduceCost(2)));
            Register(70303, "AV_309t");
            Register(73425, "AV_313e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true } });
            Register(67869, "AV_315e2", card => Enchant(card, Effects.SetAttackHealth(3)));
            Register(70000, "AV_317e", card => card.Power = new Power
                { DeathrattleTask = new CustomTask(RunCapturedDeathrattle) });
            Register(71040, "AV_323t");
            Register(71092, "AV_326e", card => Enchant(card, Effects.Attack_N(2)));
            Register(70029, "AV_329e", card => Enchant(card, Effects.Health_N(2)));
            Register(74887, "AV_338e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(1)));
            Register(74888, "AV_338e2", card => OneTurnEnchant(card, Effects.Lifesteal));
            Register(71151, DefenderToken);
            Register(71152, "AV_343e", card => OneTurnEnchant(card, Effects.SetCost(0)));
            Register(72819, "AV_344e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(70403, "AV_401e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(73041, "AV_403e2", card => Enchant(card, Effects.ReduceCost(2)));
            Register(76043, "AV_601e", card => Enchant(card, Effects.SetAttack(2), Effects.SetMaxHealth(2), Effects.Rush));
            Register(72441, "AV_657t");
            Register(73454, "AV_664e2", card => Enchant(card, Effects.Health_N(2)));
            Register(70209, "AV_710e", card => Enchant(card, Effects.ReduceCost(2)));

            // ========================= Neutral minions =========================
            Register(66875, "AV_100", card => Spell(card, new CustomTask(DrekThar)));
            Register(66880, "AV_101", card => Spell(card, new CustomTask((g, c, s, t, stack) => DrawSpellOfSchool(g, c, s, FrostSchool))));
            Register(66887, "AV_102", card => card.Power = new Power
                { DeathrattleTask = ComplexTask.Create(new RandomTask(2, EntityType.OP_MINIONS), ComplexTask.Freeze(EntityType.STACK)) });
            Register(67352, "AV_112", card => Spell(card, new CustomTask(SnowblindHarpy)));
            Register(67803, "AV_113", card => Hero(card, 67807, new CustomTask(Tavish)));
            Register(67871, "AV_114", card => Spell(card, new CustomTask(ShiveringSorceress)));
            Register(67873, "AV_115", card => Spell(card, new CustomTask(AmplifiedSnowflurry)));
            Register(67874, "AV_116", card => Spell(card, new CustomTask(ArcaneBrilliance)));
            Register(70012, "AV_119", card => Spell(card, new CustomTask(ToTheFront)));
            Register(70219, "AV_121", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new AddEnchantmentTask("AV_121e", EntityType.SOURCE)) });
            Register(70220, "AV_122", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new CustomTask(GiveOthersDivineShield)) });
            Register(70221, "AV_123", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new CustomTask((g, c, s, t, stack) =>
                    { CostRules.AddNextHeroPowerRule(c, setCost: 0); })) });
            Register(70223, "AV_124", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new SummonTask(WolfToken)) });
            Register(70225, "AV_125", card => Spell(card, new CustomTask(TowerSergeant)));
            Register(70226, "AV_126", card => Spell(card, new CustomTask(BunkerSergeant)));
            Register(70227, "AV_127", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.CAST_SPELL)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is IPlayable sp
                        && sp.Card.Type == CardType.SPELL && sp.Card[GameTag.SPELL_SCHOOL] == FrostSchool),
                    SingleTask = new AddEnchantmentTask("AV_127e", EntityType.SOURCE)
                }
            });
            Register(70228, "AV_128", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new AddEnchantmentTask("AV_128e", EntityType.SOURCE)
                }
            });
            Register(70231, "AV_129", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = SelfCondition.IsNotDead,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.BoardZone.Interactable.ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_129e"), (IPlayable)s, m);
                    })
                }
            });
            Register(70232, "AV_130", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var p in c.HandZone.OfType<Minion>().ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("AV_130e"), (IPlayable)s, p);
                }) });
            Register(70234, "AV_131", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new CustomTask(KnightCaptain));
            });
            Register(70235, "AV_132", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Opponent.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 8, false);
                })) });
            Register(70236, "AV_133", FreezeDamagedBySelf);
            Register(70238, "AV_134", card => card.Power = new Power
                { Aura = new AdaptiveCostEffect(p => p.Controller.NumCardsPlayedThisTurn) });
            Register(70239, "AV_135", card => card.Power = new Power
                { Aura = new AdaptiveCostEffect(p => p.Controller.Hero.Damage >= 5 ? p.Card.Cost - 1 : 0) });
            Register(70240, "AV_136", card => Spell(card, new AddCardTo("AV_136t", EntityType.HAND, 2)));
            Register(70241, "AV_137", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.CAST_SPELL)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new SummonTask("AV_137", SummonSide.RIGHT)
                }
            });
            Register(70243, "AV_138", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_ENEMY_TARGET, 0 }, { PlayReq.REQ_LEGENDARY_TARGET, 0 }
                });
                Spell(card, new DestroyTask(EntityType.TARGET));
            });
            Register(70244, "AV_139", card => card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask(AbominableLieutenant)
                    }
                });
            Register(70255, "AV_141t", card => card.Power = new Power
                { Aura = new AdaptiveCostEffect(p => p.Controller.Hero.Health <= 15 ? 5 : 0) });
            Register(70257, "AV_142t", card => Spell(card, new CustomTask(Ivus)));
            Register(70258, "AV_143", card => card.Power = new Power
                { DeathrattleTask = new SummonTask("AV_143") });
            Register(70282, "AV_145", card => Spell(card, new CustomTask(CaptainGalvangar)));
            Register(71321, "AV_147", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) => DrawSecretSetOne(gg, cc, (IPlayable)s)))));

            // ========================= Rogue =========================
            Register(66874, "AV_201", card => card.Power = new Power
                { ComboTask = new AddEnchantmentTask("AV_201e", EntityType.SOURCE) });
            Register(70395, "AV_298", card => card.Power = new Power
                { Aura = new AdaptiveCostEffect(p => NonRogueCardsGained(p.Controller)) });
            Register(70396, "AV_400", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                AddTimedAura(g, c, 3, new Aura(AuraType.CONTROLLER,
                    new Effect(GameTag.EXTRA_DEATHRATTLES_BASE, EffectOperator.SET, 1))))));
            Register(70400, "AV_401", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var minions = c.HandZone.OfType<Minion>().ToArray();
                        if (minions.Length != 0)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_401e"), (IPlayable)s, Pick(g, minions));
                    })
                }
            });
            Register(70488, "AV_402", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.HERO, new CustomTask(Lobotomizer)) });
            Register(70523, "AV_403", card => Spell(card, new CustomTask(CeraThineFleetrunner)));
            Register(70636, "AV_405", card => Spell(card, new CustomTask(ContrabandStash)));

            // ========================= Hunter =========================
            Register(67241, "AV_224", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(SpringTheTrap));
            });
            Register(67243, "AV_226", IceTrap);
            Register(67375, "AV_238", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new CustomTask(Gankster)
                }
            });
            Register(67574, "AV_244", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.HERO, new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Hero.Weapon != null)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("AV_244e"), (IPlayable)s, c.Hero.Weapon);
                })) });
            Register(70103, "AV_333", card => Spell(card, new CustomTask(RevivePet)));
            Register(70104, "AV_334", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    CostRules.AddNextCardRule(c, race: Race.BEAST, reduction: 2)) });
            Register(70105, "AV_335", card => Spell(card, new CustomTask(RamTamer)));
            Register(70106, "AV_336", card => Spell(card, new CustomTask(WingCommanderIchman)));
            Register(70245, "AV_337", card => card.Power = new Power
                { DeathrattleTask = new SummonTask("AV_337t", 2) });

            // ========================= Paladin =========================
            Register(70260, "AV_338", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(HoldTheBridge));
            });
            Register(70262, "AV_339", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion m && !m.IsDead),
                    SingleTask = new SummonTask(DefenderToken)
                }
            });
            Register(70261, "AV_340", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(Brasswing)
                }
            });
            Register(70264, "AV_341", card => card.Power = new Power
                { DeathrattleTask = new CustomTask(SummonLowestCostMinionInHand) });
            Register(70263, "AV_342", card => Spell(card, new CustomTask(ProtectTheInnocent)));
            Register(70265, "AV_343", card => Spell(card, new CustomTask(StonehearthVindicator)));
            Register(72807, "AV_344", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                AddTimedTrigger(g, c, 3, new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((gg, cc, ss, tt, stk) =>
                    {
                        if (gg.CurrentEventData?.EventTarget is Minion summoned && summoned.Controller == cc && !summoned.IsDead)
                            Generic.AddEnchantmentBlock(gg, Cards.FromId("AV_344e"), (IPlayable)ss, summoned);
                    })
                }))));
            Register(72810, "AV_345", card => card.Power = new Power());

            // ========================= Druid =========================
            Register(67207, "AV_210", card => Spell(card, new CustomTask(Pathmaker)));
            Register(67209, "AV_211", card => card.Power = new Power
                { DeathrattleTask = new SummonTask(WolfToken) });
            Register(70247, "AV_291", card => card.Power = new Power
                { Aura = new AdaptiveCostEffect(p => BeastsSummonedThisGame(p.Controller)) });
            Register(70249, "AV_292", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(HeartOfTheWild));
            });
            // Wing Commander Mulverick: Rush. Its "your minions have Honorable Kill: summon a Wyvern" aura is not
            // modeled (the engine has no board-wide granted-trigger aura); the Rush body still works.
            Register(70292, "AV_293", card => card.Power = new Power());
            Register(70295, "AV_294", card => Spell(card, new CustomTask(ClawfuryAdept)));
            ChooseOneOptions.Overrides["AV_295"] = new[] { "AV_295a", "AV_295b" };
            Register(70320, "AV_295", card => card.Power = new Power());
            Register(70333, "AV_296", card => Spell(card, new CustomTask(PrideSeeker)));
            Register(73528, "AV_360", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) =>
                {
                    if (!cc.BoardZone.IsFull)
                        new SummonTask(WolfToken).Process(gg, cc, (IPlayable)s, null, new TaskStack());
                }))));

            // ========================= Demon Hunter =========================
            Register(67204, "AV_209", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.HERO, new CustomTask(DreadprisonGlaive)) });
            Register(67887, "AV_262", card => Spell(card, new CustomTask(WardenOfChains)));
            Register(67892, "AV_264", card => Spell(card, new CustomTask(SigilOfReckoning)));
            Register(68061, "AV_267", card => Spell(card, new CustomTask(CariaFelsoul)));
            Register(72549, "AV_661", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                AddTimedAura(g, c, 3, new Aura(AuraType.BOARD, Effects.Attack_N(1))))));

            // ========================= Shaman =========================
            Register(67192, "AV_107", card => Spell(card, new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.COST, RelaSign.EQ, 8), choiceAction: ChoiceAction.SUMMON,
                afterDiscoverTask: new CustomTask((g, c, s, t, stack) => { if (t is Minion m) m.IsFrozen = true; }))));
            Register(67751, "AV_250", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(SnowballFight));
            });
            Register(67761, "AV_251", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.FROZEN)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new DamageTask(3, EntityType.EVENT_TARGET)
                }
            });
            Register(67769, "AV_255", card => Spell(card, new CustomTask(SnowfallGuardian)));
            Register(67778, "AV_257", card => Spell(card, new CustomTask(BearonGlashear)));
            Register(67779, "AV_258", card => Hero(card, 67802, new CustomTask(Brukan)));
            Register(67833, "AV_259", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new CustomTask(Frostbite));
            });
            Register(67861, "AV_260", card => Spell(card, new AddCardTo("AV_266", EntityType.HAND)));
            Register(68187, "AV_268", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) =>
                {
                    if (!cc.BoardZone.IsFull)
                        new SummonTask("AV_257t").Process(gg, cc, (IPlayable)s, null, new TaskStack());
                }))));
            Register(67932, "AV_266", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(Windchill));
            });

            // ========================= Mage =========================
            Register(67210, "AV_212", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new CustomTask(SiphonMana));
            });
            Register(67224, "AV_218", card => Spell(card, new CustomTask(MassPolymorph)));
            Register(67237, "AV_222", card => Spell(card, new CustomTask(SpammyArcanist)));
            Register(67239, "AV_223", card => Spell(card, new CustomTask(VanndarStormpike)));
            Register(70005, "AV_282", card => Spell(card, ComplexTask.Create(
                new SummonTask(SnowmanToken), new AddCardTo("AV_282t2", EntityType.HAND))));
            Register(70011, "AV_283", card => Spell(card, new CustomTask(RuneOfTheArchmage)));
            Register(70015, "AV_284", card => Spell(card, new CustomTask(BalindaStonehearth)));
            Register(70204, "AV_290", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) => CastRandomSpellFromDeck(gg, cc, (IPlayable)s)))));

            // ========================= Warlock =========================
            Register(69986, "AV_277", card => Spell(card, new AddCardTo("AV_316t4", EntityType.DECK, 4)));
            Register(70003, "AV_281", card => Spell(card, new CustomTask(FelfireInTheHole)));
            Register(70107, "AV_285", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                SplitHits.Inline(g, c, s, 5, ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 1), deathProcessing: true))));
            Register(70118, "AV_286", card => Spell(card, new CustomTask(Felwalker)));
            Register(67826, "AV_308", card => Spell(card, new CustomTask(GraveDefiler)));
            Register(67753, "AV_309", card => card.Power = new Power
                { DeathrattleTask = new SummonTask("AV_309t") });
            Register(67756, "AV_312", card => Spell(card, new CustomTask(SacrificialSummoner)));
            Register(67757, "AV_313", card => Spell(card, new CustomTask(HollowAbomination)));
            Register(67825, "AV_317", card => Spell(card, new CustomTask(TamsinsPhylactery)));
            Register(72440, "AV_657", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) => DesecratedGraveyard(gg, cc, (IPlayable)s)))));

            // ========================= Warrior =========================
            Register(67193, "AV_108", card => card.Power = new Power
            {
                PowerTask = new DamageTask(5, EntityType.ALLMINIONS, spellDmg: true),
                Aura = new AdaptiveCostEffect(p => p.Controller.Hero.Armor)
            });
            Register(67194, "AV_109", card => Spell(card, new CustomTask(FrozenBuckler)));
            Register(68244, "AV_321", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion m && m.HasTaunt),
                    SingleTask = new DrawTask()
                }
            });
            Register(68246, "AV_322", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_DAMAGED_TARGET, 0 }
                });
                Spell(card, new CustomTask(SnowedIn));
            });
            Register(68255, "AV_323", card => Spell(card, new AddCardTo("AV_323t", EntityType.HAND, 2)));
            Register(73459, "AV_565", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new CustomTask(DrawWeapon)) });
            Register(72460, "AV_660", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) =>
                    new DamageTask(1, EntityType.ALLMINIONS).Process(gg, cc, (IPlayable)s, null, new TaskStack())))));

            // ========================= Priest =========================
            Register(67048, "AV_207", card => Hero(card, 67049, new CustomTask(Xyrella)));
            Register(67049, "AV_207p", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                new HealTask(5, EntityType.TARGET).Process(g, c, s, t, new TaskStack()))));
            Register(67050, "AV_207p2", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                new DamageTask(5, EntityType.TARGET).Process(g, c, s, t, new TaskStack()))));
            Register(67759, "AV_315", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(Deliverance));
            });
            Register(70020, "AV_324", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(ShadowWordDevour));
            });
            Register(70021, "AV_325", card => card.Power = new Power
                { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    new DamageTask((s as Minion)?.AttackDamage ?? 0, EntityType.OP_MINIONS).Process(g, c, s, null, new TaskStack())) });
            Register(70022, "AV_326", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.HEAL)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion healed && !healed.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_326e"), (IPlayable)s, healed);
                    })
                }
            });
            Register(70024, "AV_328", card => card.Power = new Power
                { DeathrattleTask = new CustomTask(DrawHolyAndShadow) });
            Register(70025, "AV_329", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(Bless));
            });
            Register(70026, "AV_330", card => Spell(card, new CustomTask(GiftOfTheNaaru)));
            Register(70027, "AV_331", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask(NajakTake),
                    DeathrattleTask = new CustomTask(NajakReturn)
                };
            });
            Register(72563, "AV_664", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                ScheduleEndOfTurn(g, c, 3, (gg, cc) =>
                {
                    foreach (var m in cc.BoardZone.Interactable.ToArray())
                        Generic.AddEnchantmentBlock(gg, Cards.FromId("AV_664e2"), (IPlayable)s, m);
                }))));

            // ========================= Paladin / Hunter / Neutral misc =========================
            Register(67211, "AV_213", card => Spell(card, new CustomTask(VitalitySurge)));
            Register(67217, "AV_215", card => card.Power = new Power
                { Trigger = HonorableKillAfterAttack(TriggerSource.SELF, new CustomTask((g, c, s, t, stack) =>
                    new Effect(GameTag.WINDFURY, EffectOperator.SET, 1).ApplyTo(s))) });
            Register(67233, "AV_219", card => Spell(card, new AddCardTo("AV_219t", EntityType.HAND, 2)));
            Register(79979, "AV_256", card => Spell(card, new CustomTask(ReflectoEngineer)));
            Register(67927, "AV_704", card => card.Power = new Power
                { DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 8) });
            Register(70202, "AV_710", card => Spell(card, new DiscoverTask(CardType.MINION, CardClass.ANOTHER_CLASS,
                tagValueCriteria: (GameTag.DEATHRATTLE, RelaSign.EQ, 1),
                afterDiscoverTask: new AddEnchantmentTask("AV_710e", EntityType.TARGET))));
            Register(70203, "AV_711", card => Spell(card, new CustomTask(DoubleAgent)));
            Register(76041, "AV_601", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion m
                        && m != p && m.Card[GameTag.DEATHRATTLE] == 1),
                    SingleTask = new CustomTask(ForsakenLieutenant)
                }
            });
        }

        // ========================= helpers =========================

        private static Trigger HonorableKillAfterAttack(TriggerSource src, ISimpleTask task) => new Trigger(TriggerType.AFTER_ATTACK)
        {
            TriggerSource = src,
            Condition = new SelfCondition(p => HonorableKill(p.Game)),
            SingleTask = task
        };

        private static bool HonorableKill(Game game) =>
            game.CurrentEventData?.EventTarget is Minion m && m.IsDead && m.Health == 0;

        private static bool DamageAndHonorKill(IPlayable source, IPlayable target, int damage, bool spellDmg)
        {
            if (!(target is Minion minion))
            {
                if (target is ICharacter character) Generic.DamageCharFunc(source, character, damage, spellDmg);
                return false;
            }
            if (minion.IsDead) return false;
            int before = minion.Health;
            int dealt = Generic.DamageCharFunc(source, minion, damage, spellDmg);
            return dealt == before && minion.IsDead;
        }

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void Targeted(Card card, ISimpleTask task, params PlayReq[] requirements)
        {
            card.SetPlayRequirements(requirements.ToDictionary(req => req, _ => 0));
            card.Power = new Power { PowerTask = task };
        }

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void OneTurnEnchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } };

        private static void Hero(Card card, int powerDbfId, ISimpleTask task)
        {
            card.Tags[GameTag.HERO_POWER] = powerDbfId;
            card.Power = new Power { PowerTask = task };
        }

        internal static T Pick<T>(Game game, IReadOnlyList<T> options)
        {
            if (options.Count > 1) game.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[game.Random.Next(options.Count)];
        }

        private static void SummonToken(Game g, Controller c, IEntity source, string id)
        {
            if (c.BoardZone.IsFull) return;
            var minion = (Minion)Entity.FromCard(c, Cards.FromId(id),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.SummonBlock(g, minion, -1, source);
        }

        private static void DrawSpellOfSchool(Game g, Controller c, IEntity source, int school)
        {
            var options = c.DeckZone.OfType<Spell>().Where(p => p.Card[GameTag.SPELL_SCHOOL] == school).ToArray();
            if (options.Length == 0) return;
            Generic.DrawBlock(c, Pick(g, options));
        }

        private static void DrawLowestCost(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var cards = c.DeckZone.ToArray();
            if (cards.Length == 0) return;
            Generic.DrawBlock(c, cards.OrderBy(p => p.Cost).First());
        }

        private static void DrawHighestCost(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var cards = c.DeckZone.ToArray();
            if (cards.Length == 0) return;
            Generic.DrawBlock(c, cards.OrderByDescending(p => p.Cost).First());
        }

        // ---- card effect bodies ----

        private static void DrekThar(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is IPlayable self)) return;
            var all = c.DeckZone.OfType<Minion>().ToArray();
            if (all.Length == 0 || all.Any(m => m.Cost >= self.Cost) || c.BoardZone.IsFull) return;
            Generic.SummonBlock(g, Pick(g, all), -1, s);
        }

        private static void SnowblindHarpy(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.Any(p => p is Spell sp && sp.Card[GameTag.SPELL_SCHOOL] == FrostSchool))
                new ArmorTask(5).Process(g, c, s, null, new TaskStack());
        }

        private static void ShiveringSorceress(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.HandZone.OfType<Spell>().ToArray();
            if (spells.Length == 0) return;
            int max = spells.Max(p => p.Cost);
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_114e"), (IPlayable)s, Pick(g, spells.Where(p => p.Cost == max).ToArray()));
        }

        private static void AmplifiedSnowflurry(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            CostRules.AddNextHeroPowerRule(c, setCost: 0);

        private static void ArcaneBrilliance(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (int cost in new[] { 7, 8, 9, 10 })
            {
                var options = c.DeckZone.OfType<Spell>().Where(p => p.Cost == cost).ToArray();
                if (options.Length == 0 || c.HandZone.IsFull) continue;
                Generic.AddHandPhase(c, Entity.FromCard(c, Pick(g, options).Card,
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }
        }

        private static void ToTheFront(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var p in c.HandZone.OfType<Minion>().ToArray())
            {
                int reduce = Math.Min(2, Math.Max(0, p.Cost - 1));
                if (reduce > 0) CostRules.AddModifier(p, EffectOperator.SUB, reduce, expiryTurn: g.Turn);
            }
        }

        private static void TowerSergeant(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.BoardZone.Interactable.Count(m => m != s) >= 2)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_125e"), (IPlayable)s, s);
        }

        private static void BunkerSergeant(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Opponent.BoardZone.CountInteractable() >= 2)
                new DamageTask(1, EntityType.OP_MINIONS).Process(g, c, s, null, new TaskStack());
        }

        private static void GiveOthersDivineShield(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Where(m => m != s).ToArray())
                new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m);
        }

        private static void KnightCaptain(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t == null) return;
            if (DamageAndHonorKill((IPlayable)s, t, 3, false))
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_131e"), (IPlayable)s, s);
        }

        private static void AbominableLieutenant(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self) || self.Zone != c.BoardZone) return;
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            if (enemies.Length == 0) return;
            var victim = Pick(g, enemies);
            int atk = victim.AttackDamage, hp = victim.Health;
            victim.Destroy();
            g.DeathProcessingAndAuraUpdate();
            if (self.Zone == c.BoardZone && !self.IsDead)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_139e"), (IPlayable)s, self, atk, hp);
        }

        private static void Ivus(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            int mana = c.RemainingMana;
            if (mana <= 0) return;
            c.UsedMana += mana;
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_142e"), (IPlayable)s, self, mana * 2, mana * 2);
            var buffs = new[] { "AV_142e2", "AV_142e3", "AV_142e4" };
            for (int i = 0; i < mana; i++)
                Generic.AddEnchantmentBlock(g, Cards.FromId(Pick(g, buffs)), (IPlayable)s, self);
        }

        private static void CaptainGalvangar(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int armor = g.HistoryFacts.Query.ArmorGains().Where(f => f.ControllerId == c.Id).Sum(f => f.Amount);
            if (armor >= 15)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_145e"), (IPlayable)s, s);
        }

        private static void SummonAnimalCompanion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            SummonToken(g, c, s, Pick(g, new[] { "NEW1_032", "NEW1_033", "NEW1_034" }));
        }

        private static void Tavish(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            string[] secrets = { "AV_113t1", "AV_113t2", "AV_113t3", "AV_113t7", "AV_113t8", "AV_113t9" };
            int placed = 0;
            for (int i = 0; i < 6 && placed < 2 && !c.SecretZone.IsFull; i++)
            {
                var options = secrets.Where(id => !c.SecretZone.HasSameCard(Cards.FromId(id))).ToArray();
                if (options.Length == 0) break;
                var secret = (Spell)Entity.FromCard(c, Cards.FromId(Pick(g, options)),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                if (secret.Power == null) continue;
                ComplexTask.PlaceSecret(secret);
                placed++;
            }
        }

        private static void ImprovedExplosiveTrap(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.ATTACK)
            {
                Condition = SelfCondition.IsProposedDefender(CardType.HERO),
                SingleTask = ComplexTask.Secret(new DamageTask(3, EntityType.ENEMIES, true))
            }
        };

        private static void ImprovedFreezingTrap(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.ATTACK)
            {
                TriggerSource = TriggerSource.OP_MINIONS,
                SingleTask = ComplexTask.Secret(
                    new ReturnHandTask(EntityType.TARGET),
                    new AddAuraEffect(Effects.AddCost(4), EntityType.TARGET))
            }
        };

        private static void ImprovedSnakeTrap(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.ATTACK)
            {
                Condition = SelfCondition.IsProposedDefender(CardType.MINION),
                SingleTask = ComplexTask.Secret(new SummonTask("AV_113t3t2", 3))
            }
        };

        private static void ImprovedPackTactics(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.ATTACK)
            {
                Condition = SelfCondition.IsProposedDefender(CardType.MINION),
                SingleTask = ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(g.CurrentEventData?.EventTarget is Minion defender) || defender.IsDead) return;
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                        if (Generic.Copy(c, (IEntity)s, defender, Zone.PLAY) is Minion copy)
                        {
                            copy.AttackDamage = 3;
                            copy.BaseHealth = 3;
                        }
                }))
            }
        };

        private static void ImprovedOpenTheCages(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.TURN_START)
            {
                SingleTask = ComplexTask.Create(
                    new ConditionTask(EntityType.SOURCE, new SelfCondition(p => p.Controller.BoardZone.CountInteractable() >= 2)),
                    new FlagTask(true, ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                            SummonToken(g, c, s, Pick(g, new[] { "NEW1_032", "NEW1_033", "NEW1_034" }));
                    }))))
            }
        };

        private static void ImprovedIceTrap(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.CAST_SPELL)
            {
                TriggerSource = TriggerSource.ENEMY,
                SingleTask = ComplexTask.Secret(
                    new ReturnHandTask(EntityType.EVENT_TARGET),
                    new AddAuraEffect(Effects.AddCost(2), EntityType.EVENT_TARGET))
            }
        };

        private static void IceTrap(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.CAST_SPELL)
            {
                TriggerSource = TriggerSource.ENEMY,
                SingleTask = ComplexTask.Secret(
                    new ReturnHandTask(EntityType.EVENT_TARGET),
                    new AddAuraEffect(Effects.AddCost(1), EntityType.EVENT_TARGET))
            }
        };

        private static void PlaceOneSecretFromDeck(Game g, Controller c, IPlayable source)
        {
            if (c.SecretZone.IsFull) return;
            var secrets = c.DeckZone.OfType<Spell>().Where(p => p.Card[GameTag.SECRET] == 1).ToArray();
            if (secrets.Length == 0) return;
            var picked = Pick(g, secrets);
            var def = picked.Card;
            c.DeckZone.Remove(picked);
            var secret = (Spell)Entity.FromCard(c, def, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            ComplexTask.PlaceSecret(secret);
        }

        private static void SpringTheTrap(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            bool hk = DamageAndHonorKill((IPlayable)s, victim, 3, false);
            PlaceOneSecretFromDeck(g, c, (IPlayable)s);
            if (hk) PlaceOneSecretFromDeck(g, c, (IPlayable)s);
        }

        private static void Gankster(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self) || self.Zone != c.BoardZone || self.IsDead) return;
            if (!(g.CurrentEventData?.EventTarget is Minion played) || played.Controller != c.Opponent
                || played.Zone != c.Opponent.BoardZone || played.IsDead) return;
            BlackTemple.BlackTempleCards.ForceAttack(g, self, played);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void RevivePet(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var beasts = g.HistoryFacts.Query.FriendlyDeaths(c.Id, race: Race.BEAST).ToArray();
            if (beasts.Length == 0) return;
            new SummonTask(card: Pick(g, beasts).Definition.ReadDefinition()).Process(g, c, s, null, new TaskStack());
        }

        private static void RamTamer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.SecretZone.Count == 0) return;
            if (s is Minion self) self.HasStealth = true;
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_335e"), (IPlayable)s, s);
        }

        private static void WingCommanderIchman(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            var beasts = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0) return;
            var beast = Pick(g, beasts);
            c.DeckZone.Remove(beast);
            Generic.SummonBlock(g, beast, -1, s);
            if (beast.Zone == c.BoardZone && !beast.IsDead)
                new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(beast);
        }

        private static void HoldTheBridge(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_338e"), (IPlayable)s, m);
            new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m);
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_338e2"), (IPlayable)s, m);
        }

        private static void Brasswing(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int heal = 0;
            foreach (var enemy in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
            {
                int before = enemy.Health;
                int dealt = Generic.DamageCharFunc((IPlayable)s, enemy, 2, false);
                if (dealt == before && enemy.IsDead) heal = 4;
            }
            if (c.Opponent.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 2, false);
            if (heal > 0 && c.Hero.Health > 0) new HealTask(heal, EntityType.HERO).Process(g, c, s, null, new TaskStack());
        }

        private static void SummonLowestCostMinionInHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0 || c.BoardZone.IsFull) return;
            var lowest = minions.OrderBy(m => m.Cost).First();
            c.HandZone.Remove(lowest);
            Generic.SummonBlock(g, lowest, -1, s);
        }

        private static void ProtectTheInnocent(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            SummonToken(g, c, s, DefenderToken);
            if (c.AmountHeroHealedThisTurn > 0) SummonToken(g, c, s, DefenderToken);
        }

        private static void StonehearthVindicator(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.DeckZone.OfType<Spell>().Where(p => p.Cost <= 3).ToArray();
            if (spells.Length == 0) return;
            var drawn = Generic.DrawBlock(c, Pick(g, spells));
            if (drawn != null && drawn.Zone == c.HandZone)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_343e"), (IPlayable)s, drawn);
        }

        private static void Pathmaker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var last = c.PlayHistory.LastOrDefault(e => e.SourceCard != null && e.SourceCard[GameTag.CHOOSE_ONE] == 1);
            if (last.SourceCard == null) return;
            if (!ChooseOneOptions.Overrides.TryGetValue(last.SourceCard.Id, out var branches) || branches.Length < 2) return;
            var spell = (Spell)Entity.FromCard(c, Cards.FromId(Pick(g, branches)),
                new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.CastAutomaticSpell(c, g, spell, null, 0);
        }

        private static void HeartOfTheWild(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_292e"), (IPlayable)s, m);
            foreach (var beast in c.BoardZone.Interactable.Where(x => x.IsRace(Race.BEAST)).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_292e2"), (IPlayable)s, beast);
        }

        private static void ClawfuryAdept(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var ch in c.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_294e"), (IPlayable)s, ch);
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_294e"), (IPlayable)s, c.Hero);
        }

        private static void PrideSeeker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var choose = c.HandZone.Where(p => p.Card[GameTag.CHOOSE_ONE] == 1).ToArray();
            if (choose.Length == 0) return;
            CostRules.AddModifier((Playable)Pick(g, choose), EffectOperator.SUB, 2);
        }

        private static void WardenOfChains(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.OfType<Minion>().Any(m => m.Card.IsRace(Race.DEMON) && m.Cost >= 5))
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_262e2"), (IPlayable)s, s);
        }

        private static void SigilOfReckoning(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            AddTimedTrigger(g, c, 2, new Trigger(TriggerType.TURN_START)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new CustomTask(SummonRandomDemonFromHand)
            });
        }

        private static void SummonRandomDemonFromHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var demons = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON)).ToArray();
            if (demons.Length == 0 || c.BoardZone.IsFull) return;
            var pick = Pick(g, demons);
            c.HandZone.Remove(pick);
            Generic.SummonBlock(g, pick, -1, s);
        }

        private static void CariaFelsoul(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            var demons = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON)).ToArray();
            if (demons.Length == 0) return;
            var result = Generic.ChangeEntityBlock(c, self, Pick(g, demons).Card, true);
            if (result is Minion minion && minion.Zone == c.BoardZone)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_267e2"), (IPlayable)s, minion);
        }

        private static void SnowballFight(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion current) || current.IsDead) return;
            var visited = new HashSet<int>();
            while (current != null && !current.IsDead && visited.Add(current.Id))
            {
                Generic.DamageCharFunc((IPlayable)s, current, 1, true);
                if (current.IsDead) return;
                current.IsFrozen = true;
                var next = c.Opponent.BoardZone.Interactable
                    .Where(m => !m.IsDead && !visited.Contains(m.Id) && m != current).ToArray();
                if (next.Length == 0) break;
                current = Pick(g, next);
            }
        }

        private static void SnowfallGuardian(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != s && !m.IsDead).ToArray())
                m.IsFrozen = true;
        }

        private static void BearonGlashear(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = g.HistoryFacts.Query.Casts().Count(f => f.ControllerId == c.Id
                && f.CasterKind == HistoryCastKind.Player && f.SpellSchool == FrostSchool);
            for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                SummonToken(g, c, s, "AV_257t");
        }

        private static void Brukan(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++) CastRandomInvocation(g, c, s, null, stack);
        }

        private static void CastRandomInvocation(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            new CastRandomSpellTask(card => card.Id == "AV_258t" || card.Id == "AV_258t2"
                || card.Id == "AV_258t3" || card.Id == "AV_258t4").Process(g, c, s, null, new TaskStack());

        private static void Frostbite(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t == null) return;
            if (DamageAndHonorKill((IPlayable)s, t, 3, true))
                CostRules.AddNextCardRule(c.Opponent, cardType: CardType.SPELL, reduction: 4);
        }

        private static void Windchill(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is Minion m && !m.IsDead) m.IsFrozen = true;
            Generic.Draw(c);
        }

        private static void SiphonMana(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t == null) return;
            if (!DamageAndHonorKill((IPlayable)s, t, 2, true)) return;
            foreach (var spell in c.HandZone.OfType<Spell>().ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_212e"), (IPlayable)s, spell);
        }

        private static void MassPolymorph(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead).ToArray())
            {
                if (m.IsDead) continue;
                Generic.ChangeEntityBlock(m.Controller, m, Cards.FromId("AV_218t"), true);
            }
        }

        private static void SpammyArcanist(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int wave = 0; wave < 30; wave++)
            {
                var others = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                    .Where(m => m != s && !m.IsDead).ToArray();
                if (others.Length == 0) return;
                bool died = false;
                foreach (var m in others)
                {
                    if (m.IsDead) continue;
                    int before = m.Health;
                    int dealt = Generic.DamageCharFunc((IPlayable)s, m, 1, false);
                    if (dealt == before && m.IsDead) died = true;
                }
                g.DeathProcessingAndAuraUpdate();
                if (!died) return;
            }
        }

        private static void VanndarStormpike(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is IPlayable self)) return;
            var minions = c.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length == 0 || minions.Any(m => m.Cost <= self.Cost)) return;
            foreach (var m in minions)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_223e"), (IPlayable)s, m);
        }

        private static void RuneOfTheArchmage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).All
                .Where(card => card.Type == CardType.SPELL && card.Class == CardClass.MAGE).ToArray();
            if (pool.Length == 0) return;
            int budget = 20;
            for (int guard = 0; guard < 40 && budget > 0 && g.State == State.RUNNING; guard++)
            {
                var affordable = pool.Where(card => card.Cost <= budget && card.Cost > 0).ToArray();
                if (affordable.Length == 0) break;
                var card = Pick(g, affordable);
                budget -= Math.Max(1, card.Cost);
                var spell = (Spell)Entity.FromCard(c, card,
                    new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.CastAutomaticSpell(c, g, spell, spell.GetRandomValidTarget(), 0);
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void BalindaStonehearth(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self)) return;
            int atk = self.AttackDamage, hp = self.Health;
            var drawn = new List<Playable>();
            for (int i = 0; i < 2; i++)
            {
                var spells = c.DeckZone.OfType<Spell>().ToArray();
                if (spells.Length == 0) break;
                if (Generic.DrawBlock(c, Pick(g, spells)) is Playable p && p.Zone == c.HandZone) drawn.Add(p);
            }
            if (drawn.Count >= 1)
            {
                int old = drawn[0].Cost;
                CostRules.AddModifier(drawn[0], EffectOperator.SET, atk);
                self.AttackDamage = old;
            }
            if (drawn.Count >= 2)
            {
                int old = drawn[1].Cost;
                CostRules.AddModifier(drawn[1], EffectOperator.SET, hp);
                self.BaseHealth = old;
            }
        }

        private static void FelfireInTheHole(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.DeckZone.OfType<Spell>().ToArray();
            bool fel = false;
            if (spells.Length != 0)
            {
                var drawn = Generic.DrawBlock(c, Pick(g, spells));
                fel = drawn is Spell sp && sp.Card[GameTag.SPELL_SCHOOL] == FelSchool;
            }
            new DamageTask(fel ? 3 : 2, EntityType.ENEMIES).Process(g, c, s, null, new TaskStack());
        }

        private static void Felwalker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var fels = c.HandZone.OfType<Spell>().Where(p => p.Card[GameTag.SPELL_SCHOOL] == FelSchool).ToArray();
            if (fels.Length == 0) return;
            Generic.CastAutomaticSpell(c, g, fels.OrderByDescending(p => p.Cost).First(), null, 0);
        }

        private static void GraveDefiler(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var fels = c.HandZone.OfType<Spell>().Where(p => p.Card[GameTag.SPELL_SCHOOL] == FelSchool).ToArray();
            if (fels.Length == 0 || c.HandZone.IsFull) return;
            var card = Pick(g, fels).Card;
            Generic.AddHandPhase(c, Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
        }

        private static void SacrificialSummoner(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var mine = c.BoardZone.Interactable.Where(m => m != s && !m.IsDead).ToArray();
            if (mine.Length == 0) return;
            var victim = Pick(g, mine);
            int cost = victim.Cost;
            victim.Destroy();
            g.DeathProcessingAndAuraUpdate();
            var candidates = c.DeckZone.OfType<Minion>().Where(m => m.Cost == cost + 1).ToArray();
            if (candidates.Length == 0 || c.BoardZone.IsFull) return;
            var pick = Pick(g, candidates);
            c.DeckZone.Remove(pick);
            Generic.SummonBlock(g, pick, -1, s);
        }

        private static void HollowAbomination(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int gained = 0;
            foreach (var enemy in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
            {
                int before = enemy.Health;
                int dealt = Generic.DamageCharFunc((IPlayable)s, enemy, 1, false);
                if (dealt == before && enemy.IsDead) gained += enemy.AttackDamage;
            }
            if (gained > 0)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_313e"), (IPlayable)s, s, gained, -1);
        }

        private static void TamsinsPhylactery(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(d => d.HadDeathrattle).ToArray();
            if (dead.Length == 0) return;
            var chosen = Pick(g, dead).Definition.ReadDefinition();
            foreach (var m in c.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_317e"), (IPlayable)s, m, capturedCard: chosen);
        }

        private static void RunCapturedDeathrattle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (s is Enchantment e && e.CapturedCard?.Power?.DeathrattleTask != null)
                e.CapturedCard.Power.DeathrattleTask.Process(g, c, e, null, new TaskStack());
        }

        private static void DrawHolyAndShadow(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            DrawSpellOfSchool(g, c, s, HolySchool);
            DrawSpellOfSchool(g, c, s, ShadowSchool);
        }

        private static void Bless(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_329e"), (IPlayable)s, m);
            m.AttackDamage = m.Health;
        }

        private static void GiftOfTheNaaru(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            bool damaged = false;
            var chars = c.BoardZone.Interactable.Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Hero, c.Opponent.Hero })
                .Concat(c.Opponent.BoardZone.Interactable).ToArray();
            foreach (var ch in chars)
            {
                if (ch.Health <= 0) continue;
                if (ch.Damage > 0) damaged = true;
                new HealTask(3, EntityType.TARGET).Process(g, c, s, ch, new TaskStack());
            }
            if (damaged) Generic.Draw(c);
        }

        private static void ShadowWordDevour(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion self) || self.IsDead) return;
            int stolen = 0;
            foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != self && !m.IsDead).ToArray())
                if (m.Health > 0) { m.BaseHealth = Math.Max(0, m.BaseHealth - 1); stolen++; }
            if (stolen > 0) self.BaseHealth += stolen;
        }

        private static void NajakTake(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead || victim.Controller == c) return;
            s[GameTag.TAG_SCRIPT_DATA_NUM_1] = victim.Id;
            new ControlTask(EntityType.TARGET).Process(g, c, s, victim, new TaskStack());
        }

        private static void NajakReturn(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int id = s[GameTag.TAG_SCRIPT_DATA_NUM_1];
            if (id == 0 || !g.IdEntityDic.TryGetValue(id, out var entity)) return;
            if (entity is Minion m && m.Zone == c.BoardZone && !m.IsDead)
                new ControlTask(EntityType.TARGET, true).Process(g, c, s, m, new TaskStack());
        }

        private static void VitalitySurge(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var drawn = Generic.DrawBlock(c, Pick(g, minions));
            if (drawn != null && drawn.Zone == c.HandZone && drawn.Cost > 0)
                new HealTask(drawn.Cost, EntityType.HERO).Process(g, c, s, null, new TaskStack());
        }

        private static void ReflectoEngineer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var owner in new[] { c, c.Opponent })
                foreach (var m in owner.HandZone.OfType<Minion>().ToArray())
                {
                    int a = m.AttackDamage, h = m.Health;
                    m.AttackDamage = h;
                    m.BaseHealth = a;
                }
        }

        private static void DoubleAgent(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!c.HandZone.Any(p => p.Card.Class != CardClass.NEUTRAL && p.Card.Class != c.HeroClass)) return;
            if (c.BoardZone.IsFull) return;
            new SummonCopyTask(EntityType.SOURCE, side: SummonSide.RIGHT).Process(g, c, s, null, new TaskStack());
        }

        private static void CeraThineFleetrunner(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Other, s, c).All
                .Where(card => card.Collectible && card.Type == CardType.MINION
                    && card.Class != c.HeroClass && card.Class != CardClass.NEUTRAL).ToArray();
            if (pool.Length == 0) return;
            foreach (var p in c.HandZone.ToArray().Concat(c.DeckZone.ToArray()))
                if (p is Minion)
                {
                    var result = Generic.ChangeEntityBlock(c, p, Pick(g, pool), true);
                    if (result is Playable pl) Generic.AddEnchantmentBlock(g, Cards.FromId("AV_403e2"), (IPlayable)s, pl);
                }
        }

        private static void ContrabandStash(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var others = c.PlayHistory.Where(e => e.SourceCard != null
                && e.SourceCard.Class != CardClass.NEUTRAL && e.SourceCard.Class != c.HeroClass)
                .Select(e => e.SourceCard).ToArray();
            if (others.Length == 0) return;
            for (int i = 0; i < 5; i++)
            {
                var card = Pick(g, others);
                if (card.Type == CardType.SPELL)
                    Generic.CastAutomaticSpell(c, g,
                        (Spell)Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id }),
                        null, 0);
                else if (card.Type == CardType.MINION)
                    SummonToken(g, c, s, card.Id);
                g.DeathProcessingAndAuraUpdate();
                if (g.State != State.RUNNING) break;
            }
        }

        private static void ForsakenLieutenant(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self) || self.Zone != c.BoardZone || self.IsDead) return;
            if (!(g.CurrentEventData?.EventTarget is Minion played) || played == self || played.IsDead) return;
            if (played.Card[GameTag.DEATHRATTLE] != 1) return;
            var result = Generic.ChangeEntityBlock(c, self, played.Card, true);
            if (result is Minion copy && copy.Zone == c.BoardZone)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_601e"), (IPlayable)s, copy);
        }

        private static void FrozenBuckler(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new ArmorTask(10).Process(g, c, s, null, new TaskStack());
            Generic.AddEnchantmentBlock(g, Cards.FromId("AV_109e"), (IPlayable)s, c.Hero);
        }

        private static void FrozenBucklerEnchant(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.TURN_START)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                RemoveAfterTriggered = true,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int lost = Math.Min(5, c.Hero.Armor);
                    c.Hero.Armor -= lost;
                })
            }
        };

        private static void FrozenUntilFire(Card card) => card.Power = new Power
        {
            Aura = new Aura(AuraType.SELF, new Effect(GameTag.FROZEN, EffectOperator.SET, 1)),
            Trigger = new Trigger(TriggerType.CAST_SPELL)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                RemoveAfterTriggered = true,
                Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is IPlayable sp
                    && sp.Card.Type == CardType.SPELL && sp.Card[GameTag.SPELL_SCHOOL] == FireSchool),
                SingleTask = RemoveEnchantmentTask.Task
            }
        };

        private static void FreezeDamagedBySelf(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
            {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (g.CurrentEventData?.EventTarget is ICharacter victim && !victim.IsDead)
                        victim.IsFrozen = true;
                })
            }
        };

        private static void MinionHonorableKillWyvern(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.AFTER_ATTACK)
            {
                TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                Condition = new SelfCondition(p => HonorableKill(p.Game)),
                SingleTask = new SummonTask("AV_293t")
            }
        };

        private static void DreadprisonGlaive(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int atk = c.Hero.AttackDamage;
            if (atk > 0 && c.Opponent.Hero.Health > 0)
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, atk, false);
        }

        private static void Lobotomizer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Opponent.DeckZone.IsEmpty || c.HandZone.IsFull) return;
            var top = c.Opponent.DeckZone.TopCard;
            if (top != null) Generic.DrawCard(c, top.Card);
        }

        private static void DrawWeapon(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var weapons = c.DeckZone.OfType<Weapon>().ToArray();
            if (weapons.Length == 0) return;
            Generic.DrawBlock(c, Pick(g, weapons));
        }

        private static void SnowedIn(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is Minion victim && !victim.IsDead) victim.Destroy();
            g.DeathProcessingAndAuraUpdate();
            foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != t && !m.IsDead).ToArray())
                m.IsFrozen = true;
        }

        private static void Deliverance(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            var card = victim.Card;
            if (!DamageAndHonorKill((IPlayable)s, victim, 3, true) || c.BoardZone.IsFull) return;
            var copy = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, copy, -1, s);
            if (copy.Zone == c.BoardZone)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_315e2"), (IPlayable)s, copy);
        }

        private static void Xyrella(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(d => d.HadDeathrattle).ToArray();
            foreach (var d in dead)
            {
                var card = d.Definition.ReadDefinition();
                if (card.Power?.DeathrattleTask != null)
                    card.Power.DeathrattleTask.Process(g, c, s, null, new TaskStack());
            }
        }

        // ---- turn-limited helpers (subscriptions are not carried across game clones) ----

        private static void ScheduleEndOfTurn(Game g, Controller c, int turns, Action<Game, Controller> body)
        {
            int remaining = turns;
            TriggerManager.TriggerHandler handler = null;
            handler = sender =>
            {
                if (!ReferenceEquals(sender, c)) return;
                if (g.State != State.RUNNING) { g.TriggerManager.EndTurnTrigger -= handler; return; }
                body(g, c);
                if (--remaining <= 0) g.TriggerManager.EndTurnTrigger -= handler;
            };
            g.TriggerManager.EndTurnTrigger += handler;
        }

        private static void AddTimedAura(Game g, Controller c, int turns, Aura aura)
        {
            aura.Activate(c.Hero);
            int remaining = turns;
            TriggerManager.TriggerHandler handler = null;
            handler = sender =>
            {
                if (!ReferenceEquals(sender, c)) return;
                if (--remaining <= 0)
                {
                    aura.Remove();
                    g.TriggerManager.EndTurnTrigger -= handler;
                }
            };
            g.TriggerManager.EndTurnTrigger += handler;
        }

        private static void AddTimedTrigger(Game g, Controller c, int turns, Trigger trigger)
        {
            var instance = trigger.Activate(c.Hero, asAncillary: true);
            if (instance == null) return;
            int remaining = turns;
            TriggerManager.TriggerHandler handler = null;
            handler = sender =>
            {
                if (!ReferenceEquals(sender, c)) return;
                if (--remaining <= 0)
                {
                    instance.Remove();
                    g.TriggerManager.EndTurnTrigger -= handler;
                }
            };
            g.TriggerManager.EndTurnTrigger += handler;
        }

        private static void DrawSecretSetOne(Game g, Controller c, IPlayable source)
        {
            if (c.SecretZone.IsFull) return;
            var secrets = c.DeckZone.OfType<Spell>().Where(p => p.Card[GameTag.SECRET] == 1).ToArray();
            if (secrets.Length == 0) return;
            var picked = Pick(g, secrets);
            var def = picked.Card;
            c.DeckZone.Remove(picked);
            var secret = (Spell)Entity.FromCard(c, def, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            ComplexTask.PlaceSecret(secret);
            CostRules.AddModifier(secret, EffectOperator.SET, 1);
        }

        private static void CastRandomSpellFromDeck(Game g, Controller c, IPlayable source)
        {
            var spells = c.DeckZone.OfType<Spell>().ToArray();
            if (spells.Length == 0) return;
            var pick = Pick(g, spells);
            c.DeckZone.Remove(pick);
            Generic.CastAutomaticSpell(c, g, pick, pick.GetRandomValidTarget(), 0);
        }

        private static void DesecratedGraveyard(Game g, Controller c, IPlayable source)
        {
            var minions = c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            if (minions.Length == 0) return;
            minions.OrderBy(m => m.AttackDamage).First().Destroy();
            g.DeathProcessingAndAuraUpdate();
            if (!c.BoardZone.IsFull) SummonToken(g, c, source, "AV_657t");
        }

        private static int BeastsSummonedThisGame(Controller c) =>
            c.Game.HistoryFacts.Query.Summons().Count(f => f.ControllerId == c.Id
                && f.DefinitionKnown && f.Races.Contains(Race.BEAST));

        private static int NonRogueCardsGained(Controller c)
        {
            int count = 0;
            foreach (var entry in c.Game.HistoryFacts.Query.HandEntries())
            {
                if (entry.ControllerId != c.Id) continue;
                if (!c.Game.IdEntityDic.TryGetValue(entry.EntityId, out var e) || e.Card == null) continue;
                var cls = e.Card.Class;
                if (cls != CardClass.ROGUE && cls != CardClass.NEUTRAL) count++;
            }
            return count;
        }
    }
}
