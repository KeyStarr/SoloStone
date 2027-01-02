using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class EngineRulesBatchBProof
{
    [GroupProof("engine-rules-batch-b")]
    internal static void Run()
    {
        var failures = new List<string>();
        void Case(string name, Action test)
        {
            try { test(); }
            catch (Exception e) { failures.Add(name + ": " + e); }
        }

        Case("#961 Tamsin Roame zero-cost Shadow spell + Raj Naz'jan", TamsinRoameZeroCostShadow);
        Case("#985 TAG_ONE_TURN_EFFECT non-cost expiry (Seaweed Strike + generic)", OneTurnNonCostEnchantments);
        Case("#959 Avenge + Duplicate + Cheat Death + Emergency Maneuvers simultaneous deaths", AvengeSimultaneousDeaths);
        Case("#955 Libram of Wisdom silenced no return + aura survives silence", LibramOfWisdomSilenced);
        Case("#962 N'Zoth + Twilight's Call + Amulet of Undying exclude granted Deathrattles", NzothInnateDeathrattleOnly);
        Case("#963 Transform into Colossal spawns appendages (Muckmorpher + Evolve + Faceless)", TransformIntoColossal);
        Case("#964 Muckmorpher excludes another Muckmorpher", MuckmorpherExcludesSelf);
        Case("#965 Combat Lifesteal after retaliation damage (Corrupted Ashbringer + fatal save + defender)", CombatLifestealOrdering);
        Case("#966 Beaststalker Tavish Summon Pet + Open the Cages respect CompanionRules upgrades", TavishUpgradedCompanions);
        Case("#967 Surprise! Murlocs! + Sand Trap + Olgra draw replacement cards", CastsWhenDrawnReplacement);
        Case("#804 Blizzard does not freeze minions spawned mid-resolution (Tower of Ghouls)", BlizzardSnapshotFreeze);
        Case("#465 AdaptiveCostEffect immediate hand-entry wire COST (Draw + AddHandPhase)", AdaptiveCostInitialHandWire);

        Core2026Proof.Check(failures.Count == 0, string.Join("\n", failures));
        Console.WriteLine("PASS engine-rules-batch-b: #961 #985 #959 #955 #962 #963 #964 #965 #966 #967 #804 #465");
    }

    private static Game WildGame(bool history = true, int seed = 17)
    {
        var g = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.WARLOCK,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            FillDecks = false,
            Shuffle = false,
            SkipMulligan = true,
            History = history,
            RandomSeed = seed,
            PoolFormat = GenerationFormat.Wild,
        });
        g.StartGame();
        g.MainBegin();
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        while (g.Player1.HandZone.Count > 0) g.Player1.SetasideZone.Add(g.Player1.HandZone.Remove(g.Player1.HandZone[0]));
        while (g.Player2.HandZone.Count > 0) g.Player2.SetasideZone.Add(g.Player2.HandZone.Remove(g.Player2.HandZone[0]));
        return g;
    }

    private static void SetDeck(Controller c, params string[] ids)
    {
        while (c.DeckZone.Count > 0) c.SetasideZone.Add(c.DeckZone.Remove(c.DeckZone[0]));
        // DeckZone draws from the end (TopCard = last added), so add in reverse so ids[0] is drawn first.
        for (int i = ids.Length - 1; i >= 0; i--) Entity.FromCard(c, Cards.FromId(ids[i]), zone: c.DeckZone);
    }

    private static void TamsinRoameZeroCostShadow()
    {
        var g = WildGame();
        var p = g.Player1;
        Summon(p, "BAR_918"); // Tamsin Roame
        var darkbomb = Add(p, "GVG_015"); // 2-cost Shadow spell
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, darkbomb, p.Opponent.Hero)), "cast paid 2-cost Darkbomb");
        Core2026Proof.Check(p.HandZone.Count == 1 && p.HandZone[0].Card.Id == "GVG_015" && p.HandZone[0].Cost == 0,
            "Tamsin adds one 0-cost Darkbomb copy");

        var freeCopy = p.HandZone[0];
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, freeCopy, p.Opponent.Hero)), "cast 0-cost Darkbomb copy");
        Core2026Proof.Check(p.HandZone.Count == 0,
            "#961: casting 0-cost Darkbomb copy must NOT trigger Tamsin again");

        // Also check a Shadow spell discounted to 0 by an external enchantment.
        var discounted = Add(p, "GVG_015");
        Generic.AddEnchantmentBlock(g, Cards.FromId("BAR_918e"), p.Hero, discounted);
        Core2026Proof.Check(discounted.Cost == 0, "discounted Shadow spell costs 0");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, discounted, p.Opponent.Hero)), "cast externally discounted 0-cost Darkbomb");
        Core2026Proof.Check(p.HandZone.Count == 0, "#961: externally discounted 0-cost Shadow spell must not trigger Tamsin");

        // Class sweep: Raj Naz'jan (TSC_073) deals damage equal to paid cost, not base cost.
        var g2 = WildGame();
        var p2 = g2.Player1;
        Summon(p2, "TSC_073");
        var freeFireball = Add(p2, "CS2_029"); // base 4, set to 0
        Generic.AddEnchantmentBlock(g2, Cards.FromId("BAR_918e"), p2.Hero, freeFireball);
        int oppHpBefore = p2.Opponent.Hero.Health;
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(p2, freeFireball, p2.Opponent.Hero)), "cast 0-cost Fireball with Raj Naz'jan");
        Core2026Proof.Check(p2.Opponent.Hero.Health == oppHpBefore - 6,
            $"#961 sweep: Raj Naz'jan deals 0 extra damage for 0-cost spell (hp={p2.Opponent.Hero.Health}, expected={oppHpBefore - 6})");

        // Class sweep: Vanndar Stormpike (AV_223) uses paid cost (Shadowstepped to 2 < 3-cost deck minion).
        var g3 = WildGame();
        var p3 = g3.Player1;
        SetDeck(p3, "CS2_124"); // 3-cost Wolfrider in deck
        var vanndar = Add(p3, "AV_223"); // printed cost 4
        Core2026Proof.Check(g3.Process(PlayCardTask.Any(p3, vanndar, null, 0)), "play full-cost Vanndar (4 !< 3)");
        Core2026Proof.Check(p3.DeckZone[0].Cost == 3, "Full-cost Vanndar (4) does not discount 3-cost minion");
        var shadowstep = Add(p3, "EX1_144");
        Core2026Proof.Check(g3.Process(PlayCardTask.Any(p3, shadowstep, vanndar)), "Shadowstep Vanndar back to hand");
        Core2026Proof.Check(vanndar.Zone == p3.HandZone && vanndar.Cost == 2,
            $"Shadowstepped Vanndar costs 2 in hand (got {vanndar.Cost})");
        Core2026Proof.Check(g3.Process(PlayCardTask.Any(p3, vanndar, null, 0)), "play 2-cost Vanndar (2 < 3)");
        Core2026Proof.Check(p3.DeckZone[0].Cost == 0,
            $"#961 sweep: Shadowstepped 2-cost Vanndar must discount 3-cost deck minion to 0 (got {p3.DeckZone[0].Cost})");
    }

    private static void OneTurnNonCostEnchantments()
    {
        // Live bug: Seaweed Strike (TSC_651 / TSC_651e) grants +4 Hero Attack this turn; TAG_ONE_TURN_EFFECT=1 in facts.
        var g = WildGame();
        var p = g.Player1;
        var enemy = Summon(p.Opponent, "CS2_182");
        var strike = Add(p, "TSC_651");
        var naga = Add(p, "TSC_073"); // Naga played while holding Seaweed Strike
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, naga, null, 0)), "play Naga while holding Seaweed Strike");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, strike, enemy)), "cast Seaweed Strike");
        Core2026Proof.Check(p.Hero.AttackDamage == 4, $"Seaweed Strike grants +4 Hero Attack this turn (got {p.Hero.AttackDamage})");
        End(g);
        Core2026Proof.Check(p.Hero.AttackDamage == 0, $"#985: Seaweed Strike +4 Attack must expire at end of turn (got {p.Hero.AttackDamage})");

        // Generic check: non-cost enchantment card with TAG_ONE_TURN_EFFECT=1 and Enchant.IsOneTurnEffect == false
        var g2 = WildGame(history: false);
        var p2 = g2.Player1;
        Generic.AddEnchantmentBlock(g2, Cards.FromId("TSC_651e"), p2.Hero, p2.Hero);
        Core2026Proof.Check(p2.Hero.AttackDamage == 4, "TSC_651e applies +4 Attack without history too");
        End(g2);
        Core2026Proof.Check(p2.Hero.AttackDamage == 0, "#985: TSC_651e expires at end of turn even with History=false");
    }

    private static void AvengeSimultaneousDeaths()
    {
        // #959 exact repro: 1 Avenge + 5 Silver Hand Recruits + 1 surviving Secretkeeper; enemy casts Warpath (GIL_654).
        var g = WildGame(history: true);
        var paladin = g.Player1;
        var warrior = g.Player2;

        var avenge = Add(paladin, "FP1_020");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(paladin, avenge)), "Paladin plays Avenge");
        for (int i = 0; i < 5; i++) Summon(paladin, "CS2_101t"); // 1/1 Silver Hand Recruits
        var keeper = Summon(paladin, "EX1_080"); // 1/2 Secretkeeper
        Core2026Proof.Check(paladin.SecretZone.Count == 1, "Avenge active in SecretZone");

        End(g); // Warrior's turn
        warrior.BaseMana = 10;
        warrior.UsedMana = 0;
        int cursor = g.PowerHistory.Full.Count;
        var warpath = Add(warrior, "GIL_654");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(warrior, warpath)), "Warrior casts Warpath");

        Core2026Proof.Check(paladin.SecretZone.Count == 0, "#959: Avenge is consumed");
        Core2026Proof.Check(paladin.BoardZone.Count == 1 && paladin.BoardZone[0] == keeper, "only Secretkeeper survives");
        // Secretkeeper started as 1/2, took 1 damage from Warpath (-> 1/1), then Avenge gave +3/+2 ONCE (-> 4/3, baseHealth 4, damage 1).
        Core2026Proof.Check(keeper.AttackDamage == 4 && keeper.Health == 3,
            $"#959: Avenge must buff survivor ONCE (+3/+2 -> 4/3), got {keeper.AttackDamage}/{keeper.Health}");
        int avengeBlocks = g.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryBlockStart>()
            .Count(b => b.BlockType == BlockType.TRIGGER && b.Source == avenge.Id);
        Core2026Proof.Check(avengeBlocks == 1, $"#959: history must contain exactly 1 Avenge TRIGGER block (got {avengeBlocks})");

        // Avenge with 0 survivors must remain armed.
        var gEmpty = WildGame();
        var avenge2 = Add(gEmpty.Player1, "FP1_020");
        Core2026Proof.Check(gEmpty.Process(PlayCardTask.Any(gEmpty.Player1, avenge2)), "play Avenge (empty board test)");
        Summon(gEmpty.Player1, "CS2_101t");
        Summon(gEmpty.Player1, "CS2_101t");
        End(gEmpty);
        gEmpty.Player2.BaseMana = 10;
        Core2026Proof.Check(gEmpty.Process(PlayCardTask.Any(gEmpty.Player2, Add(gEmpty.Player2, "GIL_654"))), "Warpath wipes all");
        Core2026Proof.Check(gEmpty.Player1.SecretZone.Count == 1, "Avenge remains armed when 0 friendly minions survive");

        // Class sweep: Duplicate (FP1_018) on simultaneous deaths triggers ONCE (adds 2 copies, not 2*N).
        var gDup = WildGame();
        var dup = Add(gDup.Player1, "FP1_018");
        Core2026Proof.Check(gDup.Process(PlayCardTask.Any(gDup.Player1, dup)), "play Duplicate");
        for (int i = 0; i < 3; i++) Summon(gDup.Player1, "CS2_101t");
        End(gDup);
        gDup.Player2.BaseMana = 10;
        Core2026Proof.Check(gDup.Process(PlayCardTask.Any(gDup.Player2, Add(gDup.Player2, "GIL_654"))), "Warpath kills 3 Recruits");
        Core2026Proof.Check(gDup.Player1.SecretZone.Count == 0 && gDup.Player1.HandZone.Count == 2,
            $"#959 sweep: Duplicate triggers once on 3 simultaneous deaths (hand={gDup.Player1.HandZone.Count})");

        // Class sweep: Cheat Death (LOOT_204) triggers ONCE on simultaneous deaths.
        var gCheat = WildGame();
        var cheat = Add(gCheat.Player1, "LOOT_204");
        Core2026Proof.Check(gCheat.Process(PlayCardTask.Any(gCheat.Player1, cheat)), "play Cheat Death");
        for (int i = 0; i < 3; i++) Summon(gCheat.Player1, "CS2_101t");
        End(gCheat);
        gCheat.Player2.BaseMana = 10;
        Core2026Proof.Check(gCheat.Process(PlayCardTask.Any(gCheat.Player2, Add(gCheat.Player2, "GIL_654"))), "Warpath kills 3 Recruits");
        Core2026Proof.Check(gCheat.Player1.SecretZone.Count == 0 && gCheat.Player1.HandZone.Count == 1,
            $"#959 sweep: Cheat Death triggers once on 3 simultaneous deaths (hand={gCheat.Player1.HandZone.Count})");

        // Class sweep: Emergency Maneuvers (TSC_929) is consumed and triggers ONCE on simultaneous deaths.
        var gEmerg = WildGame();
        var emerg = Add(gEmerg.Player1, "TSC_929");
        Core2026Proof.Check(gEmerg.Process(PlayCardTask.Any(gEmerg.Player1, emerg)), "play Emergency Maneuvers");
        for (int i = 0; i < 3; i++) Summon(gEmerg.Player1, "CS2_101t");
        End(gEmerg);
        gEmerg.Player2.BaseMana = 10;
        Core2026Proof.Check(gEmerg.Process(PlayCardTask.Any(gEmerg.Player2, Add(gEmerg.Player2, "GIL_654"))), "Warpath kills 3 Recruits");
        Core2026Proof.Check(gEmerg.Player1.SecretZone.Count == 0 && gEmerg.Player1.BoardZone.Count == 1,
            $"#959 sweep: Emergency Maneuvers triggers once and is consumed (secrets={gEmerg.Player1.SecretZone.Count}, board={gEmerg.Player1.BoardZone.Count})");
    }

    private static void LibramOfWisdomSilenced()
    {
        var g = WildGame();
        var p = g.Player1;
        var yeti = Summon(p, "CS2_182"); // 4/5
        var champion = Summon(p, "CS2_222"); // Stormwind Champion (+1/+1 board aura)
        var libram = Add(p, "BT_025"); // Libram of Wisdom (has AdaptiveCostEffect aura on the spell itself!)
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, libram, yeti)), "cast Libram of Wisdom on Yeti");
        Core2026Proof.Check(yeti.AttackDamage == 6 && yeti.Health == 7 && yeti.HasDeathrattle,
            "Yeti gets +1/+1 from Libram and +1/+1 from Stormwind Champion");

        // Silence Yeti, then kill it.
        var silence = Add(p, "CS1_129"); // Wait: Priest Silence is EX1_332
        p.SetasideZone.Add(p.HandZone.Remove(silence));
        var realSilence = Add(p, "EX1_332");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, realSilence, yeti)), "Silence the Yeti");
        Core2026Proof.Check(!yeti.HasDeathrattle && yeti.AppliedEnchantments.All(e => e.Card.Id != "BT_025e"),
            "#955: Silence removes BT_025e enchantment and Deathrattle");
        Core2026Proof.Check(yeti.AttackDamage == 5 && yeti.Health == 6,
            "External board aura (Stormwind Champion) still applies to Silenced Yeti");

        Kill(g, yeti);
        Core2026Proof.Check(!p.HandZone.Any(c => c.Card.Id == "BT_025"),
            "#955: Silenced minion dying must NOT return Libram of Wisdom to hand");

        // Sanity: unsilenced minion with Libram of Wisdom STILL returns Libram to hand on death.
        var g2 = WildGame();
        var yeti2 = Summon(g2.Player1, "CS2_182");
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(g2.Player1, Add(g2.Player1, "BT_025"), yeti2)), "cast Libram on Yeti 2");
        Kill(g2, yeti2);
        Core2026Proof.Check(g2.Player1.HandZone.Count(c => c.Card.Id == "BT_025") == 1,
            "Unsilenced Libram of Wisdom minion still returns Libram to hand on death");
    }

    private static void NzothInnateDeathrattleOnly()
    {
        var g = WildGame();
        var p = g.Player1;
        // Kill an innate Deathrattle minion first (Loot Hoarder EX1_096).
        var hoarder = Summon(p, "EX1_096");
        Kill(g, hoarder);

        // Summon a non-Deathrattle minion (Voidwalker CS2_065), grant it a Deathrattle via Tamsin's Phylactery (AV_317e) and Soul of the Forest (EX1_158e), then kill it.
        var voidwalker = Summon(p, "CS2_065");
        Generic.AddEnchantmentBlock(g, Cards.FromId("AV_317e"), p.Hero, voidwalker, capturedCard: Cards.FromId("EX1_096"));
        Generic.AddEnchantmentBlock(g, Cards.FromId("EX1_158e"), p.Hero, voidwalker);
        Core2026Proof.Check(voidwalker.HasDeathrattle, "Voidwalker has granted Deathrattle while alive");
        Kill(g, voidwalker);

        // N'Zoth must resurrect ONLY Loot Hoarder, NOT Voidwalker.
        var nzoth = Add(p, "OG_133");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, nzoth, null, 0)), "play N'Zoth");
        Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == "EX1_096") == 1, "N'Zoth resurrects innate Deathrattle Loot Hoarder");
        Core2026Proof.Check(!p.BoardZone.Any(m => m.Card.Id == "CS2_065"),
            "#962: N'Zoth must NOT resurrect Voidwalker that only had granted Deathrattle");

        // Class sweep: Twilight's Call (LOOT_187) and Amulet of Undying (DED_512) also exclude Voidwalker.
        var g2 = WildGame();
        var vw2 = Summon(g2.Player1, "CS2_065");
        Generic.AddEnchantmentBlock(g2, Cards.FromId("EX1_158e"), g2.Player1.Hero, vw2);
        Kill(g2, vw2);
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(g2.Player1, Add(g2.Player1, "LOOT_187"))), "cast Twilight's Call");
        Core2026Proof.Check(!g2.Player1.BoardZone.Any(m => m.Card.Id == "CS2_065"),
            "#962 sweep: Twilight's Call must NOT resurrect Voidwalker with granted Deathrattle");
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(g2.Player1, Add(g2.Player1, "DED_512"))), "cast Amulet of Undying");
        Core2026Proof.Check(!g2.Player1.BoardZone.Any(m => m.Card.Id == "CS2_065"),
            "#962 sweep: Amulet of Undying must NOT resurrect Voidwalker with granted Deathrattle");
    }

    private static void TransformIntoColossal()
    {
        // #963 exact repro: Muckmorpher (DAL_052) -> Neptulon the Tidehunter (TID_712) summons both hands.
        var g = WildGame();
        var p = g.Player1;
        SetDeck(p, "TID_712"); // Neptulon the Tidehunter (Colossal +2: TID_712t, TID_712t2)
        var muck = Add(p, "DAL_052");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, muck, null, 0)), "play Muckmorpher");
        Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == "TID_712") == 1, "Muckmorpher transforms into Neptulon");
        var neptulon = p.BoardZone.Single(m => m.Card.Id == "TID_712");
        Core2026Proof.Check(neptulon.AttackDamage == 4 && neptulon.Health == 4, "Muckmorpher Neptulon is a 4/4");
        Core2026Proof.Check(p.BoardZone.Any(m => m.Card.Id == "TID_712t") && p.BoardZone.Any(m => m.Card.Id == "TID_712t2"),
            $"#963: Muckmorpher -> Neptulon must summon both hands (board: {string.Join(",", p.BoardZone.Select(m => m.Card.Id))})");

        // Class sweep: Direct ChangeEntityBlock (Evolve/Devolve path) respects board space.
        var g2 = WildGame();
        var p2 = g2.Player1;
        for (int i = 0; i < 5; i++) Summon(p2, "CS2_101t");
        var target = Summon(p2, "CS2_182"); // 6 minions on board, 1 slot free
        Generic.ChangeEntityBlock(p2, target, Cards.FromId("TID_712"), true);
        Core2026Proof.Check(p2.BoardZone.Count == 7 && p2.BoardZone.Count(m => m.Card.Id == "TID_712t" || m.Card.Id == "TID_712t2") == 1,
            "#963 sweep: ChangeEntityBlock into Colossal spawns appendages up to board limit");

        // Class sweep: Faceless Manipulator (TransformCopyTask) copying a Colossal spawns its appendages.
        var g3 = WildGame();
        var p3 = g3.Player1;
        var oppNeptulon = Summon(p3.Opponent, "TID_712");
        var faceless = Add(p3, "EX1_564");
        Core2026Proof.Check(g3.Process(PlayCardTask.Any(p3, faceless, oppNeptulon, 0)), "Faceless copies enemy Neptulon");
        Core2026Proof.Check(p3.BoardZone.Count(m => m.Card.Id == "TID_712") == 1
            && p3.BoardZone.Any(m => m.Card.Id == "TID_712t") && p3.BoardZone.Any(m => m.Card.Id == "TID_712t2"),
            "#963 sweep: Faceless Manipulator copying Colossal summons appendages");

        // Ordering proof: Faceless Manipulator -> Neptulon with Observer of Myths (TTN_078, 1/4) on board.
        // Appendage summons must happen AFTER CopyInternalAttributes so Observer's +1 ATK buffs are NOT overwritten.
        // Battlecry copies Neptulon (7/7), spawns Hand 1 (4>1 -> obs 2/4, Nep 8/7) and Hand 2 (4>2 -> obs 3/4, Nep 9/7),
        // then AFTER_SUMMON of played minion fires (Nep 9>3 -> obs 4/4, Nep 10/7).
        var g4 = WildGame();
        var p4 = g4.Player1;
        var obs4 = Summon(p4, "TTN_078"); // 1/4
        var oppNep4 = Summon(p4.Opponent, "TID_712"); // 7/7
        var faceless4 = Add(p4, "EX1_564");
        Core2026Proof.Check(g4.Process(PlayCardTask.Any(p4, faceless4, oppNep4, 1)), "Faceless copies Neptulon with Observer of Myths");
        var nep4 = p4.BoardZone.Single(m => m.Card.Id == "TID_712");
        Core2026Proof.Check(nep4.AttackDamage == 10 && nep4.Health == 7 && obs4.AttackDamage == 4,
            $"#963 ordering: Faceless Neptulon keeps all 3 Observer of Myths buffs (nep={nep4.AttackDamage}/{nep4.Health}, obs={obs4.AttackDamage})");

        // Ordering proof: Muckmorpher -> Neptulon with Observer of Myths (TTN_078, 1/4) on board.
        // DAL_052e (set 4/4) must apply BEFORE appendage summons so Observer's +1 ATK buffs from both Hands are NOT overwritten.
        // Hand 1 (4>1 -> obs 2/4, Nep 5/4), Hand 2 (4>2 -> obs 3/4, Nep 6/4), AFTER_SUMMON (6>3 -> obs 4/4, Nep 7/4).
        var g5 = WildGame();
        var p5 = g5.Player1;
        SetDeck(p5, "TID_712");
        var obs5 = Summon(p5, "TTN_078"); // 1/4
        var muck5 = Add(p5, "DAL_052");
        Core2026Proof.Check(g5.Process(PlayCardTask.Any(p5, muck5, null, 1)), "Muckmorpher transforms into Neptulon with Observer of Myths");
        var nep5 = p5.BoardZone.Single(m => m.Card.Id == "TID_712");
        Core2026Proof.Check(nep5.AttackDamage == 7 && nep5.Health == 4 && obs5.AttackDamage == 4,
            $"#963 ordering: Muckmorpher Neptulon keeps all 3 Observer of Myths buffs after DAL_052e (nep={nep5.AttackDamage}/{nep5.Health}, obs={obs5.AttackDamage})");
    }

    private static void MuckmorpherExcludesSelf()
    {
        // Deck contains ONLY another Muckmorpher -> Battlecry must do nothing.
        var g = WildGame();
        var p = g.Player1;
        SetDeck(p, "DAL_052");
        var muck = Add(p, "DAL_052");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, muck, null, 0)), "play Muckmorpher with only Muckmorpher in deck");
        var boardMuck = p.BoardZone.Single();
        Core2026Proof.Check(boardMuck.Card.Id == "DAL_052" && (boardMuck.AppliedEnchantments == null || !boardMuck.AppliedEnchantments.Any(e => e.Card.Id == "DAL_052e")),
            "#964: Muckmorpher does not transform into another Muckmorpher in deck");

        // Deck contains 5 Muckmorphers + 1 Chillwind Yeti -> MUST pick Yeti every time.
        var g2 = WildGame();
        var p2 = g2.Player1;
        SetDeck(p2, "DAL_052", "DAL_052", "DAL_052", "DAL_052", "DAL_052", "CS2_182");
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(p2, Add(p2, "DAL_052"), null, 0)), "play Muckmorpher with Yeti + Muckmorphers");
        var transformed = p2.BoardZone.Single();
        Core2026Proof.Check(transformed.Card.Id == "CS2_182" && transformed.AttackDamage == 4 && transformed.Health == 4,
            "#964: Muckmorpher always skips self copies and picks a different minion");
    }

    private static void CombatLifestealOrdering()
    {
        // #965 exact repro: 30-HP hero equips Corrupted Ashbringer (RLK_067, 5/2 Lifesteal) and attacks a 3/3.
        var g = WildGame();
        var p = g.Player1;
        Play(g, p, "RLK_067"); // Corrupted Ashbringer 5/2 Lifesteal
        var defender = Summon(p.Opponent, "CS2_124"); // 3/1 Wolfrider (3 Attack)
        Core2026Proof.Check(p.Hero.Health == 30 && p.Hero.Weapon.Card.Id == "RLK_067", "Hero starts at 30 HP with Corrupted Ashbringer");
        Core2026Proof.Check(g.Process(HeroAttackTask.Any(p, defender)), "Hero attacks 3-Attack minion");
        Core2026Proof.Check(p.Hero.Health == 30,
            $"#965: Hero must take 3 retaliation damage BEFORE Lifesteal heals 5, ending at 30 HP (got {p.Hero.Health})");

        // Fatal-save proof: 2-HP hero attacks a 3-Attack minion with 5-Attack Lifesteal weapon -> 2 - 3 + 5 = 4 HP, survives!
        var gSave = WildGame();
        var pSave = gSave.Player1;
        Play(gSave, pSave, "RLK_067");
        pSave.Hero.Damage = 28; // 2 HP
        var def3 = Summon(pSave.Opponent, "CS2_124"); // 3 Attack
        Core2026Proof.Check(gSave.Process(HeroAttackTask.Any(pSave, def3)), "2-HP hero attacks 3-Attack minion with 5-Attack Lifesteal");
        Core2026Proof.Check(gSave.State != State.COMPLETE && !pSave.Hero.IsDead && pSave.Hero.Health == 4,
            $"#965 fatal save: 2 HP - 3 + 5 Lifesteal = 4 HP alive (state={gSave.State}, hp={pSave.Hero.Health})");

        // Fatal-save proof WITH active HealIntentEvent listener (Lightsteed YOP_008) on board!
        var gSteed = WildGame();
        var pSteed = gSteed.Player1;
        Summon(pSteed, "YOP_008"); // Lightsteed subscribes to HealIntentEvent
        Play(gSteed, pSteed, "RLK_067");
        pSteed.Hero.Damage = 28; // 2 HP
        var defSteed = Summon(pSteed.Opponent, "CS2_124"); // 3 Attack
        Core2026Proof.Check(gSteed.Process(HeroAttackTask.Any(pSteed, defSteed)),
            "2-HP hero with Lightsteed on board attacks 3-Attack minion with Ashbringer");
        Core2026Proof.Check(gSteed.State != State.COMPLETE && !pSteed.Hero.IsDead && !pSteed.Hero.ToBeDestroyed && pSteed.Hero.Health == 4,
            $"#965 fatal save + Lightsteed: hero survives at 4 HP (state={gSteed.State}, hp={pSteed.Hero.Health}, tbd={pSteed.Hero.ToBeDestroyed})");

        // Explicit hero destroy must NOT be rescued by Lifesteal (even with Health > 0).
        var gDestroy = WildGame();
        var pDestroy = gDestroy.Player1;
        pDestroy.Hero.Damage = 10;
        pDestroy.Hero.ToBeDestroyed = true;
        HealingRules.Lifesteal(pDestroy.Hero, 5);
        Core2026Proof.Check(pDestroy.Hero.ToBeDestroyed && pDestroy.Hero.Damage == 10,
            $"#965 explicit destroy: Lifesteal must NOT rescue or heal an explicitly destroyed hero (tbd={pDestroy.Hero.ToBeDestroyed}, dmg={pDestroy.Hero.Damage})");

        // Nested triggered damage inside combat (Lifesteal Axe Flinger BRM_016) must NOT merge into combat Lifesteal.
        var gAxe = WildGame(history: true);
        var p1Axe = gAxe.Player1;
        var p2Axe = gAxe.Player2;
        p2Axe.Hero.Damage = 10;
        p2Axe[GameTag.OUTGOING_HEALING_ADJUSTMENT] = 1; // +1 per separate heal: 2 separate heals => (2+1)+(2+1)=6, merged would be (4+1)=5
        var yetiAtk = Summon(p1Axe, "CS2_182"); // 4/5
        yetiAtk.IsExhausted = false;
        var axeFlinger = Summon(p2Axe, "BRM_016"); // 2/5: whenever this takes damage, deal 2 to enemy hero
        axeFlinger.HasLifeSteal = true;
        int axeCursor = gAxe.PowerHistory.Full.Count;
        Core2026Proof.Check(gAxe.Process(MinionAttackTask.Any(p1Axe, yetiAtk, axeFlinger)), "Yeti attacks Lifesteal Axe Flinger");
        var axeLifestealBlocks = gAxe.PowerHistory.Full.Skip(axeCursor).OfType<PowerHistoryBlockStart>()
            .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == axeFlinger.Id && b.TriggerKeyword == (int)GameTag.LIFESTEAL)
            .ToArray();
        Core2026Proof.Check(axeLifestealBlocks.Length == 2,
            $"#965 nested damage: Axe Flinger triggered damage and combat retaliation must resolve as 2 separate Lifesteal blocks (got {axeLifestealBlocks.Length})");
        Core2026Proof.Check(p2Axe.Hero.Damage == 4,
            $"#965 nested damage: +1 healing bonus applies independently to both heals (2+1)+(2+1)=6 (damage={p2Axe.Hero.Damage}, expected=4)");

        // Class sweep: Lifesteal minion attacking into another Lifesteal minion (both heal after both hits).
        var gMinion = WildGame();
        var p1 = gMinion.Player1;
        var p2 = gMinion.Player2;
        p1.Hero.Damage = 10;
        p2.Hero.Damage = 10;
        var atk = Summon(p1, "CS2_182"); // 4/5
        atk.HasLifeSteal = true;
        atk.IsExhausted = false;
        var def = Summon(p2, "CS2_182"); // 4/5
        def.HasLifeSteal = true;
        Core2026Proof.Check(gMinion.Process(MinionAttackTask.Any(p1, atk, def)), "Lifesteal minion attacks Lifesteal minion");
        Core2026Proof.Check(p1.Hero.Damage == 6 && p2.Hero.Damage == 6,
            $"#965 sweep: both Lifesteal minions heal their heroes for 4 (p1Dmg={p1.Hero.Damage}, p2Dmg={p2.Hero.Damage})");
    }

    private static void TavishUpgradedCompanions()
    {
        var g = WildGame();
        var p = g.Player1;
        // Upgrade Animal Companions using CompanionRules (same path as #400 cards like Spiritspeaker).
        var upgrader = Entity.FromCard(p, Cards.FromId("MEND_300"), zone: p.SetasideZone);
        Core2026Proof.Check(CompanionRules.Upgrade(p, upgrader, 1), "upgrade Animal Companions by +1 Cost");
        var upgradedRoster = CompanionRules.Roster(p);
        Core2026Proof.Check(!upgradedRoster.SequenceEqual(new[] { "NEW1_032", "NEW1_033", "NEW1_034" }),
            "CompanionRules roster upgraded off base tokens");

        // Equip Beaststalker Tavish hero power (AV_113p: Summon Pet).
        p.Hero.HeroPower = (HeroPower)Entity.FromCard(p, Cards.FromId("AV_113p"));
        p.Hero.HeroPower.IsExhausted = false;
        Core2026Proof.Check(g.Process(HeroPowerTask.Any(p)), "use Summon Pet (AV_113p)");
        Core2026Proof.Check(p.BoardZone.Count == 1 && upgradedRoster.Contains(p.BoardZone[0].Card.Id),
            $"#966: AV_113p Summon Pet must summon from upgraded CompanionRules roster (got {p.BoardZone.FirstOrDefault()?.Card.Id}, roster={string.Join(",", upgradedRoster)})");

        // Also check CompanionRules.ExtraSummons applies to Summon Pet.
        p[CompanionRules.ExtraSummons] = 1;
        p.Hero.HeroPower.IsExhausted = false;
        Core2026Proof.Check(g.Process(HeroPowerTask.Any(p)), "use Summon Pet with ExtraSummons=1");
        Core2026Proof.Check(p.BoardZone.Count == 3 && p.BoardZone.All(m => upgradedRoster.Contains(m.Card.Id)),
            $"#966: AV_113p respects ExtraSummons and upgraded roster (count={p.BoardZone.Count})");

        // Class sweep: Open the Cages (DMF_123) also uses upgraded roster.
        var g2 = WildGame();
        var p2 = g2.Player1;
        var upgrader2 = Entity.FromCard(p2, Cards.FromId("MEND_300"), zone: p2.SetasideZone);
        Core2026Proof.Check(CompanionRules.Upgrade(p2, upgrader2, 1), "upgrade roster for DMF_123");
        var roster2 = CompanionRules.Roster(p2);
        Summon(p2, "CS2_101t");
        Summon(p2, "CS2_101t");
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(p2, Add(p2, "DMF_123"))), "play Open the Cages");
        End(g2);
        End(g2); // Back to Player1 turn start -> Open the Cages triggers
        Core2026Proof.Check(p2.SecretZone.Count == 0 && p2.BoardZone.Any(m => roster2.Contains(m.Card.Id)),
            "#966 sweep: Open the Cages (DMF_123) summons from upgraded CompanionRules roster");
    }

    private static void CastsWhenDrawnReplacement()
    {
        // #967 exact repro: ULDA_801t Surprise! Murlocs! draws a replacement card.
        var g = WildGame();
        var p = g.Player1;
        SetDeck(p, "ULDA_801t", "CS2_182");
        Generic.Draw(p);
        Core2026Proof.Check(p.BoardZone.Any(m => m.IsRace(Race.MURLOC)), "ULDA_801t summons Murloc(s)");
        Core2026Proof.Check(p.HandZone.Count == 1 && p.HandZone[0].Card.Id == "CS2_182",
            $"#967: ULDA_801t must draw replacement card (hand={string.Join(",", p.HandZone.Select(c => c.Card.Id))})");

        // Class sweep: ULDA_030 Sand Trap draws a replacement card after removing top 2 cards.
        var g2 = WildGame();
        var p2 = g2.Player1;
        SetDeck(p2, "ULDA_030", "CS2_101t", "CS2_101t", "CS2_182");
        Generic.Draw(p2);
        Core2026Proof.Check(p2.HandZone.Count == 1 && p2.HandZone[0].Card.Id == "CS2_182",
            $"#967 sweep: ULDA_030 Sand Trap must draw replacement card (hand={string.Join(",", p2.HandZone.Select(c => c.Card.Id))})");

        // Class sweep: BAR_721t Olgra, Mankrik's Wife draws a replacement card.
        var g3 = WildGame();
        var p3 = g3.Player1;
        SetDeck(p3, "BAR_721t", "CS2_182");
        Generic.Draw(p3);
        Core2026Proof.Check(p3.BoardZone.Any(m => m.Card.Id == "BAR_721t2"), "BAR_721t summons Mankrik");
        Core2026Proof.Check(p3.HandZone.Count == 1 && p3.HandZone[0].Card.Id == "CS2_182",
            $"#967 sweep: BAR_721t Olgra must draw replacement card (hand={string.Join(",", p3.HandZone.Select(c => c.Card.Id))})");
    }

    private static void BlizzardSnapshotFreeze()
    {
        // #804 exact repro: Blizzard (CS2_028) vs Tower of Ghouls (JAIL_440: "After this minion takes damage, summon two 1/1 Frail Ghouls").
        var g = WildGame();
        var p = g.Player1;
        var tower = Summon(p.Opponent, "JAIL_440"); // 2/7 Tower of Ghouls
        var yeti = Summon(p.Opponent, "CS2_182");   // 4/5 Yeti
        var blizzard = Add(p, "CS2_028");
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, blizzard)), "cast Blizzard");

        Core2026Proof.Check(tower.IsFrozen && tower.Damage == 2, "Tower of Ghouls took 2 damage and is Frozen");
        Core2026Proof.Check(yeti.IsFrozen && yeti.Damage == 2, "Yeti took 2 damage and is Frozen");
        var ghouls = p.Opponent.BoardZone.Where(m => m.Card.Id == "HERO_11bpt").ToArray();
        Core2026Proof.Check(ghouls.Length == 2, $"Tower of Ghouls summoned 2 Frail Ghouls (got {ghouls.Length})");
        Core2026Proof.Check(ghouls.All(gh => !gh.IsFrozen),
            "#804: Blizzard must NOT freeze Frail Ghouls spawned mid-resolution by Tower of Ghouls");

        // Also check Imp Gang Boss (BRM_006) mid-resolution spawn is not frozen.
        var g2 = WildGame();
        var igb = Summon(g2.Player2, "BRM_006");
        Core2026Proof.Check(g2.Process(PlayCardTask.Any(g2.Player1, Add(g2.Player1, "CS2_028"))), "cast Blizzard vs Imp Gang Boss");
        var imp = g2.Player2.BoardZone.Single(m => m.Card.Id == "BRM_006t");
        Core2026Proof.Check(igb.IsFrozen && !imp.IsFrozen, "#804: Imp Gang Boss's newly spawned Imp must NOT be frozen by Blizzard");
    }

    private static void AdaptiveCostInitialHandWire()
    {
        // #465: Draw an AdaptiveCostEffect card (EX1_586 Sea Giant, base 10; or BAR_917 Barrens Scavenger, base 6 -> 1 when deck <= 10).
        // Verify BOTH engine Cost AND wire PowerHistory TAG_CHANGE COST update immediately on hand entry without playing another card.
        var g = WildGame(history: true);
        var p = g.Player1;
        for (int i = 0; i < 4; i++) Summon(p, "CS2_101t"); // 4 minions on board -> Sea Giant costs 10 - 4 = 6.
        SetDeck(p, "EX1_586");
        int drawCursor = g.PowerHistory.Full.Count;
        var drawnGiant = Generic.Draw(p);
        Core2026Proof.Check(drawnGiant.Cost == 6, $"#465 Draw: Sea Giant cost is 6 immediately (got {drawnGiant.Cost})");
        var drawCostTags = g.PowerHistory.Full.Skip(drawCursor).OfType<PowerHistoryTagChange>()
            .Where(tc => tc.EntityId == drawnGiant.Id && tc.Tag == GameTag.COST).ToArray();
        Core2026Proof.Check(drawCostTags.Length > 0 && drawCostTags.Last().Value == 6,
            $"#465 Draw: wire must immediately emit TAG_CHANGE COST=6 on hand entry (tags={string.Join(",", drawCostTags.Select(t => t.Value))})");

        // Also test AddHandPhase directly (e.g. Discover/generated card entering hand).
        int addCursor = g.PowerHistory.Full.Count;
        var generated = Entity.FromCard(p, Cards.FromId("BAR_917")); // Barrens Scavenger: base 6 -> 1 when deck <= 10 (deck is 0)
        Generic.AddHandPhase(p, generated);
        Core2026Proof.Check(generated.Cost == 1, $"#465 AddHandPhase: Barrens Scavenger cost is 1 immediately (got {generated.Cost})");
        var addCostTags = g.PowerHistory.Full.Skip(addCursor).OfType<PowerHistoryTagChange>()
            .Where(tc => tc.EntityId == generated.Id && tc.Tag == GameTag.COST).ToArray();
        Core2026Proof.Check(addCostTags.Length > 0 && addCostTags.Last().Value == 1,
            $"#465 AddHandPhase: wire must immediately emit TAG_CHANGE COST=1 on hand entry (tags={string.Join(",", addCostTags.Select(t => t.Value))})");

        // Also test hand-size AdaptiveCostEffect (Mountain Giant EX1_105) updates in wire when another card is drawn.
        var g2 = WildGame(history: true);
        var p2 = g2.Player1;
        for (int i = 0; i < 3; i++) Add(p2, "CS2_182");
        SetDeck(p2, "EX1_105", "CS2_182");
        int mgCursor = g2.PowerHistory.Full.Count;
        var mg = Generic.Draw(p2); // 3 other cards -> 12 - 3 = 9
        Core2026Proof.Check(mg.Cost == 9, $"#465 Mountain Giant initial cost 9 (got {mg.Cost})");
        var mgInitialTags = g2.PowerHistory.Full.Skip(mgCursor).OfType<PowerHistoryTagChange>()
            .Where(tc => tc.EntityId == mg.Id && tc.Tag == GameTag.COST).ToArray();
        Core2026Proof.Check(mgInitialTags.Length > 0 && mgInitialTags.Last().Value == 9,
            "#465 Mountain Giant emits TAG_CHANGE COST=9 on initial draw");

        int mgNextCursor = g2.PowerHistory.Full.Count;
        Generic.Draw(p2); // 4 other cards -> 12 - 4 = 8
        Core2026Proof.Check(mg.Cost == 8, $"#465 Mountain Giant updates to 8 on next draw (got {mg.Cost})");
        var mgNextTags = g2.PowerHistory.Full.Skip(mgNextCursor).OfType<PowerHistoryTagChange>()
            .Where(tc => tc.EntityId == mg.Id && tc.Tag == GameTag.COST).ToArray();
        Core2026Proof.Check(mgNextTags.Length > 0 && mgNextTags.Last().Value == 8,
            "#465 Mountain Giant emits TAG_CHANGE COST=8 when another card is drawn");

        // Temporary cost overlay proof: Mountain Giant drawn & discounted by Sharp-Eyed Lookout (EDR_950)
        // must still emit immediate TAG_CHANGE COST when the next card is drawn.
        var gOverlay = WildGame(history: true);
        var pOverlay = gOverlay.Player1;
        Add(pOverlay, "CS2_182");
        Add(pOverlay, "CS2_182");
        SetDeck(pOverlay, "EX1_105", "CS2_182");
        var lookout = Add(pOverlay, "EDR_950"); // Battlecry draws EX1_105 (3 cards in hand -> 12-2=10) and adds -1 overlay (-> 9)
        Core2026Proof.Check(gOverlay.Process(PlayCardTask.Any(pOverlay, lookout, null, 0)), "play Sharp-Eyed Lookout");
        var mgOverlaid = pOverlay.HandZone.Single(c => c.Card.Id == "EX1_105");
        Core2026Proof.Check(mgOverlaid.Cost == 9, $"Mountain Giant with Sharp-Eyed Lookout -1 overlay costs 9 (got {mgOverlaid.Cost})");
        int overlayDrawCursor = gOverlay.PowerHistory.Full.Count;
        Generic.Draw(pOverlay); // 4 cards in hand -> 12 - 3 - 1 = 8
        Core2026Proof.Check(mgOverlaid.Cost == 8, $"Overlaid Mountain Giant updates to 8 on next draw (got {mgOverlaid.Cost})");
        var overlayCostTags = gOverlay.PowerHistory.Full.Skip(overlayDrawCursor).OfType<PowerHistoryTagChange>()
            .Where(tc => tc.EntityId == mgOverlaid.Id && tc.Tag == GameTag.COST).ToArray();
        Core2026Proof.Check(overlayCostTags.Length > 0 && overlayCostTags.Last().Value == 8,
            $"#465 overlay: wire must emit TAG_CHANGE COST=8 on next draw despite temporary cost overlay (tags={string.Join(",", overlayCostTags.Select(t => t.Value))})");

        // Fair-view projection parity: Genn (CATA_615) + Mountain Giant (EX1_105) + 3-cost (CS2_124) + Coin (GAME_005).
        // Playing The Coin raises Mountain Giant from 9 (odd) to 10 (even) in BOTH live and projected states,
        // keeping hand parity mixed (10 even, 3 odd) so Genn stays CATA_615 in both.
        var gFair = WildGame(history: false);
        var pFair = gFair.Player1;
        Add(pFair, "EX1_105");
        Add(pFair, "CS2_124");
        var liveCoin = Add(pFair, "GAME_005");
        Add(pFair, "CATA_615"); // Added last so hand already has mixed parity (9 odd, 3 odd, 0 even)
        var liveGiant = pFair.HandZone.Single(c => c.Card.Id == "EX1_105");
        Core2026Proof.Check(liveGiant.Cost == 9, $"Live Mountain Giant starts at 9 (got {liveGiant.Cost})");
        Core2026Proof.Check(pFair.HandZone.Any(c => c.Card.Id == "CATA_615"), "Live Genn starts un-transformed");
        var fair = FairBotState.Create(gFair, pFair.PlayerId, 77, DeckStyle.Control);
        var projGame = fair.FingerprintGame;
        var projPlayer = projGame.Player1;
        var projCoin = projPlayer.HandZone.Single(c => c.Card.Id == "GAME_005");
        var projGiant = projPlayer.HandZone.Single(c => c.Card.Id == "EX1_105");
        Core2026Proof.Check(projGiant.Cost == 9, $"Projected Mountain Giant starts at 9 (got {projGiant.Cost})");

        Core2026Proof.Check(gFair.Process(PlayCardTask.Any(pFair, liveCoin)), "play Coin in live game");
        Core2026Proof.Check(projGame.Process(PlayCardTask.Any(projPlayer, projCoin)), "play Coin in projected fair view");
        Core2026Proof.Check(liveGiant.Cost == 10 && projGiant.Cost == 10,
            $"#465 fair-view parity: Mountain Giant must update 9->10 in both live ({liveGiant.Cost}) and projected ({projGiant.Cost})");
        var liveGenn = pFair.HandZone.Single(c => c.Card.Id == "CATA_615" || c.Card.Id == "CATA_615t");
        var projGenn = projPlayer.HandZone.Single(c => c.Card.Id == "CATA_615" || c.Card.Id == "CATA_615t");
        Core2026Proof.Check(liveGenn.Card.Id == "CATA_615" && projGenn.Card.Id == "CATA_615",
            $"#465 fair-view parity: Genn must stay un-transformed in both live ({liveGenn.Card.Id}) and projected ({projGenn.Card.Id})");
    }
}
