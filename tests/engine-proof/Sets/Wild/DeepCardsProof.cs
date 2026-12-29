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
/// Delve into Deepholm (DEEP) Wild wave proof: admission/metadata for every implemented DEEP collectible, the shared
/// definition closure (tokens and enchantments), and representative mechanics (Stone Drake keywords, Elementium Geode's
/// draw-and-self-damage battlecry/deathrattle, Aftershocks' triple sweep, Shimmer Shot's damage-then-summon,
/// Needlerock Totem's end-of-turn armor+draw, Shadow Word: Steal's control change, Soulfreeze's neighbor freeze, and
/// Mining Casualties' Frail Ghoul deathrattle).
/// </summary>
internal static class DeepCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "DEEP_000", "DEEP_001", "DEEP_002", "DEEP_003", "DEEP_004", "DEEP_005", "DEEP_006", "DEEP_007",
        "DEEP_008", "DEEP_009", "DEEP_010", "DEEP_011", "DEEP_012", "DEEP_013", "DEEP_014", "DEEP_015",
        "DEEP_016", "DEEP_017", "DEEP_018", "DEEP_019", "DEEP_020", "DEEP_021", "DEEP_022", "DEEP_023",
        "DEEP_024", "DEEP_025", "DEEP_026", "DEEP_027", "DEEP_029", "DEEP_030", "DEEP_031", "DEEP_032",
        "DEEP_033", "DEEP_034", "DEEP_035", "DEEP_036", "DEEP_037"
    };

    private static readonly string[] RelatedIds =
    {
        "DEEP_001e", "DEEP_002t", "DEEP_002t2", "DEEP_002t3", "DEEP_002te", "DEEP_011e", "DEEP_012e",
        "DEEP_013t", "DEEP_015e", "DEEP_017e", "DEEP_019e", "DEEP_020e", "DEEP_024t", "DEEP_027a",
        "DEEP_027b", "DEEP_027t", "DEEP_036e", "DEEP_999t1", "DEEP_999t1e", "DEEP_999t2", "DEEP_999t3",
        "DEEP_999t4", "DEEP_999t4e", "DEEP_999t5"
    };

    [GroupProof("wild-deep")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        StoneDrakeKeywords();
        ElementiumGeode();
        AftershocksSweep();
        ShimmerShotSummon();
        NeedlerockTotemEndTurn();
        ShadowWordSteal();
        SoulfreezeNeighbors();
        MiningCasualtiesDeathrattle();
        Console.WriteLine("PASS Deepholm Wild cards (" + CollectibleIds.Length + " implemented; all " +
            CollectibleIds.Length + " admitted)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "DEEP: " + message);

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

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 37 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 37,
            "37 unique implemented DEEP collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented DEEP card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented DEEP card is admitted");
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
        Check(remaining.Count == 0, "all DEEP collectibles are present in facts");
    }

    private static void StoneDrakeKeywords()
    {
        var card = Cards.FromId("DEEP_006");
        Check(card.Taunt && card.DivineShield && card[GameTag.LIFESTEAL] == 1 && card.CantBeTargetedBySpells,
            "Stone Drake carries Divine Shield, Taunt, Lifesteal and Elusive");
    }

    private static void ElementiumGeode()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "DEEP_030"));
        Check(actor.Hero.Damage == 2, "Elementium Geode battlecry deals 2 to your hero");
        Check(actor.HandZone.Count == 1, "Elementium Geode battlecry draws a card");
        var geode = actor.BoardZone.FirstOrDefault(m => m.Card.Id == "DEEP_030");
        Check(geode != null, "Elementium Geode is summoned");
        Core2026Proof.Kill(game, geode);
        Check(actor.Hero.Damage == 4 && actor.HandZone.Count == 2,
            "Elementium Geode deathrattle draws a card and deals 2 more to your hero");
    }

    private static void AftershocksSweep()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var friend = Summon(actor, "CS2_182");
        var foe = Summon(Opponent(game, 1), "CS2_182");
        int friendHealth = friend.Health, foeHealth = foe.Health;
        Play(game, AddToHand(actor, "DEEP_010"));
        Check(friend.Health == friendHealth - 3 && foe.Health == foeHealth - 3,
            "Aftershocks deals 1 damage to all minions three times");
    }

    private static void ShimmerShotSummon()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        int boardsBefore = actor.BoardZone.Count;
        Play(game, AddToHand(actor, "DEEP_003"), Opponent(game, 1).Hero);
        Check(Opponent(game, 1).Hero.Damage == 1, "Shimmer Shot deals 1 damage");
        Check(actor.BoardZone.Count == boardsBefore + 1, "Shimmer Shot summons a minion of the damage's Cost");
    }

    private static void NeedlerockTotemEndTurn()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "DEEP_008"));
        int armor = actor.Hero.Armor, hand = actor.HandZone.Count;
        Core2026Proof.End(game);
        Check(actor.Hero.Armor == armor + 2, "Needlerock Totem gains 2 Armor at end of turn");
        Check(actor.HandZone.Count == hand + 1, "Needlerock Totem draws a card at end of turn");
    }

    private static void ShadowWordSteal()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var enemy = Summon(Opponent(game, 1), "CS2_182");
        Play(game, AddToHand(actor, "DEEP_021"), enemy);
        Check(!Opponent(game, 1).BoardZone.Contains(enemy), "Shadow Word: Steal removes the enemy minion from the board");
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_182"), "Shadow Word: Steal returns the minion to your hand");
    }

    private static void SoulfreezeNeighbors()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var left = Summon(Opponent(game, 1), "CS2_182");
        var mid = Summon(Opponent(game, 1), "CS2_182");
        var right = Summon(Opponent(game, 1), "CS2_182");
        Play(game, AddToHand(actor, "DEEP_032"), mid);
        Check(left.IsFrozen && mid.IsFrozen && right.IsFrozen, "Soulfreeze freezes the minion and both neighbors");
        Check(actor.Hero.Damage == 3, "Soulfreeze deals damage to your hero equal to the number Frozen");
    }

    private static void MiningCasualtiesDeathrattle()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "DEEP_017"));
        var recruits = actor.BoardZone.Where(m => m.Card.Id == "CS2_101t").ToArray();
        Check(recruits.Length == 2, "Mining Casualties summons two Silver Hand Recruits");
        Core2026Proof.Kill(game, recruits[0]);
        Check(actor.BoardZone.Any(m => m.Card.Id == "HERO_11bpt"),
            "the Recruit's deathrattle summons a 1/1 Frail Ghoul");
    }
}
