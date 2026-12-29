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
/// YOG_ (The Lost City) Wild wave proof: admission/metadata for every implemented YOG_ card, the shared definition
/// closure (tokens and enchantments), and representative mechanics (Chaotic Tendrils, Treant Battlecry/Deathrattle,
/// the "next spell Spell Damage" buff, hand/deck/board Attack buff, conditional Battlecries, Keeper's Strength, Twilight
/// Torrent's friendly/enemy split).
/// </summary>
internal static class YogCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "YOG_082", "YOG_300", "YOG_301", "YOG_401", "YOG_402", "YOG_403", "YOG_410", "YOG_411",
        "YOG_500", "YOG_501", "YOG_502", "YOG_503", "YOG_505", "YOG_506", "YOG_507", "YOG_508",
        "YOG_509", "YOG_510", "YOG_511", "YOG_512", "YOG_513", "YOG_515", "YOG_516", "YOG_517",
        "YOG_518", "YOG_519", "YOG_520", "YOG_521", "YOG_522", "YOG_523", "YOG_524", "YOG_525",
        "YOG_526", "YOG_527", "YOG_528", "YOG_529", "YOG_530"
    };

    private static readonly string[] RelatedIds =
    {
        "YOG_082e", "YOG_300e", "YOG_410e", "YOG_410e1", "YOG_500e2", "YOG_502t", "YOG_503e1",
        "YOG_505e", "YOG_506t", "YOG_509e", "YOG_510e", "YOG_510e2", "YOG_511e", "YOG_513e",
        "YOG_516t", "YOG_516t2", "YOG_516t3", "YOG_521e", "YOG_522e", "YOG_525e", "YOG_525e1",
        "YOG_525t", "YOG_529a", "YOG_529b", "YOG_529e", "YOG_530e"
    };

    [GroupProof("wild-yog")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        CelestialShotSpellPower();
        EyeOfChaosTendrils();
        AerosoilizerTreants();
        InfestedWatcherDeathrattle();
        BestialMadnessBuff();
        PrisonBreakerConditional();
        KeepersStrength();
        TwilightTorrent();
        Console.WriteLine("PASS YOG Wild cards (" + CollectibleIds.Length + " implemented and admitted)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Yog: " + message);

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

    private static IPlayable AddToDeck(Controller owner, string id) =>
        Entity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone);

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
        Check(CollectibleIds.Length == 37 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 37,
            "37 unique implemented YOG collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented YOG card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented YOG card is admitted");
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
        Check(remaining.Count == 0, "all YOG fact definitions are present");
    }

    private static void CelestialShotSpellPower()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var enemy = Opponent(game, 1);
        int before = actor.CurrentSpellPower;
        Play(game, AddToHand(actor, "YOG_082"), enemy.Hero);
        Check(enemy.Hero.Health == 27, "Celestial Shot deals 3 damage");
        Check(actor.CurrentSpellPower == before + 2, "Celestial Shot grants Spell Damage +2 for the next spell");
    }

    private static void EyeOfChaosTendrils()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "YOG_515"));
        Check(actor.HandZone.Count(c => c.Card.Id == "YOG_514") == 2,
            "Eye of Chaos grants two 1/1 Chaotic Tendrils");
    }

    private static void AerosoilizerTreants()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "YOG_403"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "GIL_663t") == 1, "Aerosoilizer summons one 2/2 Treant");

        var aero = actor.BoardZone.First(m => m.Card.Id == "YOG_403");
        aero.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.BoardZone.Count(m => m.Card.Id == "GIL_663t") == 2,
            "Aerosoilizer's Deathrattle summons another 2/2 Treant");
    }

    private static void InfestedWatcherDeathrattle()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "YOG_523"));
        var watcher = actor.BoardZone.First(m => m.Card.Id == "YOG_523");
        watcher.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.HandZone.Count(c => c.Card.Id == "YOG_514") == 2,
            "Infested Watcher's Deathrattle grants two Chaotic Tendrils");
    }

    private static void BestialMadnessBuff()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var inHand = AddToHand(actor, "CS2_182");
        var inDeck = AddToDeck(actor, "CS2_182");
        var onBoard = Summon(actor, "CS2_182");
        int handAtk = ((Minion)inHand).AttackDamage, deckAtk = ((Minion)inDeck).AttackDamage, boardAtk = onBoard.AttackDamage;

        PlayAny(game, AddToHand(actor, "YOG_505"));
        Check(((Minion)inHand).AttackDamage == handAtk + 1, "Bestial Madness buffs a minion in hand");
        Check(((Minion)inDeck).AttackDamage == deckAtk + 1, "Bestial Madness buffs a minion in deck");
        Check(onBoard.AttackDamage == boardAtk + 1, "Bestial Madness buffs a minion on the battlefield");
    }

    private static void PrisonBreakerConditional()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var enemy = Opponent(game, 1);
        var enemyMinion = Summon(enemy, "CS2_182"); // 4/5
        actor.NumSpellsPlayedThisGame = 5;
        PlayAny(game, AddToHand(actor, "YOG_411"));
        Check(enemy.Hero.Health == 28 && enemyMinion.Health == 3,
            "Prison Breaker deals 2 to all enemies once 5 spells have been cast");

        var game2 = NewGame(CardClass.MAGE, seed: 31);
        var actor2 = Actor(game2, 1);
        var enemy2 = Opponent(game2, 1);
        var enemyMinion2 = Summon(enemy2, "CS2_182");
        actor2.NumSpellsPlayedThisGame = 4;
        PlayAny(game2, AddToHand(actor2, "YOG_411"));
        Check(enemy2.Hero.Health == 30 && enemyMinion2.Health == 5,
            "Prison Breaker does nothing below 5 spells");
    }

    private static void KeepersStrength()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var enemy = Opponent(game, 1);
        var friendly = Summon(actor, "CS2_182"); // 4/5
        var enemyMinion = Summon(enemy, "CS2_182"); // 4/5
        Play(game, AddToHand(actor, "YOG_509"), friendly);
        Check(friendly.AttackDamage == 6 && friendly.Health == 7, "Keeper's Strength gives +2/+2");
        Check(enemyMinion.IsDead, "Keeper's Strength deals its Attack (6) to all other minions");
    }

    private static void TwilightTorrent()
    {
        var heal = NewGame(CardClass.PRIEST);
        var healActor = Actor(heal, 1);
        healActor.Hero.Damage = 5;
        Play(heal, AddToHand(healActor, "YOG_508"), healActor.Hero);
        Check(healActor.Hero.Damage == 0, "Twilight Torrent restores 6 Health to a friendly character");

        var hit = NewGame(CardClass.PRIEST, seed: 37);
        var hitActor = Actor(hit, 1);
        var target = Summon(Opponent(hit, 1), "CS2_182"); // 4/5
        Play(hit, AddToHand(hitActor, "YOG_508"), target);
        Check(target.Health == 2, "Twilight Torrent deals 3 damage to an enemy character");
    }
}
