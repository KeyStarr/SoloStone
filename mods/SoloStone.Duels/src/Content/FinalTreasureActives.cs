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
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Content
{
    using Card = SabberStoneCore.Model.Card;
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Weapon = SabberStoneCore.Model.Entities.Weapon;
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
    using Aura = SabberStoneCore.Auras.Aura;
    using ICharacter = SabberStoneCore.Model.Entities.ICharacter;
    using MultiTrigger = SabberStoneCore.Triggers.MultiTrigger;
    using AuraType = SabberStoneCore.Auras.AuraType;

    /// <summary>0.20: final-season Active Treasures, second part (weapons, minions, upgrade chains, Quel'Delar). See
    /// FinalTreasures for the conventions.</summary>
    internal static class FinalTreasureActives
    {
        internal const string BladeOfQuelDelar = QuelDelar.Blade, HiltOfQuelDelar = QuelDelar.Hilt, QuelDelarSword = QuelDelar.Sword, HiltBuff = "LOOTA_842be";
        internal const string LoyalHenchman = "PVPDR_SCH_Active50", Scheming = "PVPDR_SCH_Active50e";
        internal const string Jaws = "PVPDR_SCH_Active59", ExtraTeeth = "PVPDR_SCH_Active59e";
        internal const string Exorcisor = "PVPDR_SCH_Active42";
        internal const string Hyperblaster = "PVPDR_SCH_Active51";
        internal const string PhaorisBlade = "PVPDR_SCH_Active20", PhaorisFury = "PVPDR_SCH_Active20e1";
        internal const string GreedyPickaxe = "PVPDR_SCH_Active27";
        internal const string ArchmageStaff = "PVPDR_SCH_Active10";
        internal const string TinyThimble = "PVPDR_RLK_Active01", RegularThimble = "PVPDR_RLK_Active01a";
        internal const string BeastlyBeauty = "PVPDR_SCH_Active29", BeautifulBeast = "PVPDR_SCH_Active29m1";
        internal const string DetectiveHolmes = "PVPDR_SCH_Active34";
        internal const string PartyPortal = "PVPDR_SCH_Active08";
        internal const string GrimmerPatron = "DALA_705";
        internal const string WaxRager = "LOOTA_840";
        internal const string GnomishArmyKnife = "DALA_702";
        internal const string BookOfTheDead = "PVPDR_SCH_Active54";
        internal const string Crusty = "PVPDR_SCH_Active52", OmNomNom = "PVPDR_SCH_Active52e";
        internal const string BananaSplit = "PVPDR_SCH_Active23", GlowingGreen = "PVPDR_SCH_Active23e1";
        internal const string CanopicJars = "PVPDR_SCH_Active19", CanopicJarsE = "PVPDR_SCH_Active19e1";
        internal const string CoinPouch = "PVPDR_SCH_Active31", SackOfCoins = "PVPDR_SCH_Active31s1", HeftySack = "PVPDR_SCH_Active31s2";
        internal const string OldMilitiaHorn = "PVPDR_SCH_Active35", MilitiaHorn = "PVPDR_SCH_Active35s1", VeteransHorn = "PVPDR_SCH_Active35s2";
        internal const string SurlyMob = "PVPDR_SCH_Active39", AngryMob = "PVPDR_SCH_Active39s1", CrazedMob = "PVPDR_SCH_Active39s2";
        internal const string CreepyCurio = "PVPDR_SCH_Active28", HauntedCurio = "PVPDR_SCH_Active28s1", CursedCurio = "PVPDR_SCH_Active28s2";
        internal static readonly string[] Ghosts = { "PVPDR_SCH_Active28m1", "PVPDR_SCH_Active28m2", "PVPDR_SCH_Active28m3" };
        internal const string GoldenKobold = "LOOT_998k";
        internal const string PuzzleBox = "PVPDR_SCH_Active02";

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }
        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t)); }
        private static void Run(ISimpleTask task, Game g, Controller c, IEntity s, IPlayable t) { TaskRunner.Run(task, g, c, s, t); }
        private static void Target(Card card, params PlayReq[] reqs)
        {
            var d = new Dictionary<PlayReq, int>();
            foreach (var r in reqs) d[r] = 0;
            EngineCards.SetPlayRequirements(card, d);
        }

        /// <summary>"Start of Game: Draw this." - the engine resolves Start of Game for deck cards (StartOfGameRules.Capture).</summary>
        private static void DrawAtStartOfGame(Card card)
        {
            if (SabberStoneCore.Actions.StartOfGameRules.HasEffect(card)) return;
            SabberStoneCore.Actions.StartOfGameRules.Declare(card, src =>
            {
                var c = src.Controller;
                if (src.Zone == c.DeckZone) SabberStoneCore.Actions.Generic.Draw(c, src);
            });
        }

        private static Minion RandomMinionOfCost(Game g, Controller c, int cost, IEntity source)
        {
            var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Minions(cost));
            return pick == null ? null : FinalTreasures.Summon(c, pick.Id, source);
        }

        /// <summary>The character being attacked: the engine marks it DEFENDING for the whole attack (with or without
        /// history - Game.ProposedDefender is only kept when history is recorded).</summary>
        internal static ICharacter Defender(Game g)
        {
            foreach (var c in new[] { g.Player1, g.Player2 })
                foreach (var ch in c.BoardZone.Cast<ICharacter>().Concat(new ICharacter[] { c.Hero }))
                {
                    int v; if (ch != null && ch.NativeTags.TryGetValue(GameTag.DEFENDING, out v) && v > 0) return ch;
                }
            return null;
        }

        /// <summary>ATTACK remembers the defender on the source (TAG_SCRIPT_DATA_ENT_2, an entity id), AFTER_ATTACK acts on it.</summary>
        private static Trigger AttackThen(TriggerSource src, Action<Game, Controller, IEntity, ICharacter> after)
        {
            var mark = new Trigger(TriggerType.ATTACK) { TriggerSource = src, SingleTask = Do((g, c, s, t) =>
            {
                var d = Defender(g); s[GameTag.TAG_SCRIPT_DATA_ENT_2] = d == null ? 0 : d.Id;
            }) };
            var act = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = src, SingleTask = Do((g, c, s, t) =>
            {
                int id = s[GameTag.TAG_SCRIPT_DATA_ENT_2]; s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 0;
                IPlayable d; if (id == 0 || !g.IdEntityDic.TryGetValue(id, out d)) return;
                after(g, c, s, d as ICharacter);
            }) };
            return new MultiTrigger(mark, act);
        }

        private static bool Killed(ICharacter d) { return d != null && (d.IsDead || d.ToBeDestroyed || d.Health <= 0); }

        internal static void Add(ContentRegistry r)
        {
            // ---- Quel'Delar -------------------------------------------------------------------------------------------
            FinalTreasures.Active(r, BladeOfQuelDelar, card => { }, "2/2 weapon without text; with the Hilt it is forged into Quel'Delar between matches (QuelDelar.Assemble).");
            FinalTreasures.Buff(r, HiltBuff, Fx("Attack_N", 3), Fx("Health_N", 3));
            FinalTreasures.Active(r, HiltOfQuelDelar, card =>
            {
                Target(card, PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
                card.Power = new Power { PowerTask = new AddEnchantmentTask(HiltBuff, EntityType.TARGET) };
            }, "Give a minion +3/+3 (client 'Armed?'); with the Blade it is forged into Quel'Delar between matches.", HiltBuff);
            FinalTreasures.Support(r, QuelDelarSword, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO,
                    SingleTask = new DamageTask(4, EntityType.ENEMIES) } };
                DrawAtStartOfGame(card);
            });

            // Loyal Henchman (2) 1/1 Start of Game: Draw this. Taunt. Each turn this is in your hand, gain +1/+1.
            FinalTreasures.Buff(r, Scheming, Fx("Attack_N", 1), Fx("Health_N", 1));
            FinalTreasures.Active(r, LoyalHenchman, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new AddEnchantmentTask(Scheming, EntityType.SOURCE) } };
                DrawAtStartOfGame(card);
            }, "'Each turn' = the start of each of your turns while it is in your hand (client 'Scheming').", Scheming);

            // ---- weapons ----------------------------------------------------------------------------------------------
            FinalTreasures.Buff(r, ExtraTeeth, Fx("Attack_N", 2));
            FinalTreasures.Active(r, Jaws, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.DEATH) { TriggerSource = TriggerSource.ALL_MINIONS,
                    SingleTask = Do((g, c, s, t) => { if (t != null && (t.HasDeathrattle || t.Card[GameTag.DEATHRATTLE] > 0)) Run(new AddEnchantmentTask(ExtraTeeth, EntityType.SOURCE), g, c, s, null); }) } };
            }, "Any minion (either side) with Deathrattle.", ExtraTeeth);

            FinalTreasures.Active(r, Exorcisor, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.ATTACK) { TriggerSource = TriggerSource.HERO,
                    SingleTask = Do((g, c, s, t) =>
                    {
                        var defender = Defender(g) as Minion;
                        if (defender != null && c.Hero.Weapon == s) Run(new SilenceTask(EntityType.TARGET), g, c, s, defender);
                    }) } };
            }, "The defender is silenced when the attack starts (before damage).");

            FinalTreasures.Active(r, Hyperblaster, card =>
            {
                card.Power = new Power { Aura = new Aura(AuraType.HERO, new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.SET, 1)) };
            }, "Poisonous from the card's own tag; the hero gets IMMUNE_WHILE_ATTACKING while the weapon is equipped.");

            FinalTreasures.Buff(r, PhaorisFury, Fx("Attack_N", 2), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1));   // weapons: +1 Durability
            FinalTreasures.Active(r, PhaorisBlade, card =>
            {
                card.Power = new Power { Trigger = AttackThen(TriggerSource.HERO, (g, c, s, d) =>
                {
                    if (d is Minion && Killed(d) && c.Hero.Weapon == s) Run(new AddEnchantmentTask(PhaorisFury, EntityType.SOURCE), g, c, s, null);
                }) };
            }, null, PhaorisFury);

            FinalTreasures.Active(r, GreedyPickaxe, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO, SingleTask = new ManaCrystalEmptyTask(1) } };
            }, null);

            FinalTreasures.Active(r, ArchmageStaff, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = Do((g, c, s, t) =>
                    FinalTreasures.AddToHand(c, DuelsGenerationPool.Pick(g, DuelsGenerationPool.Spells(x => x.Class == CardClass.MAGE)), s)) } };
            }, "Random Mage spell from the Duels generation pool.");

            // ---- minions ------------------------------------------------------------------------------------------------
            FinalTreasures.Support(r, RegularThimble, card =>
            {
                card.Power = new Power { Trigger = AttackThen(TriggerSource.SELF, (g, c, s, d) =>
                {
                    var me = s as Minion;
                    if (me == null || me.IsDead || me.Health <= 0 || !(d is Minion) || !Killed(d)) return;
                    me.AttackDamage += 2; me.BaseHealth += 2;
                }) };
            });
            FinalTreasures.Active(r, TinyThimble, card =>
            {
                card.Power = new Power { DeathrattleTask = new AddCardTo(RegularThimble, EntityType.HAND) };
            }, "Regular-Size Thimble grows +2/+2 (base stats) after it attacks and kills a minion and survives.", RegularThimble);

            FinalTreasures.Token(r, BeautifulBeast);
            FinalTreasures.Active(r, BeastlyBeauty, card =>
            {
                card.Power = new Power { Trigger = AttackThen(TriggerSource.SELF, (g, c, s, d) =>
                {
                    var me = s as Minion;
                    if (me != null && !me.IsDead && !me.ToBeDestroyed && me.Health > 0 && d is Minion) Run(new TransformTask(BeautifulBeast, EntityType.SOURCE), g, c, s, null);
                }) };
            }, null, BeautifulBeast);

            FinalTreasures.Active(r, DetectiveHolmes, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.DRAW) { TriggerSource = TriggerSource.ENEMY,
                    SingleTask = Do((g, c, s, t) => { if (t != null) FinalTreasures.AddToHand(c, t.Card, s); }) } };
            }, "A new card of the drawn card's id.");

            FinalTreasures.Active(r, PartyPortal, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.CAST_SPELL) { TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = Do((g, c, s, t) => { if (t is Spell) RandomMinionOfCost(g, c, Math.Min(10, Math.Max(0, t.Cost)), s); }) } };
            }, "Same Cost = the Cost the spell was cast for; random minion from the Duels generation pool.");

            FinalTreasures.Active(r, GrimmerPatron, card =>
            {
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new SummonCopyTask(EntityType.SOURCE) } };
            }, null);

            FinalTreasures.Active(r, WaxRager, card =>
            {
                card.Power = new Power { DeathrattleTask = new SummonTask(WaxRager) };
            }, "A new Wax Rager (5/1) is summoned.");

            FinalTreasures.Active(r, Crusty, card =>
            {
                Target(card, PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_MINION_TARGET);
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var m = t as Minion; var me = s as Minion;
                    if (m == null || me == null) return;
                    int atk = m.AttackDamage, hp = m.Health;
                    Run(new DestroyTask(EntityType.TARGET), g, c, s, m);
                    me.AttackDamage += atk; me.BaseHealth += hp;
                }) };
            }, "Gains the target's current Attack and Health (base stats).");

            // ---- spells ----------------------------------------------------------------------------------------------------
            FinalTreasures.Active(r, GnomishArmyKnife, card =>
            {
                Target(card, PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var m = t as Minion; if (m == null) return;
                    m[GameTag.CHARGE] = 1; m[GameTag.WINDFURY] = 1; m.HasDivineShield = true; m[GameTag.LIFESTEAL] = 1;
                    m.Poisonous = true; m[GameTag.TAUNT] = 1; m[GameTag.STEALTH] = 1;
                }) };
            }, "Keywords set on the minion (no client enchantment card exists for it).");

            FinalTreasures.Active(r, BookOfTheDead, card =>
            {
                card.Power = new Power
                {
                    PowerTask = new DamageTask(7, EntityType.ENEMIES, true),
                    Aura = new SabberStoneCore.Auras.AdaptiveCostEffect(p => DeadMinions(p.Game))
                };
            }, "Minions that died this game = minions in both graveyards (engine adaptive cost).");

            FinalTreasures.Buff(r, GlowingGreen, Fx("Attack_N", 2), Fx("Health_N", 2));
            FinalTreasures.Active(r, BananaSplit, card =>
            {
                Target(card, PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
                card.Power = new Power { PowerTask = StateTaskList.Chain(new AddEnchantmentTask(GlowingGreen, EntityType.TARGET),
                    new SummonCopyTask(EntityType.TARGET), new SummonCopyTask(EntityType.TARGET)) };
            }, "Copies are summoned after the buff (they keep it).", GlowingGreen);

            FinalTreasures.Support(r, CanopicJarsE, card =>
            {
                card.Power = new Power { DeathrattleTask = Do((g, c, s, t) =>
                {
                    var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => x.Rarity == Rarity.LEGENDARY));
                    if (pick != null) FinalTreasures.Summon(c, pick.Id, s);
                }) };
            });
            FinalTreasures.Active(r, CanopicJars, card =>
            {
                card.Power = new Power { PowerTask = new AddEnchantmentTask(CanopicJarsE, EntityType.MINIONS) };
            }, "Random Legendary minion from the Duels generation pool.", CanopicJarsE);

            // upgrade chains: each step summons/buffs/destroys, then shuffles the next step into the deck
            FinalTreasures.Support(r, HeftySack, card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
            { foreach (var cost in new[] { 3, 6, 9 }) RandomMinionOfCost(g, c, cost, s); }) }; });
            FinalTreasures.Support(r, SackOfCoins, card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
            { RandomMinionOfCost(g, c, 6, s); FinalTreasures.ShuffleIn(c, s, HeftySack); }) }; });
            FinalTreasures.Active(r, CoinPouch, card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
            { RandomMinionOfCost(g, c, 3, s); FinalTreasures.ShuffleIn(c, s, SackOfCoins); }) }; }, "Random minions of that Cost from the Duels generation pool.", SackOfCoins, HeftySack);

            var horns = new[] { new[] { OldMilitiaHorn, "PVPDR_SCH_Active35e1", MilitiaHorn }, new[] { MilitiaHorn, "PVPDR_SCH_Active35e2", VeteransHorn }, new[] { VeteransHorn, "PVPDR_SCH_Active35e3", null } };
            FinalTreasures.Buff(r, "PVPDR_SCH_Active35e1", Fx("Attack_N", 1), Fx("Health_N", 1), new Effect(GameTag.TAUNT, EffectOperator.SET, 1));
            FinalTreasures.Buff(r, "PVPDR_SCH_Active35e2", Fx("Attack_N", 2), Fx("Health_N", 2), new Effect(GameTag.TAUNT, EffectOperator.SET, 1));
            FinalTreasures.Buff(r, "PVPDR_SCH_Active35e3", Fx("Attack_N", 4), Fx("Health_N", 4), new Effect(GameTag.TAUNT, EffectOperator.SET, 1), new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1));
            foreach (var h in horns)
            {
                string ench = h[1], next = h[2];
                Action<Card> cfg = card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    Run(new AddEnchantmentTask(ench, EntityType.MINIONS), g, c, s, null);
                    if (next != null) FinalTreasures.ShuffleIn(c, s, next);
                }) }; };
                if (h[0] == OldMilitiaHorn) FinalTreasures.Active(r, OldMilitiaHorn, cfg, null, "PVPDR_SCH_Active35e1", "PVPDR_SCH_Active35e2", "PVPDR_SCH_Active35e3", MilitiaHorn, VeteransHorn);
                else FinalTreasures.Support(r, h[0], cfg);
            }

            FinalTreasures.Support(r, CrazedMob, card => { card.Power = new Power { PowerTask = StateTaskList.Chain(new SilenceTask(EntityType.OP_MINIONS), new DestroyTask(EntityType.OP_MINIONS)) }; });
            FinalTreasures.Support(r, AngryMob, card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
            { DestroyRandomEnemies(g, c, s, 2); FinalTreasures.ShuffleIn(c, s, CrazedMob); }) }; });
            FinalTreasures.Active(r, SurlyMob, card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
            { DestroyRandomEnemies(g, c, s, 1); FinalTreasures.ShuffleIn(c, s, AngryMob); }) }; }, null, AngryMob, CrazedMob);

            foreach (var gh in Ghosts) FinalTreasures.Token(r, gh);
            var curios = new[] { new[] { CreepyCurio, Ghosts[0], HauntedCurio }, new[] { HauntedCurio, Ghosts[1], CursedCurio }, new[] { CursedCurio, Ghosts[2], null } };
            foreach (var cu in curios)
            {
                string ghost = cu[1], next = cu[2];
                Action<Card> cfg = card => { card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    for (int i = 0; i < 3; i++) FinalTreasures.Summon(c, ghost, s);
                    if (next != null) FinalTreasures.ShuffleIn(c, s, next);
                }) }; };
                if (cu[0] == CreepyCurio) FinalTreasures.Active(r, CreepyCurio, cfg, null, HauntedCurio, CursedCurio, Ghosts[0], Ghosts[1], Ghosts[2]);
                else FinalTreasures.Support(r, cu[0], cfg);
            }

            // engine-scripted card: Golden Kobold (LOOT_998k) - Duels only offers it
            FinalTreasures.Active(r, GoldenKobold, null, "Engine-scripted card LOOT_998k (Kobolds & Catacombs).");

            // Puzzle Box (3): Transform all minions into random ones that cost (3) more.
            FinalTreasures.Active(r, PuzzleBox, card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).Where(x => !x.IsDead).ToList())
                    {
                        var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Minions(Math.Min(10, m.Card.Cost + 3)));
                        if (pick != null) Run(new TransformTask(pick.Id, EntityType.TARGET), g, c, s, m);
                    }
                }) };
            }, "Cost = the minion's base Cost + 3 (capped at 10); random from the Duels generation pool.");
        }

        private static int DeadMinions(Game g)
        {
            return g.Player1.GraveyardZone.Count(x => x is Minion) + g.Player2.GraveyardZone.Count(x => x is Minion);
        }

        private static void DestroyRandomEnemies(Game g, Controller c, IEntity s, int n)
        {
            var list = c.Opponent.BoardZone.Where(m => !m.IsDead && !m.ToBeDestroyed).ToList();
            for (int i = 0; i < n && list.Count > 0; i++)
            {
                var m = list[TaskRunner.Next(g, list.Count)]; list.Remove(m);
                Run(new DestroyTask(EntityType.TARGET), g, c, s, m);
            }
        }
    }
}
