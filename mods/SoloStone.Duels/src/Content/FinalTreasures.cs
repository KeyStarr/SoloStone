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
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Effect = SabberStoneCore.Enchants.Effect;
    using EffectOperator = SabberStoneCore.Enchants.EffectOperator;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using IEffect = SabberStoneCore.Enchants.IEffect;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;
    using Rarity = SabberStoneCore.Enums.Rarity;
    using Race = SabberStoneCore.Enums.Race;

    /// <summary>
    /// 0.20: the final-season Passive and Active Treasures beyond the 0.5-0.7 set (TreasureContent). Every id, name, cost
    /// and text is the client's (data\duels-treasures-master.json, from the client DBF); each script follows that text.
    /// Pool membership is NOT declared here: it comes from the manifest (TreasureManifest), so a treasure is offered only
    /// when the manifest lists it in a final-season pool AND it is scripted AND its behaviour test passed.
    ///
    /// PASSIVE MECHANISM: as in TreasureContent - the passive card is the owner's Start of Game source in SETASIDE. When the
    /// client has the passive's player enchantment ("...e1"), it is attached to the player (retail shape) and carries the
    /// trigger; otherwise the trigger runs on the passive card itself (the engine does not require a trigger owner to be in
    /// play). Per-turn limits ("the first ... each turn") are kept on that entity (TAG_SCRIPT_DATA_NUM_2 = last turn used),
    /// so they belong to this match only and are rebuilt every match.
    /// </summary>
    internal static class FinalTreasures
    {
        // spell schools (client SPELL_SCHOOL)
        internal const int Arcane = 1, Fire = 2, Frost = 3, Nature = 4, Holy = 5, Shadow = 6, Fel = 7;

        internal static void Add(ContentRegistry r)
        {
            AddPassivePool1(r);
            AddPassivePool2(r);
            AddActives(r);
        }

        // ---- helpers ------------------------------------------------------------------------------------------------

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        internal static void Support(ContentRegistry r, string id, Action<Card> configure)
        {
            if (r.Entry(id) == null) r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure });
        }

        internal static void Buff(ContentRegistry r, string id, params IEffect[] effects)
        {
            Support(r, id, card => { card.Power = new Power { Enchant = new Enchant(effects) }; });
        }

        /// <summary>A supporting card: Duels cards the engine lacks are registered from the catalog; engine cards (already
        /// scripted) are only required, never re-registered (that would replace their script).</summary>
        internal static void Token(ContentRegistry r, string id) { if (!EngineCards.Has(id)) Support(r, id, null); }

        /// <summary>A passive whose effect is a trigger for the whole match. enchantment: the client's player enchantment
        /// (attached to the owner, carries the trigger) or null (trigger on the passive card).</summary>
        internal static void Passive(ContentRegistry r, string id, string enchantment, Trigger trigger, string notes, params string[] more)
        {
            var requires = new List<string>(more ?? new string[0]);
            Action<Controller, IPlayable> start;
            if (enchantment != null)
            {
                Support(r, enchantment, card => { card.Power = new Power { Trigger = trigger }; });
                requires.Insert(0, enchantment);
                start = (c, src) => TaskRunner.Run(new AddEnchantmentTask(enchantment, EntityType.CONTROLLER), c.Game, c, src, null);
            }
            else start = (c, src) => { if (src.ActivatedTrigger == null) trigger.Activate(src); };
            r.Add(new ContentEntry { Id = id, Kind = "Passive", Requires = requires.ToArray(), GameStart = start, Notes = notes ?? "",
                PlayerEnchantment = enchantment, MatchLong = true });
        }

        /// <summary>A passive with a one-time Start of Game effect.</summary>
        internal static void StartPassive(ContentRegistry r, string id, Action<Controller, IPlayable> start, string notes, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Passive", Requires = requires ?? new string[0], GameStart = start, Notes = notes ?? "" });
        }

        internal static void Active(ContentRegistry r, string id, Action<Card> configure, string notes, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Active", Configure = configure, Requires = requires ?? new string[0], Notes = notes ?? "" });
        }

        /// <summary>True once per turn per source (marks it). Call only when everything else matched.</summary>
        internal static bool FirstThisTurn(IEntity s)
        {
            int turn = s.Game.Turn;
            if (s[GameTag.TAG_SCRIPT_DATA_NUM_2] == turn) return false;
            s[GameTag.TAG_SCRIPT_DATA_NUM_2] = turn;
            return true;
        }

        internal static int School(IPlayable p) { return p == null ? 0 : p.Card[GameTag.SPELL_SCHOOL]; }
        internal static bool IsSpellOf(IPlayable p, int school) { return p is Spell && School(p) == school; }
        internal static bool Has(IPlayable p, GameTag tag) { return p != null && (p[tag] > 0 || p.Card[tag] > 0); }

        internal static void Run(ISimpleTask task, Game g, Controller c, IEntity s, IPlayable t) { TaskRunner.Run(task, g, c, s, t); }

        internal static T Pick<T>(Game g, IList<T> list) where T : class { return list == null || list.Count == 0 ? null : list[TaskRunner.Next(g, list.Count)]; }

        internal static IPlayable AddToHand(Controller c, Card card, IEntity source)
        {
            // 0.33: an unknown card (the AI's view of a hidden one) has no id: nothing can be copied from it
            if (card == null || string.IsNullOrEmpty(card.Id) || c.HandZone.IsFull) return null;
            var e = TaskRunner.Create(c, card.Id);
            if (e == null) return null;
            SabberStoneCore.Actions.Generic.AddHandPhase(c, e);
            return e;
        }

        internal static void ShuffleIn(Controller c, IEntity source, string cardId)
        {
            var card = TaskRunner.CreateLoose(c, cardId);
            card[GameTag.CREATOR] = source.Id;
            SabberStoneCore.Actions.Generic.ShuffleIntoDeck(c, source as IPlayable ?? card, card, true);
        }

        internal static Minion Summon(Controller c, string cardId, IEntity source)
        {
            if (c.BoardZone.IsFull) return null;
            var m = TaskRunner.Create(c, cardId) as Minion;
            if (m == null) return null;
            SabberStoneCore.Actions.Generic.SummonBlock(c.Game, m, -1, source);
            return m;
        }

        internal static void Enchant(Game g, Controller c, IEntity source, string enchantment, IPlayable target)
        {
            Run(new AddEnchantmentTask(enchantment, EntityType.TARGET), g, c, source, target);
        }

        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body)
        {
            return new CustomTask((g, c, s, t, stack) => body(g, c, s, t));
        }

        private static Trigger After(TriggerType type, TriggerSource src, Action<Game, Controller, IEntity, IPlayable> body)
        {
            return new Trigger(type) { TriggerSource = src, SingleTask = Do(body) };
        }

        // ---- Passive Pool 1 ------------------------------------------------------------------------------------------

        internal const string AllShallServe = "PVPDR_SCH_Passive18", AllShallServeBuff = "PVPDR_SCH_Passive18e2";
        internal const string ArcaneFlux = "PVPDR_BAR_Passive17";
        internal const string ArcaniteCrystal = "PVPDR_BAR_Passive16", ArcaniteCrystalBuff = "PVPDR_BAR_Passive16e2";
        internal const string ArcticArmor = "PVPDR_BAR_Passive21";
        internal const string BeckoningBicorn = "PVPDR_TSC_Passive4", Patches = "CFM_637";
        internal const string BookOfWonders = "DALA_739", ScrollOfWonder = "LOOT_106t";
        internal const string CoilCasting = "PVPDR_TSC_Passive2";
        internal const string DivineIllumination = "PVPDR_BAR_Passive25";
        internal const string Dragonblood = "PVPDR_SCH_Passive21", DragonbloodE = "PVPDR_SCH_Passive21e", DragonbloodBuff = "PVPDR_SCH_Passive21e2";
        internal const string FirekeepersIdol = "PVPDR_BAR_Passive22", FlameElemental = "UNG_809t1";
        internal const string FromTheSwamp = "PVPDR_SCH_Passive24", FromTheSwampE = "PVPDR_SCH_Passive24e", BloatedZombie = "PVPDR_SCH_Passive24t";
        internal const string InspiringPresence = "PVPDR_SW_Passive_02", InspiringPresenceBuff = "PVPDR_SW_Passive_02e2";
        internal const string MendingPools = "PVPDR_BAR_Passive14";
        internal const string OptimizedPolarity = "PVPDR_TSC_Passive3";
        internal const string RighteousReserves = "PVPDR_BAR_Passive03", RighteousReservesE = "PVPDR_BAR_Passive03e1";
        internal const string RingOfPhaseshifting = "PVPDR_AV_Passive03", RingOfPhaseshiftingE = "PVPDR_AV_Passive03e1", PhaseshiftedBuff = "PVPDR_AV_Passive03e2";
        internal const string RobesOfShrinking = "PVPDR_SCH_Passive07";
        internal const string RocketBackpacks = "PVPDR_SCH_Passive11", RocketBackpacksE = "PVPDR_SCH_Passive11e1", RocketBackpack = "PVPDR_SCH_Passive11e2";
        internal const string StaffOfPain = "PVPDR_BAR_Passive27";
        internal const string StakingAClaim = "PVPDR_SCH_Passive34", StakingAClaimE = "PVPDR_SCH_Passive34e", StakingAClaimBuff = "PVPDR_SCH_Passive34e2";
        internal const string Starving = "PVPDR_SCH_Passive36", StarvingE = "PVPDR_SCH_Passive36e";
        internal const string FloorIsLava = "PVPDR_SCH_Passive39", FloorIsLavaE = "PVPDR_SCH_Passive39e", FloorIsLavaBuff = "PVPDR_SCH_Passive39e2";
        internal const string UnholyGift = "PVPDR_AV_Passive10";
        internal static readonly string[] LichKingCards = { "ICC_314t1", "ICC_314t2", "ICC_314t3", "ICC_314t4", "ICC_314t5", "ICC_314t6", "ICC_314t7", "ICC_314t8" };
        internal const string WitherTheWeak = "PVPDR_BAR_Passive19";
        internal const string HoldTheLine = "PVPDR_BAR_Passive06", HoldTheLineE = "PVPDR_BAR_Passive06e1";

        private static void AddPassivePool1(ContentRegistry r)
        {
            // All Shall Serve: After the first time a friendly Demon dies in a turn, draw a minion from your deck and give it +1 Attack.
            Buff(r, AllShallServeBuff, Fx("Attack_N", 1));
            Passive(r, AllShallServe, "PVPDR_SCH_Passive18e", After(TriggerType.DEATH, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.DEMON) || !FirstThisTurn(s)) return;
                var minions = c.DeckZone.Where(x => x is Minion).ToList();
                var pick = Pick(g, minions);
                if (pick == null) return;
                var drawn = SabberStoneCore.Actions.Generic.Draw(c, pick);
                if (drawn != null && drawn.Zone == c.HandZone) Enchant(g, c, s, AllShallServeBuff, drawn);
            }), "First friendly Demon death in any turn; a random minion of the deck is drawn (normal draw: full hand burns it).", AllShallServeBuff);

            // Arcane Flux / Divine Illumination: After you cast your first <school> spell in a turn, Discover a card from your class.
            foreach (var pair in new[] { new { Id = ArcaneFlux, School = Arcane, E = "PVPDR_BAR_Passive17e1" }, new { Id = DivineIllumination, School = Holy, E = "PVPDR_BAR_Passive25e1" } })
            {
                int school = pair.School;
                Passive(r, pair.Id, pair.E, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (!IsSpellOf(t, school) || !FirstThisTurn(s)) return;
                    Run(new DiscoverTask(CardType.INVALID, DuelsClasses.Pick(g, c)), g, c, s, null);   // 0.35: a dual-class hero: one of its classes per Discover
                }), "Discover from the engine's class pool (the Duels match format).");
            }

            // Arcanite Crystal: After you cast an Arcane spell, reduce the Cost of a card in your hand by (1), but not less than (1).
            Buff(r, ArcaniteCrystalBuff, Fx("ReduceCost", 1));
            Passive(r, ArcaniteCrystal, "PVPDR_BAR_Passive16e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Arcane)) return;
                var pick = Pick(g, c.HandZone.Where(x => x.Cost > 1).ToList());
                if (pick != null) Enchant(g, c, s, ArcaniteCrystalBuff, pick);
            }), "A random card in hand that costs (2) or more (so the floor of (1) holds).", ArcaniteCrystalBuff);

            // Arctic Armor: After the first time you Freeze an enemy each turn, gain 2 Armor.
            Passive(r, ArcticArmor, "PVPDR_BAR_Passive21e1", After(TriggerType.FROZEN, TriggerSource.ALL, (g, c, s, t) =>
            {
                if (t == null || t.Controller == c || g.CurrentPlayer != c || !FirstThisTurn(s)) return;
                Run(new ArmorTask(2), g, c, s, null);
            }), "'You Freeze' = an enemy character becomes Frozen during your turn.");

            // Beckoning Bicorn: After you play your first Pirate each turn, add a Patches the Pirate to your deck.
            Token(r, Patches);
            Passive(r, BeckoningBicorn, "PVPDR_TSC_Passive4e1", After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.PIRATE) || !FirstThisTurn(s)) return;
                ShuffleIn(c, s, Patches);
            }), "Patches (CFM_637) is shuffled into the deck.");

            // Book of Wonders: At the start of the game, shuffle 10 'Scrolls of Wonder' into your deck.
            StartPassive(r, BookOfWonders, (c, src) => { for (int i = 0; i < 10; i++) ShuffleIn(c, src, ScrollOfWonder); },
                "Scroll of Wonder = LOOT_106t (Casts When Drawn: cast a random spell).", ScrollOfWonder);
            Token(r, ScrollOfWonder);

            // Coil Casting: After you play your first Naga each turn, add a random 1-Cost spell to your hand.
            Passive(r, CoilCasting, "PVPDR_TSC_Passive2e1", After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.NAGA) || !FirstThisTurn(s)) return;
                AddToHand(c, DuelsGenerationPool.Pick(g, DuelsGenerationPool.Spells(x => x.Cost == 1)), s);
            }), "Random 1-Cost spell from the Duels generation pool (any class).");

            // Dragonblood: After the first time a friendly Dragon dies each turn, give minions in your hand +1/+1.
            Buff(r, DragonbloodBuff, Fx("Attack_N", 1), Fx("Health_N", 1));
            Passive(r, Dragonblood, DragonbloodE, After(TriggerType.DEATH, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.DRAGON) || !FirstThisTurn(s)) return;
                foreach (var m in c.HandZone.Where(x => x is Minion).ToList()) Enchant(g, c, s, DragonbloodBuff, m);
            }), null, DragonbloodBuff);

            // Firekeeper's Idol: After you cast a Fire spell, summon a 1/2 Flame Elemental and add one to your hand.
            Token(r, FlameElemental);
            Passive(r, FirekeepersIdol, "PVPDR_BAR_Passive22e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Fire)) return;
                Summon(c, FlameElemental, s);
                AddToHand(c, Cards.FromId(FlameElemental), s);
            }), "Flame Elemental = UNG_809t1 (the only 1/2 Flame Elemental token in the client).", FlameElemental);

            // From the Swamp: After the first enemy dies each turn, raise a 1/1 Bloated Zombie.
            Token(r, BloatedZombie);
            Passive(r, FromTheSwamp, FromTheSwampE, After(TriggerType.DEATH, TriggerSource.OP_MINIONS, (g, c, s, t) =>
            {
                if (!FirstThisTurn(s)) return;
                Summon(c, BloatedZombie, s);
            }), "'Enemy' = an enemy minion (the enemy hero dying ends the game).", BloatedZombie);

            // Inspiring Presence: After you play a Legendary minion, reduce the Cost of a random card in your hand by (2).
            Buff(r, InspiringPresenceBuff, Fx("ReduceCost", 2));
            Passive(r, InspiringPresence, "PVPDR_SW_Passive_02e1", After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t.Card.Rarity != Rarity.LEGENDARY) return;
                var pick = Pick(g, c.HandZone.ToList());
                if (pick != null) Enchant(g, c, s, InspiringPresenceBuff, pick);
            }), null, InspiringPresenceBuff);

            // Mending Pools: After you cast your first Nature spell in a turn, restore 2 Health to all friendly characters.
            Passive(r, MendingPools, "PVPDR_BAR_Passive14e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Nature) || !FirstThisTurn(s)) return;
                Run(new HealTask(2, EntityType.FRIENDS), g, c, s, null);
            }), null);

            // Optimized Polarity: After you play your first Non-Magnetic Mech each turn, add a random (1) mana Mech with Magnetic.
            Passive(r, OptimizedPolarity, "PVPDR_TSC_Passive3e1", After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.MECHANICAL) || t.Card[GameTag.MODULAR] > 0 || !FirstThisTurn(s)) return;
                var list = DuelsGenerationPool.Query(CardType.MINION, 1, Race.MECHANICAL, x => x[GameTag.MODULAR] > 0);
                if (list.Count == 0) list = MagneticOneCostMechs();
                AddToHand(c, DuelsGenerationPool.Pick(g, list), s);
            }), "Random 1-Cost Magnetic Mech: the Duels Standard pool has none, so the client's collectible 1-Cost Magnetic Mechs (any set) are used - the card names a fixed kind, like a token.");

            // Righteous Reserves: After you play your first Divine Shield minion each turn, give a random friendly minion Divine Shield.
            Passive(r, RighteousReserves, RighteousReservesE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t.Card[GameTag.DIVINE_SHIELD] == 0 || !FirstThisTurn(s)) return;
                var pick = Pick(g, c.BoardZone.Where(m => !m.HasDivineShield && !m.IsDead).ToList());
                if (pick != null) pick.HasDivineShield = true;
            }), "Random friendly minion WITHOUT Divine Shield (giving it to one that has it would do nothing; the original choice rule is not documented).");

            // Ring of Phaseshifting: After you play a Legendary minion, add a random Legendary minion to your hand. It costs (1) less.
            Buff(r, PhaseshiftedBuff, Fx("ReduceCost", 1));
            Passive(r, RingOfPhaseshifting, RingOfPhaseshiftingE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t.Card.Rarity != Rarity.LEGENDARY) return;
                var added = AddToHand(c, DuelsGenerationPool.Pick(g, DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => x.Rarity == Rarity.LEGENDARY)), s);
                if (added != null) Enchant(g, c, s, PhaseshiftedBuff, added);
            }), "Random Legendary minion from the Duels generation pool.", PhaseshiftedBuff);

            // Robes of Shrinking: After you draw a spell, reduce its Cost by (1) this turn.
            Passive(r, RobesOfShrinking, "PVPDR_SCH_Passive07e1", After(TriggerType.DRAW, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                var spell = t as SabberStoneCore.Model.Entities.Playable;
                if (spell == null || !(t is Spell) || spell.Zone != c.HandZone) return;
                SabberStoneCore.Actions.CostRules.AddModifier(spell, EffectOperator.SUB, 1, g.Turn);
            }), "A cost modifier that expires at the end of this turn (engine CostRules).");

            // Rocket Backpacks: The first minion you play each turn has Rush.
            Buff(r, RocketBackpack, new Effect(GameTag.RUSH, EffectOperator.SET, 1));
            Passive(r, RocketBackpacks, RocketBackpacksE, After(TriggerType.PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                var m = t as Minion;
                if (m == null || !FirstThisTurn(s)) return;
                Enchant(g, c, s, RocketBackpack, m);
            }), "Rush (client enchantment 'Rocket Backpack') is given as the minion is played (before Battlecry), so it can attack minions that turn.");

            // Staff of Pain: After you cast a Shadow spell, deal 2 damage to each hero.
            Passive(r, StaffOfPain, "PVPDR_BAR_Passive27e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Shadow)) return;
                Run(new DamageTask(2, EntityType.HEROES), g, c, s, null);
            }), "Fixed 2 (no $: Spell Damage does not apply).");

            // Staking A Claim: After you play your first Discover card in a turn, all friendly minions gain +1 Attack.
            Buff(r, StakingAClaimBuff, Fx("Attack_N", 1));
            Passive(r, StakingAClaim, StakingAClaimE, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t.Card[GameTag.DISCOVER] == 0 || !FirstThisTurn(s)) return;
                Run(new AddEnchantmentTask(StakingAClaimBuff, EntityType.MINIONS), g, c, s, null);
            }), "A Discover card = client DISCOVER keyword on the played card.", StakingAClaimBuff);

            // Starving: After the first time a friendly Beast dies in your turn, draw a card.
            Passive(r, Starving, StarvingE, After(TriggerType.DEATH, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.BEAST) || g.CurrentPlayer != c || !FirstThisTurn(s)) return;
                Run(new DrawTask(1), g, c, s, null);
            }), "Final text (patch 27.4.2): 'in your turn'.");

            // The Floor is Lava: After you play your first minion each turn, deal 1 damage to it and give it +2 Attack.
            Buff(r, FloorIsLavaBuff, Fx("Attack_N", 2));
            Passive(r, FloorIsLava, FloorIsLavaE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                var m = t as Minion;
                if (m == null || !FirstThisTurn(s)) return;
                Run(new DamageTask(1, EntityType.TARGET), g, c, s, m);
                if (!m.IsDead && m.Zone == c.BoardZone) Enchant(g, c, s, FloorIsLavaBuff, m);
            }), "Damage first, then the buff (text order); a 1-Health minion dies and gets no buff.", FloorIsLavaBuff);

            // Unholy Gift: At the start of the game, shuffle 8 Lich King cards in your deck.
            StartPassive(r, UnholyGift, (c, src) => { foreach (var id in LichKingCards) ShuffleIn(c, src, id); },
                "The 8 Lich King cards = ICC_314t1-t8 (Frostmourne ... Death Grip), one of each.", LichKingCards);
            foreach (var id in LichKingCards) Token(r, id);

            // Wither the Weak: After you cast your first Fel spell in a turn, deal 1 damage to the lowest-Health enemy.
            Passive(r, WitherTheWeak, "PVPDR_BAR_Passive19e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Fel) || !FirstThisTurn(s)) return;
                var enemies = c.Opponent.BoardZone.Where(m => !m.IsDead).Cast<ICharacter>().Concat(new ICharacter[] { c.Opponent.Hero }).ToList();
                int low = enemies.Min(e => e.Health);
                var pick = Pick(g, enemies.Where(e => e.Health == low).ToList());
                Run(new DamageTask(1, EntityType.TARGET), g, c, s, pick);
            }), "Ties: random among the lowest-Health enemies (hero included).");

            // Hold the Line: Your Taunt minions have +3 Attack during your opponent's turn.
            Support(r, HoldTheLineE, card => { card.Power = new Power { Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.BOARD, Fx("Attack_N", 3))
            {
                Condition = new SelfCondition(p => p[GameTag.TAUNT] > 0 && p.Game.CurrentPlayer != p.Controller),
                Restless = true
            } }; });
            r.Add(new ContentEntry { Id = HoldTheLine, Kind = "Passive", Requires = new[] { HoldTheLineE }, PlayerEnchantment = HoldTheLineE, MatchLong = true,
                GameStart = (c, src) => TaskRunner.Run(new AddEnchantmentTask(HoldTheLineE, EntityType.CONTROLLER), c.Game, c, src, null),
                Notes = "Board aura on the player enchantment, re-evaluated on every aura update (Restless): Taunt minions get +3 Attack while it is the opponent's turn." });
        }

        // ---- Passive Pool 2 and Ultra Rare -----------------------------------------------------------------------------

        internal const string AvengingArmaments = "PVPDR_BAR_Passive04", AvengingArmamentsE = "PVPDR_BAR_Passive04e1", AvengingArmamentsBuff = "PVPDR_BAR_Passive04e2";
        internal const string BandOfBees = "PVPDR_BAR_Passive28", BandOfBeesE = "PVPDR_BAR_Passive28e1", BandOfBeesBuff = "PVPDR_BAR_Passive28e2";
        internal const string BronzeSignet = "PVPDR_AV_Passive23", BronzeSignetE = "PVPDR_AV_Passive23e1";
        internal const string CloakOfEmeraldDreams = "PVPDR_AV_Passive35", CloakOfEmeraldDreamsE = "PVPDR_AV_Passive35e1";
        internal static readonly string[] DreamCards = { "DREAM_01", "DREAM_02", "DREAM_03", "DREAM_04", "DREAM_05" };
        internal const string CookiesLadle = "PVPDR_TSC_Passive5";
        internal const string CorruptedFelstone = "PVPDR_BAR_Passive18", CorruptedFelstoneBuff = "PVPDR_BAR_Passive18e2";
        internal const string FlameWaves = "PVPDR_BAR_Passive23";
        internal const string FlamesOfTheKirinTor = "PVPDR_AV_Passive16", FlamesOfTheKirinTorE = "PVPDR_AV_Passive16e1";
        internal const string GlacialDownpour = "PVPDR_AV_Passive36", GlacialDownpourE = "PVPDR_AV_Passive36e1", WaterElemental = "PVPDR_AV_Passive36m1";
        internal const string GuardianLight = "PVPDR_AV_Passive15", GuardianLightE = "PVPDR_AV_Passive15e1", AncientGuardian = "PVPDR_AV_Passive15m1";
        internal const string HagathasEmbrace = "PVPDR_SW_Passive21", HagathasEmbraceBuff = "PVPDR_SW_Passive21e2";
        internal const string IronRoots = "PVPDR_AV_Passive20", IronRootsE = "PVPDR_AV_Passive20e1", IronRootsBuff = "PVPDR_AV_Passive20e2";
        internal const string KhadgarsScryingOrb = "LOOTA_824";
        internal const string MulchMadness = "PVPDR_AV_Passive19", MulchMadnessE = "PVPDR_AV_Passive19e1";
        internal const string MummyMagic = "ULDA_005", MummyMagicE = "ULDA_005e";
        internal const string RallyTheTroops = "PVPDR_BAR_Passive01", RallyTheTroopsE = "PVPDR_BAR_Passive01e1", RallyTheTroopsBuff = "PVPDR_BAR_Passive01e2";
        internal const string RingOfRefreshment = "PVPDR_AV_Passive30", RingOfRefreshmentE = "PVPDR_AV_Passive30e1";
        internal const string RunicHelm = "PVPDR_AV_Passive32", RunicHelmE = "PVPDR_AV_Passive32e1";
        internal const string SpreadingSaplings = "PVPDR_BAR_Passive15", Sapling = "AT_037t";
        internal const string EerieStone = "PVPDR_BAR_Passive26", EerieStoneE = "PVPDR_BAR_Passive26e1", EerieStoneBuff = "PVPDR_BAR_Passive26e2";
        internal const string CapturedFlag = "LOOTA_828", BannerOfInspiration = "LOOTA_828e";
        internal const string RobeOfTheMagi = "LOOTA_825";
        internal const string Manastorm = "PVPDR_SCH_Passive28";
        internal const string UnstableMagic = "PVPDR_AV_Passive13", UnstableMagicE = "PVPDR_AV_Passive13e1", Sheep = "CS2_tk1";
        internal const string DisksOfLegend = "PVPDR_SW_Passive_09", DisksOfLegendE = "PVPDR_SW_Passive_09e1";
        internal const string ShadowcastingE = "PVPDR_AV_Passive04e1", Shadowcasting = "PVPDR_AV_Passive04", ShadowcastingBuff = "PVPDR_AV_Passive04e2";
        internal const string UnlockedPotential = "ULDA_009";
        internal const string ExpeditedBurial = "PVPDR_AV_Passive06", ExpeditedBurialBuff = "PVPDR_AV_Passive06e2";

        private static void AddPassivePool2(ContentRegistry r)
        {
            // Avenging Armaments: After a friendly minion loses its Divine Shield, give it +2/+1.
            Buff(r, AvengingArmamentsBuff, Fx("Attack_N", 2), Fx("Health_N", 1));
            Passive(r, AvengingArmaments, AvengingArmamentsE, After(TriggerType.LOSE_DIVINE_SHIELD, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                if (t is Minion && !((Minion)t).IsDead) Enchant(g, c, s, AvengingArmamentsBuff, t);
            }), null, AvengingArmamentsBuff);

            // Band of Bees: Whenever you play a minion that cost (2) or less, give it Poisonous.
            Buff(r, BandOfBeesBuff, new Effect(GameTag.POISONOUS, EffectOperator.SET, 1));
            Passive(r, BandOfBees, BandOfBeesE, After(TriggerType.PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                var m = t as Minion;
                if (m == null || m.Cost > 2) return;
                Enchant(g, c, s, BandOfBeesBuff, m);
            }), "'cost (2) or less' = the cost it was played for; Poisonous through the client enchantment.", BandOfBeesBuff);

            // Bronze Signet: Whenever you draw a minion, add a copy of it to your hand.
            Passive(r, BronzeSignet, BronzeSignetE, After(TriggerType.DRAW, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!(t is Minion) || c.HandZone.IsFull) return;
                AddToHand(c, t.Card, s);
            }), "A new copy of the drawn card (base card, no enchantments).");

            // Cloak of Emerald Dreams: At the end of your turn, add a Dream Card to your hand.
            foreach (var d in DreamCards) Token(r, d);
            Passive(r, CloakOfEmeraldDreams, CloakOfEmeraldDreamsE, new Trigger(TriggerType.TURN_END)
            {
                SingleTask = Do((g, c, s, t) => AddToHand(c, Cards.FromId(DreamCards[TaskRunner.Next(g, DreamCards.Length)]), s))
            }, "Dream Cards = Ysera's five (DREAM_01-05), equal chance.", DreamCards);

            // Cookie's Ladle: After you play your first Murloc each turn, draw a Murloc.
            Passive(r, CookiesLadle, "PVPDR_TSC_Passive5e1", After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || !t.Card.IsRace(Race.MURLOC) || !FirstThisTurn(s)) return;
                var pick = Pick(g, c.DeckZone.Where(x => x.Card.IsRace(Race.MURLOC)).ToList());
                if (pick != null) SabberStoneCore.Actions.Generic.Draw(c, pick);
            }), "Draws a random Murloc from the deck; nothing when there is none.");

            // Corrupted Felstone: After you cast a Fel spell, give the left- and right-most minions in your hand +2/+1.
            Buff(r, CorruptedFelstoneBuff, Fx("Attack_N", 2), Fx("Health_N", 1));
            Passive(r, CorruptedFelstone, "PVPDR_BAR_Passive18e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Fel)) return;
                var minions = c.HandZone.Where(x => x is Minion).ToList();
                if (minions.Count == 0) return;
                foreach (var m in new[] { minions.First(), minions.Last() }.Distinct()) Enchant(g, c, s, CorruptedFelstoneBuff, m);
            }), "Final text (patch 27.4.2): left- and right-most MINIONS in hand; one minion gets it once.", CorruptedFelstoneBuff);

            // Flame Waves: At the end of your turn, deal 2 damage to all enemy minions for each Fire spell you've cast this turn.
            Passive(r, FlameWaves, "PVPDR_BAR_Passive23e1", new Trigger(TriggerType.TURN_END)
            {
                SingleTask = Do((g, c, s, t) =>
                {
                    int fire = CastThisTurn(c).Count(id => Cards.FromId(id)[GameTag.SPELL_SCHOOL] == Fire);
                    if (fire > 0) Run(new DamageTask(2 * fire, EntityType.OP_MINIONS), g, c, s, null);
                })
            }, "One hit of 2 x (Fire spells cast this turn) (engine spell history of this turn).");

            // Flames of the Kirin Tor: After you cast your first Fire spell in a turn, add a random non-Legendary Fire spell from your class.
            Passive(r, FlamesOfTheKirinTor, FlamesOfTheKirinTorE, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Fire) || !FirstThisTurn(s)) return;
                AddToHand(c, DuelsGenerationPool.Pick(g, DuelsGenerationPool.Spells(x => x[GameTag.SPELL_SCHOOL] == Fire && x.Rarity != Rarity.LEGENDARY && DuelsClasses.Has(c, x.Class))), s);
            }), "From your class = the hero's class (not neutral), Duels generation pool.");

            // Glacial Downpour: At the end of your turn, summon a 2/3 Water Elemental if you've cast a Frost spell this turn.
            Token(r, WaterElemental);
            Passive(r, GlacialDownpour, GlacialDownpourE, new Trigger(TriggerType.TURN_END)
            {
                SingleTask = Do((g, c, s, t) =>
                {
                    if (CastThisTurn(c).Any(id => Cards.FromId(id)[GameTag.SPELL_SCHOOL] == Frost)) Summon(c, WaterElemental, s);
                })
            }, "Water Elemental = PVPDR_AV_Passive36m1 (2/3, Freeze).", WaterElemental);

            // Guardian Light: After you cast a Holy spell, summon an Ancient Guardian with stats equal to its Cost.
            Token(r, AncientGuardian);
            Passive(r, GuardianLight, GuardianLightE, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Holy)) return;
                int cost = Math.Max(0, t.Card.Cost);
                var m = Summon(c, AncientGuardian, s);
                if (m == null) return;
                m.AttackDamage = cost; m.BaseHealth = Math.Max(1, cost);
            }), "'Its Cost' = the spell's base Cost; a 0-Cost spell gives a 0/1 (a minion needs Health).", AncientGuardian);

            // Hagatha's Embrace: At the start of your turn, give two random minions in your hand +1/+1.
            Buff(r, HagathasEmbraceBuff, Fx("Attack_N", 1), Fx("Health_N", 1));
            Passive(r, HagathasEmbrace, "PVPDR_SW_Passive21e", new Trigger(TriggerType.TURN_START)
            {
                SingleTask = Do((g, c, s, t) =>
                {
                    var minions = c.HandZone.Where(x => x is Minion).ToList();
                    for (int i = 0; i < 2 && minions.Count > 0; i++)
                    {
                        var m = minions[TaskRunner.Next(g, minions.Count)]; minions.Remove(m);
                        Enchant(g, c, s, HagathasEmbraceBuff, m);
                    }
                })
            }, "Two different minions.", HagathasEmbraceBuff);

            // Iron Roots: After you cast a Nature spell, give a random friendly minion +1/+1 and Taunt.
            Buff(r, IronRootsBuff, Fx("Attack_N", 1), Fx("Health_N", 1), new Effect(GameTag.TAUNT, EffectOperator.SET, 1));
            Passive(r, IronRoots, IronRootsE, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Nature)) return;
                var pick = Pick(g, c.BoardZone.Where(m => !m.IsDead).ToList());
                if (pick != null) Enchant(g, c, s, IronRootsBuff, pick);
            }), null, IronRootsBuff);

            // Mulch Madness: Whenever a Neutral minion dies on your turn, gain 1 Mana Crystal for that turn only.
            Passive(r, MulchMadness, MulchMadnessE, After(TriggerType.DEATH, TriggerSource.ALL_MINIONS, (g, c, s, t) =>
            {
                if (t == null || t.Card.Class != CardClass.NEUTRAL || g.CurrentPlayer != c) return;
                Run(new TempManaTask(1), g, c, s, null);
            }), "Any Neutral minion (either side) dying on your turn.");

            // Mummy Magic: After you play your first Deathrattle minion each turn, give it Reborn.
            Passive(r, MummyMagic, MummyMagicE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                var m = t as Minion;
                if (m == null || !m.HasDeathrattle || !FirstThisTurn(s)) return;
                m[GameTag.REBORN] = 1;
            }), null);

            // Rally the Troops: After you play your first Battlecry card in a turn, draw a card. It costs (2) less, but not less than (2).
            Passive(r, RallyTheTroops, RallyTheTroopsE, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t.Card[GameTag.BATTLECRY] == 0 || !FirstThisTurn(s)) return;
                var drawn = SabberStoneCore.Actions.Generic.Draw(c) as SabberStoneCore.Model.Entities.Playable;
                if (drawn == null || drawn.Zone != c.HandZone) return;
                int cut = Math.Min(2, Math.Max(0, drawn.Cost - 2));
                if (cut > 0) SabberStoneCore.Actions.CostRules.AddModifier(drawn, EffectOperator.SUB, cut);
            }), "The reduction is capped so the drawn card's cost does not go below (2) (cards at (2) or less keep their cost).");

            // Ring of Refreshment: After you cast a spell, refresh your Hero Power.
            Passive(r, RingOfRefreshment, RingOfRefreshmentE, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t is Spell && c.Hero.HeroPower != null) c.Hero.HeroPower.IsExhausted = false;
            }), null);

            // Runic Helm: At the end of your turn, add a random Lich King card to your hand.
            Passive(r, RunicHelm, RunicHelmE, new Trigger(TriggerType.TURN_END)
            {
                SingleTask = Do((g, c, s, t) => AddToHand(c, Cards.FromId(LichKingCards[TaskRunner.Next(g, LichKingCards.Length)]), s))
            }, null, LichKingCards);

            // Spreading Saplings: After you cast a Nature spell, summon a 1/1 Sapling.
            Token(r, Sapling);
            Passive(r, SpreadingSaplings, "PVPDR_BAR_Passive15e1", After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (IsSpellOf(t, Nature)) Summon(c, Sapling, s);
            }), "Sapling = AT_037t (1/1).", Sapling);

            // Eerie Stone: After you destroy an enemy minion with a Shadow spell, add a copy of that minion to your hand. It costs (2) less.
            Buff(r, EerieStoneBuff, Fx("ReduceCost", 2));
            // CAST_SPELL marks the Shadow spell, DEATH (resolved inside the spell) copies, AFTER_CAST clears - the engine's order
            // for a played spell is CAST_SPELL, effect, deaths, AFTER_CAST (Actions\PlayCard.cs).
            Passive(r, EerieStone, EerieStoneE, new SabberStoneCore.Triggers.MultiTrigger(
                After(TriggerType.CAST_SPELL, TriggerSource.FRIENDLY, (g, c, s, t) => { s[GameTag.TAG_SCRIPT_DATA_ENT_2] = IsSpellOf(t, Shadow) ? t.Id : 0; }),
                After(TriggerType.DEATH, TriggerSource.OP_MINIONS, (g, c, s, t) =>
                {
                    if (s[GameTag.TAG_SCRIPT_DATA_ENT_2] == 0 || t == null) return;
                    var copy = AddToHand(c, t.Card, s);
                    if (copy != null) Enchant(g, c, s, EerieStoneBuff, copy);
                }),
                After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) => { s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 0; })),
                "An enemy minion that dies while your Shadow spell resolves (spell effect and its death step).", EerieStoneBuff);

            // Ultra Rare: Captured Flag (Your minions have +1/+1), Robe of the Magi (Spell Damage +3), Manastorm (10 Mana Crystals).
            Buff(r, BannerOfInspiration, Fx("Attack_N", 1), Fx("Health_N", 1));
            StartPassive(r, CapturedFlag, (c, src) => { new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.BOARD, BannerOfInspiration).Activate(src); },
                "Board aura owned by the passive card, applying the client's 'Banner of Inspiration' (+1/+1) to friendly minions.", BannerOfInspiration);
            r.Entry(CapturedFlag).MatchLong = true;
            StartPassive(r, RobeOfTheMagi, (c, src) => { c[GameTag.SPELLPOWER] = c[GameTag.SPELLPOWER] + 3; }, "The player's Spell Damage +3 for the match.");
            StartPassive(r, Manastorm, (c, src) =>
            {
                // "Players start with 10 Mana Crystals": both players, at the Start of Game step (before the first turn's refill).
                foreach (var p in new[] { c, c.Opponent }) { p.BaseMana = 10; }
            }, "Both players get 10 Mana Crystals at the Start of Game (before turn 1).");

            // Unstable Magic: After you cast an Arcane spell, transform a random enemy minion into a 1/1 Sheep.
            Token(r, Sheep);
            Passive(r, UnstableMagic, UnstableMagicE, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!IsSpellOf(t, Arcane)) return;
                var pick = Pick(g, c.Opponent.BoardZone.Where(m => !m.IsDead).ToList());
                if (pick != null) Run(new TransformTask(Sheep, EntityType.TARGET), g, c, s, pick);
            }), null, Sheep);

            // Disks of Legend: After you play a Legendary minion, summon a copy of it.
            Passive(r, DisksOfLegend, DisksOfLegendE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t.Card.Rarity != Rarity.LEGENDARY || t.Zone != c.BoardZone) return;
                Run(new SummonCopyTask(EntityType.TARGET), g, c, s, t);
            }), "Engine SummonCopyTask (current stats and enchantments of the played minion).");

            // Shadowcasting 101: After you play your first minion each turn, add a 1/1 copy of it to your hand. It costs (1).
            Support(r, ShadowcastingBuff, card => { card.Power = new Power { Enchant = new Enchant(Fx("SetAttack", 1), Fx("SetMaxHealth", 1), Fx("SetCost", 1)) }; });
            Passive(r, Shadowcasting, ShadowcastingE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!(t is Minion) || !FirstThisTurn(s)) return;
                var copy = AddToHand(c, t.Card, s);
                if (copy != null) Enchant(g, c, s, ShadowcastingBuff, copy);
            }), null, ShadowcastingBuff);

            // Unlocked Potential: At the start of the game, set the Attack of each of your minions equal to its Health.
            StartPassive(r, UnlockedPotential, (c, src) =>
            {
                foreach (var m in c.HandZone.Concat(c.DeckZone).OfType<Minion>().ToList()) m.AttackDamage = m.Health;
            }, "'Each of your minions' = minions in hand and deck at the Start of Game.");

            // Expedited Burial: At the start of the game, change each Deathrattle minion in your hand and deck into a 1/1 that costs (1).
            Support(r, ExpeditedBurialBuff, card => { card.Power = new Power { Enchant = new Enchant(Fx("SetAttack", 1), Fx("SetMaxHealth", 1), Fx("SetCost", 1)) }; });
            StartPassive(r, ExpeditedBurial, (c, src) =>
            {
                foreach (var m in c.HandZone.Concat(c.DeckZone).OfType<Minion>().Where(m => m.HasDeathrattle).ToList())
                    Enchant(c.Game, c, src, ExpeditedBurialBuff, m);
            }, "Client enchantment 'Stats changed to 1/1' plus Cost (1).", ExpeditedBurialBuff);
        }

        private static List<Card> magnetic;
        internal static List<Card> MagneticOneCostMechs()
        {
            if (magnetic == null)
                magnetic = Cards.All.Where(x => x != null && x.Collectible && x.Implemented && x.Type == CardType.MINION && x.Cost == 1
                    && x.IsRace(Race.MECHANICAL) && x[GameTag.MODULAR] > 0).OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
            return magnetic;
        }

        /// <summary>Card ids of the spells the controller cast this turn (engine spell play history).</summary>
        internal static List<string> CastThisTurn(Controller c)
        {
            // Engine Controller.CardsPlayedThisTurn: spells PLAYED from hand this turn (copies cast by other effects are not
            // counted - the engine keeps no per-turn list of those).
            return c.CardsPlayedThisTurn.Where(x => x != null && x.Type == CardType.SPELL).Select(x => x.Id).ToList();
        }

        private static IPlayable SpellBeingCast(Game g, Controller c)
        {
            return g.IdEntityDic.Values.OfType<Spell>().FirstOrDefault(sp => sp.Controller == c && sp.Zone != null && sp.Zone.Type == Zone.PLAY);
        }

        // ---- Actives ---------------------------------------------------------------------------------------------------

        internal const string Amalgamate = "PVPDR_SCH_Active44", Amalgamation = "PVPDR_SCH_Active44m1";
        internal const string Deathcharger = "FP1_006";
        internal const string Enrage = "NAX12_04", EnrageE = "NAX12_04e";
        internal const string LoomingPresence = "LOEA_01";
        internal const string MutatingInjection = "NAX11_04", MutatingInjectionE = "NAX11_04e";
        internal const string HiltOfQuelDelar = "LOOTA_842b", HiltBuff = "LOOTA_842be";
        internal const string Spyglass = "PVPDR_SCH_Active38";
        internal const string Worshipper = "NAX2_05H";
        internal const string VampiricFangs = "GILA_BOSS_35t";
        internal const string RoyalGift = "GILA_824";
        internal const string StaffOfScales = "ULDA_008";
        internal const string HolyBook = "PVPDR_SCH_Active43", HolyEssence = "PVPDR_SCH_Active43e1";
        internal const string Wish = "PVPDR_SCH_Active56";
        internal const string StoneOfJordan = "PVPDR_GUEST_Diablot7";

        private static void AddActives(ContentRegistry r)
        {
            // Amalgamate (0): Destroy all friendly minions. Summon an Amalgamation with their combined Attack and Health.
            Token(r, Amalgamation);
            Active(r, Amalgamate, card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var mine = c.BoardZone.Where(m => !m.IsDead).ToList();
                    int atk = mine.Sum(m => m.AttackDamage), hp = mine.Sum(m => m.Health);
                    foreach (var m in mine) m.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                    var a = Summon(c, Amalgamation, s);
                    if (a != null) { a.AttackDamage = atk; a.BaseHealth = Math.Max(1, hp); }
                }) };
            }, "Combined = current Attack and current Health of the destroyed minions; summoned after deaths resolve (board space).", Amalgamation);

            // Deathcharger (1) 2/3 Charge, Deathrattle: Deal 3 damage to your hero - the engine's own card (FP1_006), already scripted.
            Active(r, Deathcharger, null, "Engine-scripted card FP1_006 (Curse of Naxxramas); Duels only offers it.");

            // Enrage (3): Give your hero +6 Attack this turn.
            Support(r, EnrageE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 6)) { IsOneTurnEffect = true } }; });
            Active(r, Enrage, card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(EnrageE, EntityType.HERO) }; }, null, EnrageE);

            // Looming Presence (3): Draw 2 cards. Gain 4 Armor.
            Active(r, LoomingPresence, card => { card.Power = new Power { PowerTask = StateTaskList.Chain(new DrawTask(2), new ArmorTask(4)) }; }, null);

            // Mutating Injection (3): Give a minion +4/+4 and Taunt.
            Support(r, MutatingInjectionE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 4), Fx("Health_N", 4), new Effect(GameTag.TAUNT, EffectOperator.SET, 1)) }; });
            Active(r, MutatingInjection, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new AddEnchantmentTask(MutatingInjectionE, EntityType.TARGET) };
            }, null, MutatingInjectionE);

            // Spyglass (1): Put a copy of a random card in your opponent's hand into yours. It costs (3) less.
            Active(r, Spyglass, card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var pick = Pick(g, c.Opponent.HandZone.ToList());
                    if (pick == null) return;
                    var copy = AddToHand(c, pick.Card, s);
                    var pc = copy as SabberStoneCore.Model.Entities.Playable;
                    if (pc != null) SabberStoneCore.Actions.CostRules.AddModifier(pc, EffectOperator.SUB, 3);
                }) };
            }, "A new card of the same id (no enchantments of the original); (3) less through the engine's cost modifier (the client has no Spyglass enchantment).");

            // Worshipper (Heroic, 3) 2/4: Your hero has +3 Attack on your turn.
            Buff(r, "NAX2_05He", Fx("Attack_N", 3));
            Active(r, Worshipper, card =>
            {
                card.Power = new Power
                {
                    Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HERO, "NAX2_05He")
                    { Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller), Restless = true }
                };
            }, "Hero aura ('Heroic Worship' +3 Attack) while it is its controller's turn.", "NAX2_05He");

            // Vampiric Fangs (3): Destroy a minion. Restore its Health to your hero.
            Active(r, VampiricFangs, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var m = t as Minion; if (m == null) return;
                    int health = Math.Max(0, m.Health);
                    Run(new DestroyTask(EntityType.TARGET), g, c, s, m);
                    if (health > 0) Run(new HealTask(health, EntityType.HERO), g, c, s, null);
                }) };
            }, "Its Health = its current Health when the spell resolves.");

            // Royal Gift (4): Give a minion +2/+2 for each minion you control.
            Buff(r, "GILA_824e", Fx("Attack_N", 2), Fx("Health_N", 2));
            Active(r, RoyalGift, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    int n = c.BoardZone.Count(m => !m.IsDead);
                    for (int i = 0; i < n; i++) Enchant(g, c, s, "GILA_824e", t);
                }) };
            }, "One +2/+2 per minion you control (counted on resolution, the target included if it is yours).", "GILA_824e");

            // Staff of Scales (5): Summon three 1/1 Snakes with Rush, Poisonous and Reborn.
            Token(r, "EX1_554t");
            Active(r, StaffOfScales, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var m = Summon(c, "EX1_554t", s); if (m == null) break;
                        m[GameTag.RUSH] = 1; m.Poisonous = true; m[GameTag.REBORN] = 1;
                    }
                }) };
            }, "Snake = EX1_554t (1/1) given Rush, Poisonous and Reborn (the Dungeon Run token ULDA_008t is not in this client).", "EX1_554t");

            Support(r, HolyEssence, card => { card.Power = new Power { Enchant = new Enchant(Fx("SetAttack", 10), Fx("SetMaxHealth", 10)) }; });
            // Holy Book (8): Silence and destroy a minion. Summon a 10/10 copy of it.
            Active(r, HolyBook, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var m = t as Minion; if (m == null) return;
                    var id = m.Card.Id;
                    Run(new SilenceTask(EntityType.TARGET), g, c, s, m);
                    Run(new DestroyTask(EntityType.TARGET), g, c, s, m);
                    g.DeathProcessingAndAuraUpdate();
                    var copy = Summon(c, id, s);
                    if (copy != null) Enchant(g, c, s, HolyEssence, copy);
                }) };
            }, "The copy is a new minion of the same card for the caster with the client's 'Holy Essence' (Attack and Health set to 10).", HolyEssence);

            // Wish (10): Fill your board with Legendary minions. Fully heal your hero.
            Active(r, Wish, card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var legends = DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => x.Rarity == Rarity.LEGENDARY);
                    while (!c.BoardZone.IsFull && legends.Count > 0)
                    {
                        var pick = DuelsGenerationPool.Pick(g, legends);
                        if (Summon(c, pick.Id, s) == null) break;
                    }
                    Run(new HealFullTask(EntityType.HERO), g, c, s, null);
                }) };
            }, "Random Legendary minions from the Duels generation pool until the board is full.");

            // The Stone of Jordan (3): Gain +2 Attack this turn only. Draw 2 cards and give any spells drawn Spell Damage +1.
            Support(r, StoneOfJordan + "e1", card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2)) { IsOneTurnEffect = true } }; });
            Support(r, StoneOfJordan + "e2", card => { card.Power = new Power { Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)) }; });
            Active(r, StoneOfJordan, card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    Run(new AddEnchantmentTask(StoneOfJordan + "e1", EntityType.HERO), g, c, s, null);
                    for (int i = 0; i < 2; i++)
                    {
                        var d = SabberStoneCore.Actions.Generic.Draw(c);
                        if (d is Spell && d.Zone == c.HandZone) Enchant(g, c, s, StoneOfJordan + "e2", d);
                    }
                }) };
            }, "'Spell Damage +1' on a drawn spell = the spell's own SPELLPOWER tag (counts only for that spell).", StoneOfJordan + "e1", StoneOfJordan + "e2");
        }
    }
}
