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
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Effect = SabberStoneCore.Enchants.Effect;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// Sai Shadestorm (Death Knight), final-season Duels hero (guest hero 369), 0.16. Card ids, costs, stats and texts are the
    /// client's own (data\duels-catalog.json); final versions per hearthstone.wiki.gg (read 2026-11-14):
    ///  - Ghoul Blitz: 2/1 Charge Relentless Ghoul, no Reborn (25.4.3; was 1/1 Charge Reborn);
    ///  - Gathering Storm: full-board bug fixed (26.6.2);
    ///  - Lichborne Might: 2 Mana (26.0.4; was 1);
    ///  - Gluth: 5 Mana (25.4.3; was 4);
    ///  - Glaciaxe: 3/2, equips a 2/3 Wings of Glaciaxe (26.6.2: was 2/5; 25.2.2: 5 -> 3 Attack); Wings: Windfury, three 1/1
    ///    Reborn Zombies (25.2.2: was four);
    ///  - Remembrance of Ice: only YOUR Frost spells' kills (27.4.2 bug fix).
    /// No SoloStone-custom card. The Death Knight systems are the engine's own: Corpses (CorpseRules, CORPSES /
    /// CORPSES_SPENT_THIS_GAME on the player, shown by the client's native counter), Reborn, Freeze, timed Dormant; runes are the
    /// engine's RuneRules (Core\CardPool + Engine\EnginePool). Revive is Engine\DuelsRevive.
    /// </summary>
    internal static class SaiContent
    {
        internal const string Hero = "PVPDR_Hero_Sai";
        // Hero Powers
        internal const string GhoulBlitz = "PVPDR_RLK_Sai_HP1", RelentlessGhoul = "PVPDR_RLK_Sai_HP1t";
        internal const string GatheringStorm = "PVPDR_RLK_Sai_HP2";
        internal const string LichborneMight = "PVPDR_RLK_Sai_HP3", LichborneE = "PVPDR_RLK_Sai_HP3e";
        // Signature Treasures
        internal const string Gluth = "PVPDR_Sai_T1", GluthsGrowth = "PVPDR_Sai_T1e";
        internal const string Glaciaxe = "PVPDR_Sai_T2", WingsOfGlaciaxe = "PVPDR_Sai_T2a", ShamblingZombie = "PVPDR_Sai_T2at1";
        internal const string RemembranceOfIce = "PVPDR_Sai_T3";
        internal const string UnholyEmbrace = "PVPDR_Sai_T4";
        internal const string GluthSicle = "PVPDR_Sai_T5";
        internal const string InexorableGhoul = "PVPDR_Sai_T6";
        internal const int InexorableReviveTurns = 2, UnholyEmbraceMax = 10, WingsZombies = 3;

        internal static readonly string[] Powers = { GhoulBlitz, GatheringStorm, LichborneMight };
        internal static readonly string[] Treasures = { Gluth, Glaciaxe, RemembranceOfIce, UnholyEmbrace, GluthSicle, InexorableGhoul };

        // ---- presentation (retail-proven prefabs from the user's logs, retail_subspells.txt) ---------------------------------
        internal const string NecroticBuff = SoloStoneMods.Duels.LocalClientBindings.SaiContent_NecroticBuff;
        internal const string ConsumeCorpse = SoloStoneMods.Duels.LocalClientBindings.SaiContent_ConsumeCorpse;
        internal const string SpawnFromCorpse = SoloStoneMods.Duels.LocalClientBindings.SaiContent_SpawnFromCorpse;
        internal const string UndeadSpawnToHand = SoloStoneMods.Duels.LocalClientBindings.SaiContent_UndeadSpawnToHand;

        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }

        private static void Support(ContentRegistry r, string id, Action<Card> configure, params string[] requires)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Support", Configure = configure, Requires = requires ?? new string[0] });
        }

        internal static void Add(ContentRegistry r)
        {
            DuelsRevive.Turns[InexorableGhoul] = InexorableReviveTurns;
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; } });
            // the Revive dormant condition (engine needs a Power, as Stelina's Summoning Ritual)
            Support(r, DuelsRevive.RevivingEnchantment, card => { card.Power = new Power(); });

            // ---- Ghoul Blitz (2): Summon a 2/1 Ghoul with Charge. It dies at end of turn. ----------------------------------
            Support(r, RelentlessGhoul, card =>
            {
                // Relentless Ghoul 2/1 Undead, Charge (card tags); "At the end of your turn, this minion dies." A normal death
                // (it has no 'leaves no Corpse' tag, so it leaves a Corpse). Silence removes the trigger (it then stays).
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new DestroyTask(EntityType.SOURCE) } };
            });
            r.Add(new ContentEntry
            {
                Id = GhoulBlitz, Kind = "HeroPower", Requires = new[] { RelentlessGhoul },
                Notes = "Final 25.4.3 version: the client token Relentless Ghoul PVPDR_RLK_Sai_HP1t (2/1 Undead, Charge, no Reborn; 'At the end of your turn, this minion dies'). Needs a free board slot. Its own CardDef play effect.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!c.BoardZone.IsFull) MozakiContent.SummonOne(g, c, RelentlessGhoul, (IPlayable)s);
                    }) };
                }
            });

            // ---- Gathering Storm (2): Gain a Corpse. Draw a card. ------------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = GatheringStorm, Kind = "HeroPower",
                Notes = "The engine's own Corpse gain (CorpseRules.Gain: CORPSES on the player, sent to the client's native counter) and draw. No play requirement: usable with a full board (26.6.2 fix), a full hand (the card burns) or an empty deck (fatigue).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        CorpseRules.Gain(c, 1);
                        TaskRunner.Run(new DrawTask(), g, c, s, null);
                    }) };
                }
            });

            // ---- Lichborne Might (2): Give a friendly minion +3/+3. It dies at the end of your turn. -------------------------
            Support(r, LichborneE, card =>
            {
                // the engine's Power Overwhelming pattern (EX1_316e): stats + "dies at the end of the turn" bound to the
                // enchanted minion (DestroyTask TARGET). Silence, return to hand or transform remove the enchantment, so the
                // minion then survives; two enchantments destroy it once.
                card.Power = new Power
                {
                    Enchant = new Enchant(Fx("Attack_N", 3), Fx("Health_N", 3)),
                    Trigger = new Trigger(TriggerType.TURN_END) { EitherTurn = true, SingleTask = new DestroyTask(EntityType.TARGET) }
                };
            });
            r.Add(new ContentEntry
            {
                Id = LichborneMight, Kind = "HeroPower", Requires = new[] { LichborneE },
                Notes = "Final 2-Mana version (26.0.4). A friendly minion gets the client enchantment Lichborne Might (+3/+3, real stats) which destroys that minion at the end of the turn (engine Power Overwhelming pattern). Effect: retail necrotic buff impact on the target.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var m = t as Minion;
                        if (m == null || m.Controller != c) return;
                        DuelsFx.SubSpell(g, s, NecroticBuff, new IEntity[] { m },
                            () => TaskRunner.Run(new AddEnchantmentTask(LichborneE, EntityType.TARGET), g, c, (IPlayable)s, m));
                    }) };
                }
            });

            // ---- Gluth 4/2 Undead Beast (5): Battlecry: Give your other Undead +2/+1 and Reborn. -----------------------------
            Support(r, GluthsGrowth, card =>
            {
                card.Power = new Power { Enchant = new Enchant(Fx("Attack_N", 2), Fx("Health_N", 1), new Effect(GameTag.REBORN, EffectOperator.SET, 1)) };
            });
            r.Add(new ContentEntry
            {
                Id = Gluth, Kind = "Signature", Requires = new[] { GluthsGrowth },
                Notes = "Final 5 Mana (25.4.3). Other friendly Undead minions on the board (not Dormant) get the client enchantment Gluth's Growth: +2/+1 and the engine's own Reborn keyword (REBORN SET 1, so a minion that already has Reborn keeps one Reborn; Silence removes both). Effect: retail necrotic buff impact.",
                Configure = card =>
                {
                    card.Tags.Remove(GameTag.REBORN);   // client keyword mention only (its text names Reborn): Gluth has none
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var undead = SlateContent.LiveMinions(c).Where(m => m != s && m.IsRace(Race.UNDEAD)).ToList();
                        if (undead.Count == 0) return;
                        DuelsFx.SubSpell(g, s, NecroticBuff, undead.Cast<IEntity>(), () =>
                        {
                            foreach (var m in undead) TaskRunner.Run(new AddEnchantmentTask(GluthsGrowth, EntityType.TARGET), g, c, (IPlayable)s, m);
                        });
                    }) };
                }
            });

            // ---- Glaciaxe 3/2 weapon (4): Deathrattle: Equip a 2/3 Wings of Glaciaxe. ------------------------------------------
            Support(r, ShamblingZombie, card => { });   // 1/1 Undead, Reborn (card tag)
            Support(r, WingsOfGlaciaxe, card =>
            {
                card.Tags.Remove(GameTag.REBORN);   // keyword mention of its Zombies' Reborn (a weapon has none)
                card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < WingsZombies && !c.BoardZone.IsFull; i++)
                        TaskRunner.Run(new SummonTask(ShamblingZombie), g, c, s, null);   // a weapon has no board slot: the engine's default (right) side
                }) };
            }, ShamblingZombie);
            r.Add(new ContentEntry
            {
                Id = Glaciaxe, Kind = "Signature", Requires = new[] { WingsOfGlaciaxe },
                Notes = "Final 3/2 (25.2.2) equipping a 2/3 Wings of Glaciaxe (26.6.2; the spec's 2/5 is the older version). Wings PVPDR_Sai_T2a: 2/3 Windfury, Deathrattle: three 1/1 Shambling Zombies PVPDR_Sai_T2at1 with Reborn (25.2.2: was four). Both Deathrattles are the engine's weapon Deathrattles (break by Durability or replacement); the equip is the engine's WeaponTask.",
                Configure = card =>
                {
                    card.Power = new Power { DeathrattleTask = new WeaponTask(WingsOfGlaciaxe) };
                }
            });

            // ---- Remembrance of Ice (6, Frost): Resurrect the minions your Frost spells have killed this game. -------------
            r.Add(new ContentEntry
            {
                Id = RemembranceOfIce, Kind = "Signature",
                Notes = "Kills = the engine's own death records this match (HistoryFacts MinionDiedFact) whose fatal source is a SPELL entity of the Frost school controlled by the caster at that time (damage, Spell Damage included, or destroy; copies and recasts of Frost spells are Frost spells too). Opponent Frost spells never count (27.4.2 fix); minions merely Frozen, killed by Frost minions/weapons/heroes or by tokens a spell summoned do not count. Each death counts (a minion killed twice comes back twice), as the card it was when it died. Fresh copies are summoned for the caster in a random order until the board is full. Effect: retail necrotic spawn from corpse.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var left = FrostKills(g, c);
                        LastRemembranceKills = left.Count;
                        while (left.Count > 0 && !c.BoardZone.IsFull)
                        {
                            int k = TaskRunner.Next(g, left.Count);
                            var id = left[k].Id;
                            left.RemoveAt(k);
                            DuelsFx.SubSpell(g, s, SpawnFromCorpse, null, () => MozakiContent.SummonOne(g, c, id, (IPlayable)s));
                        }
                    }) };
                }
            });

            // ---- Unholy Embrace (4): Spend up to 10 Corpses and add an Unholy Rune card to your hand for each. ---------------
            r.Add(new ContentEntry
            {
                Id = UnholyEmbrace, Kind = "Signature",
                Notes = "Spends min(10, available) Corpses through the engine (CorpseRules.TrySpend: CORPSES_SPENT_THIS_GAME, Corpse-spent facts) and adds that many random Unholy Rune cards: collectible Death Knight cards that need at least one Unholy rune (single- and multi-rune) from the Duels Standard generation pool. Generated cards ignore deck rune limits (they are not deckbuilding). With a full hand the extra cards are lost; the Corpses stay spent (no refund). Effects: retail consume-corpse, Undead spawn-to-hand.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int n = Math.Min(UnholyEmbraceMax, CorpseRules.Available(c));
                        if (n <= 0 || !CorpseRules.TrySpend(c, n, s)) { LastEmbraceSpent = 0; return; }
                        LastEmbraceSpent = n;
                        var pool = UnholyRuneCards();
                        DuelsFx.SubSpell(g, s, ConsumeCorpse, new IEntity[] { c.Hero }, () => { });
                        if (pool.Count == 0) return;
                        DuelsFx.SubSpell(g, s, UndeadSpawnToHand, null, () =>
                        {
                            for (int i = 0; i < n; i++) MozakiContent.AddToHand(g, c, DuelsGenerationPool.Pick(g, pool).Id, (IPlayable)s);
                        });
                    }) };
                }
            });

            // ---- Gluth-sicle 6/4 Undead Beast (7): Battlecry: Summon two Undead from your deck and Freeze them. -------------
            r.Add(new ContentEntry
            {
                Id = GluthSicle, Kind = "Signature",
                Notes = "Up to two random Undead MINIONS of your actual deck are moved deck -> board (the engine's RemoveFromDeck + SummonTask, Stelina's Summoning Ritual pattern: no Battlecry, owner unchanged) and get the engine's Freeze (FROZEN). Gluth-sicle itself is not frozen. Board limit respected (a full board leaves them in the deck).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                        {
                            var undead = c.DeckZone.Where(e => e is Minion && e.Card.IsRace(Race.UNDEAD)).ToList();
                            if (undead.Count == 0) break;
                            var pick = undead[TaskRunner.Next(g, undead.Count)];
                            var pickStack = new TaskStack { Playables = new List<IPlayable> { pick } };
                            TaskRunner.Run(new RemoveFromDeck(EntityType.STACK), g, c, (IPlayable)s, null, pickStack);
                            TaskRunner.Run(new SummonTask(), g, c, (IPlayable)s, null, pickStack);
                            var m = pick as Minion;
                            if (m != null && m.Zone == c.BoardZone) TaskRunner.Run(new SetGameTagTask(GameTag.FROZEN, 1, EntityType.TARGET), g, c, (IPlayable)s, m);
                        }
                    }) };
                }
            });

            // ---- Inexorable Ghoul 5/5 Undead (5): Rush. Revive: (2) ----------------------------------------------------------
            r.Add(new ContentEntry
            {
                Id = InexorableGhoul, Kind = "Signature", Requires = new[] { DuelsRevive.RevivingEnchantment },
                Notes = "Rush from its card tag. Revive (2) = Engine\\DuelsRevive: on each real death while not silenced, a NEW Inexorable Ghoul is summoned in its slot and goes Dormant for 2 of its controller's turns (engine DormantRules with the client's Revive enchantment 'Reviving' BOM_08_Merc_Reviving_01), awakening at the start of its controller's turn (as a fresh 5/5 that can attack). Repeats endlessly. Silenced, transformed, returned to hand: no Revive. Full board: no Revive. The death leaves a Corpse as usual.",
                Configure = card => { card.Implemented = true; }
            });
        }

        // ---- helpers --------------------------------------------------------------------------------------------------

        internal static int LastRemembranceKills, LastEmbraceSpent;

        internal const int FrostSchool = 3;

        /// <summary>Card definitions of the minions the controller's Frost spells killed this match (one per death).</summary>
        internal static List<Card> FrostKills(Game g, Controller c)
        {
            var list = new List<Card>();
            foreach (var f in g.HistoryFacts.Records.OfType<SabberStoneCore.Model.MinionDiedFact>())
            {
                if (f.SourceControllerId != c.Id || f.SourceId == 0) continue;
                IPlayable source;
                if (!g.IdEntityDic.TryGetValue(f.SourceId, out source) || !(source is Spell) || source.Card[GameTag.SPELL_SCHOOL] != FrostSchool) continue;
                IPlayable victim;
                Card card = g.IdEntityDic.TryGetValue(f.EntityId, out victim) && victim != null ? victim.Card : null;
                if (card == null || card.Type != CardType.MINION) continue;
                list.Add(card);
            }
            return list;
        }

        /// <summary>Unholy Embrace's pool: collectible Death Knight cards needing an Unholy rune (Duels Standard pool).</summary>
        internal static List<Card> UnholyRuneCards()
        {
            return DuelsGenerationPool.All().Where(k => k.Class == CardClass.DEATHKNIGHT && k[GameTag.COST_UNHOLY] > 0).ToList();
        }
    }
}
