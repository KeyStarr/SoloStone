using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineGame = SabberStoneCore.Model.Game;
using NativeOption = PegasusGame.Option;

internal static partial class Program
{
    private static void DuelsAdmissionHistory(string onlyCard = null)
    {
        // Hero Powers (targeted, Choose One, summon, attack-arming)
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Magep3") AdmitDuelsHeroPowerWyrmBolt();
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Druidp3") AdmitDuelsHeroPowerNaturesGifts();
        if (onlyCard == null || onlyCard == "PVPDR_DMF_Paladinp1") AdmitDuelsHeroPowerBringOnRecruits();
        if (onlyCard == null || onlyCard == "PVPDR_SCH_DemonHunterp1") AdmitDuelsHeroPowerInfernalStrike();

        // Signature Treasures (minion, spell, weapon, Corrupt Discover, Spellburst, dual-class)
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Warlockt5") AdmitDuelsSignatureDemonizer();
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Priestt1") AdmitDuelsSignatureFracturedSpirits();
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Paladint1") AdmitDuelsSignatureRoyalGreatsword();
        if (onlyCard == null || onlyCard == "PVPDR_DMF_Warlockt3") AdmitDuelsSignatureGiftOfOldGods();
        if (onlyCard == null || onlyCard == "PVPDR_DMF_Priestt2") AdmitDuelsSignatureDropletOfInsanity();
        if (onlyCard == null || onlyCard == "PVPDR_YOP_WarPalT1") AdmitDuelsSignatureSuLeadfoot();

        // Active Treasures (Overpowered, Scroll of Confusion, Quel'Delar)
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Active05") AdmitDuelsActiveOverpowered();
        if (onlyCard == null || onlyCard == "LOOTA_839") AdmitDuelsActiveScrollOfConfusion();
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Active25") AdmitDuelsActiveQuelDelar();

        // Passives (Small Pouches, Rocket Backpacks, Recycling, Cannibalism)
        if (onlyCard == null || onlyCard == "PVPDR_SCH_Passive19") AdmitDuelsPassivesBundle();
    }

    private static (Capture Capture, NativeMatch Match, EngineGame Game, Controller Human, Controller Boss) StartDuelsAdmission(
        string heroId,
        string heroPowerId,
        string[] hand = null,
        string[] board = null,
        string[] npcBoard = null,
        string[] deck = null,
        string[] loadout = null,
        Dictionary<string, int> scriptData = null,
        int seed = 7101)
    {
        var encounter = new EncounterSpec
        {
            PlayerHero = heroId,
            PlayerHeroPower = heroPowerId,
            PlayerDeck = deck ?? Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerStartingHealth = 25,
            PlayerHand = hand,
            PlayerBoard = board,
            PlayerLoadout = loadout,
            PlayerScriptDataNum1 = scriptData,
            NpcHero = "PVPDR_Hero_Rattlegore",
            NpcHeroPower = "PVPDR_SCH_Warriorp1",
            NpcDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            NpcBoard = npcBoard,
            NpcCoin = false,
            FirstPlayer = 1,
            MissionId = 3466,
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", seed)
        {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game;
        return (capture, match, game, game.Player1, game.Player2);
    }

    private static void SendPowerOption(NativeMatch match, Capture capture, int sourceId, int targetId = 0, int subOption = -1, int position = 0)
    {
        var options = capture.Last<AllOptions>(14);
        int index = options.Options.FindIndex(o => o.Type_ == NativeOption.Type.POWER && o.MainOption?.Id == sourceId);
        Check(index >= 0, "Duels admission options lack source entity " + sourceId);
        match.SendOption(options.Id, index, targetId, subOption, position);
    }

    private static void ResolveOpenChoices(NativeMatch match, Capture capture, Controller human, int max = 6)
    {
        for (int i = 0; i < max && human.Choice != null; i++)
        {
            var choice = capture.Last<EntityChoices>(17);
            match.SendChoices(choice.Id, new List<int> { choice.Entities[0] });
        }
    }

    private static void AdmitDuelsHeroPowerWyrmBolt()
    {
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Mozaki", "PVPDR_SCH_Magep3", npcBoard: new[] { "CS2_231" });
        var target = boss.BoardZone.Interactable.Single();
        SendPowerOption(match, capture, human.Hero.HeroPower.Id, target.Id);
        Check(target.Zone == boss.GraveyardZone && human.BoardZone.Interactable.Any(m => m.Card.Id == "NEW1_012"),
            "Duels admission Wyrm Bolt kills minion and summons Mana Wyrm");
        AdmitFixture("duels-hp", "PVPDR_SCH_Magep3", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsHeroPowerNaturesGifts()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Omu", "PVPDR_SCH_Druidp3");
        var options = capture.Last<AllOptions>(14);
        int hpIdx = options.Options.FindIndex(o => o.MainOption?.Id == human.Hero.HeroPower.Id);
        Check(hpIdx >= 0 && options.Options[hpIdx].SubOptions.Count == 2,
            "Duels admission Nature's Gifts offers 2 Choose One sub-options");
        match.SendOption(options.Id, hpIdx, 0, 0, 0);
        Check(human.Hero.AttackDamage == 2, "Duels admission Nature's Gifts sub-option 0 grants +2 Attack");
        AdmitFixture("duels-hp", "PVPDR_SCH_Druidp3", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsHeroPowerBringOnRecruits()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Turalyon", "PVPDR_DMF_Paladinp1");
        int handBefore = human.HandZone.Count;
        SendPowerOption(match, capture, human.Hero.HeroPower.Id);
        Check(human.BoardZone.Interactable.Any(m => m.Card.Id == "CS2_101t") && human.HandZone.Count == handBefore + 1,
            "Duels admission Bring on Recruits summons and adds a Recruit");
        AdmitFixture("duels-hp", "PVPDR_DMF_Paladinp1", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsHeroPowerInfernalStrike()
    {
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Stelina", "PVPDR_SCH_DemonHunterp1", npcBoard: new[] { "CS2_231" });
        var target = boss.BoardZone.Interactable.Single();
        SendPowerOption(match, capture, human.Hero.HeroPower.Id);
        Check(human.Hero.AttackDamage == 1, "Duels admission Infernal Strike grants +1 Attack");
        SendPowerOption(match, capture, human.Hero.Id, target.Id);
        Check(target.Zone == boss.GraveyardZone && human.HandZone.Any(c => c.Card.Id == "BT_175t"),
            "Duels admission Infernal Strike adds Second Slice on minion kill");
        AdmitFixture("duels-hp", "PVPDR_SCH_DemonHunterp1", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsSignatureDemonizer()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Willow", "PVPDR_SCH_Warlockp3",
            hand: new[] { "PVPDR_SCH_Warlockt5" },
            scriptData: new Dictionary<string, int> { ["PVPDR_SCH_Warlockt5"] = 2 });
        int handBefore = human.HandZone.Count;
        var card = human.HandZone.Single(c => c.Card.Id == "PVPDR_SCH_Warlockt5");
        SendPowerOption(match, capture, card.Id, position: 1);
        Check(human.HandZone.Count == handBefore - 1 + 2,
            "Duels admission Demonizer adds 2 Demons using script data");
        AdmitFixture("duels-sig", "PVPDR_SCH_Warlockt5", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsSignatureFracturedSpirits()
    {
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Illucia", "PVPDR_SCH_Priestp1",
            hand: new[] { "PVPDR_SCH_Priestt1" }, npcBoard: new[] { "CS2_125" });
        var target = boss.BoardZone.Interactable.Single();
        var card = human.HandZone.Single(c => c.Card.Id == "PVPDR_SCH_Priestt1");
        SendPowerOption(match, capture, card.Id, target.Id);
        Check(target.IsSilenced && human.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_125") == 2,
            "Duels admission Fractured Spirits copies target twice and silences original");
        AdmitFixture("duels-sig", "PVPDR_SCH_Priestt1", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsSignatureRoyalGreatsword()
    {
        var deck = Enumerable.Repeat("CS2_182", 14).Append("EX1_298").ToArray();
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Turalyon", "PVPDR_SCH_Paladinp1",
            hand: new[] { "PVPDR_SCH_Paladint1" }, deck: deck);
        var card = human.HandZone.Single(c => c.Card.Id == "PVPDR_SCH_Paladint1");
        SendPowerOption(match, capture, card.Id);
        SendPowerOption(match, capture, human.Hero.Id, boss.Hero.Id);
        Check(human.BoardZone.Interactable.Any(m => m.Card.Id == "EX1_298"),
            "Duels admission Royal Greatsword summons Legendary from deck on swing");
        AdmitFixture("duels-sig", "PVPDR_SCH_Paladint1", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsSignatureGiftOfOldGods()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Willow", "PVPDR_SCH_Warlockp3",
            hand: new[] { "PVPDR_DMF_Warlockt3" });
        int handBefore = human.HandZone.Count;
        var card = human.HandZone.Single(c => c.Card.Id == "PVPDR_DMF_Warlockt3");
        SendPowerOption(match, capture, card.Id);
        ResolveOpenChoices(match, capture, human, 4);
        Check(human.Choice == null && human.HandZone.Count == handBefore - 1 + 2,
            "Duels admission Gift of the Old Gods completes 2 Corrupt Discovers");
        AdmitFixture("duels-sig", "PVPDR_DMF_Warlockt3", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsSignatureDropletOfInsanity()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Illucia", "PVPDR_SCH_Priestp1",
            hand: new[] { "PVPDR_DMF_Priestt2", "GAME_005" });
        var droplet = human.HandZone.Single(c => c.Card.Id == "PVPDR_DMF_Priestt2");
        SendPowerOption(match, capture, droplet.Id, position: 1);
        int handBefore = human.HandZone.Count;
        var coin = human.HandZone.Single(c => c.Card.Id == "GAME_005");
        SendPowerOption(match, capture, coin.Id);
        Check(human.HandZone.Count == handBefore - 1 + 2,
            "Duels admission Droplet of Insanity Spellburst adds 2 Corrupted cards");
        AdmitFixture("duels-sig", "PVPDR_DMF_Priestt2", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsSignatureSuLeadfoot()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Turalyon", "PVPDR_SCH_Paladinp1",
            hand: new[] { "PVPDR_YOP_WarPalT1", "CS2_231" });
        var su = human.HandZone.Single(c => c.Card.Id == "PVPDR_YOP_WarPalT1");
        SendPowerOption(match, capture, su.Id, position: 1);
        var wisp = human.HandZone.Single(c => c.Card.Id == "CS2_231");
        SendPowerOption(match, capture, wisp.Id, position: 2);
        var boardWisp = human.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_231");
        Check(boardWisp.HasDivineShield && boardWisp.IsRush,
            "Duels admission Su Leadfoot grants Divine Shield and Rush");
        AdmitFixture("duels-sig", "PVPDR_YOP_WarPalT1", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsActiveOverpowered()
    {
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Mozaki", "PVPDR_SCH_Magep3",
            hand: new[] { "PVPDR_SCH_Active05", "CS2_189" });
        var op = human.HandZone.Single(c => c.Card.Id == "PVPDR_SCH_Active05");
        SendPowerOption(match, capture, op.Id);
        var archer = human.HandZone.Single(c => c.Card.Id == "CS2_189");
        SendPowerOption(match, capture, archer.Id, targetId: boss.Hero.Id, position: 1);
        int archerCount = human.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_189")
            + human.GraveyardZone.Count(e => e.Card.Id == "CS2_189");
        Check(archerCount == 2,
            "Duels admission Overpowered replays Elven Archer with Battlecry (total=" + archerCount + ")");
        AdmitFixture("duels-active", "PVPDR_SCH_Active05", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsActiveScrollOfConfusion()
    {
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Mozaki", "PVPDR_SCH_Magep3",
            hand: new[] { "LOOTA_839" },
            board: new[] { "CS2_182", "CS2_120" },
            npcBoard: new[] { "CS2_182", "CS2_120" });
        var scroll = human.HandZone.Single(c => c.Card.Id == "LOOTA_839");
        SendPowerOption(match, capture, scroll.Id);
        Check(human.BoardZone.Count + boss.BoardZone.Count == 4,
            "Duels admission Scroll of Confusion preserves all 4 minions");
        AdmitFixture("duels-active", "LOOTA_839", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsActiveQuelDelar()
    {
        var deck = Enumerable.Repeat("CS2_182", 14).Append("PVPDR_SCH_Active25").ToArray();
        var (capture, match, game, human, boss) = StartDuelsAdmission(
            "PVPDR_Hero_Rattlegore", "PVPDR_SCH_Warriorp1",
            deck: deck, npcBoard: new[] { "CS2_182" });
        var qd = human.HandZone.Single(c => c.Card.Id == "PVPDR_SCH_Active25");
        var enemy = boss.BoardZone.Interactable.Single();
        SendPowerOption(match, capture, qd.Id);
        SendPowerOption(match, capture, human.Hero.Id, boss.Hero.Id);
        Check(boss.Hero.Damage == 8 && enemy.Damage == 4,
            "Duels admission Quel'Delar draws at Start of Game and deals 4 AoE on swing");
        AdmitFixture("duels-active", "PVPDR_SCH_Active25", human.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void AdmitDuelsPassivesBundle()
    {
        var (capture, match, game, human, _) = StartDuelsAdmission(
            "PVPDR_Hero_Rattlegore", "PVPDR_SCH_Warriorp1",
            hand: new[] { "CS2_182" },
            board: new[] { "CS2_182", "CS2_182" },
            loadout: new[] { "PVPDR_SCH_Passive08", "PVPDR_SCH_Passive11", "PVPDR_SCH_Passive17", "PVPDR_SCH_Passive19" });
        var yeti = human.HandZone.First(c => c.Card.Id == "CS2_182");
        SendPowerOption(match, capture, yeti.Id, position: 2);
        var placed = (Minion)yeti;
        Check(placed.IsRush, "Duels admission Rocket Backpacks grants Rush to first minion");
        AdmitFixture("duels-passive", "PVPDR_SCH_Passive19", human.PlayerId, capture.HistorySnapshots(), game);
    }
}
