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
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Mindrender Illucia (Priest), final-season Duels hero (guest hero 122). Card ids, costs and texts are the client's
    /// own (data\duels-catalog.json); every token and enchantment is a Duels client card already in the catalog.
    /// Droplet of Insanity is a SOLOSTONE-CUSTOM REDESIGN approved by the user (not Blizzard's card): "Spellburst: Steal 2
    /// random cards from your opponent's deck. They cost (3) less." It replaces the original Corrupt effect; Corrupt itself
    /// is not touched anywhere.
    /// </summary>
    internal static class IlluciaContent
    {
        internal const string Hero = "PVPDR_Hero_Illucia";
        // Hero Powers
        internal const string ShadowMend = "PVPDR_SCH_Priestp1";
        internal const string MindTether = "PVPDR_DMF_Priestp1";
        internal const string CallOfMadness = "PVPDR_YOP_PriestP1", Voidfiend = "PVPDR_YOP_PriestP1m1", VoidDrink = "PVPDR_YOP_PriestP1m1e";
        // Signature Treasures
        internal const string FracturedSpirits = "PVPDR_SCH_Priestt1";
        internal const string DropletOfInsanity = "PVPDR_DMF_Priestt2";
        internal const string ScionOfTheDeep = "PVPDR_DMF_Priestt1";
        internal const string ShadowWordVoid = "PVPDR_YOP_PriestT1";
        internal const string HeraldOfTheScaledOnes = "PVPDR_YOP_PriestT2", HeraldE = "PVPDR_YOP_PriestT2e1";
        internal const string JorasThuldoom = "PVPDR_YOP_LocPriT1";

        internal static readonly string[] Powers = { ShadowMend, MindTether, CallOfMadness };
        internal static readonly string[] Treasures = { FracturedSpirits, DropletOfInsanity, ScionOfTheDeep, ShadowWordVoid, HeraldOfTheScaledOnes, JorasThuldoom };

        /// <summary>The custom text the client shows for Droplet of Insanity (Plugin.DuelsCardText), exactly as specified.</summary>
        internal const string DropletText = "<b>Spellburst</b>: Steal 2 random cards from your opponent's deck. They cost (3) less.";
        internal const int DropletSteals = 2, DropletDiscount = 3;
        internal const GameTag Corrupt = (GameTag)1524;   // client CORRUPT keyword: dropped from the SoloStone Droplet only

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        private static readonly Dictionary<PlayReq, int> AnyTarget = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } };
        private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });

            // ---- tokens and enchantments --------------------------------------------------------------------------------
            Support(r, VoidDrink, card => { card.Power = new Power { Enchant = new Enchant(Fx("Health_N", 1)) }; });
            // Voidfiend 0/2: At the end of your turn, steal 1 Health from the enemy hero (1 damage to it, +1 Health here).
            Support(r, Voidfiend, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) => StealHealth(g, c, s as Minion))
                } };
            }, VoidDrink);
            Support(r, HeraldE, card => { card.Power = new Power { Enchant = new Enchant(Fx("ReduceCost", 2)) }; });

            // ---- Hero Powers --------------------------------------------------------------------------------------------

            // Shadow Mend (2): Restore #2 Health to a character. If it's still damaged, draw a card.
            r.Add(new ContentEntry
            {
                Id = ShadowMend, Kind = "HeroPower",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, AnyTarget);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var target = t as ICharacter;
                        if (target == null) return;
                        TaskRunner.Run(new HealTask(2, EntityType.TARGET), g, c, s, t);
                        if (!target.IsDead && target.Damage > 0) TaskRunner.Run(new DrawTask(), g, c, s, null);
                    }) };
                }
            });

            // Mind Tether (1): Passive. After you cast a spell, deal 1 damage to the enemy hero.
            r.Add(new ContentEntry
            {
                Id = MindTether, Kind = "HeroPower", PassiveHeroPower = true,
                Notes = "Passive: never usable; its trigger is switched on at the start of each match (the engine only does that for its own passive powers).",
                Configure = card =>
                {
                    EngineCards.AddPlayAvailability(card, (c, k) => false);
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!DuelsPassivePowers.IsLive(s)) return;   // 0.12: replaced power does nothing
                            var spell = t as Spell;
                            if (spell == null || spell.Controller != c || MozakiContent.GameOver(g)) return;
                            TaskRunner.Run(new DamageTask(1, EntityType.OP_HERO), g, c, s, null);
                        })
                    } };
                }
            });

            // Call of Madness (2): Summon a 0/2 Voidfiend. It steals 1 Health from the enemy hero every turn.
            r.Add(new ContentEntry
            {
                Id = CallOfMadness, Kind = "HeroPower", Requires = new[] { Voidfiend },
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                    // Presentation (0.10): no play effect in its client CardDef: a shadow spirit spawn (DuelsFx).
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowSpiritSpawn, null, () => TaskRunner.Run(new SummonTask(Voidfiend), g, c, s, null))) };
                }
            });

            // ---- Signature Treasures ------------------------------------------------------------------------------------

            // Fractured Spirits (6): Summon 2 copies of a minion, then Silence it.
            r.Add(new ContentEntry
            {
                Id = FracturedSpirits, Kind = "Signature",
                Notes = "Any minion can be chosen (the text says 'a minion'; the original target rule is server data). The copies keep its current state and are summoned for the caster.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, MinionTarget);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var target = t as Minion;
                        if (target == null) return;
                        TaskRunner.Run(new CopyTask(EntityType.TARGET, Zone.PLAY, 2), g, c, s, target);
                        if (target.Zone == target.Controller.BoardZone) TaskRunner.Run(new SilenceTask(EntityType.TARGET), g, c, s, target);
                    }) };
                }
            });

            // Droplet of Insanity 3/4 (3) - SOLOSTONE CUSTOM: Spellburst: Steal 2 random cards from your opponent's deck.
            // They cost (3) less.
            r.Add(new ContentEntry
            {
                Id = DropletOfInsanity, Kind = "Signature",
                Notes = "SOLOSTONE-CUSTOM redesign (not Blizzard's card): Spellburst: Steal 2 random cards from your opponent's deck. They cost (3) less. The real cards leave that deck (no copies); a full hand burns them.",
                Configure = card =>
                {
                    card.Tags.Remove(Corrupt);
                    card.Power = new Power { Trigger = DuelsSpellburst.Create((g, c, self, spell) => StealCards(g, c, self, DropletSteals, DropletDiscount)) };
                }
            });

            // Scion of the Deep 1/3 (1): The third spell you cast each turn costs Health instead of Mana.
            r.Add(new ContentEntry
            {
                Id = ScionOfTheDeep, Kind = "Signature",
                Notes = "'Cast' counts the spells its owner played this turn (CardsPlayedThisTurn); while exactly two were played, spells in hand cost Health. Only while it is on the board and not silenced.",
                Configure = card =>
                {
                    card.Power = new Power { Aura = new SabberStoneCore.Auras.Aura(SabberStoneCore.Auras.AuraType.HAND, new Effect(GameTag.CARD_COSTS_HEALTH, EffectOperator.SET, 1))
                    {
                        Restless = true,
                        Condition = new SelfCondition(p => p is Spell && SpellsThisTurn(p.Controller) == 2)
                    } };
                }
            });

            // Shadow Word: Void (4): Destroy a minion and summon 0/2 Voidfiends equal to half its Health, rounded up.
            r.Add(new ContentEntry
            {
                Id = ShadowWordVoid, Kind = "Signature", Requires = new[] { Voidfiend },
                Notes = "'Its Health' = the minion's current Health when the spell resolves.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, MinionTarget);
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var target = t as Minion;
                        if (target == null) return;
                        int fiends = (Math.Max(0, target.Health) + 1) / 2;
                        // Presentation (0.10): no play effect in its client CardDef: shadow impact on the target, then
                        // shadow spirit spawns for the Voidfiends (DuelsFx).
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowBuffImpact, new IEntity[] { target }, () => target.Destroy());
                        g.DeathProcessingAndAuraUpdate();
                        DuelsFx.SubSpell(g, s, DuelsFx.ShadowSpiritSpawn, null, () =>
                        {
                            for (int i = 0; i < fiends && !c.BoardZone.IsFull; i++) MozakiContent.SummonOne(g, c, Voidfiend, (IPlayable)s);
                        });
                    }) };
                }
            });

            // Herald of the Scaled Ones 4/5 (4): Taunt. Battlecry: Add @ Dragon(s) to your hand. They cost (2) less.
            // (Improves during run.)
            r.Add(new ContentEntry
            {
                Id = HeraldOfTheScaledOnes, Kind = "Signature", Requires = new[] { HeraldE },
                ImprovesDuringRun = true, Upgrade = SoloStoneMods.Duels.Core.DuelsTreasureUpgradeService.Ladder(1), UpgradeMeaning = "Dragons added",
                Notes = "Random Dragons: collectible Dragon minions of any class in the match format.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Max(1, ((IPlayable)s)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        var pool = Dragons(g);
                        for (int i = 0; i < n && pool.Count > 0 && !c.HandZone.IsFull; i++)
                        {
                            var added = MozakiContent.AddToHand(g, c, pool[TaskRunner.Next(g, pool.Count)].Id, (IPlayable)s);
                            if (added != null) TaskRunner.Run(new AddEnchantmentTask(HeraldE, EntityType.TARGET), g, c, (IPlayable)s, added);
                        }
                    }) };
                }
            });

            // Joras Thuldoom 4/4 Rush (4): Whenever your Health changes on your turn, summon a copy of this minion.
            r.Add(new ContentEntry
            {
                Id = JorasThuldoom, Kind = "Signature",
                Notes = "Health changes = your hero takes damage or is healed (Armor alone does not change Health). Each Joras copies itself, as each copy has the same text.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TAKE_DAMAGE) { TriggerSource = TriggerSource.HERO, SingleTask = new CustomTask((g, c, s, t, stack) => JorasCopy(g, c, s as Minion, null)) },
                        new Trigger(TriggerType.HEAL) { SingleTask = new CustomTask((g, c, s, t, stack) => JorasCopy(g, c, s as Minion, t ?? TaskRunner.EventTarget(g) as IPlayable)) }) };
                }
            });
        }

        // ---- effects ---------------------------------------------------------------------------------------------------

        private static void StealHealth(Game g, Controller c, Minion fiend)
        {
            if (fiend == null || fiend.Zone != c.BoardZone || fiend.IsSilenced || MozakiContent.GameOver(g)) return;
            // Presentation (0.11): the retail shadow drain missile, Source = the hero losing Health, Target = the Voidfiend
            // (same shape as the Necrolyte drain in the user's logs). Not Lifesteal: the hero takes 1, the Voidfiend gets
            // +1 Health (Void Drink); the controlling hero is not healed.
            var enemy = c.Opponent.Hero;
            DuelsFx.SubSpell(g, enemy, DuelsFx.ShadowDrain, new IEntity[] { fiend }, () =>
            {
                int before = enemy.Health + enemy.Armor;
                TaskRunner.Run(new DamageTask(1, EntityType.OP_HERO), g, c, fiend, null);
                bool stolen = enemy.Health + enemy.Armor < before;   // an Immune hero loses nothing: nothing is stolen
                if (stolen && fiend.Zone == c.BoardZone && !fiend.IsDead) TaskRunner.Run(new AddEnchantmentTask(VoidDrink, EntityType.SOURCE), g, c, fiend, null);
            });
        }

        /// <summary>Droplet of Insanity (SoloStone custom): up to `count` random REAL cards leave the opponent's deck for the
        /// thief's hand (same entities, new owner); each one that reaches the hand costs `discount` less (never below 0,
        /// as a normal permanent cost modifier on that entity). With a full hand a stolen card burns, as an overdraw does.
        /// Returns the cards that reached the hand.</summary>
        internal static List<IPlayable> StealCards(Game g, Controller thief, IPlayable source, int count, int discount)
        {
            var got = new List<IPlayable>();
            var deck = thief.Opponent.DeckZone;
            for (int i = 0; i < count && deck.Count > 0; i++)
            {
                var pick = deck[TaskRunner.Next(g, deck.Count)];
                if (DuelsCardMoves.StealFromDeck(g, thief, pick, source) && pick.Zone == thief.HandZone)
                {
                    int before = pick.Cost;
                    CostRules.AddModifier((Playable)pick, EffectOperator.SUB, discount);
                    // a permanent modifier writes no history row by itself: tell the client the new cost (green cost)
                    if (g.History && pick.Cost != before) g.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.TagChange(pick.Id, GameTag.COST, pick.Cost));
                    got.Add(pick);
                }
            }
            return got;
        }

        internal static int SpellsThisTurn(Controller c)
        {
            return c == null ? 0 : c.CardsPlayedThisTurn.Count(k => k.Type == CardType.SPELL);
        }

        private static void JorasCopy(Game g, Controller c, Minion joras, IPlayable healed)
        {
            if (joras == null || joras.Zone != c.BoardZone || joras.IsSilenced || g.CurrentPlayer != c || c.BoardZone.IsFull || MozakiContent.GameOver(g)) return;
            if (healed != null && healed != c.Hero) return;
            TaskRunner.Run(new CopyTask(EntityType.SOURCE, Zone.PLAY), g, c, joras, null);
        }

        internal static List<Card> Dragons(Game g)
        {
            return MozakiContent.FormatPool(g).Where(k => k.Type == CardType.MINION && k.IsRace(Race.DRAGON)).OrderBy(k => k.Id, StringComparer.Ordinal).ToList();
        }
    }
}
