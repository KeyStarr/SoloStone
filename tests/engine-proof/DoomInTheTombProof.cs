using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Engine proofs for Doom in the Tomb (October 2019 solo Tavern Brawl, Weeks 1 & 2, issue #4).
internal static class DoomInTheTombProof
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("DoomInTheTombProof FAIL: " + message);
        checks++;
    }

    internal static void Run()
    {
        checks = 0;
        LazulLeapAndReturnFateful();
        TogwaggleFoolsGold();
        RafaamMasterSchemer();
        HeadlessHorsemanPhaseTransitionAndWin();
        SinisterSquashlingAndPulsingPumpkin();
        BestFriendForeverCombineAndDraw();
        EtherealContractAndCovenant();
        LookWhatIFoundAndScythe();
        Console.WriteLine("PASS DoomInTheTombProof (" + checks + " checks)");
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

    private static void LazulLeapAndReturnFateful()
    {
        // Deck has 1 Deathrattle minion (EX1_029 Leper Gnome) + plain Chillwind Yetis.
        var deck = Enumerable.Repeat("CS2_182", 5).Append("EX1_029").Concat(Enumerable.Repeat("CS2_182", 5)).ToList();
        var g = Start("TB_TempleOutrun_LazulH", "TB_TempleOutrun_Ichabod", p1Deck: deck);
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;

        Check(g.Player1.Hero.HeroPower.Card.Id == "TB_TempleOutrun_Lazul_HP", "Lazul starts with Leap of Fate");
        g.Process(HeroPowerTask.Any(g.Player1));
        var summoned = g.Player1.BoardZone.FirstOrDefault();
        Check(g.Player1.BoardZone.Count == 1 && summoned.Card.Id == "EX1_029"
            && summoned.AttackDamage == 1 && summoned.Health == 1,
            $"Leap of Fate summons a 1/1 copy of a Deathrattle minion from deck (board={g.Player1.BoardZone.Count}, id={summoned?.Card.Id}, atk={summoned?.AttackDamage}, hp={summoned?.Health}, deckDR={g.Player1.DeckZone.Count(e => e.Card.Id == "EX1_029")})");

        // Kill the 1/1 copy so it enters graveyard, then remove all Deathrattles from deck and verify switch to Return Fateful.
        g.Player1.BoardZone[0].TakeDamage(g.Player2.Hero, 5);
        g.Process(EndTurnTask.Any(g.Player1));
        g.Process(EndTurnTask.Any(g.Player2));
        foreach (var dr in g.Player1.DeckZone.Where(e => e.Card.Id == "EX1_029").ToList())
            g.Player1.DeckZone.Remove(dr);
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        g.Player1.Hero.HeroPower.IsExhausted = false;
        g.Process(HeroPowerTask.Any(g.Player1));
        Check(g.Player1.Hero.HeroPower.Card.Id == "TB_TempleOutrun_Lazul_HP3",
            "Lazul switches to Return Fateful when deck has no Deathrattle minions");

        g.Player1.Hero.HeroPower.IsExhausted = false;
        g.Process(HeroPowerTask.Any(g.Player1));
        Check(g.Player1.BoardZone.Any(m => m.Card.Id == "EX1_029"),
            "Return Fateful resurrects a friendly Deathrattle minion that died this game");
    }

    private static void TogwaggleFoolsGold()
    {
        var g = Start("TB_TempleOutrun_TogwaggleH", "TB_TempleOutrun_Ichabod",
            p1Deck: Enumerable.Repeat("CS2_182", 12));
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        Check(g.Player1.HandZone.All(c => c.Cost == 4), "Hand cards start at 4 Mana");
        g.Process(HeroPowerTask.Any(g.Player1));
        Check(g.Player1.HandZone.Any(c => c.Cost == 0), "Fool's Gold reduces a random card in hand to (0)");
    }

    private static void RafaamMasterSchemer()
    {
        var g = Start("TB_TempleOutrun_RafaamH", "TB_TempleOutrun_Ichabod",
            p1Deck: Enumerable.Repeat("CS2_182", 12));
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        var yeti = g.Player1.HandZone[0];
        g.Process(PlayCardTask.Any(g.Player1, yeti, zonePosition: 0));
        Check(g.Player1.BoardZone.Count == 1, "Rafaam played Chillwind Yeti");

        g.Process(HeroPowerTask.Any(g.Player1));
        Check(g.Player1.Choice != null && g.Player1.Choice.Choices.Count >= 1,
            "Master Schemer offers Discover of cards played this turn");
        g.Process(ChooseTask.Pick(g.Player1, g.Player1.Choice.Choices[0]));
        Check(g.Player1.BoardZone.Count == 2 && g.Player1.BoardZone.All(m => m.Card.Id == "CS2_182"),
            $"Master Schemer immediately replays the discovered card (board={g.Player1.BoardZone.Count}, choice={g.Player1.Choice != null}, hand={g.Player1.HandZone.Count})");
    }

    private static void HeadlessHorsemanPhaseTransitionAndWin()
    {
        var g = Start("TB_TempleOutrun_BoomH", "TB_TempleOutrunHHorsema");
        Check(g[GameTag.MISSION_EVENT] == 100,
            $"Turn 1 vs Headless Horseman emits MISSION_EVENT 100 for intro VO (got {g[GameTag.MISSION_EVENT]})");
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;

        // Deal lethal damage to Phase 1 Headless Horseman (30 HP).
        g.Player2.Hero.TakeDamage(g.Player1.Hero, 35);
        Check(g[GameTag.MISSION_EVENT] == 101,
            $"Phase 1->2 transition emits MISSION_EVENT 101 for reaction VO (got {g[GameTag.MISSION_EVENT]})");
        g.Process(EndTurnTask.Any(g.Player1));
        Check(g.State != State.COMPLETE, "Lethal damage to Phase 1 Horseman does not immediately end the game");
        Check(g.Player2.Hero.Card.Id == "TB_TempleOutrun_HHnoHead", "Horseman transforms into TB_TempleOutrun_HHnoHead");
        Check(g.Player2.BoardZone.Any(m => m.Card.Id == "TB_TempleOutrun_HHHead"), "Headless Horseman's Head is summoned");
        Check(g.Player2.Hero.IsImmune, "Headless Horseman is Immune while his Head is alive");

        // Destroying the Head immediately wins the game for the player.
        g.Process(EndTurnTask.Any(g.Player2));
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        var head = g.Player2.BoardZone.First(m => m.Card.Id == "TB_TempleOutrun_HHHead");
        var assassinate = Entity.FromCard(g.Player1, Cards.FromId("CS2_076")) as IPlayable;
        g.Player1.HandZone.Add(assassinate);
        g.Process(PlayCardTask.Any(g.Player1, assassinate, head));
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON,
            $"Destroying the Headless Horseman's Head wins the game (state={g.State}, p1={g.Player1.PlayState}, hp={g.Player2.Hero.Health}, headAlive={g.Player2.BoardZone.Any(m => m.Card.Id == "TB_TempleOutrun_HHHead")})");
    }

    private static void SinisterSquashlingAndPulsingPumpkin()
    {
        var g = Start("TB_TempleOutrun_BoomH", "TB_TempleOutrunHHorsema");
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        var squashling = Entity.FromCard(g.Player1, Cards.FromId("TB_HeadlessHorseman_002")) as Minion;
        Generic.SummonBlock(g, squashling, 0, g.Player1.Hero);
        squashling.IsExhausted = false;
        squashling.NumAttacksThisTurn = 0;
        int opHpBefore = g.Player2.Hero.Health;
        g.Process(MinionAttackTask.Any(g.Player1, squashling, g.Player2.Hero));
        Check(g.Player2.Hero.Health == opHpBefore - 5, "Sinister Squashling deals 2 attack + 3 AoE damage");
        Check(!g.Player1.BoardZone.Contains(squashling), "Sinister Squashling destroys itself after attacking");
    }

    private static void BestFriendForeverCombineAndDraw()
    {
        var deck = new[] { "TB_TempleOutrun_Lender", "TB_TempleOutrun_Lender", "CS2_182", "CS2_182",
            "TB_TempleOutrun_Lender", "TB_TempleOutrun_Lender", "CS2_182", "CS2_182", "CS2_182", "CS2_182" };
        var g = Start("TB_TempleOutrun_BoomH", "TB_TempleOutrun_Ichabod", p1Deck: deck);
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;

        int bffInHand = g.Player1.HandZone.Count(e => e.Card.Id == "TB_TempleOutrun_Lender");
        int bffInDeck = g.Player1.DeckZone.Count(e => e.Card.Id == "TB_TempleOutrun_Lender");
        Check(bffInHand >= 2 && bffInDeck >= 1, "Setup has Best Friend Forever in both hand and deck");
        int handBefore = g.Player1.HandZone.Count;

        var firstBff = g.Player1.HandZone.First(e => e.Card.Id == "TB_TempleOutrun_Lender");
        g.Process(PlayCardTask.Any(g.Player1, firstBff, zonePosition: 0));

        var boardBff = g.Player1.BoardZone.First(m => m.Card.Id == "TB_TempleOutrun_Lender");
        int expectedStats = bffInHand + bffInDeck;
        Check(boardBff.AttackDamage == expectedStats && boardBff.Health == expectedStats,
            $"Best Friend Forever combines stats to {expectedStats}/{expectedStats} (got {boardBff.AttackDamage}/{boardBff.Health})");
        Check(!g.Player1.HandZone.Any(e => e.Card.Id == "TB_TempleOutrun_Lender")
            && !g.Player1.DeckZone.Any(e => e.Card.Id == "TB_TempleOutrun_Lender"),
            "All other Best Friend Forever copies are removed from hand and deck");
        Check(g.Player1.HandZone.Count == handBefore - 1,
            "Hand copies absorbed by Best Friend Forever draw replacement cards");
    }

    private static void EtherealContractAndCovenant()
    {
        var g = Start("TB_TempleOutrun_RafaamH", "TB_TempleOutrun_Ichabod",
            p1Deck: new[] { "TB_TempleOutrun_EC", "CS2_182", "CS2_182", "CS2_182", "CS2_182", "CS2_182" });
        // Initialize run-deck slots so RunDeckRules.Remove records an edit.
        var allOwned = g.Player1.HandZone.Concat(g.Player1.DeckZone).ToList();
        RunDeckRules.InitializeSlots(g.Player1, allOwned.Select((c, i) => (c, i + 1)).ToList(), allOwned.Count);

        g.Player1.BaseMana = 1;
        g.Player1.UsedMana = 0;
        var contract = g.Player1.HandZone.First(e => e.Card.Id == "TB_TempleOutrun_EC");
        g.Process(PlayCardTask.Any(g.Player1, contract));

        var yeti = g.Player1.HandZone.First(e => e.Card.Id == "CS2_182");
        Check(yeti.Cost == 0, "Ethereal Contract makes next card cost (0)");
        g.Process(PlayCardTask.Any(g.Player1, yeti, zonePosition: 0));
        Check(RunDeckRules.EditsOf(g.Player1).Any(e => e.Kind == RunDeckRules.EditKind.RemoveCard && e.Card.Id == "CS2_182"),
            "Ethereal Contract records RemoveCard edit for the played card");
        Check(g.Player1.HandZone.First(e => e.Card.Id == "CS2_182").Cost == 4,
            "Ethereal Contract expires after one played card");
    }

    private static void LookWhatIFoundAndScythe()
    {
        var g = Start("TB_TempleOutrun_Reno", "TB_TempleOutrun_Pillager",
            p1Deck: new[] { "TB_TempleOutrun_Treasure_Reno1", "CS2_182", "CS2_182", "CS2_182", "CS2_182" });
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        int handBefore = g.Player1.HandZone.Count;
        var spell = g.Player1.HandZone.First(e => e.Card.Id == "TB_TempleOutrun_Treasure_Reno1");
        g.Process(PlayCardTask.Any(g.Player1, spell));
        Check(g.Player1.Choice != null && g.Player1.Choice.Choices.Count == 3,
            "Look What I Found! discovers 3 Treasures");
        g.Process(ChooseTask.Pick(g.Player1, g.Player1.Choice.Choices[0]));
        Check(g.Player1.HandZone.Count == handBefore, "Discovered Treasure is added to hand");
    }
}
