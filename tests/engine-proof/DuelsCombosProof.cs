using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Cross-card combo matrix for Duels: replay/double-cast treasures, cost-reduction passives
/// with Corrupt/Outcast/Spellburst/PlayedCost, Deathrattle/Reborn/summon chains, all 9
/// CountScalingSignatures + Loyal Sidekick + Yogg-tastic Tasties, forged Quel'Delar, and
/// all 5 Mid-Season 1 dual-class treasures.
/// </summary>
internal static class DuelsCombosProof
{
    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "DuelsCombos: " + message);

    internal static void Run()
    {
        ReplayAndDoubleCastMatrix();
        CostReductionAndKeywordMatrix();
        DeathrattleRebornSummonMatrix();
        ScalingAndForgedMatrix();
        DualClassComboMatrix();
        Console.WriteLine("PASS Duels cross-card combo matrix (30 scenarios)");
    }

    private static Game LoadoutGame(CardClass cls, string[] passives, List<Card> deck = null,
        Dictionary<string, int> scriptData = null, int seed = 53)
    {
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = cls,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = deck ?? Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = passives,
            Player1ScriptDataNum1 = scriptData,
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            History = true,
            RandomSeed = seed
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    private static void ClearHand(Controller c)
    {
        foreach (var h in c.HandZone.ToList()) c.SetasideZone.Add(c.HandZone.Remove(h));
    }

    private static HeroPower EquipPower(Game g, string id)
    {
        var hp = (HeroPower)Entity.FromCard(g.Player1, Cards.FromId(id));
        hp[GameTag.ZONE] = (int)Zone.PLAY;
        g.Player1.Hero.HeroPower = hp;
        BasicHeroPowerRules.EnrollPowerAuras(g.Player1, hp);
        return hp;
    }

    // =========================================================================
    // 1. Replay / double-cast treasures x spells, minions, Choose One, Secrets,
    //    Spellburst, full board, Robes of Gaudiness (DALA_735)
    // =========================================================================
    private static void ReplayAndDoubleCastMatrix()
    {
        // C1: Overpowered (PVPDR_SCH_Active05) x damaging spell replays without infinite loop.
        var c1 = NewGame(CardClass.MAGE);
        Play(c1, AddToHand(c1.Player1, "PVPDR_SCH_Active05"));
        int hp0 = c1.Player1.Hero.Health + c1.Player2.Hero.Health;
        Play(c1, AddToHand(c1.Player1, "CS2_029"), c1.Player2.Hero); // Fireball (6 dmg)
        int dmgTotal = hp0 - (c1.Player1.Hero.Health + c1.Player2.Hero.Health);
        Check(dmgTotal == 12, $"C1 Overpowered x Fireball deals 12 total damage (got {dmgTotal})");

        // C2: Overpowered x Choose One spell resolves cleanly without throwing.
        var c2 = NewGame(CardClass.DRUID);
        Play(c2, AddToHand(c2.Player1, "PVPDR_SCH_Active05"));
        c2.Process(PlayCardTask.Any(c2.Player1, AddToHand(c2.Player1, "EX1_160"), chooseOne: 2)); // Power of the Wild -> Panther
        Check(c2.Player1.BoardZone.Interactable.Any(), "C2 Overpowered x Choose One spell replays cleanly");

        // C3: Overpowered x Secret does not duplicate an identical Secret into SecretZone.
        var c3 = NewGame(CardClass.MAGE);
        Play(c3, AddToHand(c3.Player1, "PVPDR_SCH_Active05"));
        Play(c3, AddToHand(c3.Player1, "EX1_287")); // Counterspell
        Check(c3.Player1.SecretZone.Count(s => s.Card.Id == "EX1_287") == 1,
            "C3 Overpowered x Secret keeps at most 1 copy in SecretZone");

        // C4: Overpowered x Spellburst minion replays the minion cleanly without crashing.
        var c4 = NewGame(CardClass.MAGE);
        Play(c4, AddToHand(c4.Player1, "PVPDR_SCH_Active05"));
        Play(c4, AddToHand(c4.Player1, "PVPDR_YOP_MageT3")); // Embercaster (Spellburst)
        Check(c4.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "PVPDR_YOP_MageT3") == 2,
            "C4 Overpowered x Embercaster summons 2 Embercasters");
        int handBeforeSpell = c4.Player1.HandZone.Count;
        Play(c4, AddToHand(c4.Player1, "GAME_005"));
        Check(c4.Player1.HandZone.Count(c => c.Card.Id == "GAME_005") >= 6,
            "C4b both Embercasters trigger Spellburst on cast spell");

        // C5: Overpowered x minion on a full board (6 existing + 1 played = 7) does not overflow or throw.
        var c5 = NewGame(CardClass.MAGE);
        for (int i = 0; i < 6; i++) Summon(c5.Player1, "CS2_231");
        Play(c5, AddToHand(c5.Player1, "PVPDR_SCH_Active05"));
        Play(c5, AddToHand(c5.Player1, "CS2_182"));
        Check(c5.Player1.BoardZone.Interactable.Count() == 7,
            "C5 Overpowered x minion on 6-minion board respects 7-slot cap");

        // C6: Overpowered + Battle Totem (LOOTA_846) x Battlecry minion.
        var c6 = LoadoutGame(CardClass.MAGE, new[] { "LOOTA_846" });
        Play(c6, AddToHand(c6.Player1, "PVPDR_SCH_Active05"));
        int h6 = c6.Player1.HandZone.Count;
        Play(c6, AddToHand(c6.Player1, "EX1_015")); // Novice Engineer (Battlecry: draw 1)
        Check(c6.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "EX1_015") == 2
            && c6.Player1.HandZone.Count == h6 + 4,
            $"C6 Overpowered + Battle Totem draws 4 cards from 2x2 Battlecries (delta={c6.Player1.HandZone.Count - h6})");

        // C7: Overpowered + Robes of Gaudiness (DALA_735): replayed card must NOT lock out the 2nd real play!
        var c7 = NewGame(CardClass.MAGE);
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(c7, Cards.FromId("DALA_735e"), c7.Player1.Hero, c7.Player1);
        Play(c7, AddToHand(c7.Player1, "PVPDR_SCH_Active05")); // 1st play (costs 1)
        var c7Yeti = AddToHand(c7.Player1, "CS2_182");
        c7.AuraUpdate();
        Check(c7Yeti.Cost == 2, $"C7 Robes of Gaudiness halves Yeti Cost to 2 (got {c7Yeti.Cost})");
        Check(c7.Process(PlayCardTask.Any(c7.Player1, c7Yeti)), "C7 2nd real play succeeds under Robes of Gaudiness");
        Check(c7.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_182") == 2,
            "C7 Overpowered replays 2nd card under Robes of Gaudiness");
        var c7Third = AddToHand(c7.Player1, "CS2_231");
        Check(!c7.Player1.Options().Any(o => o.Source?.Id == c7Third.Id),
            "C7 Robes of Gaudiness blocks 3rd manual card play");

        // C8: Overpowered + Zukara the Wild (PVPDR_YOP_DruShaT1): both trigger on 4+ Cost spell without looping.
        var c8 = NewGame(CardClass.MAGE);
        Summon(c8.Player1, "PVPDR_YOP_DruShaT1");
        Play(c8, AddToHand(c8.Player1, "PVPDR_SCH_Active05"));
        int hp8 = c8.Player1.Hero.Health + c8.Player2.Hero.Health;
        Play(c8, AddToHand(c8.Player1, "CS2_029"), c8.Player2.Hero); // Fireball
        int dmg8 = hp8 - (c8.Player1.Hero.Health + c8.Player2.Hero.Health);
        Check(dmg8 == 18, $"C8 Overpowered + Zukara x Fireball casts 3 Fireballs (18 dmg, got {dmg8})");
    }

    // =========================================================================
    // 2. Cost-reduction passives x Corrupt, Outcast, Spellburst, PlayedCost
    // =========================================================================
    private static void CostReductionAndKeywordMatrix()
    {
        // C9: Robes of Shrinking (Passive07) + Corrupt: drawn 5-cost spell discounted to 4 still corrupts a 3-cost card?
        // Playing a card whose PAID/current cost is 4 corrupts a 3-cost card, NOT a 4-cost card.
        var c9 = LoadoutGame(CardClass.PRIEST, new[] { "PVPDR_SCH_Passive07" });
        ClearHand(c9.Player1);
        var corrupt3 = AddToHand(c9.Player1, "DMF_082"); // Darkmoon Statue (3-cost Corrupt)
        var drawn5 = Entity.FromCard(c9.Player1, Cards.FromId("CS1_112")); // Holy Nova (4-cost? Use CS2_032 Flamestrike 7 or CS2_029 Fireball 4)
        drawn5 = Entity.FromCard(c9.Player1, Cards.FromId("CS2_029")); // 4-cost Fireball -> discounted to 3!
        c9.Player1.DeckZone.Add(drawn5);
        SabberStoneCore.Actions.Generic.Draw(c9.Player1);
        c9.AuraUpdate();
        Check(drawn5.Cost == 3, $"C9 Robes of Shrinking discounts Fireball to 3 (got {drawn5.Cost})");
        Play(c9, drawn5, c9.Player2.Hero);
        // 3-cost played does NOT corrupt a 3-cost card (needs strictly higher cost).
        Check(corrupt3.Card.Id == "DMF_082", "C9 discounted 4->3 Fireball does NOT corrupt 3-cost DMF_082");

        // C10: Rhonin's Scrying Orb (Passive05) + Spellburst + Party Portal (Active08): uses PlayedCost (3, not 4).
        var c10 = LoadoutGame(CardClass.MAGE, new[] { "PVPDR_SCH_Passive05" });
        ClearHand(c10.Player1);
        Summon(c10.Player1, "PVPDR_SCH_Active08"); // Party Portal
        var fb10 = AddToHand(c10.Player1, "CS2_029"); // 4-cost -> 3-cost
        c10.AuraUpdate();
        Check(fb10.Cost == 3, $"C10 Rhonin's Scrying Orb discounts Fireball to 3 (got {fb10.Cost})");
        Play(c10, fb10, c10.Player2.Hero);
        var portalSummon = c10.Player1.BoardZone.Interactable.FirstOrDefault(m => m.Card.Id != "PVPDR_SCH_Active08");
        Check(portalSummon != null && portalSummon.Card.Cost == 3,
            $"C10 Party Portal reads PlayedCost=3 under Rhonin's Scrying Orb (got {portalSummon?.Card.Cost})");

        // C11: Khadgar's Scrying Orb (LOOTA_824) + Britz Blazebucket (RogMagT1): summons 2 minions of discounted PlayedCost.
        var c11 = LoadoutGame(CardClass.MAGE, new[] { "LOOTA_824" });
        ClearHand(c11.Player1);
        var b11 = Summon(c11.Player1, "PVPDR_YOP_RogMagT1");
        var fb11 = AddToHand(c11.Player1, "CS2_029"); // 4-cost -> 3-cost
        c11.AuraUpdate();
        Play(c11, fb11, c11.Player2.Hero);
        var b11Summons = c11.Player1.BoardZone.Interactable.Where(m => m.Id != b11.Id).ToList();
        Check(b11Summons.Count == 2 && b11Summons.All(m => m.Card.Cost == 3),
            "C11 Britz Blazebucket uses PaidCost=3 under Khadgar's Scrying Orb");

        // C12: Emerald Goggles (Passive12) + Outcast edge tracking: left-most card shifts when played, next left-most gets -2.
        var c12 = LoadoutGame(CardClass.DEMONHUNTER, new[] { "PVPDR_SCH_Passive12" });
        ClearHand(c12.Player1);
        var outLeft = AddToHand(c12.Player1, "BT_480"); // 1-cost Crimson Sigil Runner (Outcast, floor 1)
        var outNext = AddToHand(c12.Player1, "CS2_182"); // 4-cost Yeti -> shifts to left-most -> 2-cost
        c12.AuraUpdate();
        Check(outLeft.Cost == 1 && outNext.Cost == 4,
            $"C12 Emerald Goggles floors 1-cost at 1 and leaves 2nd card at 4 (got {outLeft.Cost}, {outNext.Cost})");
        int h12 = c12.Player1.HandZone.Count;
        Play(c12, outLeft);
        c12.AuraUpdate();
        Check(c12.Player1.HandZone.Count == h12 && outNext.Cost == 2,
            $"C12 Outcast fires and shifted left-most Yeti drops to 2 (got {outNext.Cost})");

        // C13: Emerald Goggles + Sandy Surprise (Passive32): 4-cost Yeti discounted to 2 gets Stealth!
        var c13 = LoadoutGame(CardClass.ROGUE, new[] { "PVPDR_SCH_Passive12", "PVPDR_SCH_Passive32" });
        ClearHand(c13.Player1);
        var y13 = AddToHand(c13.Player1, "CS2_182");
        c13.AuraUpdate();
        Check(y13.Cost == 2, $"C13 Yeti discounted to 2 by Emerald Goggles (got {y13.Cost})");
        Play(c13, y13);
        Check(((Minion)y13).HasStealth, "C13 Sandy Surprise sees PaidCost=2 and grants Stealth");

        // C14: Recycling (Passive17) + From the Swamp (Passive24): enemy death spawns zombie; zombie death grants Armor.
        var c14 = LoadoutGame(CardClass.WARLOCK, new[] { "PVPDR_SCH_Passive17", "PVPDR_SCH_Passive24" });
        var foe14 = Summon(c14.Player2, "CS2_231");
        foe14.Destroy();
        c14.DeathProcessingAndAuraUpdate();
        var zombie = c14.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "PVPDR_SCH_Passive24t");
        Check(zombie != null && c14.Player1.Hero.Armor == 0,
            "C14 Recycling ignores enemy death while From the Swamp raises 1/1 Zombie");
        zombie.Destroy();
        c14.DeathProcessingAndAuraUpdate();
        Check(c14.Player1.Hero.Armor == 1, "C14 Recycling grants 1 Armor when Bloated Zombie dies");

        // C15: Crystal Gem (Passive14) + Rhonin's Scrying Orb (Passive05): Turn 1 has 2 mana, casts 3-cost Arcane Intellect? (No, 2-cost Frostbolt -> 1 mana left!)
        var c15 = new Game(new GameConfig
        {
            StartPlayer = 1, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive14", "PVPDR_SCH_Passive05" },
            SkipMulligan = true, FillDecks = false, Shuffle = false, History = true, RandomSeed = 53
        });
        c15.StartGame();
        var fb15 = AddToHand(c15.Player1, "CS2_024"); // 2-cost Frostbolt -> 1-cost
        c15.AuraUpdate();
        Check(c15.Player1.RemainingMana == 2 && fb15.Cost == 1, "C15 Crystal Gem + Rhonin's Orb on turn 1");
        Play(c15, fb15, c15.Player2.Hero);
        Check(c15.Player1.RemainingMana == 1, $"C15 1 mana left after playing discounted Frostbolt (got {c15.Player1.RemainingMana})");

        // C16: Plaguebringer (Passive30) + Stormcatcher (YOP_ShamanP1): spells cost (2) less with ZERO Overload!
        var c16 = LoadoutGame(CardClass.SHAMAN, new[] { "PVPDR_SCH_Passive30" });
        ClearHand(c16.Player1);
        EquipPower(c16, "PVPDR_YOP_ShamanP1");
        var ai16 = AddToHand(c16.Player1, "CS2_023"); // 3-cost -> 1-cost
        c16.AuraUpdate();
        Check(ai16.Cost == 1, $"C16 Plaguebringer reduces 3-cost spell to 1 (got {ai16.Cost})");
        Play(c16, ai16);
        Check(c16.Player1.OverloadOwed == 0 && c16.Player1.OverloadLocked == 0,
            "C16 Stormcatcher cancels Plaguebringer's Overload (1)");
    }

    // =========================================================================
    // 3. Deathrattle / Reborn / summon passives x simultaneous deaths,
    //    full board, tokens
    // =========================================================================
    private static void DeathrattleRebornSummonMatrix()
    {
        // C17: Totem of the Dead (LOOTA_845) + Death Games (DMF_Hunterp1): triggers Deathrattle twice.
        var c17 = LoadoutGame(CardClass.HUNTER, new[] { "LOOTA_845" });
        EquipPower(c17, "PVPDR_DMF_Hunterp1");
        Summon(c17.Player1, "EX1_096"); // Loot Hoarder
        int h17 = c17.Player1.HandZone.Count;
        Check(c17.Process(HeroPowerTask.Any(c17.Player1)), "C17 Death Games under Totem of the Dead processes");
        Check(c17.Player1.HandZone.Count == h17 + 2,
            $"C17 Death Games + Totem of the Dead draws 2 cards (delta={c17.Player1.HandZone.Count - h17})");

        // C18: Totem of the Dead + Deathstrider (YOP_HunterT1, script=2): 2 triggers x 2 from Totem = 4 draws!
        var c18 = LoadoutGame(CardClass.HUNTER, new[] { "LOOTA_845" });
        Summon(c18.Player1, "EX1_096");
        int h18 = c18.Player1.HandZone.Count;
        var ds18 = AddToHand(c18.Player1, "PVPDR_YOP_HunterT1");
        ds18[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        Play(c18, ds18);
        Check(c18.Player1.HandZone.Count == h18 + 4,
            $"C18 Deathstrider(2) + Totem of the Dead draws 4 cards (delta={c18.Player1.HandZone.Count - h18})");

        // C19: Mummy Magic (ULDA_005) + Lunar Band (Passive10): played DR minion triggers DR AND gains Reborn.
        var c19 = LoadoutGame(CardClass.PRIEST, new[] { "ULDA_005", "PVPDR_SCH_Passive10" });
        int h19 = c19.Player1.HandZone.Count;
        var hoarder19 = AddToHand(c19.Player1, "EX1_096");
        Play(c19, hoarder19);
        var h19Board = (Minion)hoarder19;
        Check(h19Board[GameTag.REBORN] > 0 && c19.Player1.HandZone.Count == h19 + 1,
            $"C19 Mummy Magic + Lunar Band gives Reborn and triggers DR on play (reborn={h19Board[GameTag.REBORN]}, draw={c19.Player1.HandZone.Count - h19})");
        h19Board.Destroy();
        c19.DeathProcessingAndAuraUpdate();
        var reborn19 = c19.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "EX1_096");
        Check(reborn19 != null && reborn19.Health == 1 && reborn19[GameTag.REBORN] == 0,
            "C19 Mummy Magic Reborn revives Loot Hoarder at 1 Health");

        // C20: Dragonbone Ritual (Passive22) + Totem of the Dead (LOOTA_845) on 6-minion board respects 7-slot cap.
        var c20 = LoadoutGame(CardClass.WARRIOR, new[] { "PVPDR_SCH_Passive22", "LOOTA_845" });
        for (int i = 0; i < 5; i++) Summon(c20.Player1, "CS2_231");
        var d20 = AddToHand(c20.Player1, "NEW1_023"); // Faerie Dragon
        Play(c20, d20); // 6 minions total
        ((Minion)d20).Destroy();
        c20.DeathProcessingAndAuraUpdate();
        // 5 wisps left + up to 2 dormant dragons = 7 total (capped at 7)
        Check(c20.Player1.BoardZone.Count <= 7 && c20.Player1.BoardZone.Count(m => m.Card.Id == "NEW1_023" && m.IsDormant) == 2,
            $"C20 Dragonbone Ritual + Totem of the Dead respects board cap (dormant={c20.Player1.BoardZone.Count(m => m.Card.Id == "NEW1_023" && m.IsDormant)})");

        // C21: Cannibalism (Passive19) + simultaneous board wipe leaves zero crash and buffs only survivors.
        var c21 = LoadoutGame(CardClass.WARRIOR, new[] { "PVPDR_SCH_Passive19" });
        var w0 = Summon(c21.Player1, "CS2_182");
        var w1 = Summon(c21.Player1, "CS2_182");
        var w2 = Summon(c21.Player1, "CS2_182");
        var w3 = Summon(c21.Player1, "CS2_182");
        w1.Destroy(); w2.Destroy();
        c21.DeathProcessingAndAuraUpdate();
        Check(w0.AttackDamage == 5 && w3.AttackDamage == 5,
            $"C21 Cannibalism simultaneous middle wipe buffs edges +1 once (got {w0.AttackDamage}, {w3.AttackDamage})");

        // C22: Cannibalism (Passive19) + Recycling (Passive17) + token death (1/1 Wisp / Recruit).
        var c22 = LoadoutGame(CardClass.PALADIN, new[] { "PVPDR_SCH_Passive19", "PVPDR_SCH_Passive17" });
        var left = Summon(c22.Player1, "CS2_182");
        var tok = Summon(c22.Player1, "CS2_101t"); // Silver Hand Recruit token
        var right = Summon(c22.Player1, "CS2_182");
        tok.Destroy();
        c22.DeathProcessingAndAuraUpdate();
        Check(c22.Player1.Hero.Armor == 1 && left.AttackDamage == 5 && right.AttackDamage == 5,
            "C22 Token death triggers both Recycling (+1 Armor) and Cannibalism (+1 Atk to neighbors)");

        // C23: From the Swamp (Passive24) on a full 7-minion board does not overflow.
        var c23 = LoadoutGame(CardClass.WARLOCK, new[] { "PVPDR_SCH_Passive24" });
        for (int i = 0; i < 7; i++) Summon(c23.Player1, "CS2_231");
        Summon(c23.Player2, "CS2_231").Destroy();
        c23.DeathProcessingAndAuraUpdate();
        Check(c23.Player1.BoardZone.Count == 7, "C23 From the Swamp on full board does not overflow 7 slots");
    }

    // =========================================================================
    // 4. Scaling cards: Loyal Sidekick, Yogg-tastic Tasties, all 9
    //    CountScalingSignatures, and forged Quel'Delar
    // =========================================================================
    private static void ScalingAndForgedMatrix()
    {
        // C24: Loyal Sidekick (PVPDR_SCH_Active26) scales cleanly at 0, 5, and 11 wins.
        foreach (int wins in new[] { 0, 5, 11 })
        {
            var g = NewGame(CardClass.WARRIOR);
            var sk = AddToHand(g.Player1, "PVPDR_SCH_Active26");
            sk[GameTag.TAG_SCRIPT_DATA_NUM_1] = wins;
            Play(g, sk);
            var m = (Minion)sk;
            Check(m.AttackDamage == 2 + wins && m.BaseHealth == 2 + wins,
                $"C24 Loyal Sidekick at {wins} wins is {2 + wins}/{2 + wins} (got {m.AttackDamage}/{m.BaseHealth})");
        }

        // C25: Yogg-tastic Tasties (PVPDR_YOP_MageT1) clamps cost reduction at 0 and spins cleanly.
        var yogg = NewGame(CardClass.MAGE);
        var yt = AddToHand(yogg.Player1, "PVPDR_YOP_MageT1");
        yt[GameTag.TAG_SCRIPT_DATA_NUM_1] = 15; // exceeds base cost 10
        yogg.AuraUpdate();
        Check(yt.Cost == 0, $"C25 Yogg-tastic Tasties floors Cost at 0 (got {yt.Cost})");
        Play(yogg, yt);

        // C26: All 9 CountScalingSignatures honor TAG_SCRIPT_DATA_NUM_1 = 2 via GameConfig.Player1ScriptDataNum1.
        var scriptData = new Dictionary<string, int>
        {
            ["PVPDR_SCH_Warlockt5"] = 2,
            ["PVPDR_YOP_DemonHuntert2"] = 2,
            ["PVPDR_YOP_DruidT1"] = 2,
            ["PVPDR_YOP_HunterT1"] = 2,
            ["PVPDR_YOP_PaladinT1"] = 2,
            ["PVPDR_YOP_PriestT2"] = 2,
            ["PVPDR_YOP_RogueT1"] = 2,
            ["PVPDR_YOP_ShamanT1"] = 2,
            ["PVPDR_YOP_WarriorT1"] = 2
        };
        var sdGame = LoadoutGame(CardClass.WARRIOR, Array.Empty<string>(), scriptData: scriptData);
        foreach (var kv in scriptData)
        {
            var e = AddToHand(sdGame.Player1, kv.Key);
            Check(e[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
                $"C26 {kv.Key} receives TAG_SCRIPT_DATA_NUM_1=2 from GameConfig (got {e[GameTag.TAG_SCRIPT_DATA_NUM_1]})");
            sdGame.Player1.HandZone.Remove(e);
        }

        // Verify all 9 actually execute at N=2 (Demonizer, Blade of Quickening, Awakened Ancient, Deathstrider,
        // Favored Racer, Herald of the Scaled Ones, Green Tortollan Shell, Payload Totem Specialist, Scrapmetal Demolitionist).
        // Quick focused execution checks:
        var war = LoadoutGame(CardClass.WARLOCK, Array.Empty<string>(), scriptData: scriptData);
        ClearHand(war.Player1);
        Play(war, AddToHand(war.Player1, "PVPDR_SCH_Warlockt5"));
        Check(war.Player1.HandZone.Count == 2, "C26a Demonizer N=2 adds 2 Demons");

        var dh26 = LoadoutGame(CardClass.DEMONHUNTER, Array.Empty<string>(), scriptData: scriptData);
        dh26.Player1.DeckZone.Add(Entity.FromCard(dh26.Player1, Cards.FromId("BT_480")));
        dh26.Player1.DeckZone.Add(Entity.FromCard(dh26.Player1, Cards.FromId("BT_491")));
        var dh26Ids = dh26.Player1.HandZone.Select(x => x.Id).ToHashSet();
        Play(dh26, AddToHand(dh26.Player1, "PVPDR_YOP_DemonHuntert2"));
        Check(dh26.Player1.HandZone.Count(x => !dh26Ids.Contains(x.Id)) == 2, "C26b Blade of Quickening N=2 draws 2 Outcasts");

        var dr26 = LoadoutGame(CardClass.DRUID, Array.Empty<string>(), scriptData: scriptData);
        int dr26H = dr26.Player1.HandZone.Count;
        Play(dr26, AddToHand(dr26.Player1, "PVPDR_YOP_DruidT1"), dr26.Player2.Hero);
        Check(dr26.Player1.HandZone.Count == dr26H + 2 && dr26.Player2.Hero.Damage == 2 && dr26.Player1.Hero.Armor == 2,
            "C26c Awakened Ancient N=2 draws 2, deals 2, gains 2 Armor");

        var hu26 = LoadoutGame(CardClass.HUNTER, Array.Empty<string>(), scriptData: scriptData);
        Summon(hu26.Player1, "EX1_096");
        int hu26H = hu26.Player1.HandZone.Count;
        Play(hu26, AddToHand(hu26.Player1, "PVPDR_YOP_HunterT1"));
        Check(hu26.Player1.HandZone.Count == hu26H + 2, "C26d Deathstrider N=2 triggers DR twice");

        var pa26 = LoadoutGame(CardClass.PALADIN, Array.Empty<string>(), scriptData: scriptData);
        Play(pa26, AddToHand(pa26.Player1, "PVPDR_YOP_PaladinT1"));
        var pa26M = pa26.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_YOP_PaladinT1");
        Check((pa26M.AppliedEnchantments?.Count ?? 0) >= 2 || pa26M.AttackDamage > 3 || pa26M.BaseHealth > 3,
            "C26e Favored Racer N=2 casts 2 Blessings");

        var pr26 = LoadoutGame(CardClass.PRIEST, Array.Empty<string>(), scriptData: scriptData);
        int pr26H = pr26.Player1.HandZone.Count;
        Play(pr26, AddToHand(pr26.Player1, "PVPDR_YOP_PriestT2"));
        Check(pr26.Player1.HandZone.Count == pr26H + 2, "C26f Herald of the Scaled Ones N=2 adds 2 Dragons");

        var ro26 = LoadoutGame(CardClass.ROGUE, Array.Empty<string>(), scriptData: scriptData);
        Summon(ro26.Player2, "CS2_182"); Summon(ro26.Player2, "CS2_120"); Summon(ro26.Player2, "CS2_231");
        Play(ro26, AddToHand(ro26.Player1, "PVPDR_YOP_RogueT1"));
        Check(ro26.Player2.BoardZone.Interactable.Count() == 1, "C26g Green Tortollan Shell N=2 bounces 2 enemies");

        var sh26 = LoadoutGame(CardClass.SHAMAN, Array.Empty<string>(), scriptData: scriptData);
        int sh26H = sh26.Player1.HandZone.Count;
        Play(sh26, AddToHand(sh26.Player1, "PVPDR_YOP_ShamanT1"));
        Check(sh26.Player1.HandZone.Count == sh26H + 2, "C26h Payload Totem Specialist N=2 adds 2 Totems");

        var wr26 = LoadoutGame(CardClass.WARRIOR, Array.Empty<string>(), scriptData: scriptData);
        Play(wr26, AddToHand(wr26.Player1, "PVPDR_YOP_WarriorT1"));
        Check(wr26.Player1.Hero.Armor == 5 && wr26.Player2.DeckZone.Count(c => c.Card.Id == "PVPDR_YOP_WarriorP1s1") == 2,
            "C26i Scrapmetal Demolitionist N=2 gains 5 Armor and shuffles 2 Bombs");

        // C27: Forged Quel'Delar (PVPDR_SCH_Active25) + Pillage the Fallen (Passive16) when broken on attack.
        var qdDeck = Enumerable.Repeat(Cards.FromId("CS2_182"), 12).Append(Cards.FromId("PVPDR_SCH_Active25")).ToList();
        var qd = LoadoutGame(CardClass.WARRIOR, new[] { "PVPDR_SCH_Passive16" }, deck: qdDeck);
        var qdCard = qd.Player1.HandZone.Single(c => c.Card.Id == "PVPDR_SCH_Active25");
        var qdEnemy = Summon(qd.Player2, "CS2_182");
        Play(qd, qdCard);
        qd.Player1.Hero.Weapon.Damage = qd.Player1.Hero.Weapon.Durability - 1;
        Check(qd.Process(HeroAttackTask.Any(qd.Player1, qd.Player2.Hero)), "C27 Quel'Delar final swing");
        Check(qd.Player2.Hero.Damage == 8 && qdEnemy.Damage == 4
            && qd.Player1.Hero.Weapon != null && qd.Player1.Hero.Weapon.Card.Cost == 6,
            $"C27 Quel'Delar AoE fires and Pillage replaces with 6-cost weapon (heroDmg={qd.Player2.Hero.Damage}, wepCost={qd.Player1.Hero.Weapon?.Card.Cost})");
    }

    // =========================================================================
    // 5. All 5 Mid-Season 1 dual-class treasures in combo contexts
    // =========================================================================
    private static void DualClassComboMatrix()
    {
        // C28: Traktamer Aelessa (PVPDR_YOP_DemHun) + Carrot on a Stick (PVPDR_YOP_HunterT2, 1/3).
        var c28 = NewGame(CardClass.HUNTER);
        Summon(c28.Player1, "PVPDR_YOP_DemHun");
        Play(c28, AddToHand(c28.Player1, "PVPDR_YOP_HunterT2")); // 1/3 Weapon
        int hp28 = c28.Player2.Hero.Damage;
        c28.Process(HeroAttackTask.Any(c28.Player1, c28.Player2.Hero));
        var compIds28 = new HashSet<string> { "SCH_600t1", "SCH_600t2", "SCH_600t3" };
        Check(c28.Player1.BoardZone.Interactable.Any(m => compIds28.Contains(m.Card.Id))
            && c28.Player2.Hero.Damage >= hp28 + 2,
            $"C28 Traktamer Aelessa + Carrot on a Stick summons Demon Companion attacking target (dmg={c28.Player2.Hero.Damage - hp28})");

        // C29: Joras Thuldoom (PVPDR_YOP_LocPriT1) HEAL branch on your turn summons a copy; enemy-turn damage does not.
        var c29 = NewGame(CardClass.PRIEST);
        c29.Player1.Hero.Damage = 5;
        Summon(c29.Player1, "PVPDR_YOP_LocPriT1");
        new SabberStoneCore.Tasks.SimpleTasks.HealTask(3, SabberStoneCore.Tasks.SimpleTasks.EntityType.HERO)
            .Process(c29, c29.Player1, c29.Player1.Hero, c29.Player1.Hero);
        c29.DeathProcessingAndAuraUpdate();
        Check(c29.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "PVPDR_YOP_LocPriT1") == 2,
            "C29 Joras Thuldoom summons a copy when Hero is healed on own turn");
        Core2026Proof.End(c29); // enemy turn
        c29.Player1.Hero.TakeDamage(c29.Player2.Hero, 2);
        c29.DeathProcessingAndAuraUpdate();
        Check(c29.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "PVPDR_YOP_LocPriT1") == 2,
            "C29 Joras Thuldoom ignores damage on opponent's turn");

        // C30: Su Leadfoot (PVPDR_YOP_WarPalT1) + Zukara (PVPDR_YOP_DruShaT1) + Britz Blazebucket (PVPDR_YOP_RogMagT1).
        var c30 = NewGame(CardClass.MAGE);
        Summon(c30.Player1, "PVPDR_YOP_WarPalT1");
        Summon(c30.Player1, "PVPDR_YOP_DruShaT1");
        Summon(c30.Player1, "PVPDR_YOP_RogMagT1");
        Play(c30, AddToHand(c30.Player1, "CS2_029"), c30.Player2.Hero); // 4-cost Fireball -> Zukara replays -> Britz summons 2x4-cost -> Su gives DS+Rush!
        var spawned30 = c30.Player1.BoardZone.Interactable
            .Where(m => m.Card.Id != "PVPDR_YOP_WarPalT1" && m.Card.Id != "PVPDR_YOP_DruShaT1" && m.Card.Id != "PVPDR_YOP_RogMagT1")
            .ToList();
        Check(spawned30.Count >= 2 && spawned30.All(m => m.HasDivineShield && m.IsRush),
            $"C30 Su + Zukara + Britz gives DS+Rush to spawned minions (count={spawned30.Count})");
    }
}
