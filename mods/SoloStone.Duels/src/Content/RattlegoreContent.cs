using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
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
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using ICharacter = SabberStoneCore.Model.Entities.ICharacter;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Rattlegore (Warrior), final-season Duels hero (guest hero 129, client card PVPDR_Hero_Rattlegore, DBF 63478), 0.18.
    /// Ids, costs, stats and texts are the client's own (data\duels-catalog.json, data\duels_cards_all.tsv); final versions per
    /// hearthstone.wiki.gg patch histories (read 2026-11-15):
    ///  - No Guts, No Glory: 1 Mana (27.6.2; it moved 2/1/2/1/2/1 between 18.6 and 27.6.2);
    ///  - Bruising: 0 Mana (25.4.3; was 1), "Force a friendly minion to attack a random enemy minion"; the wiki notes it cannot
    ///    force "Can't attack" minions;
    ///  - Magnetic Mines: Passive (25.0 wording);
    ///  - Su Leadfoot 3 Mana 2/6 (23.0; shared with Turalyon, the same script); Spiked Arms 4 Mana 1/3 (26.4.3 / 26.2.2);
    ///  - Brewster, the Brutal 6 Mana 7/5 Rush Beast (25.2.2); Collector's Ire 6 Mana, FROM YOUR DECK (26.0 / 26.0.4);
    ///  - Auto-Armaments 4 Mana 2/6 Mech; Scrapmetal Demolitionist 6 Mana 4/5 Mech, 1 Bomb at the start of a run (client
    ///    TAG_SCRIPT_DATA_NUM_1 = 1) and "(Improves during run)".
    /// No SoloStone-custom card.
    ///
    /// Bombs: ONE implementation (RattlegoreContent.ConfigureBomb, the engine's Boomsday Bomb BOT_511t script: Casts When Drawn,
    /// 5 damage to the drawer's hero, then a draw). Scrapmetal Demolitionist shuffles BOT_511t (its text says "Bomb"). Magnetic
    /// Mines shuffles the client's own token PVPDR_YOP_WarriorP1s1 "Magnetic Mine" (same text, CASTS_WHEN_DRAWN in the client
    /// data) - configured with the same Bomb script. Config Rattlegore.MinesUseBoomsdayBomb = true makes Magnetic Mines shuffle
    /// BOT_511t instead.
    /// </summary>
    internal static class RattlegoreContent
    {
        internal const string Hero = "PVPDR_Hero_Rattlegore";
        // Hero Powers
        internal const string NoGutsNoGlory = "PVPDR_SCH_Warriorp1", Glory = "PVPDR_SCH_Warriorp1e";
        internal const string Bruising = "PVPDR_DMF_Warriorp1";
        internal const string MagneticMines = "PVPDR_YOP_WarriorP1", MagneticMine = "PVPDR_YOP_WarriorP1s1";
        // Signature Treasures
        internal const string AutoArmaments = "PVPDR_SCH_Warriort1", AutoArmed = "PVPDR_SCH_Warriort1e";
        internal const string SpikedArms = "PVPDR_SCH_Warriort2", BrutalInspiration = "PVPDR_SCH_Warriort2e1";
        internal const string CollectorsIre = "PVPDR_DMF_Warriort1";
        internal const string Brewster = "PVPDR_DMF_Warriort2";
        internal const string ScrapmetalDemolitionist = "PVPDR_YOP_WarriorT1";
        internal const string SuLeadfoot = TuralyonContent.SuLeadfoot;
        internal const string Bomb = "BOT_511t";
        /// <summary>No Guts, No Glory's own server sub-spell for the Armor gain (listed in its client CardDef m_SubSpellEffectDefs;
        /// not in the retail logs - CardDef evidence only).</summary>
        internal const string NoGutsArmorFx = SoloStoneMods.Duels.LocalClientBindings.RattlegoreContent_NoGutsArmorFx;
        internal const int NoGutsDamage = 1, NoGutsAttack = 2, NoGutsArmor = 2, ScrapmetalArmor = 5;

        internal static readonly string[] Powers = { NoGutsNoGlory, Bruising, MagneticMines };
        internal static readonly string[] Treasures = { AutoArmaments, SpikedArms, CollectorsIre, Brewster, ScrapmetalDemolitionist, SuLeadfoot };

        /// <summary>Config Rattlegore.MinesUseBoomsdayBomb (0.19 default true: the client's own Magnetic Mine token has an EMPTY
        /// CardDef - no explosion when drawn - while BOT_511t has Bomb_Explosion_FX / BurrowingMine_FX; user's spec also named it).</summary>
        public static bool MinesUseBoomsdayBomb = true;
        internal static string MinesToken { get { return MinesUseBoomsdayBomb ? Bomb : MagneticMine; } }

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure });
        }

        /// <summary>The shared Bomb: the engine's own BOT_511t script (Casts When Drawn: you take 5 damage, then draw).</summary>
        internal static void ConfigureBomb(Card card)
        {
            var bomb = Cards.FromId(Bomb);
            card.Power = bomb.Power;
            card.Implemented = true;
        }

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });
            Support(r, MagneticMine, ConfigureBomb);
            Support(r, Glory, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", NoGutsAttack)) }; });
            Support(r, AutoArmed, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1), Fx("Health_N", 1)) }; });
            Support(r, BrutalInspiration, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2)) }; });

            // ---- No Guts, No Glory (1): Deal 1 damage to a minion. If it survives, +2 Attack. If it dies, gain 2 Armor. ----
            r.Add(new ContentEntry
            {
                Id = NoGutsNoGlory, Kind = "HeroPower", Requires = new[] { Glory },
                Notes = "Final 1 Mana. Any minion (friendly or enemy). 'Survives' is checked after the damage resolved: a Divine Shield or Immune that prevents the damage means it survives (+2 Attack). It dies = the damage left it at 0 Health (destroyed in the death step that follows): +2 Armor for the power's owner. Never both.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var m = t as Minion;
                        if (m == null || m.Zone == null || m.Zone.Type != SabberStoneCore.Enums.Zone.PLAY) return;
                        TaskRunner.Run(new DamageTask(NoGutsDamage, EntityType.TARGET), g, c, (IPlayable)s, m);
                        if (Dying(m)) DuelsFx.SubSpell(g, (IPlayable)s, NoGutsArmorFx, new[] { (SabberStoneCore.Model.Entities.IEntity)c.Hero },
                            () => TaskRunner.Run(new ArmorTask(NoGutsArmor), g, c, (IPlayable)s, null));
                        else TaskRunner.Run(new AddEnchantmentTask(Glory, EntityType.TARGET), g, c, (IPlayable)s, m);
                    }) };
                }
            });

            // ---- Bruising (0): Force a friendly minion to attack a random enemy minion. ------------------------------------
            r.Add(new ContentEntry
            {
                Id = Bruising, Kind = "HeroPower",
                Notes = "Final 0 Mana. You pick the friendly minion (the wiki tags it Targeted; 25.0 text was 'Choose a friendly minion'). A real forced attack through the engine's AttackTask (Illidari Inquisitor path): full combat, retaliation, Poisonous, Lifesteal, Divine Shield, after-attack triggers. Forced attacks work for exhausted, Frozen and already-attacked minions and do not use up their normal attack (wiki 'Force attack'; the engine keeps NumAttacksThisTurn for forced attacks). Not for 'Can't attack' minions (wiki, Bruising page). Defender: a random enemy minion that can be attacked (not Dormant/untouchable, not Stealthed - Stealth exclusion is an approximation, the wiki is silent).",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> {
                        { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } });
                    SetSourceTargeting(card, (source, target) => target is Minion && CanBeForced((Minion)target));
                    EngineCards.AddPlayAvailability(card, (c, k) => c.BoardZone.Any(CanBeForced) && BruisingDefenders(c).Count > 0);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var attacker = t as Minion;
                        if (attacker == null || attacker.Controller != c || !CanBeForced(attacker)) return;
                        var defenders = BruisingDefenders(c);
                        if (defenders.Count == 0) return;
                        var defender = defenders[TaskRunner.Next(g, defenders.Count)];
                        TaskRunner.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), g, c, attacker, defender);
                    }) };
                }
            });

            // ---- Magnetic Mines (Passive): end of your turn, with Armor, shuffle a Bomb into the opponent's deck. -----------
            r.Add(new ContentEntry
            {
                Id = MagneticMines, Kind = "HeroPower", PassiveHeroPower = true, Requires = new[] { MagneticMine },
                Notes = "Final passive version. At the end of YOUR turn, if your hero has at least 1 Armor (Armor is not spent): one token into the opponent's deck through the engine's AddCardTo(OP_DECK) (Seaforium Bomber's own path: random position, hidden from you). Token = the client's PVPDR_YOP_WarriorP1s1 'Magnetic Mine' with the shared Bomb script (config Rattlegore.MinesUseBoomsdayBomb = BOT_511t). Stops when replaced (DuelsPassivePowers.IsLive).",
                Configure = card =>
                {
                    EngineCards.AddPlayAvailability(card, (c, k) => false);
                    card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!DuelsPassivePowers.IsLive(s) || g.CurrentPlayer != c || c.Hero == null || c.Hero.Armor <= 0) return;
                            DuelsCardMoves.ShuffleIntoOpponentDeck(g, c, (IPlayable)s, MinesToken, 1);
                        })
                    } };
                }
            });

            // ---- Auto-Armaments 2/6 Mech (4): Whenever this takes damage, draw a minion and give it +1/+1. ------------------
            r.Add(new ContentEntry
            {
                Id = AutoArmaments, Kind = "Signature", Requires = new[] { AutoArmed },
                Notes = "Final 4 Mana 2/6 Mech. Engine TAKE_DAMAGE (prevented damage - Divine Shield, Immune - is not taken: no trigger). Draws a random MINION of the actual deck (engine DrawMinionTask) and puts the Auto-Armed enchantment (+1/+1, client card PVPDR_SCH_Warriort1e) on that card in hand; it keeps it when played. Full hand: the minion is burned, no buff. No minion in the deck: nothing.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var drawn = new TaskStack();
                            TaskRunner.Run(new DrawMinionTask(false, 1, true), g, c, (IPlayable)s, null, drawn);
                            if (drawn.Playables == null) return;
                            foreach (var p in drawn.Playables.Where(p => p != null && p.Zone == c.HandZone).ToList())
                                TaskRunner.Run(new AddEnchantmentTask(AutoArmed, EntityType.TARGET), g, c, (IPlayable)s, p);
                        })
                    } };
                }
            });

            // ---- Spiked Arms 1/3 weapon (4): After you summon a minion, deal 1 damage to it and give it +2 Attack. ------------
            r.Add(new ContentEntry
            {
                Id = SpikedArms, Kind = "Signature", Requires = new[] { BrutalInspiration },
                Notes = "Final 4 Mana 1/3. While equipped: after a friendly minion is summoned (played, from deck, tokens), 1 damage to that minion, then +2 Attack (client enchantment Brutal Inspiration) if it is still alive (a 1-Health minion dies and gets nothing). Damage triggers (Frenzy...) fire normally; Divine Shield absorbs the damage and the minion still gets +2 Attack.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                    {
                        TriggerSource = TriggerSource.MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var m = t as Minion;
                            if (m == null || m.Controller != c || m.Zone != c.BoardZone || m.IsDead) return;
                            TaskRunner.Run(new DamageTask(1, EntityType.TARGET), g, c, (IPlayable)s, m);
                            if (!Dying(m)) TaskRunner.Run(new AddEnchantmentTask(BrutalInspiration, EntityType.TARGET), g, c, (IPlayable)s, m);
                        })
                    } };
                }
            });

            // ---- Collector's Ire (6): Summon a Mech, Pirate, and Dragon from your deck. --------------------------------------
            r.Add(new ContentEntry
            {
                Id = CollectorsIre, Kind = "Signature",
                Notes = "Final 6 Mana, from the DECK (26.0). Real deck entities move deck -> board (RemoveFromDeck + SummonTask: no Battlecry, owner unchanged). Roles Mech, Pirate, Dragon; one entity fills at most one role; a multi-tribe (or All) minion may fill any of its roles. Assignment: among all ways to fill the most roles, one at random with the game's random (the original selection rule is not documented - SoloStone choice). Summoned in Mech, Pirate, Dragon order while the board has room.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in CollectorsPicks(g, c))
                        {
                            if (c.BoardZone.IsFull) break;
                            SummonFromDeck(g, c, (IPlayable)s, m);
                        }
                    }) };
                }
            });

            // ---- Brewster, the Brutal 7/5 Rush Beast (6): After this minion attacks, summon a Rush minion from your deck. ------
            r.Add(new ContentEntry
            {
                Id = Brewster, Kind = "Signature",
                Notes = "Final 6 Mana 7/5. Engine AFTER_ATTACK of this minion (also forced attacks, e.g. Bruising: each attack triggers). A random minion WITH Rush from your actual deck moves deck -> board (no Battlecry). Board full or no Rush minion: nothing. If Brewster died in the combat the engine has already removed its trigger (engine timing; not documented on the wiki).",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c.BoardZone.IsFull) return;
                            var rush = c.DeckZone.Where(e => e is Minion && (e.Card[GameTag.RUSH] != 0 || ((Minion)e).IsRush)).ToList();
                            if (rush.Count == 0) return;
                            SummonFromDeck(g, c, (IPlayable)s, rush[TaskRunner.Next(g, rush.Count)]);
                        })
                    } };
                }
            });

            // ---- Scrapmetal Demolitionist 4/5 Mech (6): Battlecry: Gain 5 Armor. Shuffle @ Bomb(s) into the opponent's deck. ---
            r.Add(new ContentEntry
            {
                Id = ScrapmetalDemolitionist, Kind = "Signature", ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "Bombs shuffled",
                Notes = "Final 6 Mana 4/5 Mech. 5 Armor for its owner, then N Boomsday Bombs (BOT_511t, engine AddCardTo OP_DECK, the shared Bomb). N = the card's TAG_SCRIPT_DATA_NUM_1: the client's start value 1; 1/2/3 at 0/4/8 wins is the documented SoloStone approximation (Rules.ImproveAtWins) - the original schedule is not documented (wiki: only '(Improves during run)').",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        TaskRunner.Run(new ArmorTask(ScrapmetalArmor), g, c, (IPlayable)s, null);
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        DuelsCardMoves.ShuffleIntoOpponentDeck(g, c, (IPlayable)s, Bomb, n);
                    }) };
                }
            });
            // Su Leadfoot: the same entry as Turalyon's (TuralyonContent), offered to Rattlegore by the client's treasure list.
        }

        // ---- helpers -----------------------------------------------------------------------------------------------------

        /// <summary>The minion is dead or will die in the coming death step (0 Health, destroyed, left the board).</summary>
        internal static bool Dying(Minion m)
        {
            return m == null || m.IsDead || m.ToBeDestroyed || m.Health <= 0 || m.Zone == null || m.Zone.Type != SabberStoneCore.Enums.Zone.PLAY;
        }

        /// <summary>A friendly minion Bruising may force: on the board, not Dormant/untouchable, no "Can't attack".</summary>
        internal static bool CanBeForced(Minion m)
        {
            return m != null && m.Zone != null && m.Zone.Type == SabberStoneCore.Enums.Zone.PLAY && !m.Untouchable && !m.IsDead && !m.ToBeDestroyed
                && m.Card[GameTag.CANT_ATTACK] == 0 && m[GameTag.CANT_ATTACK] == 0;
        }

        internal static List<Minion> BruisingDefenders(Controller c)
        {
            return c.Opponent.BoardZone.Where(m => !m.Untouchable && !m.IsDead && !m.ToBeDestroyed && !m.HasStealth).ToList();
        }

        private static PropertyInfo sourceTargeting;

        /// <summary>Card.SourceTargetingPredicate (internal): extra condition on a target of this card.</summary>
        internal static void SetSourceTargeting(Card card, Func<IPlayable, ICharacter, bool> predicate)
        {
            if (sourceTargeting == null) sourceTargeting = typeof(Card).GetProperty("SourceTargetingPredicate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (sourceTargeting != null) sourceTargeting.SetValue(card, predicate, null);
        }

        /// <summary>A real deck entity onto the board (Gluth-sicle's pattern: RemoveFromDeck + SummonTask; no Battlecry).</summary>
        internal static Minion SummonFromDeck(Game g, Controller c, IPlayable source, IPlayable deckCard)
        {
            if (deckCard == null || deckCard.Zone != c.DeckZone || c.BoardZone.IsFull) return null;
            var pick = new TaskStack { Playables = new List<IPlayable> { deckCard } };
            TaskRunner.Run(new RemoveFromDeck(EntityType.STACK), g, c, source, null, pick);
            TaskRunner.Run(new SummonTask(), g, c, source, null, pick);
            return deckCard.Zone == c.BoardZone ? deckCard as Minion : null;
        }

        internal static readonly Race[] IreRoles = { Race.MECHANICAL, Race.PIRATE, Race.DRAGON };

        /// <summary>Collector's Ire: deck minions for the roles Mech, Pirate, Dragon (in that order); each entity once; the most
        /// roles possible; among equally good assignments one at random.</summary>
        internal static List<IPlayable> CollectorsPicks(Game g, Controller c)
        {
            var candidates = IreRoles.Select(race => c.DeckZone.Where(e => e is Minion && e.Card.IsRace(race)).Cast<IPlayable>().ToList()).ToList();
            var best = new List<IPlayable[]>();
            int bestCount = 0;
            var current = new IPlayable[IreRoles.Length];
            Action<int, int> search = null;
            search = (role, filled) =>
            {
                if (role == IreRoles.Length)
                {
                    if (filled > bestCount) { bestCount = filled; best.Clear(); }
                    if (filled == bestCount && filled > 0) best.Add((IPlayable[])current.Clone());
                    return;
                }
                // leave this role empty only if it cannot reach the best count otherwise (keeps the search small)
                current[role] = null;
                search(role + 1, filled);
                foreach (var e in candidates[role])
                {
                    if (current.Take(role).Contains(e)) continue;
                    current[role] = e;
                    search(role + 1, filled + 1);
                }
                current[role] = null;
            };
            search(0, 0);
            if (best.Count == 0) return new List<IPlayable>();
            var chosen = best[TaskRunner.Next(g, best.Count)];
            return chosen.Where(e => e != null).ToList();
        }
    }
}
