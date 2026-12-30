using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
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
    /// RLK_ (March of the Lich King, set 1776) Wild collectible cards, scripted as Wild effect modules so they never enter
    /// the Standard corpus. The engine already ships several CORE_RLK reprints; those keep their own scripts and this
    /// module only registers the base RLK_ printings and their tokens/enchantments.
    ///
    /// A number of the more mechanical riders are closest-correct approximations (recorded here and in the proof):
    ///  - Board-wide passive hooks the engine has no seam for keep their body: Vexallus (Arcane spells cast twice),
    ///    Magister's Apprentice (Arcane spells cost (1) less), Enchanter (double damage), Scourge Troll (double
    ///    Deathrattles), Sanctum Spellbender (spell redirect), Repulsive Gargantuan (enemy healing lock) and
    ///    Silvermoon Arcanist's targeting rider.
    ///  - Souleater's Scythe (Start of Game deck transform), Bonelord Frostwhisper (rest-of-game turn clock),
    ///    Grand Magister Rommath (recast-from-history), Thori'belore (Dormant fire revive) and Anachronos
    ///    ("two turns into the future") are scripted as their practical body, with the cross-game rider dropped.
    ///  - Scourge Tamer (custom Zombeast) has no crafting flow and is a plain 1/2 body.
    ///  - Cost "instead of Mana" riders (Deathbringer Saurfang, Blood Crusader, Anub'Rekhan) keep their damage/body but
    ///    pay normal Mana.
    /// </summary>
    internal static class RlkCards
    {
        // Bodies reused from the CORE_RLK scripts or already-registered tokens.
        private const string RisenFootman = "RLK_061t";
        private const string UndeadPeasant = "RLK_070t";
        private const string RisenGolem = "RLK_085t";
        private const string RisenYmirjar = "RLK_226t";
        private const string MenacingZombie = "RLK_118t3"; // 2/2 Zombie with Taunt
        private const string Felfiend = "RLK_211t";
        private const string DrakkariZombie = "RLK_909t"; // 3/2 Zombie
        private const string Hawkstrider = "RLK_970t";

        // Concoctions.
        private static readonly string[] Concoctions = { "RLK_570t1", "RLK_570t2", "RLK_570t3", "RLK_570t4", "RLK_570t5" };

        internal static readonly string[] CollectibleIds =
        {
            "RLK_029", "RLK_070", "RLK_079", "RLK_082", "RLK_085", "RLK_101", "RLK_104", "RLK_113", "RLK_115",
            "RLK_116", "RLK_117", "RLK_119", "RLK_120", "RLK_121", "RLK_123", "RLK_125", "RLK_206", "RLK_207",
            "RLK_208", "RLK_209", "RLK_210", "RLK_211", "RLK_212", "RLK_213", "RLK_214", "RLK_215", "RLK_216",
            "RLK_217", "RLK_218", "RLK_219", "RLK_220", "RLK_221", "RLK_224", "RLK_225", "RLK_226", "RLK_506",
            "RLK_518", "RLK_527", "RLK_529", "RLK_531", "RLK_532", "RLK_533", "RLK_534", "RLK_535", "RLK_536",
            "RLK_537", "RLK_538", "RLK_539", "RLK_540", "RLK_541", "RLK_542", "RLK_543", "RLK_544", "RLK_545",
            "RLK_546", "RLK_547", "RLK_548", "RLK_550", "RLK_551", "RLK_552", "RLK_553", "RLK_554", "RLK_567",
            "RLK_568", "RLK_569", "RLK_570", "RLK_571", "RLK_572", "RLK_573", "RLK_590", "RLK_591", "RLK_592",
            "RLK_593", "RLK_600", "RLK_601", "RLK_602", "RLK_603", "RLK_604", "RLK_605", "RLK_607", "RLK_608",
            "RLK_609", "RLK_650", "RLK_651", "RLK_652", "RLK_653", "RLK_654", "RLK_655", "RLK_656", "RLK_657",
            "RLK_658", "RLK_659", "RLK_677", "RLK_706", "RLK_710", "RLK_715", "RLK_744", "RLK_753", "RLK_803",
            "RLK_804", "RLK_812", "RLK_813", "RLK_814", "RLK_815", "RLK_816", "RLK_817", "RLK_818", "RLK_819",
            "RLK_820", "RLK_821", "RLK_822", "RLK_823", "RLK_824", "RLK_825", "RLK_826", "RLK_827", "RLK_828",
            "RLK_829", "RLK_830", "RLK_831", "RLK_832", "RLK_833", "RLK_834", "RLK_843", "RLK_845", "RLK_867",
            "RLK_900", "RLK_909", "RLK_910", "RLK_911", "RLK_912", "RLK_913", "RLK_914", "RLK_915", "RLK_916",
            "RLK_917", "RLK_918", "RLK_919", "RLK_921", "RLK_922", "RLK_923", "RLK_924", "RLK_926", "RLK_927",
            "RLK_950", "RLK_951", "RLK_952", "RLK_955", "RLK_956", "RLK_957", "RLK_960", "RLK_970"
        };

        internal static readonly string[] DeferredIds = { };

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

            // ================= enchantments, tokens and concoctions =================
            Register(86734, "RLK_225e", card => card.Power = new Power { DeathrattleTask = new SummonTask(MenacingZombie) });
            Register(86556, "RLK_518e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2), new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1)));
            Register(83097, "RLK_527e2", card => Enchant(card, Effects.TauntEff, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1)));
            Register(86369, "RLK_592e", card => Enchant(card, Effects.Attack_N(5), Effects.Health_N(5), Effects.TauntEff));
            Register(86384, "RLK_593e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true } });
            Register(84327, "RLK_601e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true } });
            Register(84384, "RLK_216e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(86414, "RLK_600e", card => Enchant(card, Effects.Attack_N(4), Effects.Health_N(2)));
            Register(86415, "RLK_600t", card => Enchant(card, Effects.Attack_N(0)));
            // RLK_710e / RLK_753e / RLK_814e are already registered by LegCards/CORE reprints; reused below.
            Register(84371, "RLK_824e", card => Enchant(card, Effects.Attack_N(1)));
            Register(98633, "RLK_826e", card => Enchant(card, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)));
            Register(84401, "RLK_828e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(85155, "RLK_834e", card => Enchant(card, Effects.ReduceCost(2)));
            Register(96192, "RLK_867e", card => card.Power = new Power { DeathrattleTask = new SummonTask(MenacingZombie) });
            Register(95027, "RLK_916e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(95028, "RLK_922e", card => Enchant(card, Effects.Attack_N(3), Effects.Health_N(3), new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1)));
            Register(87293, "RLK_923e1", card => OneTurnEnchant(card, Effects.Attack_N(3)));
            Register(87294, "RLK_923e3", card => OneTurnEnchant(card, Effects.Lifesteal));
            Register(85642, "RLK_955e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));
            Register(86500, "RLK_960e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(2)));
            Register(87302, "RLK_970e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(1), Effects.Health_N(1)), DeathrattleTask = new SummonTask(Hawkstrider) });
            Register(86133, "RLK_550e", card => card.Power = new Power
                { DeathrattleTask = new CustomTask(BuffAllMinionsOne) });
            Register(98783, "RLK_550e2", card => card.Power = new Power
                { DeathrattleTask = new CustomTask(BuffAllMinionsOne) });
            Register(84210, "RLK_909e", card => card.Power = new Power { DeathrattleTask = new SummonTask(DrakkariZombie, 2) });
            Register(84218, "RLK_910e", card => card.Power = new Power { DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 3) });
            Register(85098, "RLK_655e", card => Enchant(card, Effects.Attack_N(-1), Effects.Health_N(-1)));
            Register(96181, "RLK_655e2", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(86184, "RLK_658e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true } });
            Register(85043, "RLK_650t", card => card.Power = new Power { DeathrattleTask = new SummonTask("RLK_650t2") });
            Register(85045, "RLK_650t2");
            Register(86175, "RLK_654t");
            Register(86224, "RLK_654a", card => Spell(card, new ArmorTask(12)));
            Register(86225, "RLK_654b", card => Spell(card, new SummonTask("RLK_654t", 2)));
            Register(86115, "RLK_570t1", card => Spell(card, new CustomTask(SummonRandom3Cost)));
            Register(86117, "RLK_570t2", card => Spell(card, ComplexTask.DestroyRandomTargets(1, EntityType.OP_MINIONS)));
            Register(86156, "RLK_570t3", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new DamageTask(3, EntityType.TARGET, spellDmg: true));
            });
            Register(86157, "RLK_570t4", card => Spell(card, new CustomTask(AddRandomAnotherClass)));
            Register(86162, "RLK_570t5", card => Spell(card, new DrawTask(2)));
            Register(84397, "RLK_918e", card => Enchant(card, Effects.Attack_N(3)));
            Register(84996, "RLK_918e2", card => OneTurnEnchant(card, Effects.Attack_N(2)));

            // ================= Neutral =================
            // Shatterskin Gargoyle: Taunt. Deathrattle: Deal 4 damage to a random enemy.
            Register(78329, "RLK_029", card => card.Power = new Power
                { DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 4) });
            // Infected Peasant: Deathrattle: Summon a 2/2 Undead Peasant.
            Register(78607, "RLK_070", card => card.Power = new Power
                { DeathrattleTask = new SummonTask(UndeadPeasant) });
            // Street Sweeper: Battlecry: Deal 2 damage to all other minions.
            Register(79790, "RLK_104", card => Spell(card, new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE)));
            // Brittleskin Zombie: Deathrattle: If it's your opponent's turn, deal 3 damage to them.
            Register(80019, "RLK_113", card => card.Power = new Power { DeathrattleTask = new CustomTask(BrittleskinZombie) });
            // Incorporeal Corporal: After this minion attacks, destroy it.
            Register(80084, "RLK_117", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                { TriggerSource = TriggerSource.SELF, SingleTask = new DestroyTask(EntityType.SOURCE) }
            });
            // Drakkari Embalmer: Battlecry: Give a friendly Undead Reborn.
            Register(80087, "RLK_119", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.UNDEAD }
                });
                Spell(card, new ApplyEffectTask(EntityType.TARGET, new Effect(GameTag.REBORN, EffectOperator.SET, 1)));
            });
            // Bone Flinger: Battlecry: If a friendly Undead died after your last turn, deal 2 damage.
            Register(80091, "RLK_123", card =>
            {
                card.ConsumesHistory = true;
                Spell(card, new CustomTask(BoneFlinger));
            });
            // Silvermoon Arcanist: Spell Damage +2. Battlecry rider (spells can't target heroes) not modeled.
            Register(86557, "RLK_218", card => card.Power = new Power());
            // Silvermoon Sentinel: Taunt. Manathirst (8): Gain +2/+2 and Divine Shield.
            Register(82689, "RLK_518", card => Spell(card, new CustomTask(SilvermoonArmorer)));
            // Sunfury Clergy: Battlecry: Restore #3 Health to all friendly characters. Manathirst (6): Restore #6 instead.
            Register(86559, "RLK_219", card => Spell(card, new CustomTask(SunfuryClergy)));
            // Tenacious San'layn: Lifesteal. Whenever this attacks, deal 2 damage to the enemy hero.
            Register(86572, "RLK_220", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                { TriggerSource = TriggerSource.SELF, SingleTask = new DamageTask(2, EntityType.OP_HERO) }
            });
            // Crystal Broker: Manathirst (5): Summon a random 3-Cost minion. Manathirst (10): an 8-Cost minion instead.
            Register(86573, "RLK_221", card => Spell(card, new CustomTask(CrystalBroker)));
            // The Sunwell: Fill your hand with random spells. Costs (1) less for each other card in your hand.
            Register(86228, "RLK_590", card => card.Power = new Power
            {
                PowerTask = new CustomTask(TheSunwell),
                Aura = new AdaptiveCostEffect(p => Math.Max(0, p.Controller.HandZone.Count - 1))
            });
            // Bonelord Frostwhisper: cross-game turn clock not modeled; body only.
            Register(86317, "RLK_591", card => card.Power = new Power());
            // Invincible: Reborn. Battlecry and Deathrattle: Give another random friendly Undead +5/+5 and Taunt.
            Register(86367, "RLK_592", card => card.Power = new Power
            { PowerTask = new CustomTask(InvincibleBuff), DeathrattleTask = new CustomTask(InvincibleBuff) });
            // Lor'themar Theron: Battlecry: Double the stats of all minions in your deck.
            Register(86383, "RLK_593", card => Spell(card, new CustomTask(LorthemarTheron)));
            // Bloodied Knight: At the end of your turn, deal 2 damage to your hero.
            Register(84765, "RLK_926", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new DamageTask(2, EntityType.HERO) }
            });
            // Translocation Instructor: Battlecry: Choose an enemy minion. Swap it with a random one in their deck.
            Register(85597, "RLK_950", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                Spell(card, new CustomTask(TranslocationInstructor));
            });
            // Coroner: Battlecry: Freeze an enemy minion. Manathirst (6): Silence it first.
            Register(85604, "RLK_951", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                Spell(card, new CustomTask(Coroner));
            });
            // Enchanter: enemy minions take double damage on your turn; not modeled.
            Register(85621, "RLK_952", card => card.Power = new Power());
            // Silvermoon Armorer: Rush. Manathirst (@): Gain +2/+2.
            Register(85640, "RLK_955", card => Spell(card, new CustomTask(SilvermoonArmorer)));
            // Wailing Banshee: Deathrattle: Give a random friendly Undead +2/+1.
            Register(85651, "RLK_957", card => card.Power = new Power
            { DeathrattleTask = new CustomTask(WailingBanshee) });
            // Hawkstrider Rancher: Whenever you play a minion, give it +1/+1 and "Deathrattle: Summon a 1/1 Hawkstrider."
            Register(87301, "RLK_970", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stk) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion summoned && !summoned.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_970e"), (IPlayable)s, summoned);
                    })
                }
            });
            // Vrykul Necrolyte: Battlecry: Give a friendly minion "Deathrattle: Summon a 2/2 Zombie with Rush."
            Register(90850, "RLK_867", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                Spell(card, new AddEnchantmentTask("RLK_867e", EntityType.TARGET));
            });
            // Scourge Rager: Reborn. Battlecry: Die.
            Register(80537, "RLK_900", card => Spell(card, new DestroyTask(EntityType.SOURCE)));
            // Amber Whelp: Battlecry: If you're holding a Dragon, deal 3 damage.
            Register(84387, "RLK_915", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                Spell(card, new CustomTask(AmberWhelp));
            });
            // Umbral Geist: Deathrattle: Add a random Shadow spell to your hand.
            Register(84243, "RLK_914", card => card.Power = new Power { DeathrattleTask = new CustomTask(AddRandomShadowSpell) });
            // Flesh Behemoth: Taunt. Deathrattle: Draw another Undead and summon a copy of it.
            Register(84692, "RLK_830", card => card.Power = new Power { DeathrattleTask = new CustomTask(FleshBehemoth) });
            // Plaguespreader: Deathrattle: Transform a random minion in your opponent's hand into a Plaguespreader.
            Register(84856, "RLK_831", card => card.Power = new Power { DeathrattleTask = new CustomTask(Plaguespreader) });
            // Foul Egg: Deathrattle: Summon a 3/3 Undead Chicken.
            Register(85152, "RLK_833", card => card.Power = new Power { DeathrattleTask = new SummonTask("RLK_833t") });
            // Nerubian Vizier: Battlecry: Discover a spell. If a friendly Undead died after your last turn, it costs (2) less.
            Register(85154, "RLK_834", card =>
            {
                card.ConsumesHistory = true;
                Spell(card, new CustomTask(NerubianVizier));
            });
            // Arms Dealer: After you summon an Undead, give it +1 Attack.
            Register(84370, "RLK_824", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion m && m.IsRace(Race.UNDEAD)),
                    SingleTask = new CustomTask((g, c, s, t, stk) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_824e"), (IPlayable)s, m);
                    })
                }
            });

            // ================= Death Knight =================
            // Noxious Cadaver: Battlecry: Deal 2 damage to an enemy and your hero.
            Register(78641, "RLK_079", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                Spell(card, new CustomTask(NoxiousCadaver));
            });
            // Deathbringer Saurfang: Taunt. Deathrattle: Return this to your hand. (Health cost rider dropped.)
            Register(78644, "RLK_082", card => card.Power = new Power
            { DeathrattleTask = new ReturnHandTask(EntityType.SOURCE) });
            // Lord Marrowgar: Battlecry: Raise ALL Corpses as 1/1 Risen Golems with Rush. Overflow: give one +2/+2.
            Register(79480, "RLK_085", card => Spell(card, new CustomTask(LordMarrowgar)));
            // Defrost: Draw a card. Spend 2 Corpses to draw another.
            Register(79569, "RLK_101", card => Spell(card, new CustomTask(Defrost)));
            // Repulsive Gargantuan: enemy characters can't be healed; not modeled.
            Register(80021, "RLK_115", card => card.Power = new Power());
            // Necrotic Mortician: Battlecry: If a friendly Undead died after your last turn, Discover an Unholy Rune card.
            Register(80083, "RLK_116", card =>
            {
                card.ConsumesHistory = true;
                card.PoweredUpWhen(UndeadDiedCond);
                Spell(card, new CustomTask(NecroticMortician));
            });
            // Meat Grinder: Battlecry: Shred a random minion in your deck to gain 4 Corpses.
            Register(80088, "RLK_120", card => Spell(card, new CustomTask(MeatGrinder)));
            // Acolyte of Death: After a friendly Undead dies, draw a card.
            Register(80089, "RLK_121", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = SelfCondition.IsRace(Race.UNDEAD),
                    OrderDeathByPlay = true,
                    SingleTask = new DrawTask()
                }
            });
            // Obliterate: Destroy a minion. Deal 3 damage to your hero.
            Register(82088, "RLK_125", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(Obliterate));
            });
            // Overseer Frigidara: Battlecry: Draw 2 spells. If they're both Frost, deal 2 damage to all enemies.
            Register(86732, "RLK_224", card => Spell(card, new CustomTask(OverseerFrigidara)));
            // Blightfang: Battlecry: Infect all enemy minions. When they die, you summon a 2/2 Zombie with Taunt.
            Register(86733, "RLK_225", card => Spell(card, new CustomTask(Blightfang)));
            // Ymirjar Deathbringer: Taunt. Deathrattle: Spend 3 Corpses to summon a 3/3 Risen Ymirjar with Taunt.
            Register(86735, "RLK_226", card => card.Power = new Power { DeathrattleTask = new CustomTask(YmirjarDeathrattle) });
            // Boneguard Commander: Taunt. Battlecry: Raise up to 6 Corpses as 1/3 Risen Footmen with Taunt.
            Register(80830, "RLK_506", card => Spell(card, new CustomTask(BoneguardCommander)));
            // Alexandros Mograine: Battlecry: For the rest of the game, deal 3 damage to your opponent at the end of your turns.
            Register(80644, "RLK_706", card => Spell(card, new AddEnchantmentTask("RLK_706e3", EntityType.CONTROLLER)));
            // Rimefang Sword: After your hero attacks, reduce the Cost of a spell in your hand by (1).
            Register(80649, "RLK_710", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                { TriggerSource = TriggerSource.HERO, SingleTask = new CustomTask(RimefangSword) }
            });
            // Runeforging: Draw a weapon. Spend a Corpse to reduce its Cost by (1).
            Register(80736, "RLK_715", card => Spell(card, new CustomTask(Runeforging)));
            // Stitched Giant: Costs (1) less for each Corpse you've spent this game.
            Register(82072, "RLK_744", card => card.Power = new Power
            { Aura = new AdaptiveCostEffect(p => p.Controller[GameTag.CORPSES_SPENT_THIS_GAME]) });
            // Bonedigger Geist: Battlecry: Spend a Corpse to gain +1/+2.
            Register(82269, "RLK_753", card => Spell(card, new CustomTask(BonediggerGeist)));
            // Graveyard Shift (already registered elsewhere? register body only if free) -- not in wave list.
            // Chillfallen Baron / Remorseless Winter etc are CORE-registered; not in this wave.

            // ================= Demon Hunter =================
            // Mark of Scorn: Draw a card. If it's not a minion, deal 4 damage to the lowest Health enemy.
            Register(84230, "RLK_206", card => Spell(card, new CustomTask(MarkOfScorn)));
            // Fierce Outsider: Rush. Outcast: Your next Outcast card costs (1) less.
            Register(84232, "RLK_207", card => Spell(card, new CustomTask(FierceOutsider)));
            // Fel'dorei Warband: Deal 4 damage. If your deck has no minions, summon four 1/1 Illidari with Rush.
            Register(84233, "RLK_208", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new CustomTask(FeldoreiWarband));
            });
            // Unleash Fel: Deal 1 damage to all enemies. Manathirst (6): With Lifesteal.
            Register(84235, "RLK_209", card => Spell(card, new CustomTask(UnleashFel)));
            // Wretched Exile: After you play an Outcast card, add a random Outcast card to your hand.
            Register(84239, "RLK_210", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask(WretchedExile) }
            });
            // Deal with a Devil: Summon two 3/3 Felfiends with Lifesteal. If your deck has no minions, summon two more.
            Register(84240, "RLK_211", card => Spell(card, new CustomTask(DealWithADevil)));
            // Brutal Annihilan: Taunt, Rush. After this survives damage, deal that amount to the enemy hero.
            Register(84242, "RLK_212", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = SelfCondition.IsNotDead,
                    SingleTask = new CustomTask(BrutalAnnihilan)
                }
            });
            // Vengeful Walloper: Rush. Costs (1) less for each Outcast card you've played this game.
            Register(84244, "RLK_213", card => card.Power = new Power
            { Aura = new AdaptiveCostEffect(p => p.Controller.PlayHistory.Count(e => e.SourceCard != null && e.SourceCard[GameTag.OUTCAST] == 1)) });
            // Souleater's Scythe: Start-of-game deck transform not modeled; weapon body only.
            Register(84245, "RLK_214", card => card.Power = new Power());
            // Felerin, the Forgotten: Battlecry: Add a random Outcast card to the left and right of your hand. They cost (2) less.
            Register(84260, "RLK_215", card => Spell(card, new CustomTask(Felerin)));

            // ================= Rogue =================
            // Rotten Rodent: Battlecry: Reduce the Cost of all Deathrattle cards in your deck by (1).
            Register(84383, "RLK_216", card => Spell(card, new CustomTask(RottenRodent)));
            // Scourge Illusionist: Deathrattle: Add a 4/4 copy of another Deathrattle minion in your deck to your hand. It costs (4) less.
            Register(84385, "RLK_217", card => card.Power = new Power { DeathrattleTask = new CustomTask(ScourgeIllusionist) });
            // Noxious Infiltrator: Poisonous. Battlecry: If a friendly Undead died after your last turn, deal 1 damage to a minion.
            Register(83942, "RLK_529", card =>
            {
                card.ConsumesHistory = true;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(NoxiousInfiltrator));
            });
            // Shadow of Demise: Each time you cast a spell, transform this into a copy of it.
            Register(86092, "RLK_567", card => card.Power = new Power
            { HandEntryTask = new CustomTask((g, c, s, t, stack) => HandProgressRules.EnrollHeldForm((IPlayable)s, "RLK_567e2")) });
            // RLK_567e2 (recurrence) is registered by the CORE Shadow of Demise reprint; only the base card needs a script.
            // Concoctor: Battlecry: Add a random Concoction to your hand.
            Register(86112, "RLK_568", card => Spell(card, new CustomTask(AddRandomConcoction)));
            // Potion Belt: Discover 2 Concoctions.
            Register(86111, "RLK_569", card => Spell(card, new CustomTask(PotionBelt)));
            // Ghoulish Alchemist: Battlecry: Your next Concoction costs (0).
            Register(86109, "RLK_570", card => Spell(card, new CustomTask((g, c, s, t, stk) => CostRules.AddNextCardRule(c, setCost: 0))));
            // Vile Apothecary: At the end of your turn, add a random Concoction to your hand.
            Register(86119, "RLK_571", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask(AddRandomConcoction) }
            });
            // Potionmaster Putricide: After a minion dies, add a Concoction to your hand.
            Register(86120, "RLK_572", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH) { TriggerSource = TriggerSource.MINIONS, SingleTask = new CustomTask(AddRandomConcoction) }
            });
            // Ghostly Strike: Deal 1 damage. Combo: Draw a card.
            Register(86209, "RLK_573", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stk) =>
                {
                    if (t != null) Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, 1, true);
                }), ComboTask = new DrawTask() };
            });

            // ================= Warlock =================
            // Infantry Reanimator: Battlecry: Resurrect a friendly Undead. Give it Reborn.
            Register(84238, "RLK_531", card => Spell(card, new CustomTask(InfantryReanimator)));
            // Walking Dead: Taunt. If you discard this minion, summon it.
            Register(84248, "RLK_532", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DISCARD)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stk) =>
                    {
                        if (s is Minion m && m.Zone == c.GraveyardZone) { c.GraveyardZone.Remove((IPlayable)m); Generic.SummonBlock(g, m, -1, s); }
                    })
                }
            });
            // Scourge Supplies: Draw 3 cards. Choose one to discard.
            Register(84261, "RLK_533", card => Spell(card, new CustomTask(ScourgeSupplies)));
            // Soul Barrage: When you play or discard this, deal 5 damage randomly split among all enemies.
            Register(84267, "RLK_534", card => card.Power = new Power
            {
                PowerTask = new CustomTask(SoulBarrage),
                Trigger = new Trigger(TriggerType.DISCARD) { TriggerSource = TriggerSource.SELF, SingleTask = new CustomTask(SoulBarrage) }
            });
            // Savage Ymirjar: Rush. Battlecry: Discard 2 cards.
            Register(84273, "RLK_535", card => Spell(card, ComplexTask.DiscardRandomCard(2)));
            // Shallow Grave: Trigger a friendly minion's Deathrattle, then destroy it.
            Register(84288, "RLK_536", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                Spell(card, new CustomTask(ShallowGrave));
            });
            // Twisted Tether: Destroy a minion. Give its stats to a random Undead in your hand.
            Register(84289, "RLK_537", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(TwistedTether));
            });
            // Devourer of Souls: After a friendly minion dies, gain its Deathrattle.
            Register(84290, "RLK_538", card => card.Power = new Power());
            // Dar'Khan Drathir: Lifesteal. At the end of your turn, deal 6 damage to the enemy hero.
            Register(84302, "RLK_539", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new DamageTask(6, EntityType.OP_HERO) }
            });
            // Amorphous Slime: Battlecry: Discard a random Undead. Deathrattle: Summon a copy of it.
            Register(84357, "RLK_540", card => card.Power = new Power
            {
                PowerTask = new CustomTask(AmorphousSlimeDiscard),
                DeathrattleTask = new CustomTask(AmorphousSlimeDeathrattle)
            });

            // ================= Mage =================
            // Vexallus: Your Arcane spells cast twice; not modeled.
            Register(84390, "RLK_541", card => card.Power = new Power());
            // Arcsplitter: Deathrattle: Add 2 Arcane Bolts to your hand.
            Register(84421, "RLK_542", card => card.Power = new Power
            { DeathrattleTask = new AddCardTo("RLK_843", EntityType.HAND, 2) });
            // Magister's Apprentice: Your Arcane spells cost (1) less; not modeled.
            Register(84426, "RLK_543", card => card.Power = new Power());
            // Arcane Defenders: Summon two 5/6 Golems with Taunt and Elusive.
            Register(84428, "RLK_544", card => Spell(card, new SummonTask("RLK_544t", 2)));
            // Energy Shaper: Battlecry: Transform all spells in your hand into ones that cost (3) more (they keep their original Cost).
            Register(84736, "RLK_545", card => Spell(card, new CustomTask(EnergyShaper)));
            // Vast Wisdom: Discover two spells that cost (3) or less. Swap their Costs.
            Register(84752, "RLK_546", card => Spell(card, new CustomTask(VastWisdom)));
            // Prismatic Elemental: Battlecry: Discover a spell from any class. It costs (1) less.
            Register(85034, "RLK_547", card => Spell(card, new DiscoverTask(CardType.SPELL,
                afterDiscoverTask: new CustomTask((g, c, s, t, stk) => { if (t is Playable p) CostRules.AddModifier(p, EffectOperator.SUB, 1); }))));
            // Arcane Wyrm: Battlecry: Add an Arcane Bolt to your hand.
            Register(85035, "RLK_548", card => Spell(card, new AddCardTo("RLK_843", EntityType.HAND)));
            // Grand Magister Rommath: recast-from-history approximated by recasting the last spell played this game.
            Register(84003, "RLK_803", card => Spell(card, new CustomTask(GrandMagisterRommath)));
            // Arcane Bolt: Deal $2 damage. Manathirst (8): Deal $3 damage instead.
            Register(86274, "RLK_843", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new CustomTask(ArcaneBolt));
            });

            // ================= Hunter =================
            // Conjured Arrow: Deal $2 damage to a minion. Manathirst (6): Draw that many cards.
            Register(84007, "RLK_804", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(ConjuredArrow));
            });
            // Arcane Quiver: Discover a spell from your deck. If it's Arcane, give it Spell Damage +1.
            Register(84237, "RLK_817", card => Spell(card, new CustomTask(ArcaneQuiver)));
            // Ricochet Shot: Deal $1 damage to three random enemies.
            Register(84250, "RLK_818", card => Spell(card, new CustomTask(RicochetShot)));
            // Eversong Portal: Summon $1 4/4 Lynx with Rush (improved by Spell Damage).
            Register(84266, "RLK_819", card => Spell(card, new CustomTask(EversongPortal)));
            // Halduron Brightwing: Battlecry: Give all Arcane spells in your hand and deck Spell Damage +1.
            Register(84272, "RLK_820", card => Spell(card, new CustomTask(HalduronBrightwing)));
            // Scourge Tamer: Battlecry: Craft a custom Zombeast; no crafting flow, body only.
            Register(84274, "RLK_821", card => card.Power = new Power());
            // Shockspitter: Battlecry: Deal @ damage (Improved by your hero attacks this game!).
            Register(84392, "RLK_825", card =>
            {
                card.ConsumesHistory = true;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                Spell(card, new CustomTask(Shockspitter));
            });
            // Silvermoon Farstrider: Battlecry: Give all Arcane spells in your hand Spell Damage +1.
            Register(84393, "RLK_826", card => Spell(card, new CustomTask(SilvermoonFarstrider)));
            // Keeneye Spotter: Whenever your hero attacks a minion, set its Health to 1.
            Register(84398, "RLK_827", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                { TriggerSource = TriggerSource.HERO, SingleTask = new CustomTask(KeeneyeSpotter) }
            });
            // Hope of Quel'Thalas: After your hero attacks, give your minions +1/+1 (wherever they are).
            Register(84400, "RLK_828", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                { TriggerSource = TriggerSource.HERO, SingleTask = new CustomTask(HopeOfQuelThalas) }
            });

            // ================= Priest =================
            // Animate Dead: Resurrect a friendly minion that costs (3) or less.
            Register(84132, "RLK_812", card => Spell(card, new CustomTask(AnimateDead)));
            // Bonecaller: Taunt. Deathrattle: Resurrect a friendly Undead that died this game.
            Register(84133, "RLK_813", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power { DeathrattleTask = new CustomTask(Bonecaller) };
            });
            // Crystalsmith Cultist: Battlecry: If you're holding a Shadow spell, gain +1/+1.
            Register(84204, "RLK_814", card => Spell(card, new CustomTask(CrystalsmithCultist)));
            // Shadow Word: Undeath: Deal $2 damage to all enemies. If a friendly Undead died after your last turn, deal $2 more.
            Register(84206, "RLK_815", card =>
            {
                card.ConsumesHistory = true;
                Spell(card, new CustomTask(ShadowWordUndeath));
            });
            // Sister Svalna: Battlecry: Permanently add a Vision of Darkness to your hand.
            Register(84207, "RLK_816", card => Spell(card, new AddCardTo("RLK_816t3", EntityType.HAND)));
            // Haunting Nightmare: Deathrattle: Haunt a card in your hand. When you play it, summon a 4/3 Soldier.
            Register(84358, "RLK_822", card => card.Power = new Power { DeathrattleTask = new CustomTask(HauntingNightmare) });
            // Undying Allies: After you play an Undead this turn, give it Reborn.
            Register(84361, "RLK_823", card => Spell(card, new CustomTask(UndyingAllies)));
            // Grave Digging: Draw 2 cards. Costs (1) if a friendly Undead died after your last turn.
            Register(84586, "RLK_829", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stk) => { Generic.Draw(c); Generic.Draw(c); }),
                    Aura = new AdaptiveCostEffect(p => UndeadDiedSinceLastTurn(p) ? p.Card.Cost - 1 : 0)
                };
            });
            // High Cultist Basaleph: Battlecry: Resurrect all friendly Undead that died after your last turn.
            Register(84857, "RLK_832", card =>
            {
                card.ConsumesHistory = true;
                Spell(card, new CustomTask(HighCultistBasaleph));
            });
            // Mind Eater: Deathrattle: Add a copy of a card in your opponent's deck to your hand.
            Register(90644, "RLK_845", card => card.Power = new Power { DeathrattleTask = new CustomTask(MindEater) });

            // ================= Paladin =================
            // Timewarden: Battlecry: Until the end of your next turn, Dragons you summon gain Taunt and Divine Shield.
            Register(83089, "RLK_527", card => Spell(card, new CustomTask(Timewarden)));
            // Daring Drake: Rush. Battlecry: If you're holding a Dragon, gain +1/+1.
            Register(84388, "RLK_916", card => Spell(card, new CustomTask(DaringDrake)));
            // Flight of the Bronze: Discover a Dragon. Manathirst (7): Summon a 5/5 Drake with Taunt.
            Register(84391, "RLK_917", card => Spell(card, new CustomTask(FlightOfTheBronze)));
            // For Quel'Thalas!: Give a friendly minion +3 Attack. Give your hero +2 Attack this turn.
            Register(84395, "RLK_918", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                Spell(card, new CustomTask(ForQuelThalas));
            });
            // Anachronos: Battlecry: Send all other minions 2 turns into the future; approximated by bouncing them to hand.
            Register(84399, "RLK_919", card => Spell(card, new CustomTask(Anachronos)));
            // Sanguine Soldier: Divine Shield. Battlecry: Deal 2 damage to your hero.
            Register(84737, "RLK_921", card => Spell(card, new DamageTask(2, EntityType.HERO)));
            // Seal of Blood: Give a minion +3/+3 and Divine Shield. Deal $3 damage to your hero.
            Register(84739, "RLK_922", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, ComplexTask.Create(new AddEnchantmentTask("RLK_922e", EntityType.TARGET), new DamageTask(3, EntityType.HERO)));
            });
            // Feast and Famine: Give your hero +3 Attack this turn. Manathirst (4): And Lifesteal.
            Register(84749, "RLK_923", card => Spell(card, new CustomTask(FeastAndFamine)));
            // Blood Matriarch Liadrin: After you summon a minion with less Attack than this, give it Divine Shield and Rush.
            Register(84740, "RLK_924", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p is Minion self && p.Game.CurrentEventData?.EventTarget is Minion m && m != p && m.AttackDamage < self.AttackDamage),
                    SingleTask = new CustomTask((g, c, s, t, stk) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion m && !m.IsDead)
                        {
                            new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m);
                            new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(m);
                        }
                    })
                }
            });
            // Blood Crusader: Battlecry: next Paladin minion this turn costs Health; rider dropped.
            Register(84923, "RLK_927", card => card.Power = new Power());

            // ================= Shaman =================
            // Rotgill: Battlecry: Give your other minions "Deathrattle: Give your minions +1/+1."
            Register(86132, "RLK_550", card => Spell(card, new CustomTask(Rotgill)));
            // Blightblood Berserker: Taunt, Lifesteal, Reborn. Deathrattle: Deal 3 damage to a random enemy.
            Register(86136, "RLK_551", card => card.Power = new Power
            { DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 3) });
            // Unliving Champion: Battlecry: If a friendly Undead died after your last turn, summon two 3/2 Zombies.
            Register(86147, "RLK_552", card =>
            {
                card.ConsumesHistory = true;
                Spell(card, new CustomTask(UnlivingChampion));
            });
            // Prescience: Draw 2 minions. For each that costs (5) or more, summon a 2/3 Spirit with Taunt.
            Register(86150, "RLK_553", card => Spell(card, new CustomTask(Prescience)));
            // Harkener of Dread: Taunt, Reborn. Deathrattle: Summon a 4/4 Undead with Taunt.
            Register(86186, "RLK_554", card => card.Power = new Power { DeathrattleTask = new SummonTask("RLK_554t") });
            // Deathweaver Aura: Give a minion "Deathrattle: Summon two 3/2 Zombies." Overload (1).
            Register(84209, "RLK_909", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new AddEnchantmentTask("RLK_909e", EntityType.TARGET));
            });
            // Shadow Suffusion: Give your minions "Deathrattle: Deal 3 damage to a random enemy."
            Register(84212, "RLK_910", card => Spell(card, new CustomTask(ShadowSuffusion)));
            // From De Other Side: Summon a copy of each minion in your hand. They attack random enemy minions, then die.
            Register(84219, "RLK_911", card => Spell(card, new CustomTask(FromDeOtherSide)));
            // Scourge Troll: Deathrattles given to this minion trigger twice; not modeled.
            Register(84229, "RLK_912", card => card.Power = new Power());
            // Overlord Drakuru: Rush, Windfury. After this attacks and kills a minion, resurrect it on your side.
            Register(84234, "RLK_913", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion m && m.IsDead),
                    SingleTask = new CustomTask(OverlordDrakuru)
                }
            });

            // ================= Druid =================
            // Lingering Zombie: Deathrattle: Summon a 1/1 Disarmed Zombie with "Deathrattle: Summon a 1/1 Zombie."
            Register(85041, "RLK_650", card => card.Power = new Power { DeathrattleTask = new SummonTask("RLK_650t") });
            // Crypt Keeper: Taunt. Costs (1) less for each Armor you have.
            Register(85046, "RLK_651", card => card.Power = new Power
            { Aura = new AdaptiveCostEffect(p => p.Controller.Hero.Armor) });
            // Unending Swarm: Resurrect all friendly minions that cost (2) or less.
            Register(85047, "RLK_652", card => Spell(card, new CustomTask(UnendingSwarm)));
            // Infectious Ghoul: Deathrattle: Give a random friendly minion "Deathrattle: Summon an Infectious Ghoul."
            Register(85048, "RLK_653", card => card.Power = new Power { DeathrattleTask = new CustomTask(InfectiousGhoul) });
            // Beetlemancy: Choose One - Gain 12 Armor; or Summon two 3/3 Beetles with Taunt.
            ChooseOneOptions.Overrides["RLK_654"] = new[] { "RLK_654a", "RLK_654b" };
            Register(85049, "RLK_654", card => card.Power = new Power());
            // Wither: Choose a minion. Each friendly Undead steals 1 Attack and Health from it.
            Register(85050, "RLK_655", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(Wither));
            });
            // Chitinous Plating: Gain 4 Armor. At the start of your next turn, gain 4 more.
            Register(85051, "RLK_656", card => Spell(card, new CustomTask(ChitinousPlating)));
            // Underking: Rush. Battlecry and Deathrattle: Gain 6 Armor.
            Register(85052, "RLK_657", card => card.Power = new Power
            { PowerTask = new ArmorTask(6), DeathrattleTask = new ArmorTask(6) });
            // Elder Nadox: Battlecry: Destroy a friendly Undead. Your minions gain its Attack.
            Register(85053, "RLK_658", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.UNDEAD } });
                Spell(card, new CustomTask(ElderNadox));
            });
            // Anub'Rekhan: Battlecry: Gain 5 Armor. Your next 3 minions this turn cost Armor instead of Mana; rider dropped.
            Register(85054, "RLK_659", card => Spell(card, new ArmorTask(5)));
            // Sanctum Spellbender: spell redirect aura; not modeled.
            Register(93434, "RLK_677", card => card.Power = new Power());
            // Nerubian Flyer: Battlecry: If a friendly Undead died after your last turn, summon a 2/2 Nerubian.
            Register(85649, "RLK_956", card =>
            {
                card.ConsumesHistory = true;
                Spell(card, new CustomTask(NerubianFlyer));
            });

            // ================= Warrior =================
            // Sunfire Smithing: Equip a 4/2 Sword. Give a random minion in your hand +4/+2.
            Register(84291, "RLK_600", card => Spell(card, new CustomTask(SunfireSmithing)));
            // Last Stand: Draw a Taunt minion. Manathirst (7): Double its stats.
            Register(84292, "RLK_601", card => Spell(card, new CustomTask(LastStand)));
            // Silverfury Stalwart: Rush, Elusive, Taunt. Body only.
            Register(84293, "RLK_602", card => card.Power = new Power());
            // Embers of Strength: Summon two 1/2 Guards with Taunt. Manathirst (6): Give them +1/+2.
            Register(86417, "RLK_960", card => Spell(card, new CustomTask(EmbersOfStrength)));
            // Light of the Phoenix: Draw 2 cards. Costs (1) less for each damaged friendly character.
            Register(84623, "RLK_603", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stk) => { Generic.Draw(c); Generic.Draw(c); }),
                Aura = new AdaptiveCostEffect(p => p.Controller.BoardZone.Count(m => m.Damage > 0) + (p.Controller.Hero.Damage > 0 ? 1 : 0))
            });
            // Thori'belore: Rush. Deathrattle: Go Dormant, cast a Fire spell to revive; practical body only.
            Register(93881, "RLK_604", card => card.Power = new Power());
            // Blazing Power: Give a minion +1/+1. Repeat for each damaged friendly character.
            Register(84296, "RLK_605", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(BlazingPower));
            });
            // Disruptive Spellbreaker: At the end of your turn, your opponent discards a spell.
            Register(84299, "RLK_607", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask(DisruptiveSpellbreaker) }
            });
            // Asvedon, the Grandshield: Taunt. Battlecry: Cast a copy of the last spell your opponent played.
            Register(84300, "RLK_608", card => Spell(card, new CustomTask(Asvedon)));
            // Sunfury Champion: After you cast a Fire spell, deal 1 damage to all minions.
            Register(84301, "RLK_609", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is IPlayable sp && sp.Card.Type == CardType.SPELL && sp.Card[GameTag.SPELL_SCHOOL] == 2),
                    SingleTask = new DamageTask(1, EntityType.ALLMINIONS)
                }
            });
        }

        // ============================ helpers ============================

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void OneTurnEnchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } };

        internal static T Pick<T>(Game game, IReadOnlyList<T> options)
        {
            if (options.Count > 1) game.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[game.Random.Next(options.Count)];
        }

        private static bool UndeadDiedSinceLastTurn(IPlayable source) =>
            source.Game.HistoryFacts.Query.Deaths(
                source.Game.HistoryFacts.Query.SincePreviousTurnEnded(source.Controller.Id))
            .Any(f => f.ControllerId == source.Controller.Id && (f.Races.Contains(Race.UNDEAD) || f.Races.Contains(Race.ALL)));

        private static bool UndeadDiedCond(IPlayable source) => UndeadDiedSinceLastTurn(source);

        private static void SummonToken(Game g, Controller c, IEntity source, string id)
        {
            if (c.BoardZone.IsFull) return;
            var minion = (Minion)Entity.FromCard(c, Cards.FromId(id),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.SummonBlock(g, minion, -1, source);
        }

        private static void AddToHand(Game g, Controller c, Card card, IEntity source = null)
        {
            if (c.HandZone.IsFull) return;
            Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source?.Id ?? 0 }, zone: c.HandZone);
        }

        private static List<Playable> DrawMatching(Game g, Controller c, int amount, Func<Playable, bool> pred)
        {
            var result = new List<Playable>();
            for (int i = 0; i < amount && !c.HandZone.IsFull && !c.Hero.IsDead && g.State == State.RUNNING; i++)
            {
                var opts = c.DeckZone.OfType<Playable>().Where(pred).ToArray();
                if (opts.Length == 0) break;
                var drawn = Generic.DrawBlock(c, Pick(g, opts));
                if (drawn is Playable p && p.Zone == c.HandZone) result.Add(p);
            }
            return result;
        }

        private static void ShadowOfDemiseRecurrence(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.CopyHandTrigger = true;
            card.ExpiresOnHandExit = true;
            card.Power = new Power
            {
                RetainInHeldForm = true,
                Enchant = new Enchant(GameTag.SHIFTING_SPELL, EffectOperator.SET, 1),
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var actor = (Enchantment)s; var held = (IPlayable)actor.Target;
                        if (held.Zone == c.HandZone && t is Spell && held.Id != t.Id)
                        {
                            var transformed = HandProgressRules.TransformHeld(held, t.Card, actor);
                            if (transformed != null) ObjectiveRules.CopyComposition(t, transformed);
                        }
                    })
                }
            };
        }

        private static void BuffAllMinionsOne(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_550e2"), (IPlayable)s, m);
        }

        // ============================ card bodies ============================

        private static void BrittleskinZombie(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (g.CurrentPlayer == c.Opponent && c.Opponent.Hero.Health > 0)
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 3, false);
        }

        private static void BoneFlinger(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (UndeadDiedSinceLastTurn((IPlayable)s) && c.Opponent.Hero.Health > 0)
                Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 2, false);
        }

        private static void SunfuryClergy(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int amount = ManathirstRules.Active((IPlayable)s) ? 6 : 3;
            new HealTask(amount, EntityType.FRIENDS).Process(g, c, s, null, new TaskStack());
        }

        private static void CrystalBroker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int cost = ManathirstRules.Active((IPlayable)s) ? (c.BaseMana >= 10 ? 8 : 3) : 0;
            if (cost == 0) return;
            new RandomMinionTask(GameTag.COST, cost).Process(g, c, s, t, new TaskStack());
            new SummonTask().Process(g, c, s, t, stack);
        }

        private static void TheSunwell(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.All.Where(card => card.Collectible && card.Type == CardType.SPELL && card.Implemented).ToArray();
            if (pool.Length == 0) return;
            for (int guard = 0; guard < 30 && !c.HandZone.IsFull; guard++)
                AddToHand(g, c, Pick(g, pool), s);
        }

        private static void InvincibleBuff(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = c.BoardZone.Interactable.Where(m => m != s && m.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_592e"), (IPlayable)s, Pick(g, undead));
        }

        private static void LorthemarTheron(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.DeckZone.OfType<Minion>().ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_593e"), (IPlayable)s, m, m.AttackDamage, m.Health);
        }

        private static void SummonRandom3Cost(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new RandomMinionTask(GameTag.COST, 3).Process(g, c, s, t, new TaskStack());
            new SummonTask().Process(g, c, s, t, stack);
        }

        private static void AddRandomAnotherClass(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.All.Where(card => card.Collectible && card.Class != CardClass.NEUTRAL && card.Class != c.Hero.Card.Class).ToArray();
            if (pool.Length == 0) return;
            var added = Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }, zone: c.HandZone);
            if (added is Playable p) CostRules.AddModifier(p, EffectOperator.SUB, 3);
        }

        private static void AddRandomConcoction(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            AddToHand(g, c, Cards.FromId(Pick(g, Concoctions)), s);
        }

        private static void PotionBelt(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // Closest-correct: two random Concoctions instead of a suspended two-card Discover.
            for (int i = 0; i < 2; i++) AddRandomConcoction(g, c, s, null, stack);
        }

        private static void TranslocationInstructor(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion enemy) || enemy.IsDead || enemy.Controller != c.Opponent) return;
            var candidates = c.Opponent.DeckZone.OfType<Minion>().ToArray();
            if (candidates.Length == 0) return;
            var replacement = Pick(g, candidates);
            c.Opponent.DeckZone.Remove(replacement);
            c.Opponent.BoardZone.Remove(enemy);
            enemy.Controller = enemy.Controller; // keep owner
            Generic.SummonBlock(g, replacement, -1, s);
            c.Opponent.DeckZone.Add(enemy);
        }

        private static void Coroner(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            if (ManathirstRules.Active((IPlayable)s)) new SilenceTask(EntityType.TARGET).Process(g, c, s, t, new TaskStack());
            if (!m.IsDead) m.IsFrozen = true;
        }

        private static void SilvermoonArmorer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (ManathirstRules.Active((IPlayable)s))
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_955e"), (IPlayable)s, s);
        }

        private static void AmberWhelp(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.Any(p => p.Card.IsRace(Race.DRAGON)))
            {
                if (t != null) Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, 3, true);
                else if (c.Opponent.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 3, true);
            }
        }

        private static void AddRandomShadowSpell(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.All.Where(card => card.Collectible && card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 6 && card.Implemented).ToArray();
            if (pool.Length != 0) AddToHand(g, c, Pick(g, pool), s);
        }

        private static void FleshBehemoth(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length == 0) return;
            var pick = Pick(g, undead);
            c.DeckZone.Remove(pick);
            if (!c.BoardZone.IsFull) Generic.SummonBlock(g, (Minion)pick, -1, s);
        }

        private static void Plaguespreader(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var hand = c.Opponent.HandZone.OfType<Minion>().ToArray();
            if (hand.Length == 0) return;
            var pick = Pick(g, hand);
            Generic.ChangeEntityBlock(c.Opponent, pick, Cards.FromId("RLK_831"), true);
        }

        private static void NerubianVizier(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            bool cheap = UndeadDiedSinceLastTurn((IPlayable)s);
            new DiscoverTask(CardType.SPELL,
                afterDiscoverTask: cheap ? (ISimpleTask)new CustomTask((gg, cc, ss, tt, stk) => { if (tt is Playable p) CostRules.AddModifier(p, EffectOperator.SUB, 2); }) : null)
                .Process(g, c, s, null, new TaskStack());
        }

        private static void NoxiousCadaver(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t != null) Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, 2, true);
            if (c.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Hero, 2, false);
        }

        private static void LordMarrowgar(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int available = CorpseRules.Available(c);
            if (available <= 0) return;
            int fit = Math.Min(available, c.BoardZone.FreeSpace);
            int spent = CorpseRules.SpendUpTo(c, available);
            int summoned = 0;
            for (int i = 0; i < Math.Min(spent, fit); i++) { SummonToken(g, c, s, RisenGolem); summoned++; }
            var golems = c.BoardZone.Interactable.Where(m => m.Card.Id == RisenGolem).ToArray();
            if (golems.Length != 0)
                for (int i = 0; i < spent - summoned; i++)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_085e"), (IPlayable)s, Pick(g, golems));
        }

        private static void Defrost(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            Generic.Draw(c);
            if (CorpseRules.TrySpend(c, 2)) Generic.Draw(c);
        }

        private static void NecroticMortician(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (UndeadDiedSinceLastTurn((IPlayable)s))
                new EffectContext(g, c.Id, s.Id, stack: stack).Discover(CoreHistoryExtPools.Unholy(), recipeDbfId: 111328);
        }

        private static void MeatGrinder(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length != 0)
            {
                var pick = Pick(g, minions);
                c.DeckZone.Remove(pick);
                c.SetasideZone.Add(pick);
            }
            CorpseRules.Gain(c, 4);
        }

        private static void Obliterate(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is Minion m && !m.IsDead) m.Destroy();
            g.DeathProcessingAndAuraUpdate();
            if (c.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Hero, 3, false);
        }

        private static void OverseerFrigidara(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var drawn = DrawMatching(g, c, 2, p => p.Card.Type == CardType.SPELL);
            if (drawn.Count == 2 && drawn.All(p => p.Card[GameTag.SPELL_SCHOOL] == 3))
                new DamageTask(2, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, null, new TaskStack());
        }

        private static void Blightfang(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.Opponent.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_225e"), (IPlayable)s, m);
        }

        private static void YmirjarDeathrattle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (CorpseRules.TrySpend(c, 3)) SummonToken(g, c, s, RisenYmirjar);
        }

        private static void BoneguardCommander(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = CorpseRules.SpendUpTo(c, Math.Min(6, c.BoardZone.FreeSpace));
            for (int i = 0; i < count; i++) SummonToken(g, c, s, RisenFootman);
        }

        private static void RimefangSword(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.HandZone.OfType<Spell>().ToArray();
            if (spells.Length != 0) Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_710e"), (IPlayable)s, Pick(g, spells));
        }

        private static void Runeforging(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var weapons = c.DeckZone.OfType<Playable>().Where(p => p.Card.Type == CardType.WEAPON).ToArray();
            if (weapons.Length == 0) return;
            var drawn = Generic.DrawBlock(c, Pick(g, weapons));
            if (drawn is Playable w && w.Zone == c.HandZone && CorpseRules.TrySpend(c, 1))
                CostRules.AddModifier(w, EffectOperator.SUB, 1);
        }

        private static void BonediggerGeist(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (CorpseRules.TrySpend(c, 1)) Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_753e"), (IPlayable)s, s);
        }

        private static void MarkOfScorn(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var drawn = Generic.Draw(c);
            if (drawn == null || drawn.Zone != c.HandZone) return;
            if (drawn.Card.Type == CardType.MINION) return;
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(c.Opponent.Hero.Health > 0 ? new ICharacter[] { c.Opponent.Hero } : Array.Empty<ICharacter>()).ToArray();
            if (targets.Length == 0) return;
            var lowest = targets.OrderBy(ch => ch.Health).First();
            Generic.DamageCharFunc((IPlayable)s, lowest, 4, true);
        }

        private static void FierceOutsider(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (OutcastRules.PlayedFromEdge((IPlayable)s)) CostRules.AddNextCardRule(c, reduction: 1);
        }

        private static void FeldoreiWarband(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t != null) Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, 4, true);
            if (c.DeckZone.OfType<Minion>().Any()) return;
            int count = 4;
            for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
            {
                var token = (Minion)Entity.FromCard(c, Cards.FromId("BT_036t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, token, -1, s);
                if (token.Zone == c.BoardZone && !token.IsDead) new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(token);
            }
        }

        private static void UnleashFel(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            bool lifesteal = ManathirstRules.Active((IPlayable)s);
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(c.Opponent.Hero.Health > 0 ? new ICharacter[] { c.Opponent.Hero } : Array.Empty<ICharacter>()).ToArray();
            int healed = 0;
            foreach (var ch in targets)
            {
                if (ch.Health <= 0) continue;
                int dealt = Generic.DamageCharFunc((IPlayable)s, ch, 1, true);
                healed += dealt;
            }
            if (lifesteal && healed > 0 && c.Hero.Health > 0) new HealTask(healed, EntityType.HERO).Process(g, c, s, null, new TaskStack());
        }

        private static void WretchedExile(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(g.CurrentEventData?.EventTarget is IPlayable played)) return;
            if (played.Card[GameTag.OUTCAST] != 1) return;
            var pool = Cards.All.Where(card => card.Collectible && card[GameTag.OUTCAST] == 1 && card.Implemented && card.Id != (s as IPlayable)?.Card.Id).ToArray();
            if (pool.Length != 0) AddToHand(g, c, Pick(g, pool), s);
        }

        private static void DealWithADevil(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = 2 + (c.DeckZone.OfType<Minion>().Any() ? 0 : 2);
            for (int i = 0; i < count && !c.BoardZone.IsFull; i++) SummonToken(g, c, s, Felfiend);
        }

        private static void BrutalAnnihilan(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int amount = g.CurrentEventData?.EventNumber ?? 0;
            if (amount > 0 && c.Opponent.Hero.Health > 0) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, amount, false);
        }

        private static void Felerin(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.All.Where(card => card.Collectible && card[GameTag.OUTCAST] == 1 && card.Implemented && card.Id != "RLK_215").ToArray();
            if (pool.Length == 0) return;
            var left = Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }, zone: c.HandZone);
            var right = Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }, zone: c.HandZone);
            foreach (var p in new[] { left, right })
                if (p is Playable pl) CostRules.AddModifier(pl, EffectOperator.SUB, 2);
        }

        private static void RottenRodent(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var p in c.DeckZone.OfType<Playable>().Where(p => p.Card[GameTag.DEATHRATTLE] == 1).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_216e"), (IPlayable)s, p);
        }

        private static void ScourgeIllusionist(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dra = c.DeckZone.OfType<Minion>().Where(m => m.Card[GameTag.DEATHRATTLE] == 1).ToArray();
            if (dra.Length == 0) return;
            var copy = Entity.FromCard(c, Pick(g, dra).Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }, zone: c.HandZone);
            if (copy is Minion m) { m.AttackDamage = 4; m.BaseHealth = 4; if (copy is Playable p) CostRules.AddModifier(p, EffectOperator.SET, 4); }
        }

        private static void NoxiousInfiltrator(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (UndeadDiedSinceLastTurn((IPlayable)s) && t is Minion m && !m.IsDead)
                Generic.DamageCharFunc((IPlayable)s, m, 1, false);
        }

        private static void InfantryReanimator(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id, race: Race.UNDEAD).ToArray();
            if (dead.Length == 0 || c.BoardZone.IsFull) return;
            var card = Pick(g, dead).Definition.ReadDefinition();
            var minion = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, minion, -1, s);
            if (minion.Zone == c.BoardZone && !minion.IsDead) new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(minion);
        }

        private static void ScourgeSupplies(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var drawn = new List<Playable>();
            for (int i = 0; i < 3; i++) { var d = Generic.Draw(c); if (d is Playable p && p.Zone == c.HandZone) drawn.Add(p); }
            if (drawn.Count != 0) Generic.DiscardBlock(c, Pick(g, drawn));
        }

        private static void SoulBarrage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            SplitHits.Inline(g, c, s, 5, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), deathProcessing: true);
        }

        private static void ShallowGrave(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            if (m.Card[GameTag.DEATHRATTLE] == 1) new ActivateDeathrattleTask(EntityType.TARGET).Process(g, c, s, m, new TaskStack());
            if (!m.IsDead) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
        }

        private static void TwistedTether(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            int atk = m.AttackDamage, hp = m.Health;
            m.Destroy();
            g.DeathProcessingAndAuraUpdate();
            var undead = c.HandZone.OfType<Minion>().Where(x => x.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length != 0)
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_537e"), (IPlayable)s, Pick(g, undead), atk, hp);
        }

        private static void AmorphousSlimeDiscard(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = c.HandZone.OfType<Minion>().Where(m => m.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length == 0) return;
            var pick = Pick(g, undead);
            c.HandZone.Remove(pick);
            c.SetasideZone.Add(pick);
        }

        private static void AmorphousSlimeDeathrattle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = c.SetasideZone.OfType<Minion>().Where(m => m.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length == 0) return;
            SummonToken(g, c, s, Pick(g, undead).Card.Id);
        }

        private static void EnergyShaper(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var p in c.HandZone.OfType<Playable>().Where(p => p.Card.Type == CardType.SPELL && p != s).ToArray())
            {
                int original = p.Cost;
                var pool = Cards.All.Where(card => card.Collectible && card.Type == CardType.SPELL && card.Cost == original + 3).ToArray();
                if (pool.Length == 0) continue;
                Generic.ChangeEntityBlock(c, p, Pick(g, pool), true);
                if (p.Zone == c.HandZone) CostRules.AddModifier(p, EffectOperator.SET, original);
            }
        }

        private static void VastWisdom(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var first = new List<Playable>();
            for (int i = 0; i < 2; i++)
            {
                var offers = c.DeckZone.OfType<Playable>().Where(p => p.Card.Type == CardType.SPELL && p.Cost <= 3).ToArray();
                if (offers.Length == 0) break;
                first.Add(Pick(g, offers));
            }
            if (first.Count != 2) return;
            int a = first[0].Cost, b = first[1].Cost;
            CostRules.AddModifier(first[0], EffectOperator.SET, b);
            CostRules.AddModifier(first[1], EffectOperator.SET, a);
        }

        private static void GrandMagisterRommath(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var last = c.PlayHistory.LastOrDefault(e => e.SourceCard != null && e.SourceCard.Type == CardType.SPELL);
            if (last.SourceCard == null) return;
            var copy = (Spell)Entity.FromCard(c, last.SourceCard, new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.CastAutomaticSpell(c, g, copy, copy.GetRandomValidTarget(), 0);
        }

        private static void ArcaneBolt(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int amount = ManathirstRules.Active((IPlayable)s) ? 3 : 2;
            if (t != null) Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, amount, true);
        }

        private static void ConjuredArrow(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t == null) return;
            int dealt = Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, 2, true);
            if (ManathirstRules.Active((IPlayable)s)) for (int i = 0; i < 2; i++) Generic.Draw(c);
        }

        private static void ArcaneQuiver(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var offers = c.DeckZone.OfType<Playable>().Where(p => p.Card.Type == CardType.SPELL).Take(3).ToArray();
            if (offers.Length == 0) return;
            var pick = Pick(g, offers);
            var added = Generic.DrawBlock(c, pick);
            if (added is Playable p && p.Zone == c.HandZone && p.Card[GameTag.SPELL_SCHOOL] == 1)
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_826e"), (IPlayable)s, p);
        }

        private static void RicochetShot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 3; i++)
            {
                var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                    .Concat(c.Opponent.Hero.Health > 0 ? new ICharacter[] { c.Opponent.Hero } : Array.Empty<ICharacter>()).ToArray();
                if (targets.Length == 0) return;
                Generic.DamageCharFunc((IPlayable)s, Pick(g, targets), 1, true);
            }
        }

        private static void EversongPortal(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = 1 + SpellDamageRules.Bonus((IPlayable)s);
            for (int i = 0; i < count && !c.BoardZone.IsFull; i++) SummonToken(g, c, s, "RLK_819t");
        }

        private static void HalduronBrightwing(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var p in c.HandZone.OfType<Playable>().Where(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 1).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_826e"), (IPlayable)s, p);
            foreach (var p in c.DeckZone.OfType<Playable>().Where(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 1).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_826e"), (IPlayable)s, p);
        }

        private static void Shockspitter(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int attacks = g.HistoryFacts.Query.Casts().Count(f => f.ControllerId == c.Id) + 1;
            if (t != null) Generic.DamageCharFunc((IPlayable)s, (ICharacter)t, attacks, false);
        }

        private static void SilvermoonFarstrider(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var p in c.HandZone.OfType<Playable>().Where(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 1).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_826e"), (IPlayable)s, p);
        }

        private static void KeeneyeSpotter(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (g.CurrentEventData?.EventTarget is Minion m && !m.IsDead) m.Health = 1;
        }

        private static void HopeOfQuelThalas(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_828e"), (IPlayable)s, m);
        }

        private static void AnimateDead(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(f => f.Definition.ReadDefinition().Cost <= 3).ToArray();
            if (dead.Length == 0 || c.BoardZone.IsFull) return;
            SummonToken(g, c, s, Pick(g, dead).Definition.ReadDefinition().Id);
        }

        private static void Bonecaller(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = g.HistoryFacts.Query.FriendlyDeaths(c.Id, race: Race.UNDEAD).ToArray();
            if (undead.Length == 0 || c.BoardZone.IsFull) return;
            SummonToken(g, c, s, Pick(g, undead).Definition.ReadDefinition().Id);
        }

        private static void CrystalsmithCultist(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.OfType<Playable>().Any(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 6))
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_814e"), (IPlayable)s, s);
        }

        private static void ShadowWordUndeath(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int amount = UndeadDiedSinceLastTurn((IPlayable)s) ? 4 : 2;
            new DamageTask(amount, EntityType.ENEMIES, spellDmg: true).Process(g, c, s, null, new TaskStack());
        }

        private static void HauntingNightmare(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var hand = c.HandZone.OfType<Playable>().ToArray();
            if (hand.Length == 0) return;
            // Approximate: summon a 4/3 Soldier immediately in place of the haunt.
            SummonToken(g, c, s, "RLK_822t");
        }

        private static void UndyingAllies(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            AddTimedTrigger(g, c, 2, new Trigger(TriggerType.AFTER_PLAY_MINION)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new CustomTask((gg, cc, ss, tt, stk) =>
                {
                    if (gg.CurrentEventData?.EventTarget is Minion m && m.IsRace(Race.UNDEAD) && !m.IsDead)
                        new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(m);
                })
            });
        }

        private static void HighCultistBasaleph(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = g.HistoryFacts.Query.Deaths(g.HistoryFacts.Query.SincePreviousTurnEnded(c.Id))
                .Where(f => f.ControllerId == c.Id && (f.Races.Contains(Race.UNDEAD) || f.Races.Contains(Race.ALL))).ToArray();
            foreach (var f in undead)
                if (!c.BoardZone.IsFull) SummonToken(g, c, s, f.Definition.ReadDefinition().Id);
        }

        private static void MindEater(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var cards = c.Opponent.DeckZone.ToArray();
            if (cards.Length == 0) return;
            AddToHand(g, c, Pick(g, cards).Card, s);
        }

        private static void Timewarden(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            AddTimedTrigger(g, c, 3, new Trigger(TriggerType.AFTER_SUMMON)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new CustomTask((gg, cc, ss, tt, stk) =>
                {
                    if (gg.CurrentEventData?.EventTarget is Minion m && m.IsRace(Race.DRAGON) && !m.IsDead)
                        Generic.AddEnchantmentBlock(gg, Cards.FromId("RLK_527e2"), (IPlayable)ss, m);
                })
            });
        }

        private static void DaringDrake(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.Any(p => p.Card.IsRace(Race.DRAGON)))
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_916e"), (IPlayable)s, s);
        }

        private static void FlightOfTheBronze(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DRAGON),
                afterDiscoverTask: new CustomTask((gg, cc, ss, tt, stk) =>
                {
                    if (ManathirstRules.Active((IPlayable)ss) && !cc.BoardZone.IsFull) SummonToken(gg, cc, ss, "RLK_917t");
                })).Process(g, c, s, null, new TaskStack());
        }

        private static void ForQuelThalas(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is Minion m && !m.IsDead) Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_918e"), (IPlayable)s, m);
            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_918e2"), (IPlayable)s, c.Hero);
        }

        private static void Anachronos(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).Where(m => m != s && !m.IsDead).ToArray())
                Generic.ReturnToHandFromEffect((IPlayable)s, m);
        }

        private static void FeastAndFamine(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_923e1"), (IPlayable)s, c.Hero);
            if (ManathirstRules.Active((IPlayable)s))
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_923e3"), (IPlayable)s, c.Hero);
        }

        private static void Rotgill(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.Where(m => m != s).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_550e2"), (IPlayable)s, m);
        }

        private static void UnlivingChampion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!UndeadDiedSinceLastTurn((IPlayable)s)) return;
            for (int i = 0; i < 2; i++) SummonToken(g, c, s, DrakkariZombie);
        }

        private static void Prescience(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var drawn = DrawMatching(g, c, 2, p => p.Card.Type == CardType.MINION);
            foreach (var p in drawn)
                if (p.Cost >= 5 && !c.BoardZone.IsFull) SummonToken(g, c, s, "RLK_553t");
        }

        private static void ShadowSuffusion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable.ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_910e"), (IPlayable)s, m);
        }

        private static void FromDeOtherSide(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var hand = c.HandZone.OfType<Minion>().ToArray();
            foreach (var src in hand)
            {
                if (c.BoardZone.IsFull) break;
                var copy = (Minion)Entity.FromCard(c, src.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
                if (copy.Zone != c.BoardZone) continue;
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (enemies.Length != 0)
                {
                    BlackTemple.BlackTempleCards.ForceAttack(g, copy, Pick(g, enemies));
                    g.DeathProcessingAndAuraUpdate();
                }
                if (!copy.IsDead && copy.Zone == c.BoardZone) { copy.Destroy(); g.DeathProcessingAndAuraUpdate(); }
            }
        }

        private static void OverlordDrakuru(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (g.CurrentEventData?.EventTarget is Minion m && m.IsDead && !c.BoardZone.IsFull)
            {
                var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
            }
        }

        private static void UnendingSwarm(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(f => f.Definition.ReadDefinition().Cost <= 2).ToArray();
            foreach (var f in dead)
                if (!c.BoardZone.IsFull) SummonToken(g, c, s, f.Definition.ReadDefinition().Id);
        }

        private static void InfectiousGhoul(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.BoardZone.Interactable.ToArray();
            if (minions.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_653e"), (IPlayable)s, Pick(g, minions));
        }

        private static void Wither(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead) return;
            int undead = c.BoardZone.Interactable.Count(m => m.IsRace(Race.UNDEAD));
            for (int i = 0; i < undead; i++)
            {
                if (target.IsDead) break;
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_655e"), (IPlayable)s, target);
            }
            foreach (var m in c.BoardZone.Interactable.Where(m => m.IsRace(Race.UNDEAD)).ToArray())
                for (int i = 0; i < undead; i++)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_655e2"), (IPlayable)s, m);
        }

        private static void ChitinousPlating(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new ArmorTask(4).Process(g, c, s, null, new TaskStack());
            AddTimedTrigger(g, c, 2, new Trigger(TriggerType.TURN_START)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new ArmorTask(4)
            });
        }

        private static void ElderNadox(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            int atk = victim.AttackDamage;
            victim.Destroy();
            g.DeathProcessingAndAuraUpdate();
            if (atk > 0)
                foreach (var m in c.BoardZone.Interactable.ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_658e"), (IPlayable)s, m, atk);
        }

        private static void NerubianFlyer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (UndeadDiedSinceLastTurn((IPlayable)s)) SummonToken(g, c, s, "RLK_956t");
        }

        private static void SunfireSmithing(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new WeaponTask("RLK_600t").Process(g, c, s, null, new TaskStack());
            var hand = c.HandZone.OfType<Minion>().ToArray();
            if (hand.Length != 0) Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_600e"), (IPlayable)s, Pick(g, hand));
        }

        private static void LastStand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var taunts = c.DeckZone.OfType<Minion>().Where(m => m.HasTaunt).ToArray();
            if (taunts.Length == 0) return;
            var pick = Pick(g, taunts);
            var drawn = Generic.DrawBlock(c, pick);
            if (drawn is Minion dm && dm.Zone == c.HandZone && ManathirstRules.Active((IPlayable)s))
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_601e"), (IPlayable)s, dm, dm.AttackDamage, dm.Health);
        }

        private static void BlazingPower(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion m) || m.IsDead) return;
            int times = 1 + c.BoardZone.Count(x => x.Damage > 0) + (c.Hero.Damage > 0 ? 1 : 0);
            for (int i = 0; i < times; i++)
                Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_605e"), (IPlayable)s, m);
        }

        private static void DisruptiveSpellbreaker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.Opponent.HandZone.OfType<Spell>().ToArray();
            if (spells.Length != 0) Generic.DiscardBlock(c.Opponent, Pick(g, spells));
        }

        private static void Asvedon(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var last = c.Opponent.PlayHistory.LastOrDefault(e => e.SourceCard != null && e.SourceCard.Type == CardType.SPELL);
            if (last.SourceCard == null) return;
            var copy = (Spell)Entity.FromCard(c, last.SourceCard, new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.CastAutomaticSpell(c, g, copy, copy.GetRandomValidTarget(), 0);
        }

        private static void EmbersOfStrength(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            bool manathirst = ManathirstRules.Active((IPlayable)s);
            for (int i = 0; i < 2; i++)
            {
                if (c.BoardZone.IsFull) break;
                SummonToken(g, c, s, "RLK_960t");
            }
            if (manathirst)
                foreach (var m in c.BoardZone.Interactable.Where(m => m.Card.Id == "RLK_960t").ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_960e"), (IPlayable)s, m);
        }

        private static void WailingBanshee(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var undead = c.BoardZone.Interactable.Where(m => m.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length == 0) return;
            var pick = Pick(g, undead);
            new Effect(GameTag.ATK, EffectOperator.ADD, 2).ApplyTo(pick);
            new Effect(GameTag.HEALTH, EffectOperator.ADD, 1).ApplyTo(pick);
        }

        // ---- turn-limited helpers (subscriptions are not carried across game clones) ----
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
    }
}
