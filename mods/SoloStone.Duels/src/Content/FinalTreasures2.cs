using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
    using Game = SabberStoneCore.Model.Game;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Weapon = SabberStoneCore.Model.Entities.Weapon;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using ICharacter = SabberStoneCore.Model.Entities.ICharacter;
    using Effect = SabberStoneCore.Enchants.Effect;
    using EffectOperator = SabberStoneCore.Enchants.EffectOperator;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using IEffect = SabberStoneCore.Enchants.IEffect;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using MultiTrigger = SabberStoneCore.Triggers.MultiTrigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;
    using Rarity = SabberStoneCore.Enums.Rarity;
    using Race = SabberStoneCore.Enums.Race;
    using Aura = SabberStoneCore.Auras.Aura;
    using AuraType = SabberStoneCore.Auras.AuraType;
    using IAura = SabberStoneCore.Auras.IAura;
    using MultiAura = SabberStoneCore.Auras.MultiAura;
    using AdaptiveEffect = SabberStoneCore.Auras.AdaptiveEffect;

    /// <summary>Run wins of each player of a Duels match (Loyal Sidekick: "for each Opponent you've defeated this run"). Set by
    /// ContentRegistry.ApplyRunUpgrades for that game only.</summary>
    public static class DuelsRunWins
    {
        private static readonly ConditionalWeakTable<Game, int[]> wins = new ConditionalWeakTable<Game, int[]>();
        public static void Set(Game g, int p1, int p2) { wins.Remove(g); wins.Add(g, new[] { p1, p2 }); }
        /// <summary>0.33: copies of a match (the AI's search) keep the run wins.</summary>
        internal static void CopyState(Game from, Game to) { int[] w, o; if (from != null && to != null && wins.TryGetValue(from, out w) && !wins.TryGetValue(to, out o)) wins.Add(to, w); }
        public static int Of(Controller c)
        {
            int[] w; if (c == null || !wins.TryGetValue(c.Game, out w)) return 0;
            return c == c.Game.Player1 ? w[0] : w[1];
        }
    }

    /// <summary>
    /// 0.21: the next part of the final-season treasures (cost passives, school Spell Damage, Corpse / Discover passives,
    /// Battlecry and Deathrattle doubling, Stargazing, trigger passives, six actives). Conventions as in FinalTreasures.
    /// COST PASSIVES are engine HAND auras owned by the passive card (the engine applies them and publishes the new costs).
    /// "But not less than (N)" is applied against the card's own (base) Cost: the reduction only reaches cards whose base
    /// Cost is above N, stepwise (two one-point auras for a two-point reduction) - a documented approximation when another
    /// effect already changed the cost.
    /// </summary>
    internal static class FinalTreasures2
    {
        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }
        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t)); }
        private static Trigger After(TriggerType type, TriggerSource src, Action<Game, Controller, IEntity, IPlayable> body) { return new Trigger(type) { TriggerSource = src, SingleTask = Do(body) }; }
        private static void Run(ISimpleTask task, Game g, Controller c, IEntity s, IPlayable t) { TaskRunner.Run(task, g, c, s, t); }

        /// <summary>HAND aura reducing cost by 'n' for cards matching 'when'; 'floor' keeps the cost at or above it (base cost).</summary>
        private static IAura[] Reduce(int n, int floor, Func<IPlayable, bool> when, bool restless)
        {
            var list = new List<IAura>();
            for (int i = 1; i <= n; i++)
            {
                int need = floor + i;   // base Cost needed for this one-point step
                list.Add(new Aura(AuraType.HAND, Fx("ReduceCost", 1)) { Condition = new SelfCondition(p => p.Card.Cost >= need && when(p)), Restless = restless });
            }
            return list.ToArray();
        }

        /// <summary>Start of Game: the auras become active, owned by the passive card (one aura or a MultiAura).</summary>
        private static void AuraPassive(ContentRegistry r, string id, string playerEnchantment, Func<IAura[]> auras, string notes, params string[] more)
        {
            var req = new List<string>(more ?? new string[0]);
            if (playerEnchantment != null) { FinalTreasures.Support(r, playerEnchantment, card => { card.Power = new Power { Enchant = new Enchant(new IEffect[0]) }; }); req.Insert(0, playerEnchantment); }
            r.Add(new ContentEntry
            {
                Id = id, Kind = "Passive", Requires = req.ToArray(), Notes = notes ?? "", MatchLong = true, PlayerEnchantment = playerEnchantment,
                GameStart = (c, src) =>
                {
                    if (playerEnchantment != null) Run(new AddEnchantmentTask(playerEnchantment, EntityType.CONTROLLER), c.Game, c, src, null);
                    var a = auras();
                    if (src.OngoingEffect == null) (a.Length == 1 ? a[0] : new MultiAura(a)).Activate(src);
                }
            });
        }

        // ids
        internal const string DragonAffinity = "PVPDR_SCH_Passive20", StickyFingers = "PVPDR_DMF_Passive02", GrommashsArmguards = "PVPDR_DMF_Passive01";
        internal const string AllTogetherNow = "PVPDR_BAR_Passive02", EmeraldGoggles = "PVPDR_SCH_Passive12", EnduranceTraining = "PVPDR_BAR_Passive05";
        internal const string GreedyGains = "PVPDR_SW_Passive_03", MeekMastery = "PVPDR_SW_Passive_04", KhadgarsScryingOrb = "LOOTA_824";
        internal const string RingOfHaste = "PVPDR_REV_Passive2", SunstridersCrown = "PVPDR_AV_Passive34", ScepterOfSummoning = "LOOTA_803";
        internal const string KindlingFlame = "PVPDR_AV_Passive09", BitterCold = "PVPDR_AV_Passive11", NaturalForce = "PVPDR_AV_Passive08";
        internal const string BloodShields = "PVPDR_RLK_Passive02", CadaverCollector = "PVPDR_RLK_Passive01", GhoulsRushIn = "PVPDR_RLK_Passive03", RisenGhoul = "PVPDR_RLK_Passive03m1";
        internal const string ColdFeetPact = "PVPDR_RLK_Passive04", RisenGroom = "PVPDR_RLK_Passive04m1";
        internal const string OpenTheDoorways = "PVPDR_BAR_Passive07", OrbOfRevelation = "PVPDR_BAR_Passive08", OrbBuff = "PVPDR_BAR_Passive08e2";
        internal const string BattleTotem = "LOOTA_846", TotemOfTheDead = "LOOTA_845", Stargazing = "DALA_736";
        internal const string PillageTheFallen = "PVPDR_SCH_Passive16", PillageBuff = "PVPDR_SCH_Passive16e3";
        internal const string PotionOfSparking = "PVPDR_BAR_Passive10", BrittleBones = "PVPDR_REV_Passive4", VolatileSkeleton = "REV_845";
        internal const string DeathlyDeath = "PVPDR_SW_Passive_07", RingOfBlackIce = "PVPDR_AV_Passive28", SpecialDelivery = "PVPDR_BAR_Passive11";
        internal const string FreezeSolid = "PVPDR_BAR_Passive20";
        // actives
        internal const string TopHat = "GILA_825", TopHatE = "GILA_825e", ClockworkAssistant = "PVPDR_SCH_Active48", Butch = "PVPDR_SCH_Active45";
        internal const string LoyalSidekick = "PVPDR_SCH_Active26", BladeOfTheBurningSun = "ULDA_044", Princess = "PVPDR_SCH_Active46";

        internal static void Add(ContentRegistry r)
        {
            AddCostPassives(r);
            AddEventPassives(r);
            AddActives(r);
        }

        private static bool IsMinion(IPlayable p) { return p.Card.Type == CardType.MINION; }

        private static void AddCostPassives(ContentRegistry r)
        {
            // Dragon Affinity: The first Dragon you play each turn costs (1) less.
            AuraPassive(r, DragonAffinity, null, () => new IAura[] { new Aura(AuraType.HAND, Fx("ReduceCost", 1))
            {
                Condition = new SelfCondition(p => p.Card.IsRace(Race.DRAGON) && !p.Controller.CardsPlayedThisTurn.Any(x => x != null && x.IsRace(Race.DRAGON))),
                Restless = true
            } }, "Applies to Dragons in hand until a Dragon has been played this turn (engine CardsPlayedThisTurn).");

            // Sticky Fingers: Cards that didn't start in your deck cost (1) less, but not less than (1).
            AuraPassive(r, StickyFingers, null, () => Reduce(1, 1, p => p[GameTag.CREATOR] > 0 || p[GameTag.DISPLAYED_CREATOR] > 0, false),
                "'Didn't start in your deck' = created by an effect (CREATOR / DISPLAYED_CREATOR set).");

            // Grommash's Armguards: At the start of the game, draw a weapon. Your weapons cost (1) less.
            r.Add(new ContentEntry
            {
                Id = GrommashsArmguards, Kind = "Passive", MatchLong = false,
                Notes = "Draws a random weapon from the deck (none: nothing); weapons cost (1) less through a HAND aura.",
                GameStart = (c, src) =>
                {
                    var w = FinalTreasures.Pick(c.Game, c.DeckZone.Where(x => x is Weapon).ToList());
                    if (w != null) SabberStoneCore.Actions.Generic.Draw(c, w);
                    if (src.OngoingEffect == null) new Aura(AuraType.HAND, Fx("ReduceCost", 1)) { Condition = new SelfCondition(p => p.Card.Type == CardType.WEAPON) }.Activate(src);
                }
            });

            // All Together Now: Your Battlecry cards cost (1) less, but not less than (2).
            AuraPassive(r, AllTogetherNow, "PVPDR_BAR_Passive02e1", () => Reduce(1, 2, p => p.Card[GameTag.BATTLECRY] > 0, false), null);
            // Endurance Training: Your Taunt minions cost (2) less, but not less than (1).
            AuraPassive(r, EnduranceTraining, "PVPDR_BAR_Passive05e1", () => Reduce(2, 1, p => IsMinion(p) && p.Card[GameTag.TAUNT] > 0, false), null);
            // Emerald Goggles: The left-most card in your hand costs (2) less but not less than (1).
            AuraPassive(r, EmeraldGoggles, null, () => Reduce(2, 1, p => p.Controller.HandZone.Count > 0 && p.Controller.HandZone[0] == p, true),
                "Re-evaluated on every aura update (the left-most card changes as the hand changes).");
            // Khadgar's Scrying Orb: Your spells cost (1) less.
            AuraPassive(r, KhadgarsScryingOrb, null, () => new IAura[] { new Aura(AuraType.HAND, Fx("ReduceCost", 1)) { Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL) } }, null);
            // Scepter of Summoning: Your minions that cost (5) or more cost (5).
            AuraPassive(r, ScepterOfSummoning, null, () => new IAura[] { new Aura(AuraType.HAND, Fx("SetCost", 5)) { Condition = new SelfCondition(p => IsMinion(p) && p.Card.Cost >= 5) } },
                "Minions whose base Cost is 5 or more.");
            // Ring of Haste: Every third minion you play each turn costs (1).
            AuraPassive(r, RingOfHaste, null, () => new IAura[] { new Aura(AuraType.HAND, Fx("SetCost", 1))
            {
                Condition = new SelfCondition(p => IsMinion(p) && p.Controller.CardsPlayedThisTurn.Count(x => x != null && x.Type == CardType.MINION) % 3 == 2),
                Restless = true
            } }, "Minions in hand cost (1) while two, five ... minions were played this turn.");
            // Sunstrider's Crown: Every third spell you cast each turn costs (1).
            AuraPassive(r, SunstridersCrown, null, () => new IAura[] { new Aura(AuraType.HAND, Fx("SetCost", 1))
            {
                Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL && p.Controller.CardsPlayedThisTurn.Count(x => x != null && x.Type == CardType.SPELL) % 3 == 2),
                Restless = true
            } }, "Counts spells played from hand this turn.");
            // Greedy Gains: Your minions have +2/+2 but cost (2) more (up to 10).
            FinalTreasures.Buff(r, "PVPDR_SW_Passive_03e2", Fx("Attack_N", 2), Fx("Health_N", 2));
            AuraPassive(r, GreedyGains, null, () => new IAura[]
            {
                new Aura(AuraType.HAND, Fx("AddCost", 1)) { Condition = new SelfCondition(p => IsMinion(p) && p.Card.Cost <= 9) },
                new Aura(AuraType.HAND, Fx("AddCost", 1)) { Condition = new SelfCondition(p => IsMinion(p) && p.Card.Cost <= 8) },
                new Aura(AuraType.HAND_AND_BOARD, "PVPDR_SW_Passive_03e2") { Condition = new SelfCondition(p => IsMinion(p)) },
            }, "+2/+2 in hand and on the board; +2 Cost capped at (10) by base Cost.", "PVPDR_SW_Passive_03e2");
            // Meek Mastery: Your Neutral minions have +1/+1 and cost (1) less, but not less than (2).
            FinalTreasures.Buff(r, "PVPDR_SW_Passive_04e2", Fx("Attack_N", 1), Fx("Health_N", 1));
            AuraPassive(r, MeekMastery, null, () => Reduce(1, 2, p => IsMinion(p) && p.Card.Class == CardClass.NEUTRAL, false)
                .Concat(new IAura[] { new Aura(AuraType.HAND_AND_BOARD, "PVPDR_SW_Passive_04e2") { Condition = new SelfCondition(p => IsMinion(p) && p.Card.Class == CardClass.NEUTRAL) } }).ToArray(),
                null, "PVPDR_SW_Passive_04e2");

            // School Spell Damage (Kindling Flame, Bitter Cold, Natural Force): shared hook on the engine's Spell Damage bonus;
            // the client player enchantment ("... Enchantment", carries the client's school Spell Damage tag) is attached.
            foreach (var s in new[] { new { Id = KindlingFlame, E = "PVPDR_AV_Passive09e1", School = FinalTreasures.Fire },
                                      new { Id = BitterCold, E = "PVPDR_AV_Passive11e1", School = FinalTreasures.Frost },
                                      new { Id = NaturalForce, E = "PVPDR_AV_Passive08e1", School = FinalTreasures.Nature } })
            {
                DuelsTreasureHooks.SchoolSpellDamage[s.Id] = s.School;
                string e = s.E;
                FinalTreasures.Support(r, e, card => { card.Power = new Power { Enchant = new Enchant(new IEffect[0]) }; });
                r.Add(new ContentEntry { Id = s.Id, Kind = "Passive", Requires = new[] { e }, PlayerEnchantment = e, MatchLong = true,
                    Notes = "Spell Damage +1 for this school only (DuelsTreasureHooks: SpellDamageRules.Bonus). The client's card text may not count it in the shown damage.",
                    GameStart = (c, src) => Run(new AddEnchantmentTask(e, EntityType.CONTROLLER), c.Game, c, src, null) });
            }
        }

        private static void HookPassive(ContentRegistry r, string id, string notes, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Passive", Requires = requires ?? new string[0], MatchLong = true, Notes = notes ?? "",
                GameStart = (c, src) => { } });   // the effect is the shared hook (DuelsTreasureHooks), active while the card is the owner's source
        }

        private static void AddEventPassives(ContentRegistry r)
        {
            // Corpses (Death Knight)
            DuelsTreasureHooks.OnCorpseSpend[BloodShields] = (c, p, n) =>
            {
                if (!FinalTreasures.FirstThisTurn(p)) return;
                c.Hero.BaseHealth += 2;   // "gain 2 Health": +2 Health (maximum and current)
            };
            HookPassive(r, BloodShields, "'Gain 2 Health' = the hero's Health and maximum Health +2 (not a heal) - wording-based interpretation.");
            DuelsTreasureHooks.OnCorpseGain[CadaverCollector] = (c, p, n) =>
            {
                if (FinalTreasures.FirstThisTurn(p)) SabberStoneCore.Actions.CorpseRules.Gain(c, 1);
            };
            HookPassive(r, CadaverCollector, "The extra Corpse does not trigger itself (hook re-entry guard).");
            FinalTreasures.Token(r, RisenGhoul);
            DuelsTreasureHooks.OnCorpseSpend[GhoulsRushIn] = (c, p, n) => { if (FinalTreasures.FirstThisTurn(p)) FinalTreasures.Summon(c, RisenGhoul, p); };
            HookPassive(r, GhoulsRushIn, null, RisenGhoul);
            FinalTreasures.Token(r, RisenGroom);
            FinalTreasures.Passive(r, ColdFeetPact, null, new Trigger(TriggerType.TURN_END) { SingleTask = Do((g, c, s, t) =>
            {
                int half = SabberStoneCore.Actions.CorpseRules.Available(c) / 2;
                if (half <= 0) return;
                var m = FinalTreasures.Summon(c, RisenGroom, s);
                if (m != null) { m.AttackDamage = half; m.BaseHealth = half; }
            }) }, "Half the Corpses you have, rounded down; nothing at 0 or 1 Corpse (a 0/0 minion would die at once).", RisenGroom);

            // Discover
            DuelsTreasureHooks.OnDiscover[OpenTheDoorways] = (c, p, chosen) =>
            {
                if (FinalTreasures.FirstThisTurn(p)) FinalTreasures.AddToHand(c, chosen.Card, p);
            };
            HookPassive(r, OpenTheDoorways, "Another copy = a new card of the chosen card (added after the choice).");
            FinalTreasures.Buff(r, OrbBuff, Fx("ReduceCost", 1));
            DuelsTreasureHooks.OnDiscover[OrbOfRevelation] = (c, p, chosen) =>
            {
                if (!FinalTreasures.FirstThisTurn(p)) return;
                foreach (var sp in c.HandZone.Where(x => x is Spell && x.Cost >= 3).ToList()) FinalTreasures.Enchant(c.Game, c, p, OrbBuff, sp);
            };
            HookPassive(r, OrbOfRevelation, "Spells costing (3) or more at that moment get -1 (so none goes below 2).", OrbBuff);

            // Battle Totem / Totem of the Dead: the engine's controller doubling tags (Brann / Rivendare), owned by the passive.
            AuraPassive(r, BattleTotem, null, () => new IAura[] { new Aura(AuraType.CONTROLLER, new Effect(GameTag.EXTRA_BATTLECRIES_BASE, EffectOperator.SET, 1)) }, "Engine Battlecry doubling (as Brann Bronzebeard).");
            AuraPassive(r, TotemOfTheDead, null, () => new IAura[] { new Aura(AuraType.CONTROLLER, new Effect(GameTag.EXTRA_DEATHRATTLES_BASE, EffectOperator.SET, 1)) }, "Engine Deathrattle doubling (as Baron Rivendare).");

            // Stargazing: You can use your Hero Power twice each turn. It costs (1) less.
            r.Add(new ContentEntry
            {
                Id = Stargazing, Kind = "Passive", MatchLong = true,
                Notes = "After the first use in a turn the Hero Power is refreshed once; the Hero Power costs (1) less (HERO_POWER aura).",
                GameStart = (c, src) =>
                {
                    if (src.ActivatedTrigger == null)
                        new Trigger(TriggerType.INSPIRE) { SingleTask = Do((g, cc, s, t) =>
                        {
                            if (t == null || t.Controller != cc || cc.HeroPowerActivationsThisTurn != 1) return;
                            if (cc.Hero.HeroPower != null) cc.Hero.HeroPower.IsExhausted = false;
                        }) }.Activate(src);
                    if (src.OngoingEffect == null) new Aura(AuraType.HEROPOWER, Fx("ReduceCost", 1)).Activate(src);
                }
            });

            // Pillage the Fallen: Whenever your weapon is destroyed, equip a random weapon of the same cost. Give it +1 Attack.
            FinalTreasures.Buff(r, PillageBuff, Fx("Attack_N", 1));
            FinalTreasures.Passive(r, PillageTheFallen, null, After(TriggerType.DEATH, TriggerSource.ALL, (g, c, s, t) =>
            {
                var w = t as Weapon;
                if (w == null || w.Controller != c) return;
                // 0.25 fix: a weapon REPLACED by a newly equipped one also dies. Reacting to it equipped a random weapon over the new
                // one, which died in turn and triggered this again: an endless loop (headless tournament freeze, Axe of the
                // Forefathers). Only a weapon destroyed while no other weapon has taken its place is replaced.
                if (c.Hero.Weapon != null && c.Hero.Weapon != w) return;
                var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Query(CardType.WEAPON, w.Card.Cost));
                if (pick == null) return;
                Run(new WeaponTask(pick.Id), g, c, s, null);
                if (c.Hero.Weapon != null && c.Hero.Weapon.Card.Id == pick.Id) FinalTreasures.Enchant(g, c, s, PillageBuff, c.Hero.Weapon);
            }), "Random weapon of the same base Cost from the Duels generation pool.", PillageBuff);

            // Potion of Sparking: After a friendly Rush minion attacks an enemy minion, deal 1 damage to a random adjacent enemy minion.
            FinalTreasures.Passive(r, PotionOfSparking, null, new MultiTrigger(
                After(TriggerType.ATTACK, TriggerSource.MINIONS, (g, c, s, t) =>
                {
                    var d = FinalTreasureActives.Defender(g) as Minion;
                    s[GameTag.TAG_SCRIPT_DATA_ENT_2] = t != null && t[GameTag.RUSH] > 0 && d != null && d.Controller != c ? d.ZonePosition + 1 : 0;
                }),
                After(TriggerType.AFTER_ATTACK, TriggerSource.MINIONS, (g, c, s, t) =>
                {
                    int pos = s[GameTag.TAG_SCRIPT_DATA_ENT_2] - 1; s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 0;
                    if (pos < 0) return;
                    var board = c.Opponent.BoardZone;
                    var adj = new List<Minion>();
                    foreach (var i in new[] { pos - 1, pos + 1 }) if (i >= 0 && i < board.Count && !board[i].IsDead) adj.Add(board[i]);
                    var pick = FinalTreasures.Pick(g, adj);
                    if (pick != null) Run(new DamageTask(1, EntityType.TARGET), g, c, s, pick);
                })), "Neighbours of the attacked minion's board slot when the attack started.");

            // Brittle Bones: After you cast a spell that kills an enemy, summon a 2/2 Volatile Skeleton.
            FinalTreasures.Support(r, VolatileSkeleton, card =>
            {
                card.Power = new Power { DeathrattleTask = StateTaskList.Chain(new RandomTask(1, EntityType.ENEMIES), new DamageTask(2, EntityType.STACK)) };
            });
            FinalTreasures.Passive(r, BrittleBones, null, new MultiTrigger(
                After(TriggerType.CAST_SPELL, TriggerSource.FRIENDLY, (g, c, s, t) => { s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 1; }),
                After(TriggerType.DEATH, TriggerSource.ENEMY, (g, c, s, t) => { if (s[GameTag.TAG_SCRIPT_DATA_ENT_2] == 1) s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 2; }),
                After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    bool killed = s[GameTag.TAG_SCRIPT_DATA_ENT_2] == 2; s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 0;
                    if (killed) FinalTreasures.Summon(c, VolatileSkeleton, s);
                })), "One Skeleton per spell that killed at least one enemy; Volatile Skeleton (REV_845): Deathrattle: deal 2 damage to a random enemy (client text).", VolatileSkeleton);

            // Deathly Death!: After a friendly Deathrattle minion dies, trigger the Deathrattle of a friendly minion.
            FinalTreasures.Passive(r, DeathlyDeath, null, After(TriggerType.DEATH, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                if (t == null || !(t.HasDeathrattle || t.Card[GameTag.DEATHRATTLE] > 0)) return;
                var pick = FinalTreasures.Pick(g, c.BoardZone.Where(m => !m.IsDead && !m.ToBeDestroyed && m != t && (m.HasDeathrattle || m.Card[GameTag.DEATHRATTLE] > 0)).ToList());
                if (pick != null) Run(new ActivateDeathrattleTask(EntityType.TARGET), g, c, s, pick);
            }), "A random other friendly minion WITH a Deathrattle (a minion without one has nothing to trigger).");

            // Ring of Black Ice: Whenever a minion is Frozen, add a copy of it to your hand. It costs (2) less this turn.
            FinalTreasures.Passive(r, RingOfBlackIce, "PVPDR_AV_Passive28e1", After(TriggerType.FROZEN, TriggerSource.ALL, (g, c, s, t) =>
            {
                if (!(t is Minion)) return;
                var copy = FinalTreasures.AddToHand(c, t.Card, s) as SabberStoneCore.Model.Entities.Playable;
                if (copy != null) SabberStoneCore.Actions.CostRules.AddModifier(copy, EffectOperator.SUB, 2, g.Turn);
            }), "Any minion (either side); the discount expires at the end of this turn.");

            // Special Delivery: After you play your first Rush minion in a turn, summon a copy with 1 Health.
            FinalTreasures.Passive(r, SpecialDelivery, null, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t == null || t[GameTag.RUSH] == 0 && t.Card[GameTag.RUSH] == 0 || !FinalTreasures.FirstThisTurn(s)) return;
                var m = FinalTreasures.Summon(c, t.Card.Id, s);
                if (m != null) m.BaseHealth = 1;
            }), "The copy is a new minion of the same card with 1 Health (enchantments of the original are not copied).");

            // Freeze Solid: Whenever damage is dealt to a Frozen enemy, deal 2 more.
            FinalTreasures.Passive(r, FreezeSolid, "PVPDR_BAR_Passive20e1", After(TriggerType.TAKE_DAMAGE, TriggerSource.ALL, (g, c, s, t) =>
            {
                var ch = t as ICharacter;
                if (ch == null || ch.Controller == c || !ch.IsFrozen || ch.IsDead || s[GameTag.TAG_SCRIPT_DATA_ENT_2] == 1) return;
                s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 1;
                try { Run(new DamageTask(2, EntityType.TARGET), g, c, s, ch); }
                finally { s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 0; }
            }), "The 2 extra damage is a separate hit right after the damage (it does not trigger itself).");
        }

        private static void AddActives(ContentRegistry r)
        {
            // Gentleman's Top Hat (1): Give a minion +2/+2 and "Deathrattle: Give your Top Hat to another random friendly minion."
            FinalTreasures.Support(r, TopHatE, card =>
            {
                card.Power = new Power
                {
                    Enchant = new Enchant(Fx("Attack_N", 2), Fx("Health_N", 2)),
                    DeathrattleTask = Do((g, c, s, t) =>
                    {
                        var e = s as SabberStoneCore.Model.Entities.Enchantment;
                        var dead = e != null ? e.Target as IPlayable : t;
                        var pick = FinalTreasures.Pick(g, c.BoardZone.Where(m => !m.IsDead && !m.ToBeDestroyed && m != dead).ToList());
                        if (pick != null) Run(new AddEnchantmentTask(TopHatE, EntityType.TARGET), g, c, s, pick);
                    })
                };
            });
            FinalTreasures.Active(r, TopHat, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power { PowerTask = new AddEnchantmentTask(TopHatE, EntityType.TARGET) };
            }, "The hat (client GILA_825e) moves to another random friendly minion when its wearer dies.", TopHatE);

            // Clockwork Assistant (3) 1/1: Has +1/+1 for each spell you've cast this game.
            FinalTreasures.Active(r, ClockworkAssistant, card =>
            {
                card.Power = new Power { Aura = new MultiAura(new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => SpellsPlayed(p.Controller)),
                    new AdaptiveEffect(GameTag.HEALTH, EffectOperator.ADD, p => SpellsPlayed(p.Controller))) };
            }, "Spells played this game (engine play history); applies while it is on the board.");

            // Butch (5) 2/2 Rush: Has +1/+1 for each friendly Beast that died this game.
            FinalTreasures.Active(r, Butch, card =>
            {
                card.Power = new Power { Aura = new MultiAura(new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => DeadBeasts(p.Controller)),
                    new AdaptiveEffect(GameTag.HEALTH, EffectOperator.ADD, p => DeadBeasts(p.Controller))) };
            }, "Friendly Beasts in the graveyard; applies while it is on the board.");

            // Loyal Sidekick (4) 2/2 Taunt: Has +1/+1 for each Opponent you've defeated this run.
            FinalTreasures.Active(r, LoyalSidekick, card =>
            {
                card.Power = new Power { Aura = new MultiAura(new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => DuelsRunWins.Of(p.Controller)),
                    new AdaptiveEffect(GameTag.HEALTH, EffectOperator.ADD, p => DuelsRunWins.Of(p.Controller))) };
            }, "Opponents defeated = the run's wins, set for the match (DuelsRunWins); applies while it is on the board.");

            // Blade of the Burning Sun (4) 4/2: Battlecry: Give all minions in your deck +2 Attack. Deathrattle: Return this to your hand.
            FinalTreasures.Active(r, BladeOfTheBurningSun, card =>
            {
                card.Power = new Power
                {
                    PowerTask = Do((g, c, s, t) => { foreach (var m in c.DeckZone.OfType<Minion>().ToList()) m.AttackDamage += 2; }),
                    DeathrattleTask = new AddCardTo(BladeOfTheBurningSun, EntityType.HAND)
                };
            }, "+2 Attack on the deck minions' own stats (no client enchantment exists for it); a new copy returns to hand.");

            // Princess (7) 7/6: Battlecry: Gain the Deathrattles of 3 random minions in your deck.
            FinalTreasures.Active(r, Princess, card =>
            {
                card.Power = new Power
                {
                    PowerTask = Do((g, c, s, t) =>
                    {
                        var me = s as Minion; if (me == null) return;
                        var pool = c.DeckZone.OfType<Minion>().Where(m => m.Card.Power != null && m.Card.Power.DeathrattleTask != null).Select(m => m.Card).GroupBy(x => x.Id).Select(x => x.First()).ToList();
                        var tags = new[] { GameTag.TAG_SCRIPT_DATA_NUM_1, GameTag.TAG_SCRIPT_DATA_NUM_2, GameTag.TAG_SCRIPT_DATA_ENT_1 };
                        for (int i = 0; i < 3 && pool.Count > 0; i++)
                        {
                            var pick = pool[TaskRunner.Next(g, pool.Count)]; pool.Remove(pick);
                            me[tags[i]] = pick.AssetId;
                        }
                        if (me[tags[0]] > 0) me[GameTag.DEATHRATTLE] = 1;
                    }),
                    DeathrattleTask = Do((g, c, s, t) =>
                    {
                        foreach (var tag in new[] { GameTag.TAG_SCRIPT_DATA_NUM_1, GameTag.TAG_SCRIPT_DATA_NUM_2, GameTag.TAG_SCRIPT_DATA_ENT_1 })
                        {
                            int dbf = s[tag]; if (dbf <= 0) continue;
                            var src = Cards.All.FirstOrDefault(x => x != null && x.AssetId == dbf);
                            if (src != null && src.Power != null && src.Power.DeathrattleTask != null) Run(src.Power.DeathrattleTask, g, c, s, null);
                        }
                    })
                };
            }, "Up to 3 different Deathrattle minions of the deck (by card); their Deathrattle tasks run from Princess.");
        }

        private static int SpellsPlayed(Controller c) { return c == null ? 0 : c.PlayHistory.Count(e => e.SourceCard != null && e.SourceCard.Type == CardType.SPELL && e.SourceController == c.PlayerId); }
        private static int DeadBeasts(Controller c) { return c == null ? 0 : c.GraveyardZone.Count(x => x is Minion && x.Card.IsRace(Race.BEAST)); }
    }
}
