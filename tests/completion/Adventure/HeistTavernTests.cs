using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Adventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>The Dalaran Heist: Bob's Tavern — its hosts and the tavern spells, in a run game the adventure sets up.</summary>
internal static class HeistTavernTests
{
    // All ten run cards remain available to the host until it places the player's minions.
    private static readonly string[] RunDeck = { Fireball, Moonfire, "CS2_024", Bolt, Yeti, Raptor, Wisp, Raider, Yeti, Raptor };

    /// <summary>A tavern game: the run deck (10 cards, slots 1-10), the host, the player's first turn under way.</summary>
    private static Game Tavern(string host = "DALA_BOSS_99h", int seed = 11)
    {
        var setup = new MatchSetup
        {
            IsTavern = true, PlayerHeroCardId = "HERO_08", PlayerStartHealth = 20, PlayerDeck = RunDeck,
            PlayerDeckSlotCount = RunDeck.Length, PlayerDeckSlots = Enumerable.Range(1, RunDeck.Length).ToArray(),
            BossHeroCardId = host, BossHeroPowerCardId = "CS2_034", BossHealth = 40, BossDeck = Enumerable.Repeat(Wisp, 5).ToArray(),
        };
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
            FillDecks = false, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = RunDeck.Select(H.Card).ToList(), Player2Deck = Enumerable.Repeat(H.Card(Wisp), 5).ToList(),
        });
        AdventureScenario.Apply(game, setup);
        game.StartGame();
        return game;
    }

    private static IPlayable Spell(Game game, string id)
    {
        IPlayable card = H.Give(game.Player1, id);
        game.Player1.UsedMana = 0;
        return card;
    }

    private static string[] Edits(Game game) => AdventureScenario.CollectDeckEdits(game).Select(e => e.Kind + "/" + e.Slot + "/" + e.CardId + "/" + e.Amount).ToArray();

    [CardTest("DALA_BOSS_99h")]
    private static void BartenderBobSetsTheTavernAndLetsThePlayerWin()
    {
        Game game = Tavern();
        Controller p = game.Player1;
        H.Eq(4, p.BoardZone.Count, "four minions of the player's deck on the board");
        H.Check(p.BoardZone.All(m => AdventureRunDeck.Slot(m) > 0 && !m.CanAttack), "run-deck minions that can't attack");
        H.Eq(4, game.Player2.BoardZone.Count, "four random minions on Bob's side");
        var spells = p.HandZone.Where(c => c.Card.Id.StartsWith("DALA_9")).ToList();
        H.Eq(5, spells.Count, "five tavern spells");
        H.Eq(5, spells.Select(c => c.Card.Id).Distinct().Count(), "five different ones");
        H.Eq(5, p.HandZone.Count, "only the tavern spells: no opening hand and no turn draw");
        H.Eq(2, p.BaseMana, "2 gold");
        H.EndTurn(game);
        H.Check(game.State == State.COMPLETE && p.PlayState == PlayState.WON, "Bob leaves: the player wins");
    }

    [CardTest("DALA_BOSS_98h")]
    private static void BartendotronOnlyOffersMechs()
    {
        Game game = Tavern("DALA_BOSS_98h");
        H.Check(game.Player2.BoardZone.Count == 4 && game.Player2.BoardZone.All(m => m.Card.IsRace(Race.MECHANICAL)), "four Mechs");
    }

    [CardTest("DALA_901")]
    private static void RecruitAddsAnEnemyMinionToTheRunDeck()
    {
        Game game = Tavern();
        Minion enemy = game.Player2.BoardZone[0];
        H.Play(game, Spell(game, "DALA_901"), enemy);
        H.Check(game.Player1.DeckZone.Contains(enemy), "it is in my deck");
        H.Eq(11, AdventureRunDeck.Slot(enemy), "the next run slot");
        H.Check(Edits(game).Contains("AddCard/11/" + enemy.Card.Id + "/0"), "recorded for the run");
    }

    [CardTest("DALA_902")]
    private static void DismissRemovesAFriendlyMinionFromTheRunDeck()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        int slot = AdventureRunDeck.Slot(mine);
        H.Play(game, Spell(game, "DALA_902"), mine);
        H.Eq(Zone.SETASIDE, mine.Zone.Type, "out of play, not dead");
        H.Check(Edits(game).Any(e => e.StartsWith("RemoveCard/" + slot + "/")), "removed from the run");
    }

    [CardTest("DALA_903", "DALA_903e")]
    private static void TakeAChanceMakesARunCardFree()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_903"));
        var buffed = game.Player1.DeckZone.Concat<IPlayable>(game.Player1.BoardZone).Single(c => Has(c, "DALA_903e"));
        H.Eq(0, buffed.Cost, "costs (0)");
        H.Check(Edits(game).Contains("AddEnchantment/" + AdventureRunDeck.Slot(buffed) + "/DALA_903e/0"), "for the run");
    }

    [CardTest("DALA_904")]
    private static void GoodFoodRaisesStartingHealth()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_904"));
        H.Check(Edits(game).Contains("AddStartingHealth/0//5"), "+5 starting Health for the run");
    }

    [CardTest("DALA_905", "DALA_905e")]
    private static void RightHandManMarksAMinionForTheOpeningHand()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        H.Play(game, Spell(game, "DALA_905"), mine);
        H.Check(Edits(game).Contains("AddEnchantment/" + AdventureRunDeck.Slot(mine) + "/DALA_905e/0"), "its run enchantment");
    }

    [CardTest("DALA_906", "DALA_906e")]
    private static void RoundOfDrinksRecruitsEveryEnemyMinionWithABuff()
    {
        Game game = Tavern();
        var enemies = game.Player2.BoardZone.ToList();
        H.Play(game, Spell(game, "DALA_906"));
        H.Eq(0, game.Player2.BoardZone.Count, "all taken");
        H.Check(enemies.All(m => game.Player1.DeckZone.Contains(m) && Has(m, "DALA_906e")), "in my deck with +1/+1");
        H.Eq(4, Edits(game).Count(e => e.StartsWith("AddCard/")), "four new run cards");
        H.Eq(4, Edits(game).Count(e => e.Contains("/DALA_906e/")), "each buffed for the run");
    }

    [CardTest("DALA_907")]
    private static void RecruitAVeteranAddsADiscoveredLegendary()
    {
        Game game = Tavern();
        int deck = game.Player1.DeckZone.Count, hand = game.Player1.HandZone.Count;
        H.Play(game, Spell(game, "DALA_907"));
        H.Check(game.Player1.Choice.Choices.All(id => game.IdEntityDic[id].Card.Rarity == Rarity.LEGENDARY), "Legendary minions");
        H.Choose(game);
        H.Eq(deck + 1, game.Player1.DeckZone.Count, "into the deck");
        H.Check(Edits(game).Any(e => e.StartsWith("AddCard/11/")), "a new run card");
        H.Eq(hand, game.Player1.HandZone.Count, "not into the hand");
    }

    [CardTest("DALA_908", "DALA_908e")]
    private static void TellAStoryBuffsForTheRun()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        int atk = mine.AttackDamage;
        H.Play(game, Spell(game, "DALA_908"), mine);
        H.Eq(atk + 2, mine.AttackDamage, "+2/+2 now");
        H.Check(Edits(game).Contains("AddEnchantment/" + AdventureRunDeck.Slot(mine) + "/DALA_908e/0"), "and for the run");
    }

    [CardTest("DALA_909")]
    private static void YoureAllFiredDismissesEveryFriendlyMinion()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_909"));
        H.Eq(0, game.Player1.BoardZone.Count, "all gone");
        H.Eq(4, Edits(game).Count(e => e.StartsWith("RemoveCard/")), "four removed from the run");
    }

    [CardTest("DALA_910")]
    private static void TheGangsAllHereAddsThreeCopiesWithTheirBuffs()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        H.Play(game, Spell(game, "DALA_908"), mine);
        H.Play(game, Spell(game, "DALA_910"), mine);
        var copies = game.Player1.DeckZone.Where(c => AdventureRunDeck.Slot(c) > 10).ToList();
        H.Eq(3, copies.Count, "three new run cards");
        H.Check(copies.All(c => c.Card.IsSameCardAs(mine.Card) && Has(c, "DALA_908e")), "copies keep the run buff");
        H.Eq(3, Edits(game).Count(e => e.Contains("/DALA_908e/") && !e.StartsWith("AddEnchantment/" + AdventureRunDeck.Slot(mine) + "/")), "recorded on the copies");
    }

    [CardTest("DALA_911")]
    private static void KindleRemovesAChosenDeckSpell()
    {
        Game game = Tavern();
        int spells = game.Player1.DeckZone.Count(c => c is Spell);
        H.Play(game, Spell(game, "DALA_911"));
        H.Check(game.Player1.Choice.Choices.Count <= 4, "up to four");
        H.Choose(game);
        H.Eq(spells - 1, game.Player1.DeckZone.Count(c => c is Spell), "one spell removed");
        H.Eq(1, Edits(game).Count(e => e.StartsWith("RemoveCard/")), "from the run");
    }

    [CardTest("DALA_912")]
    private static void BroodRefillsTheTavern()
    {
        Game game = Tavern();
        var before = game.Player2.BoardZone.ToList();
        H.Play(game, Spell(game, "DALA_912"));
        H.Eq(4, game.Player2.BoardZone.Count, "Bob has four minions again");
        H.Check(game.Player2.BoardZone.All(m => !before.Contains(m)), "new ones");
        H.Check(game.Player1.BoardZone.Count > 0 && game.Player1.BoardZone.All(m => AdventureRunDeck.Slot(m) > 0), "my deck's minions again");
    }

    [CardTest("DALA_913", "DALA_913e")]
    private static void TallTalesBuffsButCostsMore()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        int atk = mine.AttackDamage, cost = mine.Cost;
        H.Play(game, Spell(game, "DALA_913"), mine);
        H.Eq(atk + 4, mine.AttackDamage, "+4/+4");
        H.Eq(cost + 2, mine.Cost, "costs (2) more");
        H.Check(Edits(game).Contains("AddEnchantment/" + AdventureRunDeck.Slot(mine) + "/DALA_913e/0"), "for the run");
    }

    [CardTest("DALA_914", "DALA_914e")]
    private static void TheUpperHandDiscountsAChosenDeckSpell()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_914"));
        H.Choose(game);
        var cheap = game.Player1.DeckZone.Single(c => Has(c, "DALA_914e"));
        H.Eq(System.Math.Max(0, cheap.Card.Cost - 3), cheap.Cost, "(3) less");
        H.Check(Edits(game).Contains("AddEnchantment/" + AdventureRunDeck.Slot(cheap) + "/DALA_914e/0"), "for the run");
    }

    [CardTest("DALA_721")]
    private static void DuplatransmogrifierReplacesTheRunDecksMinions()
    {
        Game game = Tavern();
        Minion chosen = game.Player1.BoardZone[0];
        var others = game.Player1.DeckZone.Concat<IPlayable>(game.Player1.BoardZone)
            .Where(p => p is Minion && p != chosen && !p.Card.IsSameCardAs(chosen.Card) && AdventureRunDeck.Slot(p) > 0).ToList();
        game.Player1.BaseMana = 10; // (a treasure from a boss fight; the tavern's 2 gold would not pay for it)
        H.Play(game, Spell(game, "DALA_721"), chosen);
        var edits = Edits(game);
        H.Eq(others.Count, edits.Count(e => e.StartsWith("RemoveCard/")), "every other minion leaves the run deck");
        H.Eq(others.Count, edits.Count(e => e.StartsWith("AddCard/") && e.EndsWith("/" + chosen.Card.Id + "/0")), "a copy of the chosen one for each");
        H.Check(!edits.Any(e => e.StartsWith("RemoveCard/") && e.Contains("/Fireball")), "spells stay");
    }
}
