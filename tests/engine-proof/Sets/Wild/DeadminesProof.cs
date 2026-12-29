using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HsSim;
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>
/// The Deadmines (DED) Wild wave proof: admission/metadata for every implemented DED card, the shared definition
/// closure (transform tokens and enchantments), and representative mechanics (Choose One transform, "After you Trade"
/// hooks, the Beast-repeat battlecry, the Attack swap, excess-damage Remnant and Tradeable-weapon durability).
/// </summary>
internal static class DeadminesProof
{
    private static readonly string[] CollectibleIds = DeadminesCardsCollectibleIds();

    private static readonly string[] TokenIds =
    {
        "DED_001a", "DED_001at", "DED_001b", "DED_001bt", "DED_001c",
        "DED_004e", "DED_006e2", "DED_009e", "DED_500e", "DED_502e", "DED_502e2",
        "DED_510e", "DED_510e2", "DED_514e", "DED_517t", "DED_522t", "DED_523e", "DED_527e"
    };

    private static string[] DeadminesCardsCollectibleIds() => new[]
    {
        "DED_001", "DED_003", "DED_004", "DED_005", "DED_006", "DED_007", "DED_008", "DED_009",
        "DED_500", "DED_501", "DED_502", "DED_503", "DED_504", "DED_505", "DED_506", "DED_507",
        "DED_508", "DED_509", "DED_510", "DED_511", "DED_512", "DED_513", "DED_514", "DED_515",
        "DED_516", "DED_517", "DED_518", "DED_519", "DED_521", "DED_522", "DED_523", "DED_524",
        "DED_525", "DED_527"
    };

    [GroupProof("wild-deadmines")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        DruidOfTheReefChooseOne();
        BlackwaterCutlassAfterTrade();
        BlacksmithingHammerAfterTrade();
        DefiasBlastfisherBeasts();
        WealthRedistributorSwap();
        ArcaneOverflowRemnant();
        WickedShipmentSummonsImp();
        CookieDeathrattleWeapon();
        Console.WriteLine("PASS The Deadmines Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Deadmines: " + message);

    private static Game NewGame(CardClass actorClass, int seat = 1, int seed = 23)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = seat,
            Shuffle = false,
            SkipMulligan = true,
            Logging = false,
            History = true,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = seat == 1 ? actorClass : CardClass.MAGE,
            Player2HeroClass = seat == 2 ? actorClass : CardClass.MAGE,
            Player1Deck = Deck("CS2_182"),
            Player2Deck = Deck("CS2_182")
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray())
            {
                owner.HandZone.Remove(opening);
                owner.SetasideZone.Add(opening);
            }
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            owner.TemporaryMana = 0;
        }
        Check(game.CurrentPlayer == Actor(game, seat), "fixture starts with seat " + seat);
        return game;
    }

    private static Controller Actor(Game game, int seat) => seat == 1 ? game.Player1 : game.Player2;
    private static Controller Opponent(Game game, int seat) => seat == 1 ? game.Player2 : game.Player1;

    private static List<Card> Deck(string filler, params string[] topCards) =>
        Enumerable.Repeat(filler, Math.Max(0, 30 - topCards.Length))
            .Concat(topCards)
            .Select(Cards.FromId)
            .ToList();

    private static void SetDeck(Controller owner, params string[] ids)
    {
        foreach (var card in owner.DeckZone.ToArray())
            owner.SetasideZone.Add(owner.DeckZone.Remove(card));
        foreach (string id in ids)
            Entity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone);
    }

    private static IPlayable AddToHand(Controller owner, string id) =>
        Entity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone);

    private static Minion Summon(Controller owner, string id) =>
        (Minion)Entity.FromCard(owner, Cards.FromId(id), zone: owner.BoardZone);

    private static void Play(Game game, IPlayable card, ICharacter target = null)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && candidate.Source?.Id == card.Id
            && (target == null ? candidate.Target == null : candidate.Target?.Id == target.Id));
        Check(task != null, "legal play exists for " + card.Card.Id);
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 34 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 34,
            "34 unique implemented DED collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented DED card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented DED card is admitted");
            Check(WildCatalog.IdsAtVersion(10).All(WildCatalog.IsAdmitted), "older waves remain admitted");
        }

        foreach (string id in CollectibleIds)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Collectible && card.Implemented, id + " exists, collectible and implemented");
            Check(card.ExcludeFromLegacyRandomPools, id + " is excluded from legacy random pools");
            Check(EffectModules.ByDbfId.TryGetValue(card.AssetId, out string moduleId) && moduleId == id,
                id + " is registered as an effect module");
            Check(WildCatalog.IsAdmitted(id), id + " is admitted");
            Check(Cards.IsFormatLegal(card, FormatType.FT_WILD), id + " is Wild deck legal");
            Check(!StandardSets.CollectibleIds.Contains(id), id + " is not in the project Standard corpus");
        }

        foreach (string id in TokenIds)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && EffectModules.ByDbfId.TryGetValue(card.AssetId, out _),
                id + " related definition is implemented and registered");
        }

        VerifyFacts();
    }

    private static void VerifyFacts()
    {
        using var document = JsonDocument.Parse(File.ReadAllText("facts/violet-hold-2026-09.json"));
        var remaining = new HashSet<string>(CollectibleIds.Concat(TokenIds), StringComparer.Ordinal);
        var sections = new[]
        {
            document.RootElement.GetProperty("cards"),
            document.RootElement.GetProperty("overlay").GetProperty("cards")
        };
        foreach (var rows in sections)
        {
            foreach (var row in rows.EnumerateArray())
            {
                if (row.TryGetProperty("snapshot", out _)) continue;
                string id = row.GetProperty("id").GetString();
                if (!remaining.Remove(id)) continue;

                var card = Cards.FromId(id);
                var tags = row.GetProperty("tags").EnumerateArray()
                    .ToDictionary(pair => (GameTag)pair[0].GetInt32(), pair => pair[1].GetInt32());
                Check(card != null && card.AssetId == row.GetProperty("dbf").GetInt32()
                    && card.Name == row.GetProperty("name").GetString(), id + " fact identity");
                Check(card.Cost == tags.GetValueOrDefault(GameTag.COST), id + " fact cost");
                Check((int)card.Type == tags[GameTag.CARDTYPE] && (int)card.Class == tags[GameTag.CLASS]
                    && card.Collectible == (tags.GetValueOrDefault(GameTag.COLLECTIBLE) != 0),
                    id + " fact type, class, collectibility");
                Check(card.ATK == tags.GetValueOrDefault(GameTag.ATK), id + " fact attack");
            }
        }
        Check(remaining.Count == 0, "all DED definitions are present in facts");
    }

    private static void DruidOfTheReefChooseOne()
    {
        var shark = NewGame(CardClass.DRUID);
        var sharkActor = Actor(shark, 1);
        var sharkCard = AddToHand(sharkActor, "DED_001");
        var sharkOption = sharkActor.Options().FirstOrDefault(task =>
            task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source?.Id == sharkCard.Id && task.ChooseOne == 1);
        Check(sharkOption != null, "Druid of the Reef offers the Shark form");
        Check(shark.Process(sharkOption), "Shark form play succeeds");
        var sharkForm = sharkActor.BoardZone.FirstOrDefault(m => m.Card.Id == "DED_001at");
        Check(sharkForm != null && sharkForm.AttackDamage == 3 && sharkForm.Health == 1 && sharkForm.IsRush,
            "Druid of the Reef becomes a 3/1 Shark with Rush");

        var turtle = NewGame(CardClass.DRUID, seed: 29);
        var turtleActor = Actor(turtle, 1);
        var turtleCard = AddToHand(turtleActor, "DED_001");
        var turtleOption = turtleActor.Options().FirstOrDefault(task =>
            task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source?.Id == turtleCard.Id && task.ChooseOne == 2);
        Check(turtleOption != null, "Druid of the Reef offers the Turtle form");
        Check(turtle.Process(turtleOption), "Turtle form play succeeds");
        var turtleForm = turtleActor.BoardZone.FirstOrDefault(m => m.Card.Id == "DED_001bt");
        Check(turtleForm != null && turtleForm.AttackDamage == 1 && turtleForm.Health == 3 && turtleForm.HasTaunt,
            "Druid of the Reef becomes a 1/3 Turtle with Taunt");
    }

    private static void BlackwaterCutlassAfterTrade()
    {
        var game = NewGame(CardClass.ROGUE);
        var actor = Actor(game, 1);
        SetDeck(actor, "CS2_182");
        var spell = AddToHand(actor, "CS2_029"); // Fireball, 4 mana
        var cutlass = AddToHand(actor, "DED_004");
        Check(spell.Cost == 4, "the held spell starts at 4 mana");
        actor.UsedMana = 9; // one mana left; Trade costs 1

        var trade = actor.Options().OfType<TradeCardTask>().SingleOrDefault(task => task.Source?.Id == cutlass.Id);
        Check(trade != null, "Blackwater Cutlass offers Trade while in hand");
        Check(game.Process(trade), "Blackwater Cutlass Trade succeeds");
        Check(cutlass.Zone == actor.DeckZone, "Blackwater Cutlass returns to the deck");
        Check(spell.Cost == 3, "after Trade, the held spell's Cost is reduced by (1)");
    }

    private static void BlacksmithingHammerAfterTrade()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        SetDeck(actor, "CS2_182");
        var hammer = AddToHand(actor, "DED_527");
        Check(hammer[GameTag.DURABILITY] == 1, "Blacksmithing Hammer starts at 1 Durability");
        actor.UsedMana = 9; // one mana left; Trade costs 1

        var trade = actor.Options().OfType<TradeCardTask>().SingleOrDefault(task => task.Source?.Id == hammer.Id);
        Check(trade != null, "Blacksmithing Hammer offers Trade while in hand");
        Check(game.Process(trade), "Blacksmithing Hammer Trade succeeds");
        Check(hammer.Zone == actor.DeckZone, "Blacksmithing Hammer returns to the deck");
        Check(hammer[GameTag.DURABILITY] == 3, "after Trade, Blacksmithing Hammer gains +2 Durability");
    }

    private static void DefiasBlastfisherBeasts()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        Summon(actor, "CS2_171"); // Stonetusk Boar, a Beast
        Summon(actor, "CS2_171");
        Play(game, AddToHand(actor, "DED_007"));
        // No enemy minions exist, so every one of the 1 + 2 Beasts hits lands on the enemy hero for 2 each.
        Check(Opponent(game, 1).Hero.Damage == 6,
            "Defias Blastfisher deals 2 to the enemy hero for itself and each Beast (6 total)");
    }

    private static void WealthRedistributorSwap()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var yeti = Summon(actor, "CS2_182");   // 4/5
        var boar = Summon(Opponent(game, 1), "CS2_171"); // 1/1
        Play(game, AddToHand(actor, "DED_500"));
        Check(yeti.AttackDamage == 1 && boar.AttackDamage == 4,
            "Wealth Redistributor swaps the highest (4) and lowest (1) Attack");
    }

    private static void ArcaneOverflowRemnant()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var yeti = Summon(Opponent(game, 1), "CS2_182"); // 4/5
        Play(game, AddToHand(actor, "DED_517"), yeti);
        Check(yeti.IsDead, "Arcane Overflow kills the 5-Health minion");
        var remnant = actor.BoardZone.FirstOrDefault(m => m.Card.Id == "DED_517t");
        Check(remnant != null && remnant.AttackDamage == 3 && remnant.Health == 3,
            "Arcane Overflow summons a 3/3 Remnant for the 3 excess damage");
    }

    private static void WickedShipmentSummonsImp()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "DED_504"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "GIL_191t") == 1,
            "Wicked Shipment summons a single 1/1 Imp when untraded");
    }

    private static void CookieDeathrattleWeapon()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        var cookie = Summon(actor, "DED_522");
        cookie.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.Hero.Weapon != null && actor.Hero.Weapon.Card.Id == "DED_522t",
            "Cookie the Cook equips a Stirring Rod on death");
    }
}
