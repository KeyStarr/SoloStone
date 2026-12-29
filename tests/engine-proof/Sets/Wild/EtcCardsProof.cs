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
/// ETC_ (Festival of Legends) Wild wave proof: admission/metadata for every implemented ETC_ card, the shared
/// definition closure (tokens and enchantments), and representative mechanics (the "soloist" battlecries, Fatigue
/// scaling, weapon equip, Deathrattle tokens, Finale, and Discover).
/// </summary>
internal static class EtcCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "ETC_026", "ETC_028", "ETC_029", "ETC_034", "ETC_035", "ETC_068", "ETC_069", "ETC_070",
        "ETC_071", "ETC_072", "ETC_073", "ETC_074", "ETC_075", "ETC_076", "ETC_077", "ETC_078",
        "ETC_079", "ETC_080", "ETC_081", "ETC_082", "ETC_083", "ETC_084", "ETC_085", "ETC_086",
        "ETC_087", "ETC_088", "ETC_089", "ETC_098", "ETC_099", "ETC_101", "ETC_102", "ETC_103",
        "ETC_104", "ETC_105", "ETC_106", "ETC_107", "ETC_108", "ETC_109", "ETC_110", "ETC_111",
        "ETC_113", "ETC_121", "ETC_200", "ETC_201", "ETC_205", "ETC_206", "ETC_207", "ETC_208",
        "ETC_209", "ETC_210", "ETC_305", "ETC_312", "ETC_314", "ETC_316", "ETC_317", "ETC_318",
        "ETC_320", "ETC_321", "ETC_324", "ETC_325", "ETC_326", "ETC_328", "ETC_329", "ETC_330",
        "ETC_332", "ETC_334", "ETC_335", "ETC_336", "ETC_337", "ETC_338", "ETC_339", "ETC_349",
        "ETC_350", "ETC_355", "ETC_356", "ETC_357", "ETC_358", "ETC_359", "ETC_362", "ETC_363",
        "ETC_364", "ETC_365", "ETC_367", "ETC_369", "ETC_370", "ETC_371", "ETC_372", "ETC_375",
        "ETC_376", "ETC_379", "ETC_382", "ETC_384", "ETC_385", "ETC_386", "ETC_387", "ETC_388",
        "ETC_394", "ETC_395", "ETC_398", "ETC_399", "ETC_400", "ETC_405", "ETC_408", "ETC_409",
        "ETC_410", "ETC_411", "ETC_413", "ETC_417", "ETC_418", "ETC_419", "ETC_420", "ETC_422",
        "ETC_423", "ETC_424", "ETC_425", "ETC_427", "ETC_428", "ETC_449", "ETC_506", "ETC_518",
        "ETC_520", "ETC_521", "ETC_522", "ETC_523", "ETC_528", "ETC_532", "ETC_533", "ETC_534",
        "ETC_535", "ETC_536", "ETC_540", "ETC_541", "ETC_542", "ETC_543", "ETC_717", "ETC_742",
        "ETC_813", "ETC_831", "ETC_832", "ETC_833", "ETC_836", "ETC_838", "ETC_840"
    };

    private static readonly string[] RelatedIds =
    {
        "ETC_029t", "ETC_035e", "ETC_068e", "ETC_070t", "ETC_073e", "ETC_075e", "ETC_076t", "ETC_078t",
        "ETC_078t2", "ETC_079e", "ETC_081e", "ETC_083e", "ETC_085t", "ETC_085t2", "ETC_085t3", "ETC_085t4",
        "ETC_085t6", "ETC_085t7", "ETC_085t8", "ETC_089e", "ETC_089e2", "ETC_098t", "ETC_102e", "ETC_104e",
        "ETC_105e", "ETC_106e", "ETC_107e", "ETC_108e", "ETC_109e", "ETC_110e", "ETC_113t", "ETC_200e",
        "ETC_201e", "ETC_201t", "ETC_201t2", "ETC_206e2", "ETC_305e", "ETC_312e", "ETC_314t", "ETC_314t2",
        "ETC_317e", "ETC_320t", "ETC_332e", "ETC_335e", "ETC_336e", "ETC_338e", "ETC_350e", "ETC_363e",
        "ETC_364e", "ETC_365t", "ETC_365t2", "ETC_369t", "ETC_371e2", "ETC_375a", "ETC_375b", "ETC_376e",
        "ETC_379e", "ETC_379e2", "ETC_379t", "ETC_386t", "ETC_387b", "ETC_387c", "ETC_387bt", "ETC_387ct",
        "ETC_395e", "ETC_395e2", "ETC_399e", "ETC_408e", "ETC_409e", "ETC_410e", "ETC_413e", "ETC_413e2",
        "ETC_417e", "ETC_419e", "ETC_420e", "ETC_423t", "ETC_424e", "ETC_425t", "ETC_427e", "ETC_427e2",
        "ETC_427t", "ETC_428e", "ETC_506e", "ETC_506t", "ETC_521t", "ETC_522t", "ETC_717e", "ETC_717t",
        "ETC_742e", "ETC_813e", "ETC_831e", "ETC_838e2", "ETC_840e"
    };

    [GroupProof("wild-etc")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        GuitarSoloistDraws();
        KeyboardSoloistAmps();
        BaritoneImpFatigue();
        AudioAmplifierCaps();
        BrassElementalKeywords();
        AnnoyOTroupeDeathrattle();
        BunchOfBananasChain();
        McBlintronEquips();
        PowerChordCopy();
        GhostWriterDiscover();
        Console.WriteLine("PASS ETC_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "EtcCards: " + message);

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
        Check(CollectibleIds.Length == 143 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 143,
            "143 unique implemented ETC collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented ETC card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented ETC card is admitted");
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
        Check(remaining.Count == 0, "all ETC collectibles are present in facts");
    }

    private static void GuitarSoloistDraws()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        SetDeck(actor, Enumerable.Repeat("CS2_182", 27).Concat(new[] { "CS2_029", "CS2_091", "EX1_279" }).ToArray());
        PlayAny(game, AddToHand(actor, "ETC_026"));
        Check(actor.HandZone.Any(c => c is Spell) && actor.HandZone.Any(c => c is Minion)
            && actor.HandZone.Any(c => c is Weapon),
            "Guitar Soloist draws a spell, a minion, and a weapon");
    }

    private static void KeyboardSoloistAmps()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "ETC_029"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "ETC_029t") == 2,
            "Keyboard Soloist summons two Amps");
    }

    private static void BaritoneImpFatigue()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        actor.Hero.Fatigue = 2;
        PlayAny(game, AddToHand(actor, "ETC_068"));
        var imp = actor.BoardZone.Single(m => m.Card.Id == "ETC_068");
        Check(imp.AttackDamage == 5 && imp.Health == 5,
            "Baritone Imp takes 3 Fatigue damage and gains +3/+3");
    }

    private static void AudioAmplifierCaps()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "ETC_087"));
        Check(actor.BaseMana == 11 && actor[GameTag.MAXHANDSIZE] == 11,
            "Audio Amplifier sets maximum Mana and hand size to 11");
    }

    private static void BrassElementalKeywords()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "ETC_357"));
        var brass = actor.BoardZone.Single(m => m.Card.Id == "ETC_357");
        Check(brass.IsRush && brass.HasDivineShield && brass.HasTaunt && brass[GameTag.WINDFURY] == 1,
            "Brass Elemental has Rush, Divine Shield, Taunt and Windfury");
    }

    private static void AnnoyOTroupeDeathrattle()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "ETC_321"));
        var troupe = actor.BoardZone.Single(m => m.Card.Id == "ETC_321");
        troupe.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        Check(actor.BoardZone.Count(m => m.Card.Id == "CORE_GVG_085") == 3,
            "Annoy-o-Troupe's Deathrattle summons three Annoy-o-Trons");
    }

    private static void BunchOfBananasChain()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "ETC_201"), target);
        Check(target.AttackDamage == 5 && target.Health == 6, "Bunch of Bananas gives +1/+1");
        Check(actor.HandZone.Any(c => c.Card.Id == "ETC_201t"), "Bunch of Bananas adds the next Banana to hand");
    }

    private static void McBlintronEquips()
    {
        var game = NewGame(CardClass.ROGUE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "ETC_078"));
        Check(actor.Hero.Weapon != null && Opponent(game, 1).Hero.Weapon != null,
            "MC Blingtron equips a Microphone for each player");
    }

    private static void PowerChordCopy()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "ETC_338"), target);
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_182"), "Power Chord: Synchronize adds a copy to hand");
    }

    private static void GhostWriterDiscover()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "ETC_088"));
        Check(actor.Choice != null && actor.Choice.Choices.Count == 3, "Ghost Writer opens a three-card Discover");
        if (actor.Choice != null)
        {
            int pick = actor.Choice.Choices[0];
            PlayerDecisionProof.Answer(game, pick);
            Check(actor.HandZone.Any(c => c is Spell), "the discovered spell is added to hand");
        }
    }
}
