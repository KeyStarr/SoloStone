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
/// WON_ (Wild reprint set) wave proof: admission/metadata for every implemented WON_ collectible, the shared token and
/// enchantment closure, and representative mechanics (Jade Golem summon, the self-contained C'Thun buff, a
/// battlecry that hits both heroes, and a class-restricted Discover). The 8 deferred cards are asserted collectible but
/// unimplemented and unadmitted.
/// </summary>
internal static class WonCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "WON_003", "WON_009", "WON_010", "WON_012", "WON_013", "WON_014", "WON_018", "WON_021", "WON_022",
        "WON_024", "WON_025", "WON_026", "WON_027", "WON_028", "WON_029", "WON_031", "WON_033",
        "WON_035", "WON_036", "WON_037", "WON_038", "WON_039", "WON_040", "WON_045", "WON_046", "WON_048",
        "WON_049", "WON_051", "WON_052", "WON_056", "WON_057", "WON_058", "WON_061", "WON_062", "WON_063",
        "WON_064", "WON_065", "WON_066", "WON_067", "WON_070", "WON_071", "WON_073", "WON_075", "WON_076",
        "WON_077", "WON_078", "WON_079", "WON_081", "WON_082", "WON_083", "WON_084", "WON_085", "WON_086",
        "WON_090", "WON_091", "WON_092h", "WON_093", "WON_095", "WON_096", "WON_097", "WON_098", "WON_099",
        "WON_100", "WON_103", "WON_104", "WON_105", "WON_108", "WON_110", "WON_111", "WON_114", "WON_115",
        "WON_116", "WON_117", "WON_118", "WON_124", "WON_125", "WON_127", "WON_128", "WON_130", "WON_131",
        "WON_133", "WON_134", "WON_135", "WON_136", "WON_137", "WON_138", "WON_139", "WON_140", "WON_141",
        "WON_142", "WON_143", "WON_144", "WON_146", "WON_162", "WON_300", "WON_302", "WON_303", "WON_304",
        "WON_305", "WON_306", "WON_307", "WON_308", "WON_309", "WON_310", "WON_311", "WON_312", "WON_313",
        "WON_314", "WON_315", "WON_316", "WON_317", "WON_320", "WON_321", "WON_322", "WON_323", "WON_324",
        "WON_325", "WON_326", "WON_328", "WON_329", "WON_330", "WON_331", "WON_332", "WON_333", "WON_334",
        "WON_335", "WON_336", "WON_337", "WON_338", "WON_339", "WON_340", "WON_341", "WON_342", "WON_344",
        "WON_345", "WON_347", "WON_350", "WON_351", "WON_357", "WON_365", "WON_366"
    };

    private static readonly string[] DeferredIds =
    {
        "WON_011", "WON_015", "WON_023", "WON_041", "WON_053", "WON_113", "WON_145", "WON_318"
    };

    private static readonly string[] RelatedIds =
    {
        "WON_003e", "WON_009e", "WON_010e", "WON_013t", "WON_013t2", "WON_013t3", "WON_013t4", "WON_014s",
        "WON_014s2", "WON_026e", "WON_026e2", "WON_039e", "WON_039e2", "WON_046e", "WON_051e", "WON_056e",
        "WON_061e", "WON_065e", "WON_076t", "WON_077e", "WON_077e2", "WON_079t", "WON_092e", "WON_092p",
        "WON_093e", "WON_099e", "WON_108e", "WON_110e", "WON_117e", "WON_124e", "WON_128t", "WON_133e",
        "WON_134t", "WON_137e", "WON_138e", "WON_140e", "WON_141e", "WON_142e", "WON_146e", "WON_344e",
        "WON_347e"
    };

    [GroupProof("wild-won")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        JadeGolemSummon();
        CthunBuff();
        BothHeroesBattlecry();
        ClassDiscover();
        Console.WriteLine("PASS WON_ Wild cards (" + CollectibleIds.Length + " implemented; " + DeferredIds.Length + " deferred)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "WonCards: " + message);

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
        Check(CollectibleIds.Length == 141 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 141,
            "141 unique implemented WON collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented WON card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented WON card is admitted");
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

        foreach (string id in RelatedIds)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && EffectModules.ByDbfId.TryGetValue(card.AssetId, out _),
                id + " related definition is implemented and registered");
        }

        foreach (string id in DeferredIds)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Collectible && !card.Implemented && !WildCatalog.IsAdmitted(id),
                id + " stays deferred (collectible but unimplemented and unadmitted)");
        }

        VerifyFacts();
    }

    private static void VerifyFacts()
    {
        using var document = JsonDocument.Parse(File.ReadAllText("facts/violet-hold-2026-09.json"));
        var remaining = new HashSet<string>(CollectibleIds.Concat(DeferredIds), StringComparer.Ordinal);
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
                Check(card.Cost == tags.GetValueOrDefault(GameTag.COST)
                    && card.ATK == tags.GetValueOrDefault(GameTag.ATK)
                    && card.Health == tags.GetValueOrDefault(GameTag.HEALTH), id + " fact cost and stats");
                Check((int)card.Type == tags[GameTag.CARDTYPE] && (int)card.Class == tags[GameTag.CLASS]
                    && card.Collectible == (tags.GetValueOrDefault(GameTag.COLLECTIBLE) != 0),
                    id + " fact type, class, collectibility");
            }
        }
        Check(remaining.Count == 0, "all WON definitions are present in facts");
    }

    private static void JadeGolemSummon()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "WON_303")); // Jade Behemoth: Battlecry: Summon a Jade Golem.
        Check(actor.BoardZone.Any(m => m.Card.Id != null && m.Card.Id.Contains("CFM_712")),
            "Jade Behemoth summons a Jade Golem token");
    }

    private static void CthunBuff()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var cthun = (Minion)AddToHand(actor, "WON_135");
        Check(cthun.AttackDamage == 6 && cthun.Health == 6, "C'Thun starts 6/6");
        Play(game, AddToHand(actor, "WON_124")); // Twilight Geomancer: give C'Thun +1/+1 and Taunt.
        Check(cthun.AttackDamage == 7 && cthun.Health == 7, "WON C'Thun buff applies +1/+1 wherever it is");
        Check(cthun[GameTag.TAUNT] == 1, "WON C'Thun gains Taunt from Twilight Geomancer");
    }

    private static void BothHeroesBattlecry()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        int before = actor.Hero.Damage + Opponent(game, 1).Hero.Damage;
        Play(game, AddToHand(actor, "WON_058")); // Spawn of Shadows: Deal 4 damage to each hero.
        Check(actor.Hero.Damage == 4 && Opponent(game, 1).Hero.Damage == 4,
            "Spawn of Shadows deals 4 to each hero");
        Check(actor.Hero.Damage + Opponent(game, 1).Hero.Damage == before + 8, "both heroes took 4");
    }

    private static void ClassDiscover()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "WON_130")); // Kabal Courier: Discover a Mage, Priest or Warlock card.
        Check(actor.Choice != null && actor.Choice.Choices.Count == 3, "Kabal Courier opens a three-card Discover");
        var offers = actor.Choice.Choices.Select(id => game.IdEntityDic[id].Card).ToArray();
        Check(offers.All(card => card.Class == CardClass.MAGE || card.Class == CardClass.PRIEST || card.Class == CardClass.WARLOCK),
            "Kabal Courier offers Mage/Priest/Warlock cards");
        int pick = actor.Choice.Choices[0];
        string picked = game.IdEntityDic[pick].Card.Id;
        PlayerDecisionProof.Answer(game, pick);
        Check(actor.HandZone.Any(c => c.Card.Id == picked), "the discovered card is added to hand");
    }
}
