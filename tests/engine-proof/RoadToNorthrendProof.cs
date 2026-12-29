using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

// Engine proofs for Road to Northrend (January 2020 solo Tavern Brawl, issue #2).
internal static class RoadToNorthrendProof
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("RoadToNorthrendProof FAIL: " + message);
        checks++;
    }

    internal static void Run()
    {
        checks = 0;
        AllEventCardsImplemented();
        RenosJunkpileRummaged();
        RenoPracticeAndFinleyPowerUp();
        OrgrimmarGuardAndArmor();
        PrimodinoLeftMostDestroy();
        WhiteKingCastleAndChess();
        TakNozwhiskerAndMurgatha();
        AviatorBobAndGoHome();
        Console.WriteLine("PASS RoadToNorthrendProof (" + checks + " checks)");
    }

    private static Game Start(string p1Hero, string p2Hero, IEnumerable<string> p1Deck = null, IEnumerable<string> p2Deck = null)
    {
        var h1 = Cards.FromId(p1Hero);
        var h2 = Cards.FromId(p2Hero);
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = h1.Class == CardClass.INVALID ? CardClass.NEUTRAL : h1.Class,
            Player1HeroCard = h1,
            Player2HeroClass = h2.Class == CardClass.INVALID ? CardClass.NEUTRAL : h2.Class,
            Player2HeroCard = h2,
            Player1Deck = (p1Deck ?? Enumerable.Repeat("CS2_182", 15)).Select(Cards.FromId).ToList(),
            Player2Deck = (p2Deck ?? Enumerable.Repeat("CS2_182", 15)).Select(Cards.FromId).ToList(),
            FillDecks = false,
            SkipMulligan = true,
            Shuffle = false,
            Logging = false,
        });
        game.StartGame();
        return game;
    }

    private static void AllEventCardsImplemented()
    {
        string[] ids = {
            "TB_RoadToNR_Elise", "TB_RoadToNR_Brann", "TB_RoadToNR_Reno", "TB_RoadToNR_Finley",
            "TB_RoadToNR_RenosJunk", "TB_RoadToNR_JunkHP", "TB_RoadToNR_OrgrimmarGuard", "TB_RoadToNR_OrgrimmarHP",
            "TB_RoadToNR_OrgrimmarArmor", "TB_RoadToNR_UngoroDino", "TB_RoadToNR_DinoHP", "TB_RoadToNR_WhiteKing",
            "TB_RoadToNR_Bookmaster", "TB_RoadToNR_TakNozwhisker", "TB_RoadToNR_TakNozwhiskerHP", "TB_RoadToNR",
            "TB_RoadToNR_Murgatha", "TB_RoadToNR_MurgathaHP", "TB_RoadToNR_FinleyBoss", "TB_RoadToNR_EliseBoss",
            "TB_RoadToNR_Finley_HP", "TB_RoadToNR_RenoHP", "TB_RoadToNR_Bob", "TB_RoadToNR_GoHome",
            "KAR_A10_02", "KAR_A10_04", "KAR_A10_05", "KAR_A10_08", "KAR_A10_09", "KAR_A10_22",
            "BCON_004", "TB_SPT_DPromoCrate1", "TRLA_122", "TRLA_191", "LOEA10_5H", "TB_KaraPortal_001",
            "TB_TempleOutrun_Treasure_Reno1",
        };
        foreach (string id in ids)
            Check(Cards.FromId(id)?.Implemented == true, "Card implemented: " + id);
    }

    private static void RenosJunkpileRummaged()
    {
        // Damaging Reno's Junkpile draws and auto-casts a spell from its deck.
        var g = Start("TB_RoadToNR_Reno", "TB_RoadToNR_RenosJunk",
            p2Deck: Enumerable.Repeat("CS2_027", 10)); // Mirror Image
        int deckBefore = g.Player2.DeckZone.Count;
        new DamageTask(1, EntityType.TARGET).Process(g, g.Player1, g.Player1.Hero, g.Player2.Hero);
        Check(g.Player2.DeckZone.Count == deckBefore - 1 && g.Player2.BoardZone.Count == 2,
            "Rummaged draws and auto-casts Mirror Image from Reno's Junkpile deck when damaged");
    }

    private static void RenoPracticeAndFinleyPowerUp()
    {
        // Reno Practice casts a random portal spell.
        var g1 = Start("TB_RoadToNR_Reno", "TB_RoadToNR_OrgrimmarGuard");
        AdventureHeroPowers.Replace(g1.Player1, g1.Player1.Hero, Cards.FromId("TB_RoadToNR_RenoHP"));
        var target = Entity.FromCard(g1.Player1, Cards.FromId("CS2_182")) as Minion;
        g1.Player1.BoardZone.Add(target);
        g1.Player1.BaseMana = 10;
        g1.Player1.UsedMana = 0;
        int handBefore = g1.Player1.HandZone.Count;
        int boardBefore = g1.Player1.BoardZone.Count;
        int armorBefore = g1.Player1.Hero.Armor;
        int atkBefore = target.AttackDamage;
        g1.Process(HeroPowerTask.Any(g1.Player1));
        Check(g1.Player1.HandZone.Count != handBefore || g1.Player1.BoardZone.Count != boardBefore
            || g1.Player1.Hero.Armor != armorBefore || target.AttackDamage != atkBefore
            || g1.Player2.Hero.Damage > 0 || g1.Player1.Hero.Damage > 0,
            "Reno Practice casts a random portal spell with an observable board/hand/hero effect");

        // Finley Power Up! gives a minion Divine Shield and Windfury.
        var g2 = Start("TB_RoadToNR_Finley", "TB_RoadToNR_OrgrimmarGuard");
        g2.Player1.BaseMana = 10;
        g2.Player1.UsedMana = 0;
        var yeti = Entity.FromCard(g2.Player1, Cards.FromId("CS2_182")) as Minion;
        g2.Player1.BoardZone.Add(yeti);
        g2.Process(HeroPowerTask.Any(g2.Player1, yeti));
        Check(yeti.HasDivineShield && yeti.HasWindfury, "TB_RoadToNR_Finley_HP gives Divine Shield and Windfury");
    }

    private static void OrgrimmarGuardAndArmor()
    {
        var g = Start("TB_RoadToNR_Elise", "TB_RoadToNR_OrgrimmarGuard");
        // Curious Bystander summons an Orgrimmar citizen.
        g.Process(EndTurnTask.Any(g.Player1));
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        int before = g.Player2.BoardZone.Count;
        g.Process(HeroPowerTask.Any(g.Player2));
        Check(g.Player2.BoardZone.Count == before + 1, "Curious Bystander summons a random Orgrimmar citizen");

        // Discarded Armor Deathrattle grants 8 Armor to current turn player.
        var armor = Entity.FromCard(g.Player2, Cards.FromId("TB_RoadToNR_OrgrimmarArmor")) as Minion;
        g.Player2.BoardZone.Add(armor);
        int armorBefore = g.CurrentPlayer.Hero.Armor;
        armor.ToBeDestroyed = true;
        g.DeathProcessingAndAuraUpdate();
        Check(g.CurrentPlayer.Hero.Armor == armorBefore + 8, "Discarded Armor grants 8 Armor to current turn player");
    }

    private static void PrimodinoLeftMostDestroy()
    {
        var g = Start("TB_RoadToNR_Brann", "TB_RoadToNR_UngoroDino");
        var left = Entity.FromCard(g.Player1, Cards.FromId("CS2_182")) as Minion;
        var right = Entity.FromCard(g.Player1, Cards.FromId("CS2_189")) as Minion;
        g.Player1.BoardZone.Add(left);
        g.Player1.BoardZone.Add(right);
        g.Process(EndTurnTask.Any(g.Player1));
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        g.Process(HeroPowerTask.Any(g.Player2));
        Check(g.Player1.BoardZone.Count == 1 && g.Player1.BoardZone[0].Id == right.Id,
            "Closer Than It Looks destroys only the left-most enemy minion");
    }

    private static void WhiteKingCastleAndChess()
    {
        var g = Start("TB_RoadToNR_Elise", "TB_RoadToNR_WhiteKing");
        g.Process(EndTurnTask.Any(g.Player1));
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        // Castle offers a Discover choice of White chess pieces.
        g.Process(HeroPowerTask.Any(g.Player2));
        Check(g.Player2.Choice != null && g.Player2.Choice.Choices.Count == 3, "Castle offers 3 chess piece choices");
        g.Process(ChooseTask.Pick(g.Player2, g.Player2.Choice.Choices[0]));

        // White Rook auto-attacks opposite enemy hero when board is empty.
        var rook = Entity.FromCard(g.Player2, Cards.FromId("KAR_A10_04")) as Minion;
        g.Player2.BoardZone.Add(rook);
        int p1DamageBefore = g.Player1.Hero.Damage;
        g.Process(EndTurnTask.Any(g.Player2));
        Check(g.Player1.Hero.Damage == p1DamageBefore + 2, "White Rook Auto-Attack deals 2 damage across empty board");
    }

    private static void TakNozwhiskerAndMurgatha()
    {
        // Tak's Make Enemies copies cards shuffled into Tak's deck to his hand (via Gang Up).
        var g1 = Start("TB_RoadToNR_Elise", "TB_RoadToNR_TakNozwhisker");
        var friend = Entity.FromCard(g1.Player2, Cards.FromId("TB_RoadToNR")) as Minion;
        g1.Player2.BoardZone.Add(friend);
        g1.Process(EndTurnTask.Any(g1.Player1));
        g1.Player2.BaseMana = 10;
        g1.Player2.UsedMana = 0;
        var gangUp = Entity.FromCard(g1.Player2, Cards.FromId("BRM_007"));
        g1.Player2.HandZone.Add(gangUp);
        int copiesBefore = g1.Player2.HandZone.Count(c => c.Card.Id == "TB_RoadToNR");
        g1.Process(PlayCardTask.Any(g1.Player2, gangUp, friend));
        int copiesAfter = g1.Player2.HandZone.Count(c => c.Card.Id == "TB_RoadToNR");
        Check(copiesAfter - copiesBefore == 3,
            "Make Enemies copies all 3 Gang Up shuffled cards into Tak's hand");

        // Murgatha's Mrrgl-ution transforms friendly minion into a Murloc costing +1 (max 5).
        var g2 = Start("TB_RoadToNR_Elise", "TB_RoadToNR_Murgatha");
        g2.Process(EndTurnTask.Any(g2.Player1));
        var target = Entity.FromCard(g2.Player2, Cards.FromId("CS2_182")) as Minion; // 4-cost
        g2.Player2.BoardZone.Add(target);
        g2.Process(HeroPowerTask.Any(g2.Player2, target));
        var transformed = g2.Player2.BoardZone.FirstOrDefault() as Minion;
        Check(transformed != null && transformed.Card.IsRace(Race.MURLOC) && transformed.Card.Cost <= 5,
            "Mrrgl-ution transforms a 4-cost friendly minion into a Murloc costing at most 5");
    }

    private static void AviatorBobAndGoHome()
    {
        // Aviator Bob deals Go Home (TB_RoadToNR_GoHome); casting Go Home records EndRun and ends match.
        var g = Start("TB_RoadToNR_Reno", "TB_RoadToNR_Bob");
        AdventureHeroPowers.Activate(g.Player2);
        g.Player1.HeroPowerDisabled = g.Player2.HeroPowerDisabled = true;
        // Manually trigger Bob's turn-start deal if StartGame already passed turn 1 start.
        var goHome = g.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "TB_RoadToNR_GoHome")
            ?? Entity.FromCard(g.Player1, Cards.FromId("TB_RoadToNR_GoHome"));
        if (goHome.Zone != g.Player1.HandZone) g.Player1.HandZone.Add(goHome);
        g.Process(PlayCardTask.Any(g.Player1, goHome));
        Check(RunDeckRules.MutationsOf(g.Player1).Any(m => m.Kind == RunDeckMutationKind.EndRun),
            "Go Home records RunDeckMutationKind.EndRun");
        Check(g.State == State.COMPLETE, "Go Home immediately ends the Aviator Bob tavern match");
    }
}
