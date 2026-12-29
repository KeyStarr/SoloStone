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
/// TOY_ (Whizbang's Workshop) Wild wave proof: admission and metadata for every implemented TOY_ collectible, the
/// shared token/enchantment closure, and representative mechanics (Scarab Keychain's 2-Cost Discover, Fetch!'s
/// Beast-and-spell draw, Painted Canvasaur's random Bonus Effect, and Origami Frog's Attack swap).
/// </summary>
internal static class ToyCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "TOY_000", "TOY_006", "TOY_028", "TOY_037", "TOY_046", "TOY_054", "TOY_100", "TOY_101",
        "TOY_102", "TOY_103", "TOY_307", "TOY_312", "TOY_330", "TOY_340", "TOY_341", "TOY_350",
        "TOY_351", "TOY_352", "TOY_353", "TOY_354", "TOY_355", "TOY_356", "TOY_357", "TOY_358",
        "TOY_359", "TOY_370", "TOY_371", "TOY_372", "TOY_373", "TOY_374", "TOY_375", "TOY_376",
        "TOY_377", "TOY_378", "TOY_380", "TOY_381", "TOY_382", "TOY_383", "TOY_384", "TOY_385",
        "TOY_386", "TOY_387", "TOY_388", "TOY_390", "TOY_391", "TOY_500", "TOY_501", "TOY_503",
        "TOY_504", "TOY_505", "TOY_506", "TOY_507", "TOY_508", "TOY_509", "TOY_510", "TOY_511",
        "TOY_512", "TOY_513", "TOY_514", "TOY_515", "TOY_516", "TOY_517", "TOY_518", "TOY_519",
        "TOY_520", "TOY_521", "TOY_522", "TOY_524", "TOY_526", "TOY_527", "TOY_528", "TOY_529",
        "TOY_530", "TOY_531", "TOY_601", "TOY_602", "TOY_603", "TOY_604", "TOY_605", "TOY_606",
        "TOY_607", "TOY_640", "TOY_641", "TOY_642", "TOY_643", "TOY_644", "TOY_645", "TOY_646",
        "TOY_647", "TOY_651", "TOY_652", "TOY_670", "TOY_700", "TOY_703", "TOY_714", "TOY_716",
        "TOY_800", "TOY_801", "TOY_802", "TOY_803", "TOY_804", "TOY_805", "TOY_806", "TOY_807",
        "TOY_808", "TOY_809", "TOY_810", "TOY_811", "TOY_812", "TOY_813", "TOY_814", "TOY_820",
        "TOY_821", "TOY_822", "TOY_823", "TOY_824", "TOY_825", "TOY_826", "TOY_827", "TOY_828",
        "TOY_829", "TOY_830", "TOY_850", "TOY_851", "TOY_866", "TOY_877", "TOY_878", "TOY_879",
        "TOY_880", "TOY_881", "TOY_882", "TOY_883", "TOY_884", "TOY_886", "TOY_891", "TOY_893",
        "TOY_894", "TOY_895", "TOY_896", "TOY_897", "TOY_906", "TOY_907", "TOY_908", "TOY_913",
        "TOY_914", "TOY_915", "TOY_916", "TOY_943", "TOY_960"
    };

    private static readonly string[] RelatedIds =
    {
        "TOY_307t", "TOY_312t", "TOY_340t", "TOY_340t1", "TOY_341t", "TOY_351t", "TOY_354e", "TOY_358t",
        "TOY_373t", "TOY_375t", "TOY_376e", "TOY_376e1", "TOY_380t", "TOY_380t2", "TOY_382t", "TOY_386e",
        "TOY_390e", "TOY_501t", "TOY_504t", "TOY_512e", "TOY_513e", "TOY_513t", "TOY_518e", "TOY_521t1",
        "TOY_522t", "TOY_527e", "TOY_527e1", "TOY_529e1", "TOY_601t", "TOY_601t2", "TOY_604t",
        "TOY_645t", "TOY_645t1", "TOY_652e", "TOY_652e2", "TOY_652t", "TOY_716e", "TOY_801a", "TOY_801b",
        "TOY_801e", "TOY_801t", "TOY_804t", "TOY_805e", "TOY_805e2", "TOY_810e", "TOY_811t", "TOY_813t",
        "TOY_822e", "TOY_825e", "TOY_826e", "TOY_828e4", "TOY_828t", "TOY_829t", "TOY_829t2", "TOY_829hp",
        "TOY_829hp3", "TOY_850e", "TOY_877e1", "TOY_879t", "TOY_881e", "TOY_914t", "TOY_915e", "TOY_915t"
    };

    [GroupProof("wild-toy")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        ScarabKeychainDiscover();
        FetchDrawsMinionAndSpell();
        PaintedCanvasaurBonus();
        OrigamiFrogSwap();
        Console.WriteLine("PASS TOY_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "ToyCards: " + message);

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

    private static void PlayAny(Game game, IPlayable card)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD && candidate.Source?.Id == card.Id);
        Check(task != null, "legal play exists for " + card.Card.Id);
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 149 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 149,
            "149 unique implemented TOY collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented TOY card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented TOY card is admitted");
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
        Check(remaining.Count == 0, "all TOY collectibles are present in facts");
    }

    private static void ScarabKeychainDiscover()
    {
        var game = NewGame(CardClass.MAGE, seed: 29);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "TOY_006"));
        Check(actor.Choice != null && actor.Choice.Choices.Count == 3, "Scarab Keychain opens a three-card Discover");
        var offers = actor.Choice.Choices.Select(id => game.IdEntityDic[id].Card).ToArray();
        Check(offers.All(card => card.Cost == 2), "Scarab Keychain discovers 2-Cost cards");
    }

    private static void FetchDrawsMinionAndSpell()
    {
        var game = NewGame(CardClass.HUNTER, seed: 31);
        var actor = Actor(game, 1);
        SetDeck(actor, "CS2_172", "CS2_024"); // Bloodfen Raptor (Beast), Frostbolt (spell)
        PlayAny(game, AddToHand(actor, "TOY_352"));
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_172"), "Fetch! draws the Beast minion");
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_024"), "Fetch! then draws a spell");
    }

    private static void PaintedCanvasaurBonus()
    {
        var game = NewGame(CardClass.HUNTER, seed: 37);
        var actor = Actor(game, 1);
        var boar = Summon(actor, "CS2_171"); // 1/1 Beast, no keyword
        PlayAny(game, AddToHand(actor, "TOY_350"));
        bool gained = boar[GameTag.DIVINE_SHIELD] == 1 || boar[GameTag.TAUNT] == 1 || boar[GameTag.RUSH] == 1
            || boar[GameTag.WINDFURY] == 1 || boar[GameTag.POISONOUS] == 1 || boar[GameTag.LIFESTEAL] == 1
            || boar[GameTag.REBORN] == 1;
        Check(gained, "Painted Canvasaur gives a friendly Beast a random Bonus Effect");
    }

    private static void OrigamiFrogSwap()
    {
        var game = NewGame(CardClass.MAGE, seed: 41);
        var actor = Actor(game, 1);
        var yeti = Summon(actor, "CS2_182"); // 4/5
        var frog = AddToHand(actor, "TOY_894"); // 1/4, its Attack should swap with the Yeti's
        Play(game, frog, yeti);
        var frogMinion = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "TOY_894");
        Check(frogMinion != null, "Origami Frog is summoned");
        Check(frogMinion.AttackDamage == 4 && yeti.AttackDamage == 1, "Origami Frog swaps Attack with the target");
    }
}
