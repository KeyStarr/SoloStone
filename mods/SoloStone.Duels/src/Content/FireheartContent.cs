using System;
using System.Collections.Generic;
using System.Linq;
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
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using ICharacter = SabberStoneCore.Model.Entities.ICharacter;
    using Hero = SabberStoneCore.Model.Entities.Hero;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Effect = SabberStoneCore.Enchants.Effect;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Instructor Fireheart (Shaman), final-season Duels hero (guest hero 119), 0.14. Card ids, costs, stats and texts are the
    /// client's own (data\duels-catalog.json); final versions per hearthstone.wiki.gg patch histories (read 2026-11-14):
    /// Totemic Power 2 Mana "...instead" (18.6.1), Ferocious Flurry 2 Mana +1 Attack, Stormcatcher passive, Fluctuating Totem
    /// 2 Mana 1/4 (19.6), Tempest's Fury 5 Mana 2/3 (26.0), Invoke the Void 6 Mana (25.2.2), Payload Totem Specialist 4 Mana
    /// 3/3 (22.2), Chaos Storm 2 Mana Nature, Neptulon no longer generated (26.4.3 / 27.2.2), Zukara the Wild 3/6 (Omu's script).
    /// No SoloStone-custom card: every text is the original.
    ///
    /// Client data note: the client stores OVERLOAD (tag 215) as a keyword flag (1), also on cards that only MENTION Overload
    /// (Totemic Power, Stormcatcher, Chaos Storm). The engine reads tag 215 as the Overload amount, so these three get no
    /// Overload at all and Invoke the Void gets its printed Overload (4) (EngineCards.SetOverload).
    /// </summary>
    internal static class FireheartContent
    {
        internal const string Hero = "PVPDR_Hero_Fireheart";
        // Hero Powers
        internal const string TotemicPower = "PVPDR_SCH_Shamanp1";
        internal const string FerociousFlurry = "PVPDR_DMF_Shamanp1", FlurryE = "PVPDR_DMF_Shamanp1e";
        internal const string Stormcatcher = "PVPDR_YOP_ShamanP1";
        // Signature Treasures
        internal const string FluctuatingTotem = "PVPDR_SCH_Shamant2";
        internal const string TempestsFury = "PVPDR_DMF_Shamant1", LightningBolt = "CORE_EX1_238";
        internal const string InvokeTheVoid = "PVPDR_DMF_Shamant2", Faceless = "OG_024";
        internal const string PayloadTotemSpecialist = "PVPDR_YOP_ShamanT1", SpecialistDiscount = "PVPDR_YOP_ShamanT1e1";
        internal const string ChaosStorm = "PVPDR_YOP_ShamanT2", ChaosStormE = "PVPDR_YOP_ShamanT2e1";
        internal const string Zukara = OmuContent.Zukara;

        /// <summary>The four basic Totems (Totemic Call's own entourage, the engine's Cards.BasicTotems): Searing, Stoneclaw,
        /// Wrath of Air, Healing.</summary>
        internal static readonly string[] BasicTotems = { "CS2_050", "CS2_051", "CS2_052", "NEW1_009" };
        /// <summary>Removed from Chaos Storm's results by patch 27.2.2 ("Neptulon is no longer generated").</summary>
        internal static readonly HashSet<string> ChaosStormExcluded = new HashSet<string>(StringComparer.Ordinal) { "GVG_042" };

        internal static readonly string[] Powers = { TotemicPower, FerociousFlurry, Stormcatcher };
        internal static readonly string[] Treasures = { FluctuatingTotem, TempestsFury, InvokeTheVoid, PayloadTotemSpecialist, ChaosStorm, Zukara };

        // ---- labelled approximations (config section "Fireheart"; none is documented) --------------------------------------
        /// <summary>What "you're Overloaded" means for Totemic Power: "either" (default: locked crystals this turn OR Overload
        /// owed for next turn, the engine's own rule for Likkim's "Overloaded Mana Crystals"), "locked" or "owed".</summary>
        internal static string OverloadedMeans = "either";
        /// <summary>Totemic Power's basic Totem prefers one you don't control (Totemic Call's rule); false = any of the four.</summary>
        internal static bool BasicTotemPrefersNew = true;
        /// <summary>Tempest's Fury's Lightning Bolt Overloads you like any other cast Lightning Bolt (true, the engine's cast
        /// rule, as Yogg-Saron's casts), or not (false).</summary>
        internal static bool TempestBoltOverloads = true;

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- Totemic Power (2): Summon a random basic Totem. If you're Overloaded, summon a non-basic Totem instead. ----
            r.Add(new ContentEntry
            {
                Id = TotemicPower, Kind = "HeroPower",
                Notes = "Final '...instead' version (18.6.1). Basic = Searing/Stoneclaw/Wrath of Air/Healing Totem (preferring one you don't control, config Fireheart.BasicTotemPrefersNew). Overloaded (config Fireheart.OverloadedMeans, default either locked crystals this turn or Overload owed) = a random collectible Standard Totem that is not basic, preferring one you don't control (wiki note); empty pool = a basic one. Needs a free board slot. Its own CardDef totem-spawn effect.",
                Configure = card =>
                {
                    EngineCards.SetOverload(card, 0);
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var pick = TotemFor(g, c);
                        if (pick != null) MozakiContent.SummonOne(g, c, pick, (IPlayable)s);
                    }) };
                }
            });

            // ---- Ferocious Flurry (2): Gain +1 Attack and Windfury this turn. -----------------------------------------------
            Support(r, FlurryE, card => { card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 1), new Effect(GameTag.WINDFURY, EffectOperator.ADD, 1)) { IsOneTurnEffect = true } }; });
            r.Add(new ContentEntry
            {
                Id = FerociousFlurry, Kind = "HeroPower", Requires = new[] { FlurryE },
                Notes = "Final text (25.0 only reworded it). The client enchantment Ferocious Flurry on the hero: +1 Attack and the engine's own hero Windfury (attack limit 2; attacks already made this turn still count; a hero that attacked once may attack once more), both removed at the end of the turn. With or without a weapon. Effect: retail lightning sparks on the hero (no CardDef effect).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        DuelsFx.SubSpell(g, s, DuelsFx.LightningSparks, new IEntity[] { c.Hero }, () =>
                        {
                            int before = HeroAttackLimit(c.Hero);
                            TaskRunner.Run(new AddEnchantmentTask(FlurryE, EntityType.HERO), g, c, (IPlayable)s, null);
                            // the enchantment writes WINDFURY straight into the hero's tags, which skips the engine's own
                            // attack-limit refresh (Hero.UpdateAttackReadinessAfterAttackLimitChange): run it, so a hero that
                            // already attacked once this turn may attack once more (and never more than twice)
                            RefreshHeroReadiness(c.Hero, before);
                        });
                    }) };
                }
            });

            // ---- Stormcatcher (Passive): You can't be Overloaded. ------------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = Stormcatcher, Kind = "HeroPower", PassiveHeroPower = true,
                Notes = "Its owner gains no Overload (owed) and gets no locked crystals while Stormcatcher is the current Hero Power (Engine\\DuelsOverload on the engine's own OVERLOAD_OWED/OVERLOAD_LOCKED). Cards keep their Overload keyword: 'after you play/whenever you Overload' triggers (Chaos Storm, Overload counters) still fire and OVERLOAD_THIS_GAME still counts. Replacement stops it at once; switching back works again (DuelsPassivePowers lifecycle). Never usable.",
                Configure = card =>
                {
                    EngineCards.SetOverload(card, 0);
                    EngineCards.AddPlayAvailability(card, (c, k) => false);
                }
            });

            // ---- Fluctuating Totem 1/4 Totem (2): Stealth for 1 turn. At the end of your turn, evolve adjacent minions. -------
            r.Add(new ContentEntry
            {
                Id = FluctuatingTotem, Kind = "Signature",
                Notes = "Final 2 Mana 1/4 (19.6). Stealth from its card tag, lost at the start of your next turn (the engine's own 'Stealth for 1 turn', TriggerLibrary.OneTurnStealth). End of each of your turns while it is on the board: each adjacent friendly minion becomes a random Standard minion costing (1) more than its card (the engine's own transform, enchantments cleared, as Evolve); none at that cost = unchanged. Effect: retail lightning sparks on the evolved minions.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new MultiTrigger(TriggerLibrary.OneTurnStealth, new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var totem = s as Minion;
                            if (totem == null || totem.Zone != c.BoardZone || totem.IsSilenced || MozakiContent.GameOver(g)) return;
                            EvolveAdjacent(g, c, totem);
                        })
                    }) };
                }
            });

            // ---- Tempest's Fury 2/3 weapon (5): After your hero attacks, cast Lightning Bolt on a random enemy character. ----
            r.Add(new ContentEntry
            {
                Id = TempestsFury, Kind = "Signature",
                Notes = "Final 5 Mana 2/3 (26.0). After each attack of its owner's hero while equipped (Windfury = two Bolts): a real Lightning Bolt (CORE_EX1_238) cast through the engine's own spell cast at a random living enemy character it may target (hero or minion; not Dormant, not 'can't be targeted by spells'), so Spell Damage applies. Nothing when the game is over or the enemy hero died (27.0 fix). The Bolt Overloads (1) like any cast Lightning Bolt (engine rule; config Fireheart.TempestBoltOverloads); Stormcatcher prevents it. A cast, not a play: no Chaos Storm or Zukara trigger.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) => CastBolt(g, c, s as IPlayable))
                    } };
                }
            });

            // ---- Invoke the Void (6): Summon two 7/7 Flamewreathed Faceless. Overload (4). ----------------------------------
            r.Add(new ContentEntry
            {
                Id = InvokeTheVoid, Kind = "Signature",
                Notes = "Final 6 Mana (25.2.2). Two real Flamewreathed Faceless (OG_024, 7/7) SUMMONED (not played: their own Overload (2) does not apply); board limit respected. The spell itself Overloads (4) through the engine's Overload (client data stores only the keyword flag; set to 4). A Zukara recast (a cast copy) summons two more and Overloads (4) again (engine cast rule). Effect: retail shadow hop spawn.",
                Configure = card =>
                {
                    EngineCards.SetOverload(card, 4);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                            DuelsFx.SubSpell(g, s, DuelsFx.ShadowHopSpawn, null, () => MozakiContent.SummonOne(g, c, Faceless, (IPlayable)s));
                    }) };
                }
            });

            // ---- Payload Totem Specialist 3/3 (4): Battlecry: Add @ non-basic Totem(s) to your hand. They cost (2) less. -----
            Support(r, SpecialistDiscount, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 2)) }; });
            r.Add(new ContentEntry
            {
                Id = PayloadTotemSpecialist, Kind = "Signature", Requires = new[] { SpecialistDiscount }, ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "non-basic Totems added",
                Notes = "Final 4 Mana 3/3 (22.2). @ random collectible Standard non-basic Totems (Totemic Power's pool; different ones while the pool allows), each with the client enchantment Specialist Discount (cost 2 less). Full hand: the rest are not added. Schedule 1/2/3 at 0/4/8 wins is the shared SoloStone APPROXIMATION (Rules.ImproveAtWins). Effect: retail earth spawn-to-hand.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        var left = NonBasicTotems();
                        if (left.Count == 0) return;
                        DuelsFx.SubSpell(g, s, DuelsFx.EarthSandSpawnToHand, null, () =>
                        {
                            for (int i = 0; i < n && !c.HandZone.IsFull; i++)
                            {
                                if (left.Count == 0) left = NonBasicTotems();
                                int k = TaskRunner.Next(g, left.Count);
                                var id = left[k].Id;
                                left.RemoveAt(k);
                                var added = MozakiContent.AddToHand(g, c, id, (IPlayable)s);
                                if (added != null) TaskRunner.Run(new AddEnchantmentTask(SpecialistDiscount, EntityType.TARGET), g, c, (IPlayable)s, added);
                            }
                        });
                    }) };
                }
            });

            // ---- Chaos Storm (2): After you play a card with Overload this turn, add an Overload card to your hand. ---------
            Support(r, ChaosStormE, card =>
            {
                card.Power = new Power { Trigger = new MultiTrigger(
                    new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var e = s as Enchantment;
                            var played = t as IPlayable;
                            if (e == null || played == null || played.Controller != c || MozakiContent.GameOver(g)) return;
                            if (e.Creator != null && played.Id == e.Creator.Id) return;   // not the Chaos Storm itself
                            if (!HasOverload(played) || c.HandZone.IsFull) return;
                            var pick = DuelsGenerationPool.Pick(g, OverloadCards());
                            if (pick == null) return;
                            var added = MozakiContent.AddToHand(g, c, pick.Id, c.Hero);
                            if (added != null) ChaosStormCards++;
                        })
                    },
                    new Trigger(TriggerType.TURN_END) { EitherTurn = true, SingleTask = RemoveEnchantmentTask.Task }) };
            });
            r.Add(new ContentEntry
            {
                Id = ChaosStorm, Kind = "Signature", Requires = new[] { ChaosStormE },
                Notes = "Final 2 Mana Nature (26.4.3). Puts the client player enchantment Chaos Storm on you until the end of the turn: after each card with Overload you PLAY from hand (minion, spell, weapon; Overload amount > 0; not cast or summoned copies), a random collectible Standard card with Overload (any class; Neptulon GVG_042 excluded, 27.2.2). Two Chaos Storms stack. Chaos Storm itself has no Overload. Still works with Stormcatcher (the cards keep their Overload). Effect: retail lightning sparks on your hero.",
                Configure = card =>
                {
                    EngineCards.SetOverload(card, 0);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        DuelsFx.SubSpell(g, s, DuelsFx.LightningSparks, new IEntity[] { c.Hero },
                            () => TaskRunner.Run(new AddEnchantmentTask(ChaosStormE, EntityType.CONTROLLER), g, c, (IPlayable)s, null));
                    }) };
                }
            });

            // Zukara the Wild: Omu's script (OmuContent), registered there once.
        }

        // ---- helpers --------------------------------------------------------------------------------------------------

        internal static int ChaosStormCards, BoltsCast, Evolved;

        /// <summary>"You're Overloaded" (config OverloadedMeans).</summary>
        internal static bool IsOverloaded(Controller c)
        {
            if (c == null) return false;
            switch (OverloadedMeans)
            {
                case "locked": return c.OverloadLocked > 0;
                case "owed": return c.OverloadOwed > 0;
                default: return c.OverloadLocked > 0 || c.OverloadOwed > 0;
            }
        }

        /// <summary>A card with a real Overload amount (entity or card).</summary>
        internal static bool HasOverload(IPlayable p)
        {
            return p != null && p.Card.HasOverload && p.Card.Overload > 0;
        }

        /// <summary>Collectible Standard Totems that are not one of the four basic Totems.</summary>
        internal static List<Card> NonBasicTotems()
        {
            return DuelsGenerationPool.Query(CardType.MINION, -1, Race.TOTEM, k => !BasicTotems.Contains(k.Id));
        }

        /// <summary>Collectible Standard cards with Overload (Chaos Storm), minus Neptulon.</summary>
        internal static List<Card> OverloadCards()
        {
            return DuelsGenerationPool.All().Where(k => k.HasOverload && k.Overload > 0 && !ChaosStormExcluded.Contains(k.Id)
                && (k.Type == CardType.MINION || k.Type == CardType.SPELL || k.Type == CardType.WEAPON)).ToList();
        }

        /// <summary>Totemic Power's Totem: non-basic when Overloaded (one you don't control if possible), else basic.</summary>
        internal static string TotemFor(Game g, Controller c)
        {
            var mine = new HashSet<string>(c.BoardZone.Select(m => m.Card.Id), StringComparer.Ordinal);
            if (IsOverloaded(c))
            {
                var pool = NonBasicTotems();
                if (pool.Count > 0)
                {
                    var fresh = pool.Where(k => !mine.Contains(k.Id)).ToList();
                    var pick = DuelsGenerationPool.Pick(g, fresh.Count > 0 ? fresh : pool);
                    LastTotemWasBasic = false;
                    return pick.Id;
                }
            }
            var basics = BasicTotems.Where(EngineCards.Has).ToList();
            if (BasicTotemPrefersNew)
            {
                var freshBasic = basics.Where(id => !mine.Contains(id)).ToList();
                if (freshBasic.Count > 0) basics = freshBasic;
            }
            LastTotemWasBasic = true;
            return basics.Count == 0 ? null : basics[TaskRunner.Next(g, basics.Count)];
        }

        internal static bool LastTotemWasBasic;

        /// <summary>Fluctuating Totem: the adjacent minions become random Standard minions costing (1) more (engine transform).</summary>
        internal static void EvolveAdjacent(Game g, Controller c, Minion totem)
        {
            var adjacent = totem.GetAdjacentMinions().Where(m => m != null && !m.IsDead && !m.ToBeDestroyed).ToList();
            var plan = new List<KeyValuePair<Minion, Card>>();
            foreach (var m in adjacent)
            {
                var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Minions(m.Card.Cost + 1));
                if (pick != null) plan.Add(new KeyValuePair<Minion, Card>(m, pick));
            }
            if (plan.Count == 0) return;
            DuelsFx.SubSpell(g, totem, DuelsFx.LightningSparks, plan.Select(kv => (IEntity)kv.Key), () =>
            {
                foreach (var kv in plan)
                {
                    Generic.ChangeEntityBlock(c, kv.Key, kv.Value, true);
                    Evolved++;
                }
            });
        }

        /// <summary>Tempest's Fury: a real Lightning Bolt cast at a random enemy character.</summary>
        internal static void CastBolt(Game g, Controller c, IPlayable weapon)
        {
            if (weapon == null || MozakiContent.GameOver(g)) return;
            var enemy = c.Opponent;
            if (enemy.Hero == null || enemy.Hero.IsDead || enemy.Hero.ToBeDestroyed) return;
            var targets = new List<ICharacter>();
            if (!enemy.Hero.CantBeTargetedBySpells) targets.Add(enemy.Hero);
            targets.AddRange(enemy.BoardZone.Where(m => m != null && !m.IsDead && !m.ToBeDestroyed && !m.Untouchable && !m.CantBeTargetedBySpells));
            if (targets.Count == 0) return;
            var target = targets[TaskRunner.Next(g, targets.Count)];
            var bolt = TaskRunner.Create(c, LightningBolt) as Spell;
            if (bolt == null) return;
            bolt[GameTag.CREATOR] = weapon.Id;
            if (!TempestBoltOverloads) DuelsOverload.SuppressBegin();
            try
            {
                g.TaskQueue.StartEvent();
                Generic.CastSpell.Invoke(c, g, bolt, target, 0);
                g.DeathProcessingAndAuraUpdate();
                g.TaskQueue.EndEvent();
            }
            finally { if (!TempestBoltOverloads) DuelsOverload.SuppressEnd(); }
            BoltsCast++;
            LastBoltTarget = target.Id;
        }

        internal static int LastBoltTarget;

        private static System.Reflection.PropertyInfo attackLimit;
        private static System.Reflection.MethodInfo updateReadiness;
        private const System.Reflection.BindingFlags AnyInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        /// <summary>The engine's hero attack limit (Hero.AttackLimit, internal): 1, 2 with Windfury, 4 Mega-Windfury.</summary>
        internal static int HeroAttackLimit(Hero hero)
        {
            if (attackLimit == null) attackLimit = typeof(Hero).GetProperty("AttackLimit", AnyInstance);
            return hero == null ? 1 : (int)attackLimit.GetValue(hero, null);
        }

        /// <summary>The engine's own readiness rule after an attack-limit change (Hero.UpdateAttackReadinessAfterAttackLimitChange,
        /// internal): exhausted exactly when the attacks made this turn reach the new limit.</summary>
        internal static void RefreshHeroReadiness(Hero hero, int previousLimit)
        {
            if (hero == null) return;
            if (updateReadiness == null) updateReadiness = typeof(Hero).GetMethod("UpdateAttackReadinessAfterAttackLimitChange", AnyInstance);
            updateReadiness.Invoke(hero, new object[] { previousLimit });
        }
    }
}
