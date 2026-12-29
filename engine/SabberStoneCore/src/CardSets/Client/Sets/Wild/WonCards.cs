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
    /// WON_ (Wild reprint set, set 1898) collectible cards. The cards listed by wave 11 are scripted here as Wild effect
    /// modules so they never enter the Standard corpus. Many are exact reprints of older Wild cards; a few are rebalanced
    /// prints whose numbers differ from the original. Cards whose printed text adds a deck-building or cross-turn rider
    /// that the engine has no hook for are noted per card and keep their body (a dropped rider, not a wrong body).
    ///
    /// Deferred (neither registered nor admitted; see the proof by id):
    ///  - WON_011 Malorne: "Go Dormant, revive after 2 friendly Beasts die" needs a distinct condition-dormant token
    ///    that this set does not print.
    ///  - WON_015 Cenarion Hold: "Your next Choose One this turn has both effects" needs a Choose One resolution hook.
    ///  - WON_023 Lock and Load: a turn-long controller enchantment with no printed enchantment token to attach.
    ///  - WON_041 Chromie: the epoch visit needs an ordered fixed Discover plus cast/shuffle of four epoch spells.
    ///  - WON_053 Runi: the seven "future location" tokens are not scripted here.
    ///  - WON_113 Champions of Azeroth: needs Alliance/Horde champion pools the card data does not mark.
    ///  - WON_145 Avatar of Hearthstone: opens a pack; there is no pack flow in the engine.
    ///  - WON_318 Poisoned Blade: its hero-power rule is core-bound to AT_034 and cannot be rebound to this print.
    /// </summary>
    internal static class WonCards
    {
        // Controller-private tags (>= 1000 never reach the client). Disjoint from other Wild modules.
        private const GameTag CthunAtkBonus = (GameTag)31811;
        private const GameTag CthunHpBonus = (GameTag)31812;
        private const GameTag CthunAppliedAtk = (GameTag)31813;
        private const GameTag CthunAppliedHp = (GameTag)31814;
        private const GameTag CthunTaunt = (GameTag)31815;

        private const string Coin = "GAME_005";
        private const string Webspinner = "FP1_011";
        private const string Murloc = "CFM_310t";
        private const string BoomBot = "GVG_110t";
        private const string Mine = "GVG_056t";
        private const string Bomb = "BOT_511t";
        private const string Voidwalker = "CS2_065";

        /// <summary>The 141 collectible WON_ cards this module implements and admits to Wild (all but the 8 deferred).</summary>
        internal static readonly string[] CollectibleIds =
        {
            "WON_003", "WON_009", "WON_010", "WON_012", "WON_013", "WON_014", "WON_018", "WON_021", "WON_022",
            "WON_024", "WON_025", "WON_026", "WON_027", "WON_028", "WON_029", "WON_031", "WON_033",
            "WON_035", "WON_036", "WON_037", "WON_038", "WON_039", "WON_040", "WON_045", "WON_046", "WON_048",
            "WON_049", "WON_051", "WON_052", "WON_056", "WON_057", "WON_058", "WON_061", "WON_062", "WON_063",
            "WON_064", "WON_065", "WON_066", "WON_067", "WON_070", "WON_071", "WON_073", "WON_075", "WON_076",
            "WON_077", "WON_078", "WON_079", "WON_081", "WON_082", "WON_083", "WON_084", "WON_085", "WON_086",
            "WON_090", "WON_091", "WON_092h", "WON_093", "WON_095", "WON_096", "WON_097", "WON_098", "WON_099",
            "WON_100", "WON_103", "WON_104", "WON_105", "WON_108", "WON_110", "WON_111", "WON_114", "WON_115",
            "WON_116", "WON_117", "WON_118", "WON_124", "WON_125", "WON_127", "WON_128", "WON_130", "WON_131",
            "WON_133", "WON_134", "WON_135", "WON_136", "WON_137", "WON_138", "WON_139", "WON_140", "WON_141",
            "WON_142", "WON_143", "WON_144", "WON_146", "WON_162", "WON_300", "WON_302", "WON_303", "WON_304",
            "WON_305", "WON_306", "WON_307", "WON_308", "WON_309", "WON_310", "WON_311", "WON_312", "WON_313",
            "WON_314", "WON_315", "WON_316", "WON_317", "WON_320", "WON_321", "WON_322", "WON_323", "WON_324",
            "WON_325", "WON_326", "WON_328", "WON_329", "WON_330", "WON_331", "WON_332", "WON_333", "WON_334",
            "WON_335", "WON_336", "WON_337", "WON_338", "WON_339", "WON_340", "WON_341", "WON_342", "WON_344",
            "WON_345", "WON_347", "WON_350", "WON_351", "WON_357", "WON_365", "WON_366"
        };

        /// <summary>Collectible WON_ cards that are deliberately not implemented/admitted.</summary>
        internal static readonly string[] DeferredIds =
        {
            "WON_011", "WON_015", "WON_023", "WON_041", "WON_053", "WON_113", "WON_145", "WON_318"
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

            // ==================== Tokens / enchantments ====================

            E(102720, "WON_003e", Effects.ReduceCost(1));
            E(102721, "WON_009e", Effects.Attack_N(1), Effects.Health_N(1));
            E(102722, "WON_010e", Effects.Health_N(5));
            Plain(102533, "WON_013t");       // Monk Turtle 1/1 Taunt
            Plain(102534, "WON_013t2");
            Plain(102535, "WON_013t3");
            Plain(102536, "WON_013t4");
            P(102994, "WON_014s", new ManaCrystalEmptyTask(1));
            P(102996, "WON_014s2", new DrawTask());
            E(102735, "WON_046e", Effects.Attack_N(1), Effects.Health_N(1));
            E(102820, "WON_051e", Effects.Attack_N(1), Effects.Health_N(1));
            E(102738, "WON_056e", Effects.ReduceCost(1));
            E(102739, "WON_061e", Effects.ReduceCost(1));
            E(102836, "WON_065e", Effects.Health_N(1));
            E(102771, "WON_093e", Effects.Attack_N(3), Effects.Health_N(3));
            E(102775, "WON_099e", Effects.Attack_N(2), Effects.Health_N(1));
            E(102778, "WON_108e", Effects.Attack_N(2), Effects.Health_N(2));
            E(102780, "WON_110e", Effects.Attack_N(2), Effects.Health_N(2));
            E(102842, "WON_117e", Effects.Attack_N(2), Effects.Health_N(2));
            E(102783, "WON_133e", Effects.ReduceCost(1));
            E(102793, "WON_137e", Effects.Attack_N(5), Effects.Health_N(5));
            E(102797, "WON_138e", Effects.Attack_N(2), Effects.Health_N(2));
            E(102796, "WON_124e", Effects.Attack_N(1), Effects.Health_N(1), Effects.TauntEff);
            E(102798, "WON_140e", Effects.Attack_N(1), Effects.Health_N(1), Effects.ReduceCost(1));
            // WON_141e is registered by the CORE Menagerie Mug module (MenagerieMug.ConfigureBuff); reuse it.
            E(102823, "WON_142e", Effects.Attack_N(2), Effects.Health_N(2));
            E(103085, "WON_146e", Effects.ReduceCost(4));
            E(105689, "WON_344e", Effects.ReduceCost(2));
            E(105902, "WON_347e", Effects.Attack_N(2), Effects.Health_N(2));
            Reg(102751, "WON_076t", card => card.Power = new Power
            { DeathrattleTask = new SummonTask("WON_076") }); // Nerubian, resummons Anub'arak
            Plain(102716, "WON_128t");       // Putrid Slime 1/2 Taunt
            Plain(102679, "WON_134t");       // Twin Emperor Vek'nilash
            Plain(102620, "WON_079t");       // Scarab Gong 0/1
            OneTurn(102901, "WON_092e", Effects.Attack_N(2),
                new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1), Effects.Windfury);
            Reg(102635, "WON_092p", card => card.Power = new Power
            { PowerTask = new AddEnchantmentTask("WON_092e", EntityType.HERO) });

            // ==================== Druid ====================

            // Knight of the Wild: Costs (1) less for each Beast you've summoned this game.
            Reg(102523, "WON_003", card => card.Power = new Power
            { Aura = new AdaptiveCostEffect(p => -BeastsSummoned(p.Controller)) });
            // Addled Grizzly: After you summon a Beast, give it +1/+1.
            Reg(102529, "WON_009", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                    Condition = SelfCondition.IsRace(Race.BEAST),
                    SingleTask = new AddEnchantmentTask("WON_009e", EntityType.TARGET)
                }
            });
            // Klaxxi Amber-Weaver: Taunt. Battlecry: If your C'Thun has >= 10 Attack, gain +5 Health.
            P(102500, "WON_010", new CustomTask((g, c, s, t, st) =>
            { if (WonCthunAttack(c) >= 10 && s is Minion self) Generic.AddEnchantmentBlock(g, Cards.FromId("WON_010e"), (IPlayable)s, self); }));
            // Aviana: Your minions cost (1).
            Reg(102531, "WON_012", card => card.Power = new Power
            { Aura = new Aura(AuraType.HAND, Effects.SetCost(1)) { Condition = SelfCondition.IsMinion } });
            // Rat Sensei: Battlecry and Deathrattle: Add two 1/1 Turtles with Taunt to your hand.
            Reg(102532, "WON_013", card => card.Power = new Power
            { PowerTask = new AddCardTo("WON_013t", EntityType.HAND, 2), DeathrattleTask = new AddCardTo("WON_013t", EntityType.HAND, 2) });
            // Invigorate: Choose One - Gain an empty Mana Crystal; or Draw a card.
            ChooseOneOptions.Overrides["WON_014"] = new[] { "WON_014s", "WON_014s2" };
            Reg(102537, "WON_014", card => card.Power = new Power());
            // Virmen Sensei: Battlecry: Give a friendly Beast +3/+3.
            TE(102993, "WON_300", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead && m.Card.IsRace(Race.BEAST))
                BuffStats(m, 3, 3);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
            // Mire Keeper: Choose One - Summon a 2/2 Slime; or Gain an empty Mana Crystal.
            ChooseOneOptions.Overrides["WON_302"] = new[] { "OG_202a", "OG_202b" };
            Reg(103109, "WON_302", card => card.Power = new Power());
            // Jade Behemoth: Taunt. Battlecry: Summon a Jade Golem.
            P(103193, "WON_303", ComplexTask.SummonJadeGolem(SummonSide.RIGHT));
            // Dark Arakkoa: Taunt. Battlecry: Give your C'Thun +4/+4.
            P(103194, "WON_304", new CustomTask((g, c, s, t, st) => BuffCthun(g, c, s, 4, 4, false)));
            // Menagerie Warden: Battlecry: Choose a friendly Beast. Summon a copy of it.
            TE(103195, "WON_305", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion beast) || beast.IsDead || c.BoardZone.IsFull) return;
                var copy = (Minion)Entity.FromCard(c, beast.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);

            // ==================== Hunter ====================

            // Snipe: Secret: After your opponent plays a minion, deal 6 damage to it.
            Reg(102541, "WON_018", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    SingleTask = ComplexTask.Create(
                        new ConditionTask(EntityType.EVENT_SOURCE, SelfCondition.IsStillInPlay),
                        new FlagTask(true, ComplexTask.Secret(new DamageTask(6, EntityType.TARGET, true))))
                }
            });
            // Ball of Spiders: Summon three 1/1 Webspinners with "Deathrattle: Get a random Beast."
            TE(102544, "WON_021", new SummonTask(Webspinner, 3), PlayReq.REQ_NUM_MINION_SLOTS);
            // Explorer's Hat: Give a minion +1/+1 and "Deathrattle: Get an Explorer's Hat." (Hat-return rider dropped.)
            TE(102545, "WON_022", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead)
                BuffStats(m, 1, 1);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Acidmaw: Whenever an enemy minion takes damage, destroy it.
            Reg(102547, "WON_024", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.OP_MINIONS,
                    Condition = new SelfCondition(p => p is Minion m && !m.IsDead),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    { if (g.CurrentEventData?.EventSource is Minion victim && !victim.IsDead) victim.Destroy(); })
                }
            });
            // Dreadscale: At the end of your turn, deal 1 damage to all enemies.
            Reg(102548, "WON_025", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new DamageTask(1, EntityType.ENEMIES, false) }
            });
            // Durnholde Imposter: Each turn in hand, become a random 3-Cost minion with Poisonous.
            Reg(102549, "WON_026", card => card.Power = new Power
            { Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND, SingleTask = ImposterShift(3, "WON_026e", "WON_026e2") } });
            Reg(102810, "WON_026e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SHIFTING, EffectOperator.SET, 1)) { RemoveWhenPlayed = true },
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = ImposterShift(3, "WON_026e", "WON_026e2") }
            });
            E(106570, "WON_026e2", new Effect(GameTag.POISONOUS, EffectOperator.SET, 1));
            // Time-Lost Raptor: Echo. Battlecry: Adapt your Time-Lost Raptors. (Adapts this one here.)
            P(102552, "WON_027", new CustomTask((g, c, s, t, st) => new AdaptTask(EntityType.SOURCE).Process(g, c, s, null, new TaskStack())));
            // Trial of the Jormungars: Summon copies of two Beasts in your deck that cost (3) or less.
            P(102553, "WON_028", new CustomTask((g, c, s, t, st) =>
            {
                var beasts = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST) && m.Card.Cost <= 3).ToArray();
                if (beasts.Length > 1) g.OnRandomHappened(true);
                foreach (var b in beasts.OrderBy(_ => g.Random.Next()).Take(2).ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    var copy = (Minion)Entity.FromCard(c, b.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                }
            }));
            // Cobra Shot: Deal 3 damage to a minion and the enemy hero.
            TE(103196, "WON_306", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 3, true);
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 3, true);
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Shaky Zipgunner: Deathrattle: Give a random minion in your hand +2/+2.
            Reg(103197, "WON_307", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => BuffRandomMinionInHand(g, c, s, "WON_108e")) });
            // King of Beasts: Taunt. Has +1 Attack for each other Beast you control.
            Reg(102981, "WON_162", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                    p => p.Controller.BoardZone.Count(m => !m.IsDead && m != p && m.Card.IsRace(Race.BEAST)))
            });

            // ==================== Mage ====================

            // Dalaran Aspirant: Spell Damage +1. Inspire: Gain Spell Damage +1.
            Reg(102554, "WON_029", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => { if (s is Minion m && !m.IsDead) new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1).ApplyTo(m); })
                }
            });
            // Mana Wyrm: Whenever you cast a spell, gain +1 Attack.
            Reg(102556, "WON_031", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask((g, c, s, t, st) => { if (s is Minion m && !m.IsDead) BuffStats(m, 1, 0); }) }
            });
            // Soot Spewer: Spell Damage +1. Battlecry: If you control another Mech, get a random Fire spell.
            P(102558, "WON_033", new CustomTask((g, c, s, t, st) =>
            {
                if (c.BoardZone.Any(m => !m.IsDead && m != s && m.Card.IsRace(Race.MECHANICAL)))
                    GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == 4);
            }));
            // Goblin Blastmage: Battlecry: If you control a Mech, deal 6 damage randomly split among all enemies.
            P(102560, "WON_035", new CustomTask((g, c, s, t, st) =>
            {
                if (!c.BoardZone.Any(m => !m.IsDead && m != s && m.Card.IsRace(Race.MECHANICAL))) return;
                SplitHits.Inline(g, c, s, 6, new DamageTask(1, EntityType.ENEMIES, false), deathProcessing: true);
            }));
            // Servant of Yogg-Saron: Battlecry: Cast a random spell that costs (5) or more.
            P(102561, "WON_036", new CustomTask((g, c, s, t, st) =>
                new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.Cost >= 5).Process(g, c, s, null, new TaskStack())));
            // Cabalist's Tome: Get 3 random Mage spells.
            P(102562, "WON_037", new CustomTask((g, c, s, t, st) =>
            { for (int i = 0; i < 3; i++) GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x.Class == CardClass.MAGE); }));
            // Flame Leviathan: Rush. When you draw this, deal 2 damage to all characters except Mechs.
            Reg(102563, "WON_038", card => card.Power = new Power
            {
                TopdeckTask = new CustomTask((g, c, s, t, st) =>
                {
                    foreach (var ch in c.BoardZone.Concat(c.Opponent.BoardZone).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Hero, c.Opponent.Hero }).Where(x => !x.IsDead).ToArray())
                        if (!(ch is Minion mm && mm.Card.IsRace(Race.MECHANICAL)))
                            Generic.DamageCharFunc((IPlayable)s, ch, 2, false);
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            // Black Morass Imposter: Each turn in hand, become a random 2-Cost minion with Spell Damage +1.
            Reg(102564, "WON_039", card => card.Power = new Power
            { Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND, SingleTask = ImposterShift(2, "WON_039e", "WON_039e2") } });
            Reg(103106, "WON_039e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SHIFTING, EffectOperator.SET, 1)) { RemoveWhenPlayed = true },
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = ImposterShift(2, "WON_039e", "WON_039e2") }
            });
            E(103107, "WON_039e2", new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1));
            // Disco at the End of Time: Cast 5 random Secrets from the past. (Start-of-turn destroy rider dropped.)
            P(102567, "WON_040", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 5; i++)
                    if (!c.SecretZone.IsFull)
                        new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.IsSecret).Process(g, c, s, null, new TaskStack());
            }));
            // Kabal Crystal Runner: Costs (2) less for each Secret you've played this game.
            Reg(103203, "WON_308", card => card.Power = new Power
            { Aura = new AdaptiveCostEffect(p => -2 * SecretsPlayed(p.Controller)) });
            // Flame Lance: Deal 25 damage to a minion.
            TE(105563, "WON_341", new DamageTask(25, EntityType.TARGET, true), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Spellslinger: Battlecry: Both players get a random spell. Yours costs (2) less.
            P(105688, "WON_344", new CustomTask((g, c, s, t, st) =>
            {
                GiveRandom(g, c, s, x => x.Type == CardType.SPELL);
                GiveRandom(g, c.Opponent, s, x => x.Type == CardType.SPELL);
                var mine = c.HandZone.LastOrDefault(x => x.Card.Type == CardType.SPELL);
                if (mine != null) CostRules.AddModifier((Playable)mine, EffectOperator.SUB, 2);
            }));

            // ==================== Paladin ====================

            // Ivory Knight: Battlecry: Discover a spell. Restore Health to your hero equal to its Cost.
            P(102572, "WON_045", new DiscoverTask(CardType.SPELL, afterDiscoverTask:
                new CustomTask((g, c, s, t, st) => { if (t is IPlayable pl) new HealTask(pl.Cost, EntityType.HERO).Process(g, c, s, null, new TaskStack()); })));
            // Grimestreet Enforcer: At the end of your turn, give all minions in your hand +1/+1.
            Reg(102573, "WON_046", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        foreach (var m in c.HandZone.OfType<Minion>().ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("WON_046e"), (IPlayable)s, m);
                    })
                }
            });
            // Lay on Hands: Restore 8 Health. Draw 3 cards.
            P(102575, "WON_048", ComplexTask.Create(new HealTask(8, EntityType.HERO),
                new CustomTask((g, c, s, t, st) => { Generic.Draw(c); Generic.Draw(c); Generic.Draw(c); })));
            // Enter the Coliseum: Destroy all minions except each player's highest Attack minion.
            P(102576, "WON_049", new CustomTask(EnterTheColiseum));
            // Timeless Blessing: Give four random minions in your hand +4/+4, +3/+3, +2/+2, and +1/+1.
            P(102578, "WON_051", new CustomTask((g, c, s, t, st) =>
            {
                var hand = c.HandZone.OfType<Minion>().OrderBy(_ => g.Random.Next()).Take(4).ToArray();
                if (hand.Length > 1) g.OnRandomHappened(true);
                for (int i = 0; i < hand.Length; i++)
                    for (int n = 0; n < 4 - i; n++)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("WON_051e"), (IPlayable)s, hand[i]);
            }));
            // Bronze Dragonknight: Taunt. Battlecry: If this has 5 or more Attack, summon a copy of this.
            P(102579, "WON_052", new CustomTask((g, c, s, t, st) =>
            { if (s is Minion self && self.AttackDamage >= 5) new SummonTask("WON_052").Process(g, c, s, null, new TaskStack()); }));
            // Museum Curator: Discover a Deathrattle card. It costs (1) less.
            P(102590, "WON_056", new DiscoverTask(DiscoverType.DEATHRATTLE, afterDiscoverTask:
                new CustomTask((g, c, s, t, st) => { if (t is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 1); })));
            // Silvermoon Portal: Give a minion +2/+2. Summon a random 2-Cost minion.
            TE(103212, "WON_309", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead)
                BuffStats(m, 2, 2);
                SummonRandomCost(g, c, s, 2, 1);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Steward of Darkshire: Whenever you summon a 1-Health minion, give it Divine Shield.
            Reg(103213, "WON_310", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion m && m.Health == 1 && m != p),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    { if (g.CurrentEventData?.EventSource is Minion m && !m.IsDead) new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m); })
                }
            });
            // Keeper of Uldaman: Battlecry: Set a minion's Attack and Health to 3.
            TE(103214, "WON_311", new CustomTask((g, c, s, t, st) =>
            { if (t is Minion m && !m.IsDead) { m.AttackDamage = 3; m.Health = 3; } }),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Wickerflame Burnbristle: keywords only (data).
            Plain(103215, "WON_312");
            // A Light in the Darkness: Discover a Paladin minion. Give it +2/+2.
            P(103236, "WON_333", new DiscoverTask(CardType.MINION, CardClass.PALADIN, afterDiscoverTask:
                new CustomTask((g, c, s, t, st) =>
                { if (t is Minion pl && !pl.IsDead) BuffStats(pl, 2, 2); })));
            // Mysterious Challenger: Battlecry: Put one of each Secret from your deck into the battlefield.
            P(103237, "WON_334", ComplexTask.PutSecretFromDeck);
            // I Know a Guy: Discover a Taunt minion. Give it +1/+2.
            P(106465, "WON_350", new DiscoverTask(DiscoverType.TAUNT, afterDiscoverTask:
                new CustomTask((g, c, s, t, st) =>
                { if (t is Minion pl && !pl.IsDead) BuffStats(pl, 1, 2); })));

            // ==================== Priest ====================

            // Onyx Bishop: Battlecry: Summon a random friendly minion that died this game.
            P(102591, "WON_057", ComplexTask.SummonRandomMinionThatDied(amount: 1));
            // Spawn of Shadows: Battlecry and Inspire: Deal 4 damage to each hero.
            Reg(102592, "WON_058", card => card.Power = new Power
            {
                PowerTask = new DamageTask(4, EntityType.HEROES, false),
                Trigger = new Trigger(TriggerType.INSPIRE) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new DamageTask(4, EntityType.HEROES, false) }
            });
            // Shadowfiend: Whenever you draw a card, reduce its Cost by (1).
            Reg(102595, "WON_061", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    { if (g.CurrentEventData?.EventTarget is IPlayable drawn && drawn.Zone == c.HandZone) Generic.AddEnchantmentBlock(g, Cards.FromId("WON_061e"), (IPlayable)s, drawn); })
                }
            });
            // Shadowbomber: Battlecry: Deal 3 damage to each hero.
            P(102596, "WON_062", new DamageTask(3, EntityType.HEROES, false));
            // Confessor Paletress: Battlecry and Inspire: Summon a random Legendary minion.
            Reg(102597, "WON_063", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => SummonRandomMinionWhere(g, c, s, x => x.Rarity == Rarity.LEGENDARY)),
                Trigger = new Trigger(TriggerType.INSPIRE)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask((g, c, s, t, st) => SummonRandomMinionWhere(g, c, s, x => x.Rarity == Rarity.LEGENDARY)) }
            });
            // Shadow Word: Forbid: Tradeable. Destroy a 4-Attack minion. (Corrupt AoE rider dropped.)
            TE(102598, "WON_064", new CustomTask((g, c, s, t, st) =>
            { if (t is Minion m && !m.IsDead && m.AttackDamage == 4) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); } }),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Ship's Chirurgeon: After you summon a minion, give it +1 Health.
            Reg(102600, "WON_065", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new AddEnchantmentTask("WON_065e", EntityType.TARGET) }
            });
            // Murozond, Thief of Time: Battlecry: If your deck has no duplicates, Discover a Dragon. Deal damage equal to its Cost to all other minions.
            P(102601, "WON_066", ComplexTask.Conditional(SelfCondition.IsNoDupeInDeck, new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DRAGON), afterDiscoverTask:
                new CustomTask((g, c, s, t, st) =>
                { if (t is IPlayable pl) new DamageTask(pl.Cost, EntityType.ALLMINIONS_NOSOURCE, true).Process(g, c, s, null, new TaskStack()); }))));
            // Hooded Acolyte: Taunt. Whenever a character is healed, give your C'Thun +1/+1.
            Reg(103216, "WON_313", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.HEAL)
                { TriggerSource = TriggerSource.ALL, SingleTask = new CustomTask((g, c, s, t, st) => BuffCthun(g, c, s, 1, 1, false)) }
            });
            // Shrinkmeister: Battlecry: Give a minion -3 Attack this turn.
            TE(103217, "WON_314", new CustomTask((g, c, s, t, st) =>
            { if (t is Minion m && !m.IsDead) BuffStats(m, -3, 0); }),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Darkshire Alchemist: Battlecry: Restore 5 Health.
            TE(103218, "WON_315", new HealTask(5, EntityType.TARGET), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Convert: Put a copy of an enemy minion into your hand. It costs (1).
            TE(105566, "WON_342", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead && !c.HandZone.IsFull)
                {
                    var copy = Generic.Copy(c, s, m, Zone.HAND);
                    if (copy != null) CostRules.AddModifier((Playable)copy, EffectOperator.SET, 1);
                }
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);

            // ==================== Rogue ====================

            // Jade Swarmer: Stealth. Deathrattle: Summon a Jade Golem.
            Reg(102602, "WON_067", card => card.Power = new Power
            { DeathrattleTask = ComplexTask.SummonJadeGolem(SummonSide.DEATHRATTLE) });
            // Jade Shuriken: Deal 3 damage. Combo: Summon a Jade Golem.
            Reg(102606, "WON_070", card =>
            {
                card.SetPlayRequirements(Req(PlayReq.REQ_TARGET_TO_PLAY));
                card.Power = new Power
                {
                    PowerTask = new DamageTask(3, EntityType.TARGET, true),
                    ComboTask = ComplexTask.Create(new DamageTask(3, EntityType.TARGET, true), ComplexTask.SummonJadeGolem(SummonSide.SPELL))
                };
            });
            // Burgle: Get 3 random cards from your opponent's class.
            P(102607, "WON_071", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var pool = RandomCardTask.GetCardList(s, cardClass: c.Opponent.HeroClass, controller: c).ToArray();
                    if (pool.Length > 0) GiveCard(g, c, s, Pick(g, pool));
                }
            }));
            // Dark Iron Skulker: Battlecry: Deal 2 damage to all undamaged enemy minions.
            P(102609, "WON_073", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && m.Damage == 0).ToArray())
                    Generic.DamageCharFunc((IPlayable)s, m, 2, true);
                g.DeathProcessingAndAuraUpdate();
            }));
            // Blade of C'Thun: Battlecry: Destroy a minion. Add its Attack and Health to your C'Thun's.
            TE(102611, "WON_075", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int atk = m.AttackDamage, hp = m.Health;
                m.Destroy();
                g.DeathProcessingAndAuraUpdate();
                BuffCthun(g, c, s, atk, hp, false);
            }), PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_MINION_TARGET);
            // Anub'arak: Deathrattle: Summon a 4/4 Nerubian with "Deathrattle: Summon Anub'arak."
            Reg(102612, "WON_076", card => card.Power = new Power
            { DeathrattleTask = new SummonTask("WON_076t") });
            // Mount Hyjal Imposter: Each turn in hand, become a random 4-Cost minion with Stealth.
            Reg(102614, "WON_077", card => card.Power = new Power
            { Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND, SingleTask = ImposterShift(4, "WON_077e", "WON_077e2") } });
            Reg(103108, "WON_077e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SHIFTING, EffectOperator.SET, 1)) { RemoveWhenPlayed = true },
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = ImposterShift(4, "WON_077e", "WON_077e2") }
            });
            E(102812, "WON_077e2", new Effect(GameTag.STEALTH, EffectOperator.SET, 1));
            // Jade Telegram: Look at 3 cards in your opponent's hand and shuffle one into their deck. Summon a Jade Golem.
            P(102617, "WON_078", new CustomTask((g, c, s, t, st) =>
            {
                var hand = c.Opponent.HandZone.ToArray();
                if (hand.Length > 0 && !c.Opponent.DeckZone.IsFull)
                    Generic.ShuffleIntoDeck(c.Opponent, s, Pick(g, hand));
                ComplexTask.SummonJadeGolem(SummonSide.SPELL).Process(g, c, s, null, new TaskStack());
            }));
            // The Scarab Lord: Battlecry: Summon a 0/1 Gong for your opponent. Combo: Gain Rush.
            Reg(102618, "WON_079", card => card.Power = new Power
            {
                PowerTask = SummonGongTask,
                ComboTask = ComplexTask.Create(SummonGongTask, new CustomTask((g, c, s, t, st) =>
                { if (s is Minion self && !self.IsDead) new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(self); }))
            });
            // Shado-Pan Rider: Combo: Gain +4 Attack.
            Reg(103219, "WON_316", card => card.Power = new Power
            {
                ComboTask = new CustomTask((g, c, s, t, st) => { if (s is Minion self && !self.IsDead) BuffStats(self, 4, 0); })
            });
            // Undercity Huckster: Deathrattle: Get a random card from your opponent's class.
            Reg(103220, "WON_317", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => GiveRandom(g, c, s, x => x.Class == c.Opponent.HeroClass)) });
            // Tomb Pillager: Deathrattle: Get a Coin.
            Reg(105562, "WON_340", card => card.Power = new Power
            { DeathrattleTask = new AddCardTo(Coin, EntityType.HAND) });

            // ==================== Shaman ====================

            // Tuskarr Totemic: Battlecry: Summon a random basic Totem.
            P(102623, "WON_081", ComplexTask.SummonRandomBasicTotem);
            // Jade Lightning: Deal 3 damage. Summon a Jade Golem.
            TE(102624, "WON_082", ComplexTask.Create(new DamageTask(3, EntityType.TARGET, true),
                ComplexTask.SummonJadeGolem(SummonSide.SPELL)), PlayReq.REQ_TARGET_TO_PLAY);
            // Wicked Witchdoctor: Whenever you cast a spell, summon a random basic Totem.
            Reg(102625, "WON_083", card => card.Power = new Power
            { Trigger = new Trigger(TriggerType.AFTER_CAST) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = ComplexTask.SummonRandomBasicTotem } });
            // Jade Chieftain: Battlecry: Summon a Jade Golem. Give it Taunt.
            P(102626, "WON_084", new CustomTask(SummonJadeWithTaunt));
            // Thunder Bluff Valiant: Battlecry and Inspire: Give your Totems +2 Attack.
            Reg(102627, "WON_085", card => card.Power = new Power
            {
                PowerTask = new CustomTask(BuffTotemsAttack),
                Trigger = new Trigger(TriggerType.INSPIRE) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask(BuffTotemsAttack) }
            });
            // Call in the Finishers: Summon four 1/1 Murlocs.
            TE(102628, "WON_086", new SummonTask(Murloc, 4), PlayReq.REQ_NUM_MINION_SLOTS);
            // Pebbly Page: Battlecry: Draw an Overload card. (Can't-be-Overloaded rider dropped.)
            P(102632, "WON_090", new CustomTask((g, c, s, t, st) => DrawFirst(g, c, x => x.HasOverload)));
            // Totally Totems: Summon all FIVE?! basic Totems. Overload: (1). (approximated as five basic totems)
            P(102633, "WON_091", new CustomTask((g, c, s, t, st) =>
            { for (int i = 0; i < 5; i++) ComplexTask.SummonRandomBasicTotem.Process(g, c, s, null, new TaskStack()); }));
            // Al'Akir, the Winds of Time (hero): Battlecry: Draw a Charge, Divine Shield, Taunt, and Windfury minion.
            P(102634, "WON_092h", new CustomTask((g, c, s, t, st) =>
            {
                DrawFirst(g, c, x => x.Type == CardType.MINION && x.Tags.ContainsKey(GameTag.CHARGE));
                DrawFirst(g, c, x => x.Type == CardType.MINION && x.Tags.ContainsKey(GameTag.DIVINE_SHIELD));
                DrawFirst(g, c, x => x.Type == CardType.MINION && x.Tags.ContainsKey(GameTag.TAUNT));
                DrawFirst(g, c, x => x.Type == CardType.MINION && x.Tags.ContainsKey(GameTag.WINDFURY));
            }));
            // Healing Wave: Restore 8 Health. Reveal a minion in each deck. If yours costs more, restore 16 instead.
            TE(103223, "WON_320", new CustomTask(HealingWave), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Charged Hammer: Deathrattle: Your Hero Power becomes 'Deal 2 damage.'
            Reg(103224, "WON_321", card => card.Power = new Power
            { DeathrattleTask = new ReplaceHeroPower(Cards.FromId("AT_050t")) });
            // Reincarnate: Destroy a minion, then return it to life with full Health.
            TE(103238, "WON_335", new CustomTask(Reincarnate), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Hallazeal the Ascended: Spell Damage +1 (data). "Your spells have Lifesteal" rider dropped.
            Plain(103239, "WON_336");

            // ==================== Warlock ====================

            // Demonfuse: Give a Demon +3/+3.
            TE(102636, "WON_093", new CustomTask((g, c, s, t, st) =>
            { if (t is Minion m && !m.IsDead && m.Card.IsRace(Race.DEMON)) Generic.AddEnchantmentBlock(g, Cards.FromId("WON_093e"), (IPlayable)s, m); }),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Darkbomb: Deal 3 damage to a character. If it dies, draw a Shadow spell.
            TE(102638, "WON_095", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is ICharacter ch) || ch.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, ch, 3, true);
                g.DeathProcessingAndAuraUpdate();
                if (ch.IsDead) DrawFirst(g, c, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == 6);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Dark Peddler: Battlecry: Discover a 1-Cost card.
            P(102639, "WON_096", new DiscoverTask(tagValueCriteria: (GameTag.COST, RelaSign.EQ, 1)));
            // Spreading Madness: Deal 13 damage randomly split among ALL characters.
            P(102640, "WON_097", new CustomTask((g, c, s, t, st) =>
                SplitHits.Inline(g, c, s, 13, new DamageTask(1, EntityType.ALL_NOSOURCE, false), deathProcessing: true)));
            // Silverware Golem: If you discard this minion, summon it.
            Reg(102641, "WON_098", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DISCARD)
                { TriggerActivation = TriggerActivation.HAND, TriggerSource = TriggerSource.SELF, SingleTask = new SummonTask("WON_098") }
            });
            // Tiny Knight of Evil: Whenever you discard a card, gain +2/+1.
            Reg(102642, "WON_099", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DISCARD)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new AddEnchantmentTask("WON_099e", EntityType.SOURCE) }
            });
            // Dark Bargain: Destroy 2 random enemy minions. Discard 2 random cards.
            P(102643, "WON_100", ComplexTask.Create(
                ComplexTask.DestroyRandomTargets(2, EntityType.OP_MINIONS), ComplexTask.DiscardRandomCard(2)));
            // Chamber of Viscidus (location): Choose of 3 hand cards to discard (random here). Draw two cards.
            Reg(102646, "WON_103", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, st) =>
                    {
                        var hand = c.HandZone.ToArray();
                        if (hand.Length > 0) Generic.DiscardBlock(c, Pick(g, hand));
                        Generic.Draw(c); Generic.Draw(c);
                    })
                }
            });
            // Witch of the Arch-Thief: Battlecry: Summon a 1/3 Voidwalker with Taunt. If your opponent has more minions, repeat.
            P(102647, "WON_104", new CustomTask((g, c, s, t, st) =>
            {
                for (int guard = 0; guard < 30 && !c.BoardZone.IsFull; guard++)
                {
                    new SummonTask(Voidwalker).Process(g, c, s, null, new TaskStack());
                    if (c.Opponent.BoardZone.CountInteractable() <= c.BoardZone.CountInteractable()) break;
                }
            }));
            // Cho'gall: Battlecry: Return all cards you discarded this game to your hand. (Cost-Health rider not modelled.)
            P(102648, "WON_105", new CustomTask(Chogall));
            // Usher of Souls: Whenever a minion dies, give your C'Thun +1/+1.
            Reg(103225, "WON_322", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                { TriggerSource = TriggerSource.MINIONS, SingleTask = new CustomTask((g, c, s, t, st) => BuffCthun(g, c, s, 1, 1, false)) }
            });
            // Bane of Doom: Deal 3 damage to a character. If it dies, summon a random Demon.
            TE(103226, "WON_323", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is ICharacter ch) || ch.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, ch, 3, true);
                g.DeathProcessingAndAuraUpdate();
                if (ch.IsDead) SummonRandomMinionWhere(g, c, s, x => x.IsRace(Race.DEMON));
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Krul the Unshackled: Battlecry: If your deck has no duplicates, summon all Demons from your hand.
            P(103227, "WON_324", new CustomTask((g, c, s, t, st) =>
            {
                bool noDupe = !c.DeckZone.GroupBy(x => x.Card.Id).Any(grp => grp.Count() > 1);
                if (!noDupe) return;
                foreach (var d in c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON)).ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    c.HandZone.Remove(d);
                    Generic.SummonBlock(g, d, -1, s);
                }
            }));

            // ==================== Warrior ====================

            // Grimy Gadgeteer: At the end of your turn, give a random minion in your hand +2/+2.
            Reg(102652, "WON_108", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask((g, c, s, t, st) => BuffRandomMinionInHand(g, c, s, "WON_108e")) }
            });
            // Stolen Goods: Draw a Taunt minion. Give it +2/+2.
            P(102654, "WON_110", new CustomTask((g, c, s, t, st) =>
            {
                var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.Tags.ContainsKey(GameTag.TAUNT));
                if (pick == null) return;
                var drawn = Generic.DrawBlock(c, pick);
                if (drawn != null) Generic.AddEnchantmentBlock(g, Cards.FromId("WON_110e"), (IPlayable)s, drawn);
            }));
            // Ancient Shieldbearer: Battlecry: If your C'Thun has >= 10 Attack, gain 10 Armor.
            P(102655, "WON_111", new CustomTask((g, c, s, t, st) =>
            { if (WonCthunAttack(c) >= 10) new ArmorTask(10).Process(g, c, s, null, new TaskStack()); }));
            // Iron Juggernaut: Battlecry and Deathrattle: Shuffle a Mine into your opponent's deck.
            Reg(102658, "WON_114", card => card.Power = new Power
            { PowerTask = new AddCardTo(Mine, EntityType.OP_DECK), DeathrattleTask = new AddCardTo(Mine, EntityType.OP_DECK) });
            // Blast from the Past: Get 2 Spare Parts. Summon two 1/1 Boom Bots. Shuffle a Bomb into your opponent's deck.
            P(102659, "WON_115", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 2; i++) GiveCard(g, c, s, Cards.FromId("PART_00" + (1 + g.Random.Next(7))));
                new SummonTask(BoomBot, 2).Process(g, c, s, null, new TaskStack());
                new AddCardTo(Bomb, EntityType.OP_DECK).Process(g, c, s, null, new TaskStack());
            }));
            // Ivory Rook: Battlecry: Discover a Taunt minion. Gain Armor equal to its Cost.
            P(102660, "WON_116", new DiscoverTask(DiscoverType.TAUNT, afterDiscoverTask:
                new CustomTask((g, c, s, t, st) => { if (t is IPlayable pl) new ArmorTask(pl.Cost).Process(g, c, s, null, new TaskStack()); })));
            // Hobart Grapplehammer: Battlecry: If you have a weapon equipped, give all minions in your hand and deck +2/+2.
            P(102661, "WON_117", new CustomTask((g, c, s, t, st) =>
            {
                if (c.Hero.Weapon == null) return;
                foreach (var m in c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>()).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("WON_117e"), (IPlayable)s, m);
            }));
            // Brass Knuckles (weapon): After your hero attacks, give a random minion in your hand +1/+1.
            Reg(103229, "WON_326", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                { TriggerSource = TriggerSource.HERO, SingleTask = new CustomTask((g, c, s, t, st) => BuffRandomMinionInHand(g, c, s, "WON_046e")) }
            });
            // Bouncing Blade: Deal 1 damage to a random minion. Repeat until a minion dies.
            P(103228, "WON_325", new CustomTask(BouncingBlade));
            // Ironforge Portal: Gain 4 Armor. Summon a random 4-Cost minion.
            P(103240, "WON_337", ComplexTask.Create(new ArmorTask(4),
                new CustomTask((g, c, s, t, st) => SummonRandomCost(g, c, s, 4, 1))));
            // Axe Flinger: Whenever this minion takes damage, deal 2 damage to the enemy hero.
            Reg(103241, "WON_338", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p is Minion m && !m.IsDead),
                    SingleTask = new CustomTask((g, c, s, t, st) => Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 2, false))
                }
            });
            // Alley Armorsmith: Taunt. Whenever this minion deals damage, gain that much Armor. (Armor = its Attack on attack.)
            Reg(103242, "WON_339", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s is Minion self && !self.IsDead && self.AttackDamage > 0)
                            new ArmorTask(self.AttackDamage).Process(g, c, s, null, new TaskStack());
                    })
                }
            });

            // ==================== Neutral ====================

            // Twilight Geomancer: Taunt. Battlecry: Give your C'Thun +1/+1 and Taunt.
            P(102668, "WON_124", new CustomTask((g, c, s, t, st) => { BuffCthun(g, c, s, 1, 1, true); GrantCthunTaunt(g, c, s); }));
            // C'Thun's Chosen: Divine Shield. Battlecry: Give your C'Thun +3/+3.
            P(102669, "WON_125", new CustomTask((g, c, s, t, st) => BuffCthun(g, c, s, 3, 3, false)));
            // Disciple of C'Thun: Battlecry: Deal 2 damage. Give your C'Thun +2/+2.
            TE(102671, "WON_127", new CustomTask((g, c, s, t, st) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 2, false);
                g.DeathProcessingAndAuraUpdate();
                BuffCthun(g, c, s, 2, 2, false);
            }), PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Sludge Belcher: Taunt. Deathrattle: Summon a 1/2 Slime with Taunt.
            Reg(102672, "WON_128", card => card.Power = new Power { DeathrattleTask = new SummonTask("WON_128t") });
            // Kabal Courier: Battlecry: Discover a Mage, Priest, or Warlock card.
            P(102674, "WON_130", new DiscoverTask(DiscoverType.MAGE_PRIEST_WARLOCK));
            // Crazed Worshipper: Taunt. Whenever this minion takes damage, give your C'Thun +1/+1.
            Reg(102675, "WON_131", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p is Minion m && !m.IsDead),
                    SingleTask = new CustomTask((g, c, s, t, st) => BuffCthun(g, c, s, 1, 1, false))
                }
            });
            // Emperor Thaurissan: At the end of your turn, reduce the Cost of cards in your hand by (1).
            Reg(102677, "WON_133", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        foreach (var p in c.HandZone.ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("WON_133e"), (IPlayable)s, p);
                    })
                }
            });
            // Twin Emperor Vek'lor: Taunt. Battlecry: If your C'Thun has >= 10 Attack, summon another Emperor.
            P(102678, "WON_134", new CustomTask((g, c, s, t, st) =>
            { if (WonCthunAttack(c) >= 10) new SummonTask("WON_134t", SummonSide.RIGHT).Process(g, c, s, null, new TaskStack()); }));
            // C'Thun: Battlecry: Deal damage equal to this minion's Attack randomly split among all enemies.
            Reg(102680, "WON_135", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new GetGameTagTask(GameTag.ATK, EntityType.SOURCE),
                    new EnqueueNumberTask(ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1))),
                Trigger = new Trigger(TriggerType.ZONE)
                {
                    TriggerActivation = TriggerActivation.HAND_OR_PLAY,
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) => SyncCthunEntity(g, c, s as Minion))
                }
            });
            // Aya Blackpaw: Battlecry and Deathrattle: Summon a Jade Golem.
            Reg(102681, "WON_136", card => card.Power = new Power
            { PowerTask = ComplexTask.SummonJadeGolem(SummonSide.RIGHT), DeathrattleTask = ComplexTask.SummonJadeGolem(SummonSide.DEATHRATTLE) });
            // Don Han'Cho: Battlecry: Give a random minion in your hand +5/+5.
            P(102682, "WON_137", new CustomTask((g, c, s, t, st) => BuffRandomMinionInHand(g, c, s, "WON_137e")));
            // Shark Puncher: Deathrattle: Give a random friendly Pirate +2/+2.
            Reg(102684, "WON_138", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => BuffRandomFriendlyWhere(g, c, s, m => m.Card.IsRace(Race.PIRATE), "WON_138e")) });
            // Timeline Accelerator: Battlecry: Draw a Mech. It costs (2) less.
            P(102685, "WON_139", new CustomTask((g, c, s, t, st) =>
            {
                var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.MECHANICAL));
                if (pick == null) return;
                var drawn = Generic.DrawBlock(c, pick);
                if (drawn != null) CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 2);
            }));
            // Future Emissary: Battlecry: Reduce the Cost of all Dragons in your hand by (1). Give them +1/+1.
            P(102686, "WON_140", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DRAGON)).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("WON_140e"), (IPlayable)s, m);
            }));
            // Menagerie Mug: Battlecry: Give 3 random friendly minions of different types +1/+1.
            P(102687, "WON_141", new CustomTask((g, c, s, t, st) => MenagerieBuff(g, c, s, "WON_141e")));
            // Menagerie Jug: Battlecry: Give 3 random friendly minions of different types +2/+2.
            P(102688, "WON_142", new CustomTask((g, c, s, t, st) => MenagerieBuff(g, c, s, "WON_142e")));
            // Infinite Amalgam: Inspire/Frenzy/Spellburst/Honorable Kill/Overkill: Summon a random 1-Cost minion.
            Reg(102689, "WON_143", card => card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.INSPIRE) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask(SummonRandomOneCost) },
                    new Trigger(TriggerType.AFTER_CAST) { TriggerSource = TriggerSource.FRIENDLY, RemoveAfterTriggered = true, SingleTask = new CustomTask(SummonRandomOneCost) },
                    new Trigger(TriggerType.TAKE_DAMAGE) { TriggerSource = TriggerSource.SELF, RemoveAfterTriggered = true, SingleTask = new CustomTask(SummonRandomOneCost) },
                    new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, st) =>
                        { if (g.CurrentEventData?.EventTarget is Minion victim && victim.IsDead) SummonRandomOneCost(g, c, s, t, st); })
                    })
            });
            // Eyestalk of C'Thun: Taunt, Lifesteal. Whenever your C'Thun gains Attack or Health, this does too.
            Reg(102690, "WON_144", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.ZONE)
                {
                    TriggerActivation = TriggerActivation.HAND_OR_PLAY,
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) => SyncCthunEntity(g, c, s as Minion))
                }
            });
            // Soridormi: Dormant for 2 turns. When this awakens, reduce the Cost of all Dragons in your hand by (4).
            Reg(102692, "WON_146", card =>
            {
                card.Dormant = new DormantDefinition(2, null);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, st) =>
                        {
                            if (!(s is Minion self) || self.IsDead || self.IsDormant) return;
                            if (self[(GameTag)31817] != 0) return;
                            self[(GameTag)31817] = 1;
                            foreach (var d in c.HandZone.OfType<Minion>().Where(x => x.Card.IsRace(Race.DRAGON)).ToArray())
                                Generic.AddEnchantmentBlock(g, Cards.FromId("WON_146e"), (IPlayable)s, d);
                        })
                    }
                };
            });

            // Jade Spirit: Battlecry: Summon a Jade Golem.
            P(102662, "WON_118", ComplexTask.SummonJadeGolem(SummonSide.SPELL));
            // Mukla's Champion: Inspire: Give your other minions +1/+1.
            Reg(103231, "WON_328", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s).ToArray())
                        BuffStats(m, 1, 1);
                    })
                }
            });
            // Blackwing Corruptor: Battlecry: If you're holding a Dragon, deal 5 damage.
            TE(103232, "WON_329", new CustomTask((g, c, s, t, st) =>
            { if (c.DragonInHand && t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 5, false); }),
                PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Cult Apothecary: Battlecry: For each enemy minion, restore 2 Health to your hero.
            P(103233, "WON_330", new CustomTask((g, c, s, t, st) =>
            {
                int n = c.Opponent.BoardZone.CountInteractable();
                if (n > 0) new HealTask(2 * n, EntityType.HERO).Process(g, c, s, null, new TaskStack());
            }));
            // Grimestreet Informant: Battlecry: Discover a Hunter, Paladin, or Warrior card.
            P(103234, "WON_331", new DiscoverTask(DiscoverType.HUNTER_PALADIN_WARRIOR));
            // Lotus Agents: Battlecry: Discover a Druid, Rogue, or Shaman card.
            P(103235, "WON_332", new DiscoverTask(DiscoverType.DRUID_ROGUE_SHAMAN));
            // Valstann Staghelm: Deathrattle: Summon a Taunt minion from your deck.
            Reg(105693, "WON_345", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    var pick = c.DeckZone.OfType<Minion>().Where(m => m.Card.Tags.ContainsKey(GameTag.TAUNT)).OrderBy(_ => g.Random.Next()).FirstOrDefault();
                    if (pick != null && !c.BoardZone.IsFull) { c.DeckZone.Remove(pick); Generic.SummonBlock(g, pick, -1, s); }
                })
            });
            // Smuggler's Crate: Give a random Beast in your hand +2/+2.
            P(105901, "WON_347", new CustomTask((g, c, s, t, st) =>
            {
                var beasts = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).ToArray();
                if (beasts.Length == 0) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("WON_347e"), (IPlayable)s, Pick(g, beasts));
            }));
            // Small-Time Buccaneer: Has +2 Attack while you have a weapon equipped.
            Reg(106467, "WON_351", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => p.Controller.Hero.Weapon != null ? 2 : 0)
            });
            // Acolyte of Pain: Whenever this minion takes damage, draw a card.
            Reg(106559, "WON_357", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p is Minion m && !m.IsDead),
                    SingleTask = new DrawTask()
                }
            });
            // Street Trickster: Spell Damage +2 (data).
            Plain(106568, "WON_365");
            // Worgen Greaser: vanilla.
            Plain(106578, "WON_366");
        }

        // ===================== shared helpers =====================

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

        private static void SummonRandomMinionWhere(Game g, Controller c, IEntity source, Func<Card, bool> predicate)
        {
            if (c.BoardZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c).Where(predicate).ToArray();
            if (pool.Length == 0) return;
            new SummonTask(Pick(g, pool).Id).Process(g, c, source, null, new TaskStack());
        }

        private static void DrawFirst(Game g, Controller c, Func<Card, bool> predicate)
        {
            var pick = c.DeckZone.OfType<IPlayable>().FirstOrDefault(p => predicate(p.Card));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static Dictionary<PlayReq, int> Req(params PlayReq[] reqs) => reqs.ToDictionary(r => r, _ => 0);

        // Direct stat buffs: AttackDamage/Health read the entity's own cached values, not NativeTags, so a plain
        // Effects.ApplyTo would not move the stats. Adjust the entity's own values instead (works in hand and in play).
        private static void BuffStats(Minion m, int atk, int hp)
        {
            if (m == null || m.IsDead) return;
            if (atk != 0) m.AttackDamage += atk;
            if (hp != 0) m.BaseHealth += hp;
        }

        private static int BeastsSummoned(Controller c) =>
            c.PlayHistory.Count(e => e.SourceCard != null && e.SourceCard.IsRace(Race.BEAST));

        private static int SecretsPlayed(Controller c) =>
            c.PlayHistory.Count(e => e.SourceCard != null && e.SourceCard.IsSecret);

        private static void BuffRandomMinionInHand(Game g, Controller c, IEntity s, string enchantId)
        {
            var hand = c.HandZone.OfType<Minion>().ToArray();
            if (hand.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)s, Pick(g, hand));
        }

        private static void BuffRandomFriendlyWhere(Game g, Controller c, IEntity s, Func<Minion, bool> pred, string enchantId)
        {
            var pool = c.BoardZone.Interactable.Where(m => !m.IsDead && pred(m)).ToArray();
            if (pool.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)s, Pick(g, pool));
        }

        private static void MenagerieBuff(Game g, Controller c, IEntity s, string enchantId)
        {
            var picks = new List<Minion>();
            var usedTypes = new HashSet<Race>();
            foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).OrderBy(_ => g.Random.Next()).ToArray())
            {
                if (picks.Count >= 3) break;
                var type = m.Card.Races.FirstOrDefault();
                if (!usedTypes.Add(type)) continue;
                picks.Add(m);
            }
            if (picks.Count > 1) g.OnRandomHappened(true);
            foreach (var m in picks) Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)s, m);
        }

        private static void SummonRandomOneCost(Game g, Controller c, IEntity s, IPlayable t, TaskStack st) =>
            SummonRandomCost(g, c, s, 1, 1);

        private static void SummonJadeWithTaunt(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            ComplexTask.SummonJadeGolem(SummonSide.RIGHT).Process(g, c, s, null, new TaskStack());
            var token = c.BoardZone.LastOrDefault();
            if (token != null && !token.IsDead) new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(token);
        }

        private static void BuffTotemsAttack(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m.Card.IsRace(Race.TOTEM)).ToArray())
                BuffStats(m, 2, 0);
        }

        private static void EnterTheColiseum(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            foreach (var owner in new[] { c, c.Opponent })
            {
                var minions = owner.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (minions.Length <= 1) continue;
                int max = minions.Max(m => m.AttackDamage);
                var keep = minions.FirstOrDefault(m => m.AttackDamage == max);
                foreach (var m in minions) if (m != keep) m.Destroy();
            }
            g.DeathProcessingAndAuraUpdate();
        }

        private static void HealingWave(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            int amount = 8;
            var mine = c.DeckZone.OfType<Minion>().OrderBy(_ => g.Random.Next()).FirstOrDefault();
            var theirs = c.Opponent.DeckZone.OfType<Minion>().OrderBy(_ => g.Random.Next()).FirstOrDefault();
            if (mine != null && theirs != null && mine.Card.Cost > theirs.Card.Cost) amount = 16;
            new HealTask(amount, EntityType.TARGET).Process(g, c, s, t, st);
        }

        private static void Reincarnate(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            if (!(t is Minion m) || m.IsDead || c.BoardZone.IsFull) return;
            var card = m.Card;
            m.Destroy();
            g.DeathProcessingAndAuraUpdate();
            var reborn = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, reborn, -1, s);
            if (reborn != null && !reborn.IsDead) reborn.Damage = 0;
            g.DeathProcessingAndAuraUpdate();
        }

        private static void BouncingBlade(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            int guard = 0;
            while (guard++ < 200)
            {
                var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                    .Where(m => !m.IsDead).ToArray();
                if (minions.Length == 0) break;
                var target = Pick(g, minions);
                Generic.DamageCharFunc((IPlayable)s, target, 1, false);
                g.DeathProcessingAndAuraUpdate();
                if (target.IsDead) break;
            }
        }

        private static void Chogall(Game g, Controller c, IEntity s, IPlayable t, TaskStack st)
        {
            foreach (int id in c.DiscardedEntities.ToArray())
            {
                var dead = c.GraveyardZone.OfType<IPlayable>().FirstOrDefault(p => p.Id == id);
                if (dead == null || c.HandZone.IsFull) continue;
                c.GraveyardZone.Remove(dead);
                dead[GameTag.ZONE] = (int)Zone.HAND;
                c.HandZone.Add(dead);
            }
        }

        private static ISimpleTask SummonGongTask => new CustomTask((g, c, s, t, st) =>
        {
            if (c.Opponent.BoardZone.IsFull) return;
            var gong = (Minion)Entity.FromCard(c.Opponent, Cards.FromId("WON_079t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, gong, -1, s);
        });

        private static CustomTask ImposterShift(int cost, string shiftEnchant, string keywordEnchant) =>
            new CustomTask((g, c, s, t, st) =>
            {
                IPlayable me = s is Enchantment e ? e.Target as IPlayable : s as IPlayable;
                if (me == null || me.Zone != c.HandZone) return;
                if (s is Enchantment shifting && shifting[GameTag.TAG_SCRIPT_DATA_NUM_1] == g.Turn) return;
                var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c).Where(x => x.Cost == cost).ToArray();
                if (pool.Length == 0) return;
                IPlayable now = Generic.ChangeEntityBlock(c, me, Pick(g, pool), true);
                if (now == null || now.Zone != c.HandZone) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId(shiftEnchant), (IPlayable)now, now, g.Turn, 0, 0);
                Generic.AddEnchantmentBlock(g, Cards.FromId(keywordEnchant), (IPlayable)now, now);
            });

        // ===================== C'Thun support (self-contained for the WON_ reprints) =====================

        private static int WonCthunAttack(Controller c) => 6 + c[CthunAtkBonus];

        private static void BuffCthun(Game g, Controller c, IEntity source, int atk, int hp, bool taunt)
        {
            c[CthunAtkBonus] += atk;
            c[CthunHpBonus] += hp;
            if (taunt) c[CthunTaunt] = 1;
            foreach (var m in c.HandZone.OfType<Minion>().ToArray()) SyncIfCthun(g, c, m);
            foreach (var m in c.DeckZone.OfType<Minion>().ToArray()) SyncIfCthun(g, c, m);
            foreach (var m in c.BoardZone.OfType<Minion>().ToArray()) SyncIfCthun(g, c, m);
        }

        private static void SyncIfCthun(Game g, Controller c, Minion m)
        {
            if (m.Card.Id == "WON_135" || m.Card.Id == "WON_144") SyncCthunEntity(g, c, m);
        }

        private static void GrantCthunTaunt(Game g, Controller c, IEntity source)
        {
            c[CthunTaunt] = 1;
            foreach (var m in c.HandZone.OfType<Minion>().Where(m => m.Card.Id == "WON_135").ToArray()) new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(m);
            foreach (var m in c.DeckZone.OfType<Minion>().Where(m => m.Card.Id == "WON_135").ToArray()) new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(m);
            foreach (var m in c.BoardZone.OfType<Minion>().Where(m => m.Card.Id == "WON_135").ToArray()) new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(m);
        }

        private static void SyncCthunEntity(Game g, Controller c, Minion m)
        {
            if (m == null || m.IsDead) return;
            int dAtk = c[CthunAtkBonus] - m[CthunAppliedAtk];
            int dHp = c[CthunHpBonus] - m[CthunAppliedHp];
            if (dAtk != 0) { m.AttackDamage += dAtk; m[CthunAppliedAtk] = c[CthunAtkBonus]; }
            if (dHp != 0) { m.BaseHealth += dHp; m[CthunAppliedHp] = c[CthunHpBonus]; }
            if (c[CthunTaunt] != 0 && m.Card.Id == "WON_135" && m[GameTag.TAUNT] != 1)
                new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(m);
        }
    }
}
