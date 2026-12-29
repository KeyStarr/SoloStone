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
/// GDB_ (The Great Dark Beyond) Wild wave proof: admission and metadata for every implemented GDB_ collectible, the
/// shared token/enchantment closure, and representative mechanics (Divine Shield/Rush/Windfury keywords, Black Hole
/// sparing Demons, Solar Flare, Gravity Lapse, First Contact summons, Airlock Breach token, Arkonite's armor deathrattle,
/// and a Discover).
/// </summary>
internal static class GdbCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "GDB_100", "GDB_101", "GDB_102", "GDB_103", "GDB_104", "GDB_105", "GDB_106", "GDB_107",
        "GDB_108", "GDB_109", "GDB_110", "GDB_111", "GDB_112", "GDB_113", "GDB_116", "GDB_117",
        "GDB_118", "GDB_119", "GDB_120", "GDB_121", "GDB_122", "GDB_123", "GDB_124", "GDB_125",
        "GDB_126", "GDB_127", "GDB_128", "GDB_129", "GDB_130", "GDB_131", "GDB_132", "GDB_133",
        "GDB_134", "GDB_135", "GDB_136", "GDB_137", "GDB_138", "GDB_139", "GDB_140", "GDB_141",
        "GDB_142", "GDB_143", "GDB_144", "GDB_145", "GDB_226", "GDB_227", "GDB_228", "GDB_229",
        "GDB_230", "GDB_231", "GDB_232", "GDB_233", "GDB_234", "GDB_235", "GDB_237", "GDB_301",
        "GDB_302", "GDB_303", "GDB_304", "GDB_305", "GDB_310", "GDB_311", "GDB_320", "GDB_321",
        "GDB_322", "GDB_330", "GDB_331", "GDB_333", "GDB_340", "GDB_341", "GDB_343", "GDB_434",
        "GDB_435", "GDB_439", "GDB_440", "GDB_441", "GDB_442", "GDB_443", "GDB_444", "GDB_445",
        "GDB_447", "GDB_448", "GDB_450", "GDB_451", "GDB_452", "GDB_454", "GDB_455", "GDB_456",
        "GDB_457", "GDB_460", "GDB_461", "GDB_462", "GDB_463", "GDB_464", "GDB_465", "GDB_466",
        "GDB_467", "GDB_468", "GDB_469", "GDB_470", "GDB_471", "GDB_472", "GDB_473", "GDB_474",
        "GDB_475", "GDB_476", "GDB_477", "GDB_478", "GDB_479", "GDB_720", "GDB_721", "GDB_722",
        "GDB_723", "GDB_726", "GDB_728", "GDB_840", "GDB_841", "GDB_842", "GDB_843", "GDB_844",
        "GDB_845", "GDB_846", "GDB_851", "GDB_852", "GDB_854", "GDB_855", "GDB_856", "GDB_857",
        "GDB_860", "GDB_861", "GDB_862", "GDB_863", "GDB_864", "GDB_870", "GDB_873", "GDB_874",
        "GDB_875", "GDB_876", "GDB_877", "GDB_878", "GDB_881", "GDB_882", "GDB_883", "GDB_901",
        "GDB_902"
    };

    private static readonly string[] RelatedIds =
    {
        "GDB_430", "GDB_113t", "GDB_124t2", "GDB_237t", "GDB_840t", "GDB_882t", "GDB_118t", "GDB_118t2",
        "GDB_136t", "GDB_846hp", "GDB_234t", "GDB_139t", "GDB_331t1", "GDB_331t2", "GDB_331t3", "GDB_471t", "GDB_471t8",
        "GDB_130e", "GDB_143e", "GDB_720e", "GDB_722e", "GDB_861e", "GDB_877e", "GDB_110e", "GDB_439e",
        "GDB_457e1", "GDB_460e2", "GDB_870e2", "GDB_882e", "GDB_122e", "GDB_137e1", "GDB_138e", "GDB_230e",
        "GDB_855e", "GDB_843e2", "GDB_304e", "GDB_878e", "GDB_851a", "GDB_851b", "GDB_851e"
    };

    [GroupProof("wild-gdb")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        Keywords();
        BlackHoleSparesDemons();
        SolarFlareDamage();
        GravityLapseLowersStats();
        FirstContactSummons();
        AirlockBreachToken();
        ArkoniteArmorDeathrattle();
        DetailedNotesDiscovers();
        Console.WriteLine("PASS GDB_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "GdbCards: " + message);

    private static Game NewGame(CardClass actorClass, int seat = 1, int seed = 61)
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
            "145 unique implemented GDB collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented GDB card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented GDB card is admitted");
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
        Check(remaining.Count == 0, "all GDB collectibles are present in facts");
    }

    private static void Keywords()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "GDB_101"));
        var core = actor.BoardZone.FirstOrDefault(m => m.Card.Id == "GDB_101");
        Check(core != null && core.HasDivineShield, "Dimensional Core has Divine Shield");

        var game2 = NewGame(CardClass.DEMONHUNTER, seed: 67);
        var dh = Actor(game2, 1);
        PlayAny(game2, AddToHand(dh, "GDB_105"));
        var turret = dh.BoardZone.FirstOrDefault(m => m.Card.Id == "GDB_105");
        Check(turret != null && turret.IsRush && turret.HasWindfury, "Shattershard Turret has Rush and Windfury");

        var game3 = NewGame(CardClass.WARLOCK, seed: 71);
        var wl = Actor(game3, 1);
        PlayAny(game3, AddToHand(wl, "GDB_109"));
        var heart = wl.BoardZone.FirstOrDefault(m => m.Card.Id == "GDB_109");
        Check(heart != null && heart.HasLifeSteal, "Heart of the Legion has Lifesteal");
    }

    private static void BlackHoleSparesDemons()
    {
        var game = NewGame(CardClass.WARLOCK, seed: 73);
        var actor = Actor(game, 1);
        var demon = Summon(actor, "EX1_310");                       // Doomguard, a Demon
        var nonDemon = Summon(Opponent(game, 1), "CS2_182");        // Chillwind Yeti
        PlayAny(game, AddToHand(actor, "GDB_126"));
        Check(!demon.IsDead && demon.Zone == actor.BoardZone, "Black Hole spares Demons");
        Check(nonDemon.IsDead, "Black Hole destroys non-Demons");
    }

    private static void SolarFlareDamage()
    {
        var game = NewGame(CardClass.MAGE, seed: 79);
        var actor = Actor(game, 1);
        var enemy = Summon(Opponent(game, 1), "CS2_182");
        int enemyHp = enemy.Health;
        int heroHp = Opponent(game, 1).Hero.Health;
        PlayAny(game, AddToHand(actor, "GDB_305"));
        Check(enemy.Health == enemyHp - 2, "Solar Flare deals 2 to enemy minions");
        Check(Opponent(game, 1).Hero.Health == heroHp - 2, "Solar Flare deals 2 to the enemy hero");
    }

    private static void GravityLapseLowersStats()
    {
        var game = NewGame(CardClass.PRIEST, seed: 83);
        var actor = Actor(game, 1);
        var yeti = Summon(actor, "CS2_182"); // 4/5
        PlayAny(game, AddToHand(actor, "GDB_464"));
        Check(yeti.AttackDamage == 4 && yeti.Health == 4, "Gravity Lapse lowers 4/5 to 4/4");
    }

    private static void FirstContactSummons()
    {
        var game = NewGame(CardClass.SHAMAN, seed: 89);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "GDB_864"));
        Check(actor.BoardZone.Count == 2, "First Contact summons two 1-Cost minions");
    }

    private static void AirlockBreachToken()
    {
        var game = NewGame(CardClass.DEATHKNIGHT, seed: 97);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "GDB_113"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "GDB_113t") == 1,
            "Airlock Breach summons one 5/5 Unfortunate Soul without Corpses");
    }

    private static void ArkoniteArmorDeathrattle()
    {
        var game = NewGame(CardClass.MAGE, seed: 101);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "GDB_100"));
        var crystal = actor.BoardZone.FirstOrDefault(m => m.Card.Id == "GDB_100");
        Check(crystal != null && crystal.HasTaunt, "Arkonite Defense Crystal has Taunt");
        int armor = actor.Hero.Armor;
        crystal.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.Hero.Armor == armor + 4, "Arkonite Defense Crystal deathrattle gains 4 Armor");
    }

    private static void DetailedNotesDiscovers()
    {
        var game = NewGame(CardClass.HUNTER, seed: 103);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "GDB_844"));
        Check(actor.Choice != null && actor.Choice.Choices.Count > 0, "Detailed Notes opens a Discover");
        Check(actor.Choice.Choices.Select(id => game.IdEntityDic[id].Card)
            .All(card => card.Type == CardType.MINION && card.IsRace(Race.BEAST)), "Detailed Notes offers Beasts");
    }
}
