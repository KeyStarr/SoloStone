using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class RumbleRunUpgradesProof
{
    private static Game CreateWithBoardAndLoadout(string shrineId, string upgradeId, int seed = 1, string enemyShrineId = null)
    {
        var deck1 = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
        var deck2 = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1Name = "Rikkar",
            Player1HeroClass = CardClass.MAGE,
            Player1Deck = deck1,
            Player1StartingBoard = new[] { shrineId },
            Player2Name = "Champion",
            Player2HeroClass = CardClass.WARRIOR,
            Player2Deck = deck2,
            Player2StartingBoard = enemyShrineId == null ? null : new[] { enemyShrineId },
            FillDecks = false,
            Shuffle = false,
            SkipMulligan = true,
            RandomSeed = seed,
            PoolFormat = GenerationFormat.Wild,
            History = true,
        });
        StartOfGameRules.AddLoadout(game.Player1, new[] { upgradeId });
        game.StartGame();
        game.Player1.BaseMana = 10; game.Player1.UsedMana = 0;
        game.Player2.BaseMana = 10; game.Player2.UsedMana = 0;
        return game;
    }

    internal static void Run()
    {
        SacredRitual_801();
        FavorOfTheGods_802();
        FortifiedSpirit_803();
        EverlastingDevotion_804();
        PactWithTheLoa_805();
        WrathOfTheLoas_806();
        BoonReaper_807();
        RoaringEdifice_808();
        WindfallBlessing_809();
        Console.WriteLine("RumbleRunUpgradesProof: PASS");
    }

    private static void ReviveShrine(Game g, int turns = 3)
    {
        for (int i = 0; i < turns; i++)
        {
            End(g); // P1 -> P2
            End(g); // P2 -> P1 (tick)
        }
    }

    private static void SacredRitual_801()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_801"); // 0/3 Shrine
        var spell = Add(g.Player1, "CS2_029"); // Fireball (4)
        g.AuraUpdate();
        Core2026Proof.Check(spell.Cost == 3, "TRLA_801 reduces spell cost by 1 while Shrine is alive");

        // Kill Shrine -> discount suspended while dormant
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
        Play(g, g.Player1, "CS2_024", shrine);
        g.AuraUpdate();
        Core2026Proof.Check(spell.Cost == 4, "TRLA_801 discount inactive while Shrine is dormant");

        // Revive after 3 turns -> upgrade re-applied automatically
        ReviveShrine(g, 3);
        g.AuraUpdate();
        Core2026Proof.Check(g.Player1.BoardZone.Any(m => m.Card.Id == "TRLA_115"), "TRLA_115 revived");
        Core2026Proof.Check(spell.Cost == 3, "TRLA_801 re-applies to revived Shrine");
    }

    private static void FavorOfTheGods_802()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_802");
        var left = Summon(g.Player1, "CS2_182");
        var far = Summon(g.Player1, "CS2_182");
        g.AuraUpdate();
        Core2026Proof.Check(left.HasTaunt, "TRLA_802 gives adjacent minion Taunt");
        Core2026Proof.Check(!far.HasTaunt, "TRLA_802 does not give non-adjacent minion Taunt");
    }

    private static void FortifiedSpirit_803()
    {
        var g = CreateWithBoardAndLoadout("TRLA_112", "TRLA_803"); // 0/5 Shrine
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_112");
        shrine.Damage = 3;
        End(g); // Opponent turn start heals Shrine to full
        Core2026Proof.Check(shrine.Damage == 0, "TRLA_803 restores Shrine to full Health at turn start");
    }

    private static void EverlastingDevotion_804()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_804");
        Core2026Proof.Check(g.Player1.BoardZone.Count(m => m.Card.Id == "TRLA_115") == 2,
            "TRLA_804 starts game with a copy of the player's Shrine");
    }

    private static void PactWithTheLoa_805()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_805");
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
        Play(g, g.Player1, "CS2_024", shrine);
        var dormant = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115t");
        Core2026Proof.Check(dormant[GameTag.SCORE_VALUE_1] == 2 && dormant[GameTag.SCORE_VALUE_2] == 2,
            "TRLA_805 sets Shrine revive countdown to 2 instead of 3");
        ReviveShrine(g, 2);
        Core2026Proof.Check(g.Player1.BoardZone.Any(m => m.Card.Id == "TRLA_115"),
            "TRLA_805 revives Shrine after 2 friendly turns");
    }

    private static void WrathOfTheLoas_806()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_806", enemyShrineId: "TRLA_104");
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
        Play(g, g.Player1, "CS2_024", shrine);
        Core2026Proof.Check(!g.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_104"),
            "TRLA_806 Deathrattle destroys enemy Shrine");
        Core2026Proof.Check(g.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_104t"),
            "Destroyed enemy Shrine enters dormant countdown");
    }

    private static void BoonReaper_807()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_807");
        foreach (var card in g.Player1.HandZone.ToArray()) g.Player1.HandZone.Remove(card);
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
        Play(g, g.Player1, "CS2_024", shrine);
        Core2026Proof.Check(g.Player1.HandZone.Count == 10, "TRLA_807 Deathrattle draws until hand is full (10)");
    }

    private static void RoaringEdifice_808()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_808");
        foreach (var card in g.Player1.HandZone.ToArray()) g.Player1.HandZone.Remove(card);
        var yeti = Add(g.Player1, "CS2_182"); // Cost 4
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
        Play(g, g.Player1, "CS2_024", shrine);
        Core2026Proof.Check(yeti.Cost == 2, "TRLA_808 Deathrattle reduces cost of cards in hand by 2");
    }

    private static void WindfallBlessing_809()
    {
        var g = CreateWithBoardAndLoadout("TRLA_115", "TRLA_809");
        var shrine = g.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
        Play(g, g.Player1, "CS2_024", shrine);
        var deckMinions = g.Player1.DeckZone.OfType<Minion>().ToList();
        Core2026Proof.Check(deckMinions.Count > 0 && deckMinions.All(m => m.AttackDamage == 5 && m.Health == 6),
            "TRLA_809 Deathrattle gives all minions in deck +1/+1 (Yeti 4/5 -> 5/6)");
    }
}
