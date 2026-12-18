using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Infiltrator Lilian (Rogue), final-season Duels hero (guest hero 128), 0.11. Card ids, costs and texts are the client's
    /// own (data\duels-catalog.json). Tokens are the client cards the texts name, all present in the engine: Daggers
    /// CS2_082 Wicked Knife (1/2) and AT_132_ROGUEt Poisoned Dagger (2/2); Toxins OG_080b-f (Kingsblood, Firebloom,
    /// Bloodthistle, Briarthorn, Fadeleaf - Xaril's). Final versions: Connections is the Passive (start of turn, random
    /// 1-Cost minion), Vile Concoction gives Poisonous (+ a Toxin with Combo), Deadly Weapons 101 is +2/+2.
    /// Britz Blazebucket is shared with Mozaki (MozakiContent).
    /// </summary>
    internal static class LilianContent
    {
        internal const string Hero = "PVPDR_Hero_Lilian";
        // Hero Powers
        internal const string RoguishManeuvers = "PVPDR_SCH_Roguep1", WickedKnife = "CS2_082", PoisonedDagger = "AT_132_ROGUEt";
        internal const string Connections = "PVPDR_DMF_Roguep1";
        internal const string VileConcoction = "PVPDR_YOP_RogueP1";
        internal static readonly string[] Toxins = { "OG_080b", "OG_080c", "OG_080d", "OG_080e", "OG_080f" };
        // Signature Treasures
        internal const string DeadlyWeapons = "PVPDR_SCH_Roguet2", DeadlyPoison = "PVPDR_SCH_Roguet2e1", DeadlyUpgrades = "PVPDR_SCH_Roguet2e2";
        internal const string NerubianPeddler = "PVPDR_DMF_Roguet1", Peddling = "PVPDR_DMF_Roguet1e1";
        internal const string AcquiredAllies = "PVPDR_DMF_Roguet2";
        internal const string GreenTortollanShell = "PVPDR_YOP_RogueT1";
        internal const string AceInTheHole = "PVPDR_SCH_Roguet1";
        internal const string Britz = MozakiContent.BritzBlazebucket;

        internal static readonly string[] Powers = { RoguishManeuvers, Connections, VileConcoction };
        internal static readonly string[] Treasures = { DeadlyWeapons, NerubianPeddler, AcquiredAllies, GreenTortollanShell, AceInTheHole, Britz };

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- Roguish Maneuvers (2): Equip a 1/2 Dagger. Combo: Equip a 2/2 Dagger instead. ------------------------
            r.Add(new ContentEntry
            {
                Id = RoguishManeuvers, Kind = "HeroPower",
                Notes = "Combo = a card was played this turn (engine COMBO_ACTIVE). 1/2 Wicked Knife CS2_082, 2/2 Poisoned Dagger AT_132_ROGUEt; the new Dagger replaces any weapon.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                        TaskRunner.Run(new WeaponTask(c.IsComboActive ? PoisonedDagger : WickedKnife), g, c, s, null)) };
                }
            });

            // ---- Connections (Passive): At the start of your turn, add a random 1-Cost minion to your hand. ---------
            r.Add(new ContentEntry
            {
                Id = Connections, Kind = "HeroPower", PassiveHeroPower = true,
                Notes = "Final passive version (not the clickable 1-Mana one). Random 1-Cost minion: Duels Standard generation pool (SoloStone Standard, implemented, deny list), any class. Stops when the power is replaced (0.12).",
                Configure = card =>
                {
                    EngineCards.AddPlayAvailability(card, (c, k) => false);
                    card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            // 0.12: only while it is the hero's current power (DuelsPassivePowers), and from the Duels
                            // Standard generation pool (it handed out Wild minions before).
                            if (!DuelsPassivePowers.IsLive(s) || c.HandZone.IsFull) return;
                            var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Minions(1));
                            if (pick == null) return;
                            DuelsFx.SubSpell(g, s, DuelsFx.SneakySpawnToHand, null,
                                () => MozakiContent.AddToHand(g, c, pick.Id, (IPlayable)s));
                        })
                    } };
                }
            });

            // ---- Vile Concoction (2): Give a minion Poisonous. Combo: Add a Toxin to your hand. -----------------------
            r.Add(new ContentEntry
            {
                Id = VileConcoction, Kind = "HeroPower",
                Notes = "Final version (Poisonous + a Toxin), not the old +1/+1 Stealth. Toxin = one of Xaril's five (OG_080b-f), at random.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        bool combo = c.IsComboActive;
                        var m = t as Minion;
                        if (m != null) DuelsFx.SubSpell(g, s, DuelsFx.PoisonImpact, new IEntity[] { m }, () => { m[GameTag.POISONOUS] = 1; });
                        if (combo && !c.HandZone.IsFull)
                            DuelsFx.SubSpell(g, s, DuelsFx.SneakySpawnToHand, null,
                                () => MozakiContent.AddToHand(g, c, Toxins[TaskRunner.Next(g, Toxins.Length)], (IPlayable)s));
                    }) };
                }
            });

            // ---- Deadly Weapons 101 (3): Give your weapon +2/+2. Combo: Also give it Poisonous. -----------------------
            Support(r, DeadlyUpgrades, card => { card.Power = new Power { Enchant = new Enchant(new Effect(GameTag.ATK, EffectOperator.ADD, 2), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 2)) }; });
            Support(r, DeadlyPoison, card => { card.Power = new Power { Enchant = new Enchant(new Effect(GameTag.POISONOUS, EffectOperator.SET, 1)) }; });
            r.Add(new ContentEntry
            {
                Id = DeadlyWeapons, Kind = "Signature", Requires = new[] { DeadlyUpgrades, DeadlyPoison },
                Notes = "Final +2/+2 version. Needs an equipped weapon; the enchantments stay on that weapon (a new weapon does not inherit them).",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_WEAPON_EQUIPPED, 0 } });
                    // the engine's own Combo: PowerTask normally, ComboTask when a card was played earlier this turn
                    card.Power = new Power
                    {
                        PowerTask = new CustomTask((g, c, s, t, stack) => BuffWeapon(g, c, s, false)),
                        ComboTask = new CustomTask((g, c, s, t, stack) => BuffWeapon(g, c, s, true))
                    };
                }
            });

            // ---- Nerubian Peddler 2/3 (3): After a card is added to your hand, reduce its Cost by (2). ----------------
            Support(r, Peddling, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 2)) }; });
            r.Add(new ContentEntry
            {
                Id = NerubianPeddler, Kind = "Signature", Requires = new[] { Peddling },
                Notes = "Every card that enters its owner's hand while it is on the board (drawn, generated, returned, stolen) gets 'Peddling' (-2). Cards already in hand are not changed. Each Peddler adds its own.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.ZONE)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p.Zone == p.Controller.HandZone),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var peddler = s as Minion;
                            if (t == null || peddler == null || peddler.Zone != c.BoardZone || peddler.IsSilenced || t.Zone != c.HandZone) return;
                            TaskRunner.Run(new AddEnchantmentTask(Peddling, EntityType.TARGET), g, c, peddler, t);
                        })
                    } };
                }
            });

            // ---- Acquired Allies (2): Return a minion to its owner's hand and shuffle two copies of it into your deck. --
            r.Add(new ContentEntry
            {
                Id = AcquiredAllies, Kind = "Signature",
                Notes = "Any minion. It goes back to its OWNER's hand (destroyed if that hand is full, normal rules); the two copies are new cards of the same card (no enchantments) shuffled into the caster's deck.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var m = t as Minion;
                        if (m == null) return;
                        string id = m.Card.Id;
                        TaskRunner.Run(new ReturnHandTask(EntityType.TARGET), g, c, s, m);
                        DuelsFx.SubSpell(g, s, DuelsFx.SpawnToDeck, null, () =>
                        {
                            for (int i = 0; i < 2; i++) Generic.ShuffleIntoDeck(c, s, TaskRunner.CreateLoose(c, id), true);   // 0.17: not left in SETASIDE
                        });
                    }) };
                }
            });

            // ---- Green Tortollan Shell 1/3 weapon (3): Battlecry: Return @ random enemy minion(s) to its owner's hand --
            r.Add(new ContentEntry
            {
                Id = GreenTortollanShell, Kind = "Signature", ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "enemy minions returned",
                Notes = "Upgrade values 1/2/3 at 0/4/8 wins are the documented SoloStone approximation (no schedule is documented).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        var enemies = c.Opponent.BoardZone.Where(m => !m.Untouchable).ToList();
                        for (int i = 0; i < n && enemies.Count > 0; i++)
                        {
                            var m = enemies[TaskRunner.Next(g, enemies.Count)];
                            enemies.Remove(m);
                            TaskRunner.Run(new ReturnHandTask(EntityType.TARGET), g, c, s, m);
                        }
                    }) };
                }
            });

            // ---- Ace in the Hole (3): Add a copy of each card you played last turn to your hand. ----------------------
            r.Add(new ContentEntry
            {
                Id = AceInTheHole, Kind = "Signature",
                Notes = "'Last turn' = your previous turn; 'played' = played from hand (recorded at the moment each card leaves the hand). Copies are new cards. Bot search clones keep no record (AI limitation).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var played = DuelsEngineHooks.PlayedOnTurn(c, g.Turn - 2);
                        if (played.Count == 0) return;
                        // Presentation (0.11): no play effect in its client CardDef: a sneaky spawn-to-hand (DuelsFx).
                        DuelsFx.SubSpell(g, s, DuelsFx.SneakySpawnToHand, null, () =>
                        {
                            foreach (var id in played)
                            {
                                if (c.HandZone.IsFull) break;
                                MozakiContent.AddToHand(g, c, id, (IPlayable)s);
                            }
                        });
                    }) };
                }
            });
        }

        private static void BuffWeapon(Game g, Controller c, IEntity s, bool combo)
        {
            if (c.Hero.Weapon == null) return;
            TaskRunner.Run(new AddEnchantmentTask(DeadlyUpgrades, EntityType.WEAPON), g, c, s, null);
            if (combo) TaskRunner.Run(new AddEnchantmentTask(DeadlyPoison, EntityType.WEAPON), g, c, s, null);
        }
    }
}
