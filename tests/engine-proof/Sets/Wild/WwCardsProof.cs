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
/// WW_ (Showdown in the Badlands) Wild wave proof: admission/metadata for every implemented WW_ card, the shared
/// definition closure (tokens and enchantments), and representative mechanics (Excavate treasures, stat buffs, Showdown,
/// summon-a-copy, Armor + Excavate, and token summons).
/// </summary>
internal static class WwCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "WW_001", "WW_002", "WW_003", "WW_006", "WW_009", "WW_010", "WW_024", "WW_025", "WW_026",
        "WW_027", "WW_041", "WW_042", "WW_043", "WW_044", "WW_051", "WW_052", "WW_053", "WW_080",
        "WW_090", "WW_091", "WW_092", "WW_300", "WW_322", "WW_324", "WW_325", "WW_326", "WW_327",
        "WW_329", "WW_331", "WW_332", "WW_333", "WW_334", "WW_335", "WW_336", "WW_337", "WW_341",
        "WW_342", "WW_344", "WW_345", "WW_346", "WW_347", "WW_348", "WW_349", "WW_351", "WW_352",
        "WW_354", "WW_356", "WW_357", "WW_358", "WW_359", "WW_360", "WW_363", "WW_364", "WW_365",
        "WW_366", "WW_367", "WW_368", "WW_372", "WW_373", "WW_374", "WW_375", "WW_376", "WW_377",
        "WW_378", "WW_379", "WW_380", "WW_381", "WW_382", "WW_383", "WW_384", "WW_387", "WW_391",
        "WW_392", "WW_393", "WW_394", "WW_395", "WW_397", "WW_398", "WW_399", "WW_400", "WW_401",
        "WW_402", "WW_403", "WW_404", "WW_405", "WW_406", "WW_407", "WW_408", "WW_409", "WW_410",
        "WW_411", "WW_412", "WW_413", "WW_415", "WW_416", "WW_417", "WW_418", "WW_419", "WW_420",
        "WW_421", "WW_422", "WW_423", "WW_424", "WW_425", "WW_426", "WW_427", "WW_428", "WW_429",
        "WW_430", "WW_431", "WW_432", "WW_433", "WW_434", "WW_435", "WW_436", "WW_437", "WW_440",
        "WW_441", "WW_442", "WW_600", "WW_806", "WW_807", "WW_808", "WW_809", "WW_810", "WW_811",
        "WW_812", "WW_813", "WW_814", "WW_815", "WW_816", "WW_818", "WW_819", "WW_820", "WW_821",
        "WW_822", "WW_823", "WW_824", "WW_825", "WW_826", "WW_827", "WW_900", "WW_901", "WW_906"
    };

    private static readonly string[] RelatedIds =
    {
        "WW_001t", "WW_001t2", "WW_001t3", "WW_001t4", "WW_001t5", "WW_001t8", "WW_001t9", "WW_001t12",
        "WW_001t13", "WW_001t14", "WW_001t16", "WW_001t17", "WW_001t18", "WW_010t", "WW_010hexfrog",
        "WW_024t", "WW_044t", "WW_051t", "WW_052t", "WW_052t2", "WW_090t", "WW_331t", "WW_337t",
        "WW_345t1", "WW_345t2", "WW_345t3", "WW_345t4", "WW_345t5", "WW_345t6", "WW_345t7", "WW_345t8",
        "WW_359t", "WW_364t", "WW_368t", "WW_372t", "WW_393t", "WW_395t", "WW_437t", "WW_806t",
        "WW_816t", "WW_821t1", "WW_821t2", "WW_824t", "WW_341e", "WW_407e", "WW_419e", "WW_808e",
        "WW_811e", "WW_812e"
    };

    [GroupProof("wild-ww")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        KoboldMinerExcavates();
        TrustyCompanionBuffs();
        ShowdownSummons();
        AzeriteChainGangCopies();
        ReinforcedPlatingArmors();
        SneakySnakesSummons();
        SaloonBrewmasterBounces();
        Console.WriteLine("PASS WW_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "WwCards: " + message);

    private static Game NewGame(CardClass actorClass, int seat = 1, int seed = 29)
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

    private static void PlayAny(Game game, IPlayable card)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD && candidate.Source?.Id == card.Id);
        Check(task != null, "legal play exists for " + card.Card.Id);
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 144 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 144,
            "144 unique implemented WW collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented WW card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented WW card is admitted");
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

        foreach (string id in RelatedIds)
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
        var remaining = new HashSet<string>(CollectibleIds, StringComparer.Ordinal);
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
                Check(card != null && card.AssetId == row.GetProperty("dbf").GetInt32()
                    && card.Name == row.GetProperty("name").GetString(), id + " fact identity");
            }
        }
        Check(remaining.Count == 0, "all WW collectibles are present in facts");
    }

    private static void KoboldMinerExcavates()
    {
        var game = NewGame(CardClass.ROGUE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "WW_001"));
        Check(actor.HandZone.Any(c => c.Card.Id.StartsWith("WW_001t", StringComparison.Ordinal)),
            "Kobold Miner Excavates a treasure into hand");
    }

    private static void TrustyCompanionBuffs()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        int atk = target.AttackDamage, hp = target.Health;
        Play(game, AddToHand(actor, "WW_027"), target);
        Check(target.AttackDamage == atk + 2 && target.Health == hp + 3, "Trusty Companion gives +2/+3");
    }

    private static void ShowdownSummons()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "WW_051"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "WW_051t") == 3, "Showdown! summons three Outlaws for you");
        Check(Opponent(game, 1).BoardZone.Count(m => m.Card.Id == "WW_051t") == 3, "Showdown! summons three Outlaws for the opponent");
        Check(actor.BoardZone.Where(m => m.Card.Id == "WW_051t").All(m => m.IsRush), "your Outlaws have Rush");
    }

    private static void AzeriteChainGangCopies()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "WW_360"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "WW_360") == 2, "Azerite Chain Gang summons a copy of itself");
    }

    private static void ReinforcedPlatingArmors()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "WW_334"));
        Check(actor.Hero.Armor == 6, "Reinforced Plating gains 6 Armor");
        Check(actor.HandZone.Any(c => c.Card.Id.StartsWith("WW_001t", StringComparison.Ordinal)),
            "Reinforced Plating Excavates a treasure");
    }

    private static void SneakySnakesSummons()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "WW_806"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "WW_806t") == 2, "Sneaky Snakes summons two Snakes");
    }

    private static void SaloonBrewmasterBounces()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "WW_423"), target);
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_182"), "Saloon Brewmaster returns the minion to hand");
        Check(actor.BoardZone.All(m => m.Card.Id != "CS2_182"), "Saloon Brewmaster removed the minion from the board");
    }
}
