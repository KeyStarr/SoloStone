using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>
/// AV_ (Fractured in Alterac Valley) Wild wave proof: admission/metadata for every implemented AV_ card, the shared
/// definition closure (tokens and enchantments), and representative mechanics (freeze-all Battlecry, token generation,
/// splash damage, Honorable Kill buff, mass polymorph).
/// </summary>
internal static class AvCardsProof
{
    // The 124 collectible AV_ cards this wave implements. The 11 other collectible AV_ cards are scripted by other Wild
    // modules (WildModernIconsCards) and are not part of this wave.
    private static readonly string[] CollectibleIds =
    {
        "AV_100", "AV_101", "AV_102", "AV_107", "AV_108", "AV_109", "AV_112", "AV_113", "AV_114",
        "AV_115", "AV_116", "AV_119", "AV_121", "AV_122", "AV_123", "AV_124", "AV_125", "AV_126",
        "AV_127", "AV_128", "AV_129", "AV_130", "AV_131", "AV_132", "AV_133", "AV_134", "AV_135",
        "AV_136", "AV_137", "AV_138", "AV_139", "AV_141t", "AV_142t", "AV_143", "AV_145", "AV_147",
        "AV_201", "AV_207", "AV_209", "AV_210", "AV_211", "AV_212", "AV_213", "AV_215", "AV_218",
        "AV_219", "AV_222", "AV_223", "AV_224", "AV_226", "AV_238", "AV_244", "AV_250", "AV_251",
        "AV_255", "AV_256", "AV_257", "AV_258", "AV_259", "AV_260", "AV_262", "AV_264", "AV_266",
        "AV_267", "AV_268", "AV_277", "AV_281", "AV_282", "AV_283", "AV_284", "AV_285", "AV_286",
        "AV_290", "AV_291", "AV_292", "AV_293", "AV_294", "AV_295", "AV_296", "AV_298", "AV_308",
        "AV_309", "AV_312", "AV_313", "AV_315", "AV_317", "AV_321", "AV_322", "AV_323", "AV_324",
        "AV_325", "AV_326", "AV_328", "AV_329", "AV_330", "AV_331", "AV_333", "AV_334", "AV_335",
        "AV_336", "AV_337", "AV_338", "AV_339", "AV_340", "AV_341", "AV_342", "AV_343", "AV_344",
        "AV_345", "AV_360", "AV_400", "AV_401", "AV_402", "AV_403", "AV_405", "AV_565", "AV_601",
        "AV_657", "AV_660", "AV_661", "AV_664", "AV_704", "AV_710", "AV_711"
    };

    private static readonly string[] RelatedIds =
    {
        "AV_109e", "AV_113p", "AV_113t1", "AV_113t2", "AV_113t2e", "AV_113t3", "AV_113t3t2", "AV_113t7",
        "AV_113t8", "AV_113t9", "AV_113t9e", "AV_114e", "AV_121e", "AV_125e", "AV_127e", "AV_128e",
        "AV_129e", "AV_130e", "AV_131e", "AV_136t", "AV_136e", "AV_139e", "AV_142e", "AV_142e2",
        "AV_142e3", "AV_142e4", "AV_145e", "AV_201e", "AV_211t", "AV_212e", "AV_218t", "AV_219t",
        "AV_223e", "AV_226e", "AV_244e", "AV_257t", "AV_258p", "AV_258p2", "AV_258pt", "AV_258pt3",
        "AV_258pt4", "AV_258pt7", "AV_258t", "AV_258t2", "AV_258t3", "AV_258t4", "AV_258t6", "AV_262e2",
        "AV_267e2", "AV_282t", "AV_282t2", "AV_282t3", "AV_282t4", "AV_282t5", "AV_292e", "AV_292e2",
        "AV_293e", "AV_293t", "AV_294e", "AV_295a", "AV_295b", "AV_296e2", "AV_309t", "AV_313e",
        "AV_315e2", "AV_317e", "AV_323t", "AV_326e", "AV_329e", "AV_337t", "AV_338e", "AV_338e2",
        "AV_342t", "AV_343e", "AV_344e", "AV_401e", "AV_403e2", "AV_601e", "AV_657t", "AV_664e2", "AV_710e"
    };

    [GroupProof("wild-av")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        SnowfallGuardianFreezesOthers();
        RamCommanderTokens();
        BunkerSergeantSplash();
        KnightCaptainHonorableKill();
        ScrapsmithGrunts();
        MassPolymorphSheep();
        Console.WriteLine("PASS AV Wild cards (" + CollectibleIds.Length + " implemented and admitted)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "AvCards: " + message);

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
        Check(CollectibleIds.Length == 124 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 124,
            "124 unique implemented AV collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented AV card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented AV card is admitted");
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
                var tags = row.GetProperty("tags").EnumerateArray()
                    .ToDictionary(pair => (GameTag)pair[0].GetInt32(), pair => pair[1].GetInt32());
                Check(card != null && card.AssetId == row.GetProperty("dbf").GetInt32()
                    && card.Name == row.GetProperty("name").GetString(), id + " fact identity");
                Check((int)card.Type == tags[GameTag.CARDTYPE] && (int)card.Class == tags[GameTag.CLASS],
                    id + " fact type and class");
            }
        }
        Check(remaining.Count == 0, "all AV collectible definitions are present in facts");
    }

    private static void SnowfallGuardianFreezesOthers()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        var own = Summon(actor, "CS2_182");
        var enemy = Summon(Opponent(game, 1), "CS2_182");
        PlayAny(game, AddToHand(actor, "AV_255"));
        var guardian = actor.BoardZone.Single(m => m.Card.Id == "AV_255");
        Check(own.IsFrozen && enemy.IsFrozen && !guardian.IsFrozen,
            "Snowfall Guardian freezes every other minion but not itself");
    }

    private static void RamCommanderTokens()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "AV_219"));
        Check(actor.HandZone.Count(c => c.Card.Id == "AV_219t") == 2,
            "Ram Commander adds two 1/1 Battle Rams to hand");
    }

    private static void BunkerSergeantSplash()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var e1 = Summon(Opponent(game, 1), "CS2_182");
        var e2 = Summon(Opponent(game, 1), "CS2_182");
        PlayAny(game, AddToHand(actor, "AV_126"));
        Check(e1.Damage == 1 && e2.Damage == 1,
            "Bunker Sergeant deals 1 to all enemy minions when the opponent has two or more");
    }

    private static void KnightCaptainHonorableKill()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182");
        victim.Damage = 2; // 5 Health - 2 = 3, exactly lethal to 3 damage
        Play(game, AddToHand(actor, "AV_131"), victim);
        var captain = actor.BoardZone.Single(m => m.Card.Id == "AV_131");
        Check(victim.IsDead, "Knight-Captain's 3 damage kills the 3-Health minion");
        Check(captain.AttackDamage == 6 && captain.Health == 6,
            "Honorable Kill buffs Knight-Captain to 6/6");
    }

    private static void ScrapsmithGrunts()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "AV_323"));
        Check(actor.BoardZone.Any(m => m.Card.Id == "AV_323"), "Scrapsmith is summoned");
        Check(actor.HandZone.Count(c => c.Card.Id == "AV_323t") == 2,
            "Scrapsmith adds two 2/4 Scrappy Grunts to hand");
    }

    private static void MassPolymorphSheep()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        Summon(actor, "CS2_182");
        Summon(Opponent(game, 1), "CS2_182");
        PlayAny(game, AddToHand(actor, "AV_218"));
        var minions = actor.BoardZone.Concat(Opponent(game, 1).BoardZone).ToArray();
        Check(minions.Length == 2 && minions.All(m => m.Card.Id == "AV_218t" && m.AttackDamage == 1 && m.Health == 1),
            "Mass Polymorph turns every minion into a 1/1 Sheep");
    }
}
