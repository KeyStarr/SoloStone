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
/// TTN_ (TITANS) Wild wave proof: admission and metadata for every implemented TTN_ collectible, the shared
/// token/enchantment closure, and representative mechanics (Awakening Tremors' cost-1 Worms, Serenity's attack
/// reduction and destroy, Thornveil Tentacle's random-damage Battlecry, Trial by Fire's Val'kyr swarm, and a
/// Nature-spell Discover).
/// </summary>
internal static class TtnCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "TTN_039", "TTN_042", "TTN_071", "TTN_075", "TTN_076", "TTN_077", "TTN_078", "TTN_079",
        "TTN_080", "TTN_081", "TTN_083", "TTN_085", "TTN_087", "TTN_088", "TTN_090", "TTN_092",
        "TTN_095", "TTN_302", "TTN_317", "TTN_330", "TTN_401", "TTN_415", "TTN_429", "TTN_430",
        "TTN_441", "TTN_450", "TTN_454", "TTN_455", "TTN_456", "TTN_457", "TTN_458", "TTN_459",
        "TTN_460", "TTN_462", "TTN_463", "TTN_465", "TTN_466", "TTN_467", "TTN_468", "TTN_469",
        "TTN_470", "TTN_471", "TTN_475", "TTN_476", "TTN_477", "TTN_478", "TTN_479", "TTN_480",
        "TTN_481", "TTN_482", "TTN_483", "TTN_484", "TTN_485", "TTN_486", "TTN_487", "TTN_490",
        "TTN_503", "TTN_504", "TTN_700", "TTN_710", "TTN_711", "TTN_712", "TTN_713", "TTN_714",
        "TTN_715", "TTN_716", "TTN_717", "TTN_718", "TTN_719", "TTN_721", "TTN_722", "TTN_723",
        "TTN_724", "TTN_725", "TTN_726", "TTN_727", "TTN_728", "TTN_729", "TTN_730", "TTN_731",
        "TTN_732", "TTN_733", "TTN_734", "TTN_735", "TTN_736", "TTN_737", "TTN_741", "TTN_742",
        "TTN_744", "TTN_745", "TTN_751", "TTN_752", "TTN_753", "TTN_754", "TTN_800", "TTN_801",
        "TTN_803", "TTN_811", "TTN_812", "TTN_830", "TTN_831", "TTN_832", "TTN_833", "TTN_835",
        "TTN_840", "TTN_841", "TTN_842", "TTN_843", "TTN_844", "TTN_845", "TTN_850", "TTN_852",
        "TTN_853", "TTN_854", "TTN_855t", "TTN_856", "TTN_857", "TTN_858", "TTN_859", "TTN_860",
        "TTN_861", "TTN_862", "TTN_865", "TTN_866", "TTN_900", "TTN_903", "TTN_906", "TTN_907",
        "TTN_908", "TTN_920", "TTN_921", "TTN_922", "TTN_923", "TTN_924", "TTN_925", "TTN_926",
        "TTN_927", "TTN_930", "TTN_931", "TTN_932", "TTN_940", "TTN_950", "TTN_951", "TTN_954",
        "TTN_955", "TTN_960"
    };

    private static readonly string[] RelatedIds =
    {
        "TTN_039t", "TTN_042e", "TTN_042t", "TTN_078e", "TTN_079e1", "TTN_080e1", "TTN_081t",
        "TTN_083t", "TTN_092t", "TTN_302t", "TTN_450t", "TTN_450t2", "TTN_450t3", "TTN_465t",
        "TTN_470t", "TTN_470e", "TTN_479e", "TTN_480t", "TTN_483e", "TTN_486e", "TTN_487t",
        "TTN_490t", "TTN_719t", "TTN_719t1", "TTN_719t2", "TTN_719t3", "TTN_719t4", "TTN_719t5",
        "TTN_719t6", "TTN_719t7", "TTN_728e1", "TTN_730t", "TTN_734e", "TTN_717t", "TTN_801t1",
        "TTN_803e", "TTN_812t", "TTN_833t", "TTN_841e1", "TTN_843t1", "TTN_852e", "TTN_900t",
        "TTN_903t4", "TTN_926a", "TTN_926b", "TTN_940a", "TTN_940b", "TTN_950t", "TTN_954e",
        "TTN_955A", "TTN_955B", "TTN_960t", "TTN_960t6"
    };

    [GroupProof("wild-ttn")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        AwakeningTremorsWorms();
        SerenityLowersAttack();
        ThornveilTentacleBattlecry();
        TrialByFireValkyr();
        LightningReflexesDiscover();
        Console.WriteLine("PASS TTN_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "TtnCards: " + message);

    private static Game NewGame(CardClass actorClass, int seat = 1, int seed = 91)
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
        Check(CollectibleIds.Length == 146 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 146,
            "146 unique implemented TTN collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented TTN card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented TTN card is admitted");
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
        Check(remaining.Count == 0, "all TTN collectibles are present in facts");
    }

    private static void AwakeningTremorsWorms()
    {
        var game = NewGame(CardClass.HUNTER, seed: 93);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "TTN_081"));
        var worms = actor.HandZone.Where(c => c.Card.Id == "TTN_081t").ToArray();
        Check(worms.Length == 3, "Awakening Tremors gives three Worms");
        Check(worms.All(w => w.Cost == 1), "the Worms cost (1)");
    }

    private static void SerenityLowersAttack()
    {
        var game = NewGame(CardClass.PRIEST, seed: 97);
        var actor = Actor(game, 1);
        var opponent = Opponent(game, 1);
        var big = Summon(opponent, "CS2_182");  // 4/5
        var small = Summon(opponent, "CS2_171"); // 1/1
        PlayAny(game, AddToHand(actor, "TTN_483"));
        Check(big.AttackDamage == 2 && !big.IsDead, "Serenity lowers the 4-Attack minion to 2");
        Check(small.IsDead, "Serenity destroys the 1-Attack minion");
    }

    private static void ThornveilTentacleBattlecry()
    {
        var game = NewGame(CardClass.WARLOCK, seed: 101);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182"); // 4/5
        PlayAny(game, AddToHand(actor, "TTN_456"));
        Check(victim.Health == 3, "Thornveil Tentacle deals 2 to the random enemy minion");
    }

    private static void TrialByFireValkyr()
    {
        var game = NewGame(CardClass.WARRIOR, seed: 103);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "TTN_470"));
        var valkyr = actor.BoardZone.Where(m => m.Card.Id == "TTN_470t").ToArray();
        Check(valkyr.Length == 5, "Trial by Fire summons five Val'kyr Champions");
        Check(valkyr.All(m => m.IsRush), "the Val'kyr Champions have Rush");
    }

    private static void LightningReflexesDiscover()
    {
        var game = NewGame(CardClass.SHAMAN, seed: 107);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "TTN_317"));
        Check(actor.Choice != null && actor.Choice.Choices.Count == 3, "Lightning Reflexes opens a three-card Discover");
        var offers = actor.Choice.Choices.Select(id => game.IdEntityDic[id].Card).ToArray();
        Check(offers.All(card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 4),
            "Lightning Reflexes discovers Nature spells");
    }
}
