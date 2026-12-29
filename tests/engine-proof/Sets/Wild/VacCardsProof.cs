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
/// VAC_ (vacation / Perils in Paradise) Wild wave proof: admission and metadata for every implemented VAC_ collectible,
/// the shared token/enchantment closure, and representative mechanics (Frosty Decor summons, Cryopractor buff+Freeze,
/// Acupuncture both-heroes damage, Party Fiend tokens, Catch of the Day opponent Worm, Divine Brew shield, Beached Whale
/// self-damage, Wave Pool Thrasher board shrink, Malted Magma drinks, Sea Shanty pirates, Char excess buff, and Discover).
/// </summary>
internal static class VacCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "VAC_301", "VAC_304", "VAC_305", "VAC_308", "VAC_321", "VAC_323", "VAC_324", "VAC_327",
        "VAC_328", "VAC_329", "VAC_330", "VAC_332", "VAC_333", "VAC_334", "VAC_335", "VAC_336",
        "VAC_337", "VAC_338", "VAC_339", "VAC_340", "VAC_341", "VAC_402", "VAC_404", "VAC_406",
        "VAC_407", "VAC_408", "VAC_409", "VAC_410", "VAC_412", "VAC_413", "VAC_414", "VAC_415",
        "VAC_416", "VAC_417", "VAC_418", "VAC_419", "VAC_420", "VAC_421", "VAC_423", "VAC_424",
        "VAC_425", "VAC_426", "VAC_427", "VAC_428", "VAC_429", "VAC_430", "VAC_431", "VAC_432",
        "VAC_435", "VAC_436", "VAC_437", "VAC_438", "VAC_439", "VAC_440", "VAC_441", "VAC_442",
        "VAC_443", "VAC_444", "VAC_445", "VAC_446", "VAC_447", "VAC_449", "VAC_450", "VAC_457",
        "VAC_460", "VAC_461", "VAC_463", "VAC_464", "VAC_501", "VAC_503", "VAC_506", "VAC_507",
        "VAC_508", "VAC_509", "VAC_511", "VAC_512", "VAC_513", "VAC_514", "VAC_517", "VAC_518",
        "VAC_519", "VAC_520", "VAC_521", "VAC_522", "VAC_523", "VAC_524", "VAC_525", "VAC_526",
        "VAC_527", "VAC_528", "VAC_529", "VAC_531", "VAC_532", "VAC_533", "VAC_558", "VAC_700",
        "VAC_701", "VAC_702", "VAC_907", "VAC_915", "VAC_916", "VAC_917", "VAC_919", "VAC_920",
        "VAC_921", "VAC_922", "VAC_923", "VAC_924", "VAC_925", "VAC_926", "VAC_927", "VAC_928",
        "VAC_929", "VAC_930", "VAC_931", "VAC_932", "VAC_933", "VAC_934", "VAC_935", "VAC_936",
        "VAC_937", "VAC_938", "VAC_939", "VAC_940", "VAC_941", "VAC_942", "VAC_943", "VAC_944",
        "VAC_945", "VAC_946", "VAC_947", "VAC_948", "VAC_949", "VAC_950", "VAC_951", "VAC_952",
        "VAC_953", "VAC_954", "VAC_955", "VAC_956", "VAC_957", "VAC_958", "VAC_959", "VAC_960",
        "VAC_961"
    };

    private static readonly string[] RelatedIds =
    {
        "VAC_305t", "VAC_321t", "VAC_323t", "VAC_323t2", "VAC_327e", "VAC_338e", "VAC_338t", "VAC_338t2",
        "VAC_339t", "VAC_340e", "VAC_404t1", "VAC_404t2", "VAC_406e", "VAC_408e", "VAC_410t", "VAC_412t",
        "VAC_413t", "VAC_413e3", "VAC_420t", "VAC_421t", "VAC_426e", "VAC_428e", "VAC_445t", "VAC_449t",
        "VAC_449t20", "VAC_449e1", "VAC_464t2", "VAC_509t", "VAC_511t", "VAC_514t", "VAC_520t", "VAC_520t2",
        "VAC_525t1", "VAC_525t2", "VAC_533t", "VAC_558t", "VAC_702t", "VAC_702t2", "VAC_702t3", "VAC_702t4",
        "VAC_917t", "VAC_923t", "VAC_926t", "VAC_933t", "VAC_935t", "VAC_940t", "VAC_943t", "VAC_945t",
        "VAC_955t", "VAC_959t01", "VAC_959t10"
    };

    [GroupProof("wild-vac")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        FrostyDecorSummons();
        CryopractorBuffsAndFreezes();
        AcupunctureHitsBothHeroes();
        PartyFiendTokens();
        CatchOfTheDayWorm();
        DivineBrewShield();
        BeachedWhaleSelfDamage();
        WavePoolThrasherShrinks();
        MaltedMagmaDrinkChain();
        SeaShantyPirates();
        CharExcessBuff();
        BloodsailRecruiterDiscovers();
        Console.WriteLine("PASS VAC_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "VacCards: " + message);

    private static Game NewGame(CardClass actorClass, int seat = 1, int seed = 41)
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
        Check(CollectibleIds.Length == 145 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 145,
            "145 unique implemented VAC collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented VAC card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented VAC card is admitted");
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
        Check(remaining.Count == 0, "all VAC collectibles are present in facts");
    }

    private static void FrostyDecorSummons()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "VAC_305"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "VAC_305t") == 2,
            "Frosty Decor summons two Ice Sculptures");
    }

    private static void CryopractorBuffsAndFreezes()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        int atk = target.AttackDamage, hp = target.Health;
        Play(game, AddToHand(actor, "VAC_327"), target);
        Check(target.AttackDamage == atk + 3 && target.Health == hp + 3 && target.IsFrozen,
            "Cryopractor gives +3/+3 and Freezes");
    }

    private static void AcupunctureHitsBothHeroes()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var opponent = Opponent(game, 1);
        PlayAny(game, AddToHand(actor, "VAC_419"));
        Check(actor.Hero.Health == 26 && opponent.Hero.Health == 26, "Acupuncture deals 4 to both heroes");
    }

    private static void PartyFiendTokens()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        int hp = actor.Hero.Health;
        PlayAny(game, AddToHand(actor, "VAC_940"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "VAC_940t") == 2, "Party Fiend summons two Felbeasts");
        Check(actor.Hero.Health == hp - 3, "Party Fiend deals 3 to your hero");
    }

    private static void CatchOfTheDayWorm()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "VAC_412"));
        Check(Opponent(game, 1).BoardZone.Count(m => m.Card.Id == "VAC_412t") == 1,
            "Catch of the Day summons a Worm for the opponent");
        var self = actor.BoardZone.FirstOrDefault(m => m.Card.Id == "VAC_412");
        Check(self != null && self.IsRush, "Catch of the Day has Rush");
    }

    private static void DivineBrewShield()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "VAC_916"), target);
        Check(target.HasDivineShield, "Divine Brew gives a minion Divine Shield");
    }

    private static void BeachedWhaleSelfDamage()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "VAC_934"));
        var whale = actor.BoardZone.FirstOrDefault(m => m.Card.Id == "VAC_934");
        Check(whale != null && whale.Health == 10, "Beached Whale deals 10 damage to itself (20 -> 10)");
    }

    private static void WavePoolThrasherShrinks()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var friendly = Summon(actor, "CS2_182");
        var enemy = Summon(Opponent(game, 1), "CS2_182");
        PlayAny(game, AddToHand(actor, "VAC_947"));
        Check(friendly.AttackDamage == 3 && enemy.AttackDamage == 3,
            "Wave Pool Thrasher gives all other minions -1/-1");
    }

    private static void MaltedMagmaDrinkChain()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        var enemy = Summon(Opponent(game, 1), "CS2_182");
        int enemyHp = enemy.Health;
        int heroHp = Opponent(game, 1).Hero.Health;
        PlayAny(game, AddToHand(actor, "VAC_323"));
        Check(enemy.Health == enemyHp - 1 && Opponent(game, 1).Hero.Health == heroHp - 1,
            "Malted Magma deals 1 to all enemies");
        Check(actor.HandZone.Any(c => c.Card.Id == "VAC_323t"), "Malted Magma chains the next drink");
    }

    private static void SeaShantyPirates()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "VAC_558"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "VAC_558t") == 3, "Sea Shanty summons three 5/5 Pirates");
    }

    private static void CharExcessBuff()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_171"); // 1/1
        var handMinion = (Minion)AddToHand(actor, "CS2_182"); // 4/5
        Play(game, AddToHand(actor, "VAC_526"), victim);
        Check(victim.IsDead, "Char kills the 1-Health minion");
        Check(handMinion.AttackDamage == 10 && handMinion.Health == 11,
            "Char gives the hand minion the 6 excess damage as stats");
    }

    private static void BloodsailRecruiterDiscovers()
    {
        var game = NewGame(CardClass.ROGUE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "VAC_430"));
        Check(actor.Choice != null && actor.Choice.Choices.Count > 0, "Bloodsail Recruiter opens a Discover");
    }
}
