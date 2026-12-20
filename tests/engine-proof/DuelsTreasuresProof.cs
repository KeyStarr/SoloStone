using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

internal static class DuelsTreasuresProof
{
    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "DuelsTreasures: " + message);

    internal static void Run()
    {
        AllTreasuresImplemented();
        PassivesStartOfGameAndTriggers();
        ActivesProof();
        Console.WriteLine("PASS Duels Season 0 passives & actives proofs (18 passives, 20 actives)");
    }

    private static void AllTreasuresImplemented()
    {
        string[] ids = {
            "PVPDR_SCH_Passive06", "PVPDR_SCH_Passive07", "PVPDR_SCH_Passive08", "PVPDR_SCH_Passive09",
            "PVPDR_SCH_Passive10", "PVPDR_SCH_Passive11", "PVPDR_SCH_Passive14", "PVPDR_SCH_Passive15a1",
            "PVPDR_SCH_Passive16", "PVPDR_SCH_Passive17", "PVPDR_SCH_Passive18", "PVPDR_SCH_Passive19",
            "PVPDR_SCH_Passive21", "PVPDR_SCH_Passive23", "PVPDR_SCH_Passive28", "PVPDR_SCH_Passive32",
            "PVPDR_SCH_Passive36", "PVPDR_SCH_Passive39",
            "PVPDR_SCH_Active03", "PVPDR_SCH_Active07", "PVPDR_SCH_Active08", "PVPDR_SCH_Active10",
            "PVPDR_SCH_Active11", "PVPDR_SCH_Active14", "PVPDR_SCH_Active17", "PVPDR_SCH_Active21",
            "PVPDR_SCH_Active23", "PVPDR_SCH_Active25", "PVPDR_SCH_Active27", "PVPDR_SCH_Active30",
            "PVPDR_SCH_Active54", "PVPDR_SCH_Active55", "PVPDR_SCH_Active56", "PVPDR_SCH_Active57",
            "PVPDR_SCH_Active58", "PVPDR_SCH_Active59", "PVPDR_SCH_Active60", "PVPDR_SCH_Active61"
        };
        foreach (string id in ids)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented, id + " is implemented");
        }
    }

    private static Game LoadoutGame(params string[] passives)
    {
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = passives,
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            History = true,
            RandomSeed = 23
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    private static void PassivesStartOfGameAndTriggers()
    {
        // Small Pouches (+1 opening draw) + Robe of the Apprentice (+1 Spell Damage) + Recycling (+1 Armor on death)
        // + Rocket Backpacks (first minion played has Rush) + Fireshaper (after cast spell, 1 dmg to random enemy).
        var game = LoadoutGame("PVPDR_SCH_Passive08", "PVPDR_SCH_Passive09", "PVPDR_SCH_Passive11",
            "PVPDR_SCH_Passive17", "PVPDR_SCH_Passive23");
        Check(game.Player1.HandZone.Count == 5, "Small Pouches draws 1 extra card at Start of Game (got " + game.Player1.HandZone.Count + ")");
        Check(game.Player1.CurrentSpellPower == 1, "Robe of the Apprentice grants Spell Damage +1");

        // Rocket Backpacks gives first played minion Rush.
        Play(game, AddToHand(game.Player1, "CS2_182"));
        var yeti = game.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_182");
        Check(yeti[GameTag.RUSH] > 0, "Rocket Backpacks grants Rush to first minion played");

        // Recycling grants +1 Armor when friendly minion dies.
        yeti.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(game.Player1.Hero.Armor == 1, "Recycling grants 1 Armor after friendly minion dies");

        // Fireshaper deals 1 damage to random enemy after casting a spell (plus +1 Spell Damage on Fireball = 7 + 1 = 8).
        int enemyDmgBefore = game.Player2.Hero.Damage;
        Play(game, AddToHand(game.Player1, "CS2_029"), game.Player2.Hero);
        Check(game.Player2.Hero.Damage == enemyDmgBefore + 8,
            "Robe of the Apprentice (+1) and Fireshaper (+1) apply on Fireball (got " + (game.Player2.Hero.Damage - enemyDmgBefore) + ")");

        // Manastorm sets both players to 10 Mana Crystals at Start of Game.
        var manaGame = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive28" },
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            RandomSeed = 23
        });
        manaGame.StartGame();
        Check(manaGame.Player1.BaseMana == 10 && manaGame.Player2.BaseMana == 10,
            "Manastorm starts both players with 10 Mana Crystals");

        // The Floor is Lava deals 1 damage and gives +2 Attack to first minion played each turn.
        var lava = LoadoutGame("PVPDR_SCH_Passive39");
        Play(lava, AddToHand(lava.Player1, "CS2_182"));
        var lavaYeti = lava.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_182");
        Check(lavaYeti.Damage == 1 && lavaYeti.AttackDamage == 6,
            "The Floor is Lava deals 1 and gives +2 Attack to first minion played");
    }

    private static void ActivesProof()
    {
        var game = NewGame(CardClass.MAGE);

        // Sow the Seeds buffs all minions in deck +1/+1.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active03"));
        var deckYeti = game.Player1.DeckZone.OfType<Minion>().First();
        Check(deckYeti.AttackDamage == 5 && deckYeti.Health == 6, "Sow the Seeds gives deck minions +1/+1");

        // Bag of Coins adds 3 Coins.
        foreach (var existing in game.Player1.HandZone.ToList()) game.Player1.HandZone.Remove(existing);
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active14"));
        Check(game.Player1.HandZone.Count(c => c.Card.Id == "GAME_005") == 3, "Bag of Coins adds 3 Coins");

        // Wand of Disintegration silences and destroys all enemy minions.
        var enemy = Summon(game.Player2, "FP1_001"); // Zombie Chow (Deathrattle heals P1)
        game.Player1.Hero.Damage = 5;
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active07"));
        Check(!game.Player2.BoardZone.Interactable.Any() && game.Player1.Hero.Damage == 5,
            "Wand of Disintegration silences and destroys enemy minions without triggering Deathrattle");

        // Banana Split gives friendly minion +2/+2 and summons 2 copies.
        game.Player1.UsedMana = 0;
        var ally = Summon(game.Player1, "CS2_182");
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active23"), ally);
        var yetis = game.Player1.BoardZone.Interactable.Where(m => m.Card.Id == "CS2_182").ToList();
        Check(yetis.Count == 3 && yetis.All(m => m.AttackDamage == 6 && m.Health == 7),
            "Banana Split buffs +2/+2 and summons 2 copies");

        // Pure Cold deals 8 damage to enemy hero and freezes it.
        game.Player1.UsedMana = 0;
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active61"));
        Check(game.Player2.Hero.Damage == 8 && game.Player2.Hero.IsFrozen,
            "Pure Cold deals 8 damage and freezes enemy hero");

        // Quel'Delar Start of Game draws itself and deals 4 to all enemies after hero attacks.
        var qdDeck = Enumerable.Repeat(Cards.FromId("CS2_182"), 12).Append(Cards.FromId("PVPDR_SCH_Active25")).ToList();
        var qdGame = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.WARRIOR,
            Player2HeroClass = CardClass.MAGE,
            Player1Deck = qdDeck,
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            RandomSeed = 31
        });
        qdGame.StartGame();
        qdGame.Player1.BaseMana = 10;
        var qd = qdGame.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "PVPDR_SCH_Active25");
        Check(qd != null, "Quel'Delar Start of Game draws itself");
        var eMinion = Summon(qdGame.Player2, "CS2_182");
        Play(qdGame, qd);
        qdGame.Process(HeroAttackTask.Any(qdGame.Player1, qdGame.Player2.Hero));
        Check(qdGame.Player2.Hero.Damage == 8 && eMinion.Damage == 4,
            "Quel'Delar deals 4 attack + 4 AoE to enemy hero and 4 to enemy minions");
    }
}
