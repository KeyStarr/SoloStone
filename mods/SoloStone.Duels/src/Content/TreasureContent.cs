using System;
using System.Collections.Generic;
using System.Linq;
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
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using Effect = SabberStoneCore.Enchants.Effect;
    using EffectOperator = SabberStoneCore.Enchants.EffectOperator;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using IEffect = SabberStoneCore.Enchants.IEffect;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using Rarity = SabberStoneCore.Enums.Rarity;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Passive and Active Treasures (the between-match treasure rewards). Card ids, names, costs and texts are the
    /// client's own (data\duels-catalog.json); every script follows that text.
    ///
    /// POOLS: the original pool membership was server data and did not survive (docs\03-rules.md §7). These are the
    /// SoloStone VERIFIED pools: only treasures scripted here AND covered by a passing headless test are offered
    /// (ContentRegistry.IsPlayable). Pool 1 holds the general treasures, Pool 2 the stronger ones (Blizzard 2020: "Pool 2
    /// treasures are more powerful"), following the final schedule (Passive Pool 1 after round 1, Pool 2 after round 3;
    /// Active Pool 2 after round 4, Pool 1 otherwise).
    ///
    /// PASSIVES work like retail Duels passives: at the start of the game (after both mulligans, before the first turn)
    /// each passive card is revealed for its owner - both players, one card after another, each with its own history
    /// tile (reference A 11:01-11:03 and 20:53-20:56) - and its player enchantment (its "...e" card) is attached, or its
    /// one-time start effect runs. Mechanism: the passive card is created in the owner's SETASIDE zone as an engine
    /// Start of Game source (ContentRegistry.AddPassiveSources), so the engine and SoloStone's Start of Game presentation
    /// handle reveal, history and timing exactly as for other Start of Game cards. They persist for the run because the run re-applies them in
    /// every match (RunState.PassiveTreasures -> MatchSetup.PlayerPassives).
    /// ACTIVES are cards: they are added to the run deck (RunState.ActiveTreasures -> MatchSetup.PlayerDeck).
    /// </summary>
    internal static class TreasureContent
    {
        // passives
        internal const string SmallPouches = "PVPDR_SCH_Passive08";
        internal const string SmallBackpacks = "PVPDR_AV_Passive37";
        internal const string RobeOfTheApprentice = "PVPDR_SCH_Passive09";
        internal const string Recycling = "PVPDR_SCH_Passive17", RecyclingE = "PVPDR_SCH_Passive17e";
        internal const string Fireshaper = "PVPDR_SCH_Passive23", FireshaperE = "PVPDR_SCH_Passive23e";
        internal const string CrystalGem = "PVPDR_SCH_Passive14", CrystalGemE = "PVPDR_SCH_Passive14e1";
        internal const string BattleStance = "PVPDR_AV_Passive27", BattleStanceE = "PVPDR_AV_Passive27e1", BattleStanceBuff = "PVPDR_AV_Passive27e2";
        internal const string InvigoratingLight = "PVPDR_BAR_Passive24", InvigoratingLightE = "PVPDR_BAR_Passive24e1", InvigoratingLightBuff = "PVPDR_BAR_Passive24e2";
        internal const string Cannibalism = "PVPDR_SCH_Passive19", CannibalismE = "PVPDR_SCH_Passive19e", CannibalismBuff = "PVPDR_SCH_Passive19e2";

        // actives
        internal const string NecroticPoison = "PVPDR_SCH_Active57";
        internal const string BagOfCoins = "PVPDR_SCH_Active14";
        internal const string HuntersInsight = "PVPDR_SCH_Active17", HuntersInsightE = "PVPDR_SCH_Active17e1";
        internal const string Supercharge = "PVPDR_SCH_Active60", SuperchargeE = "PVPDR_SCH_Active60e";
        internal const string BloodMoon = "PVPDR_SCH_Active30", BloodMoonE = "PVPDR_SCH_Active30e1";
        internal const string MageArmor = "PVPDR_YOP_Active02";
        internal const string Mindpocalypse = "PVPDR_SCH_Active58";
        internal const string SowTheSeeds = "PVPDR_SCH_Active03", SowTheSeedsE = "PVPDR_SCH_Active03e1";
        internal const string WandOfDisintegration = "PVPDR_SCH_Active07";
        internal const string PureCold = "PVPDR_SCH_Active61";
        internal const string BagOfStuffing = "PVPDR_SCH_Active11";
        internal const string AstralPortal = "PVPDR_YOP_Active01";
        internal const string EmbersOfRagnaros = "PVPDR_SCH_Active55";
        internal const string Coin = "GAME_005";

        internal const int SchoolHoly = 5;   // client SPELL_SCHOOL values: 1 Arcane, 2 Fire, 3 Frost, 4 Nature, 5 Holy, 6 Shadow, 7 Fel

        internal static void Add(ContentRegistry r)
        {
            AddPassives(r);
            AddActives(r);
        }

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure });
        }

        /// <summary>A passive whose effect is a player enchantment (trigger) attached at the start of the game.</summary>
        private static void PassiveEnchantment(ContentRegistry r, string id, string pool, string enchantment, string[] more, Trigger trigger)
        {
            Support(r, enchantment, card => { card.Power = new Power { Trigger = trigger }; });
            var requires = new List<string> { enchantment };
            if (more != null) requires.AddRange(more);
            r.Add(new ContentEntry
            {
                Id = id, Kind = "Passive", Pool = pool, Requires = requires.ToArray(), PlayerEnchantment = enchantment, MatchLong = true,
                GameStart = (c, src) => TaskRunner.Run(new AddEnchantmentTask(enchantment, EntityType.CONTROLLER), c.Game, c, src, null)
            });
        }

        private static void AddPassives(ContentRegistry r)
        {
            // Small Pouches: At the start of the game, draw 1 card.
            r.Add(new ContentEntry { Id = SmallPouches, Kind = "Passive", Pool = "Passive1",
                GameStart = (c, src) => TaskRunner.Run(new DrawTask(1), c.Game, c, src, null) });

            // Small Backpacks: At the start of the game, draw 2 cards.
            r.Add(new ContentEntry { Id = SmallBackpacks, Kind = "Passive", Pool = "Passive2",
                GameStart = (c, src) => TaskRunner.Run(new DrawTask(2), c.Game, c, src, null) });

            // Robe of the Apprentice: Spell Damage +1 (the passive card itself carries SPELLPOWER=1 in the client data;
            // here it is the player's own Spell Damage for the whole game).
            r.Add(new ContentEntry { Id = RobeOfTheApprentice, Kind = "Passive", Pool = "Passive1",
                GameStart = (c, src) => { c[GameTag.SPELLPOWER] = c[GameTag.SPELLPOWER] + 1; } });

            // Recycling: After a friendly minion dies, gain 1 Armor.
            PassiveEnchantment(r, Recycling, "Passive1", RecyclingE, null, new Trigger(TriggerType.DEATH)
            {
                TriggerSource = TriggerSource.MINIONS,
                SingleTask = new ArmorTask(1)
            });

            // Fireshaper: After you cast a spell, deal $1 damage to a random enemy.
            PassiveEnchantment(r, Fireshaper, "Passive1", FireshaperE, null, new Trigger(TriggerType.AFTER_CAST)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = StateTaskList.Chain(new RandomTask(1, EntityType.ENEMIES), new DamageTask(1, EntityType.STACK, true))
            });

            // Crystal Gem: On your first two turns, you have 1 extra Mana Crystal.
            PassiveEnchantment(r, CrystalGem, "Passive1", CrystalGemE, null, new Trigger(TriggerType.TURN_START)
            {
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var e = s as IPlayable;
                    if (e == null) return;
                    int turns = e[GameTag.TAG_SCRIPT_DATA_NUM_1] + 1;
                    e[GameTag.TAG_SCRIPT_DATA_NUM_1] = turns;
                    if (turns <= 2) TaskRunner.Run(new TempManaTask(1), g, c, e, null);
                })
            });

            // Battle Stance: Your hero has +2 Attack on your turn.
            Support(r, BattleStanceBuff, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2)) { IsOneTurnEffect = true } }; });
            PassiveEnchantment(r, BattleStance, "Passive2", BattleStanceE, new[] { BattleStanceBuff }, new Trigger(TriggerType.TURN_START)
            {
                // created when it runs: the buff card is registered after this definition (AddEnchantmentTask resolves its card at construction)
                SingleTask = new CustomTask((g, c, s, t, stack) => TaskRunner.Run(new AddEnchantmentTask(BattleStanceBuff, EntityType.HERO), g, c, (IPlayable)s, null))
            });

            // Invigorating Light: Whenever you play a Holy spell, give all friendly characters +1 Health.
            Support(r, InvigoratingLightBuff, card => { card.Power = new Power { Enchant = new Enchant(Fx("Health_N", 1)) }; });
            PassiveEnchantment(r, InvigoratingLight, "Passive2", InvigoratingLightE, new[] { InvigoratingLightBuff }, new Trigger(TriggerType.CAST_SPELL)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var spell = t as Spell;
                    if (spell == null || spell.Card[GameTag.SPELL_SCHOOL] != SchoolHoly) return;
                    TaskRunner.Run(new AddEnchantmentTask(InvigoratingLightBuff, EntityType.FRIENDS), g, c, (IPlayable)s, null);
                })
            });

            // Cannibalism: Whenever a friendly minion dies, give adjacent minions +1 Attack.
            Support(r, CannibalismBuff, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1)) }; });
            PassiveEnchantment(r, Cannibalism, "Passive2", CannibalismE, new[] { CannibalismBuff }, new Trigger(TriggerType.DEATH)
            {
                TriggerSource = TriggerSource.MINIONS,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var dead = t as Minion;
                    if (dead == null) return;
                    int pos = dead.Zone == c.BoardZone ? dead.ZonePosition : dead.LastBoardPosition;   // 0-based slot it occupied
                    var board = c.BoardZone.Where(m => !m.IsDead && m != dead).ToList();
                    var adjacent = new List<Minion>();
                    if (pos >= 1 && pos - 1 < board.Count) adjacent.Add(board[pos - 1]);
                    if (pos >= 0 && pos < board.Count) adjacent.Add(board[pos]);
                    foreach (var m in adjacent.Distinct())
                        TaskRunner.Run(new AddEnchantmentTask(CannibalismBuff, EntityType.TARGET), g, c, (IPlayable)s, m);
                })
            });
        }

        private static void AddActives(ContentRegistry r)
        {
            // Necrotic Poison (2): Destroy a minion.
            r.Add(new ContentEntry { Id = NecroticPoison, Kind = "Active", Pool = "Active1", Configure = card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new DestroyTask(EntityType.TARGET) };
            } });

            // Bag of Coins (0): Add 3 Coins to your hand.
            r.Add(new ContentEntry { Id = BagOfCoins, Kind = "Active", Pool = "Active1", Configure = card =>
            {
                card.Power = new Power { PowerTask = new AddCardTo(Coin, EntityType.HAND, 3) };
            } });

            // Hunter's Insight (1): Reduce the Cost of all cards in your hand by (1).
            Support(r, HuntersInsightE, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 1)) }; });
            r.Add(new ContentEntry { Id = HuntersInsight, Kind = "Active", Pool = "Active1", Requires = new[] { HuntersInsightE }, Configure = card =>
            {
                card.Power = new Power { PowerTask = new AddEnchantmentTask(HuntersInsightE, EntityType.HAND) };
            } });

            // Supercharge (0): Give your minions +2 Health.
            Support(r, SuperchargeE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Health_N", 2)) }; });
            r.Add(new ContentEntry { Id = Supercharge, Kind = "Active", Pool = "Active1", Requires = new[] { SuperchargeE }, Configure = card =>
            {
                card.Power = new Power { PowerTask = new AddEnchantmentTask(SuperchargeE, EntityType.MINIONS) };
            } });

            // Blood Moon (3): Give your minions +1/+1 and Lifesteal.
            Support(r, BloodMoonE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1), Fx("Health_N", 1),
                new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1)) }; });
            r.Add(new ContentEntry { Id = BloodMoon, Kind = "Active", Pool = "Active1", Requires = new[] { BloodMoonE }, Configure = card =>
            {
                card.Power = new Power { PowerTask = new AddEnchantmentTask(BloodMoonE, EntityType.MINIONS) };
            } });

            // Mage Armor (3): Gain 10 Armor.
            r.Add(new ContentEntry { Id = MageArmor, Kind = "Active", Pool = "Active1", Configure = card =>
            {
                card.Power = new Power { PowerTask = new ArmorTask(10) };
            } });

            // Mindpocalypse (0): Both players draw 2 cards and gain a Mana Crystal.
            r.Add(new ContentEntry { Id = Mindpocalypse, Kind = "Active", Pool = "Active1", Configure = card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    TaskRunner.Run(new DrawTask(2), g, c, (IPlayable)s, null);
                    TaskRunner.Run(new DrawTask(2), g, c.Opponent, (IPlayable)s, null);
                    TaskRunner.Run(new ManaCrystalEmptyTask(1), g, c, (IPlayable)s, null);
                    TaskRunner.Run(new ManaCrystalEmptyTask(1, true), g, c, (IPlayable)s, null);
                }) };
            } });

            // Sow the Seeds (1): Give all minions in your deck +1/+1.
            Support(r, SowTheSeedsE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1), Fx("Health_N", 1)) }; });
            r.Add(new ContentEntry { Id = SowTheSeeds, Kind = "Active", Pool = "Active1", Requires = new[] { SowTheSeedsE }, Configure = card =>
            {
                card.Power = new Power { PowerTask = StateTaskList.Chain(new IncludeTask(EntityType.DECK), new FilterStackTask(SelfCondition.IsMinion),
                    new AddEnchantmentTask(SowTheSeedsE, EntityType.STACK)) };
            } });

            // Wand of Disintegration (5): Silence and destroy all enemy minions.
            r.Add(new ContentEntry { Id = WandOfDisintegration, Kind = "Active", Pool = "Active2", Configure = card =>
            {
                card.Power = new Power { PowerTask = StateTaskList.Chain(new SilenceTask(EntityType.OP_MINIONS), new DestroyTask(EntityType.OP_MINIONS)) };
            } });

            // Pure Cold (5): Deal $8 damage to the enemy hero, and Freeze it.
            r.Add(new ContentEntry { Id = PureCold, Kind = "Active", Pool = "Active2", Configure = card =>
            {
                card.Power = new Power { PowerTask = StateTaskList.Chain(new DamageTask(8, EntityType.OP_HERO, true),
                    new SetGameTagTask(GameTag.FROZEN, 1, EntityType.OP_HERO)) };
            } });

            // Bag of Stuffing (4): Draw cards until your hand is full.
            r.Add(new ContentEntry { Id = BagOfStuffing, Kind = "Active", Pool = "Active2", Configure = card =>
            {
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int room = Controller.MaxHandSize - c.HandZone.Count;
                    if (room > 0) TaskRunner.Run(new DrawTask(room), g, c, (IPlayable)s, null);
                }) };
            } });

            // Astral Portal (4): Summon a random Legendary minion.
            r.Add(new ContentEntry { Id = AstralPortal, Kind = "Active", Pool = "Active2", Configure = card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power { PowerTask = StateTaskList.Chain(new RandomMinionTask(GameTag.RARITY, (int)Rarity.LEGENDARY), new SummonTask()) };
            } });

            // Embers of Ragnaros (10): Shoot three fireballs at random enemies that deal $8 damage each.
            r.Add(new ContentEntry { Id = EmbersOfRagnaros, Kind = "Active", Pool = "Active2", Configure = card =>
            {
                card.Power = new Power { PowerTask = new EnqueueTask(3, StateTaskList.Chain(new RandomTask(1, EntityType.ENEMIES),
                    new DamageTask(8, EntityType.STACK, true))) };
            } });
        }
    }
}
