using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>
/// SC_ (Heroes of StarCraft) Wild wave proof: admission/metadata for every implemented SC card, the shared definition
/// closure (tokens and enchantments), and representative mechanics (a Zerg Body, a Zerg token spell, Kerrigan's hero
/// Battlecry, a location activation, a location deathrattle, an Evolution buff, the Protoss persistent cost reduction,
/// Immortal's stat doubling, Void Ray's zero-cost buff, a Starship Piece summon, and Ultra-Capacitor's scaling buff).
/// </summary>
internal static class ScCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "SC_000", "SC_001", "SC_002", "SC_003", "SC_004", "SC_008", "SC_009", "SC_010", "SC_011",
        "SC_012", "SC_013", "SC_015", "SC_018", "SC_019", "SC_020", "SC_021", "SC_022", "SC_023",
        "SC_400", "SC_401", "SC_403", "SC_404", "SC_405", "SC_406", "SC_407", "SC_408", "SC_409",
        "SC_410", "SC_411", "SC_412", "SC_413", "SC_414",
        "SC_750", "SC_751", "SC_752", "SC_753", "SC_754", "SC_755", "SC_756", "SC_757", "SC_758",
        "SC_759", "SC_760", "SC_761", "SC_762", "SC_763", "SC_764", "SC_765", "SC_783"
    };

    private static readonly string[] RelatedIds =
    {
        "SC_000te", "SC_000te2", "SC_002e", "SC_002e2", "SC_003t", "SC_003te", "SC_004hp", "SC_006",
        "SC_011e", "SC_012e", "SC_015e", "SC_015e2", "SC_019t", "SC_020e", "SC_021e", "SC_021e2",
        "SC_400e", "SC_400p", "SC_403t", "SC_403a", "SC_403ae", "SC_403b", "SC_403be", "SC_403c",
        "SC_403ce", "SC_403d", "SC_403de", "SC_403f", "SC_403fe", "SC_405e", "SC_405te", "SC_406e",
        "SC_407e", "SC_409e", "SC_412e1", "SC_412e2", "SC_412t", "SC_413t", "SC_414t", "SC_671t1",
        "SC_751e", "SC_751t", "SC_754e", "SC_754p", "SC_755e", "SC_755e2", "SC_756t", "SC_757e",
        "SC_759e", "SC_763e", "SC_783e"
    };

    [GroupProof("wild-sc")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        ZerglingBody();
        BanelingBarrage();
        KerriganBattlecry();
        SpawningPoolLocation();
        UltraliskCavernDeathrattle();
        EvolutionChamberBuff();
        SentryCostReduction();
        ImmortalDoubleStats();
        VoidRayZeroCost();
        StarportStarshipPiece();
        UltraCapacitorScaling();
        Console.WriteLine("PASS SC_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "ScCards: " + message);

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

    private static BoardObject SummonLocation(Controller owner, string id) =>
        (BoardObject)Entity.FromCard(owner, Cards.FromId(id), zone: owner.BoardZone);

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
        Check(CollectibleIds.Length == 49 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 49,
            "49 unique implemented SC collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented SC card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented SC card is admitted");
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
    }

    private static void ZerglingBody()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "SC_010"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "SC_010") == 2,
            "Zergling's Battlecry summons a second 1/1 Zergling");
    }

    private static void BanelingBarrage()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "SC_001"));
        Check(actor.HandZone.Count(c => c.Card.Id == "SC_019t") == 1,
            "Baneling Barrage gives one Baneling without another Zerg minion");

        var withZerg = NewGame(CardClass.DEATHKNIGHT, seed: 31);
        var zactor = Actor(withZerg, 1);
        Summon(zactor, "SC_010");
        Play(withZerg, AddToHand(zactor, "SC_001"));
        Check(zactor.HandZone.Count(c => c.Card.Id == "SC_019t") == 2,
            "Baneling Barrage gives a second Baneling while controlling a Zerg minion");
    }

    private static void KerriganBattlecry()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var enemyMinion = Summon(Opponent(game, 1), "CS2_182");
        int heroBefore = Opponent(game, 1).Hero.Health;
        Play(game, AddToHand(actor, "SC_004"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "SC_003") == 2, "Kerrigan summons two Hive Queens");
        Check(enemyMinion.Damage == 3 && Opponent(game, 1).Hero.Health == heroBefore - 3,
            "Kerrigan's Battlecry deals 3 damage to all enemies");
    }

    private static void SpawningPoolLocation()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var location = SummonLocation(actor, "SC_000");
        Check(game.Process(new ActivateLocationTask(actor, location, null)), "Spawning Pool activation succeeds");
        Check(actor.HandZone.Count(c => c.Card.Id == "SC_010") == 1, "Spawning Pool gives a 1/1 Zergling");
    }

    private static void UltraliskCavernDeathrattle()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var location = SummonLocation(actor, "SC_019");
        location[GameTag.DAMAGE] = location[GameTag.HEALTH] - 1; // last durability
        Check(game.Process(new ActivateLocationTask(actor, location, null)), "Ultralisk Cavern activation succeeds");
        Check(actor.BoardZone.Any(m => m.Card.Id == "SC_006" && m.IsRush),
            "Ultralisk Cavern's Deathrattle summons an 8/8 Ultralisk with Rush");
    }

    private static void EvolutionChamberBuff()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var zerg = Summon(actor, "SC_010"); // 1/1 Zerg
        var other = Summon(actor, "CS2_182"); // 4/5 vanilla
        Play(game, AddToHand(actor, "SC_021"));
        Check(zerg.AttackDamage == 3 && zerg.Health == 2, "Evolution Chamber gives Zerg +2/+1");
        Check(other.AttackDamage == 5 && other.Health == 5, "Evolution Chamber gives other minions +1 Attack only");
    }

    private static void SentryCostReduction()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var immortal = AddToHand(actor, "SC_763"); // 7-cost Protoss minion
        int before = immortal.Cost;
        var sentry = Summon(actor, "SC_764");
        sentry.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(immortal.Cost == before - 1, "Sentry's Deathrattle makes your Protoss minions cost (1) less this game");
    }

    private static void ImmortalDoubleStats()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        actor.BaseMana = 20;
        actor.UsedMana = 0;
        var immortal = AddToHand(actor, "SC_763");
        Play(game, immortal);
        var board = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "SC_763");
        Check(board != null && board.AttackDamage == 10 && board.Health == 16,
            "Immortal spends 4 Mana to double its 5/8 stats to 10/16");
    }

    private static void VoidRayZeroCost()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var voidRay = AddToHand(actor, "SC_783");
        CostRules.AddModifier((Playable)voidRay, EffectOperator.SET, 0);
        Play(game, voidRay);
        var board = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "SC_783");
        Check(board != null && board.AttackDamage == 5 && board.Health == 4,
            "Void Ray gains +2/+2 when it costs (0)");
    }

    private static void StarportStarshipPiece()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var port = SummonLocation(actor, "SC_403");
        Check(game.Process(new ActivateLocationTask(actor, port, null)), "Starport activation succeeds");
        var pieceIds = new[] { "SC_403a", "SC_403b", "SC_403c", "SC_403d", "SC_403f" };
        Check(actor.BoardZone.Any(m => pieceIds.Contains(m.Card.Id) && m.AttackDamage == 2 && m.Health == 1),
            "Starport summons a 2/1 Starship Piece");
    }

    private static void UltraCapacitorScaling()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var a = Summon(actor, "CS2_182");
        var b = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "SC_405"));
        var cap = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "SC_405");
        Check(cap != null && cap.AttackDamage == 3 && cap.Health == 3,
            "Ultra-Capacitor gains +1/+1 for each other friendly minion (2 others -> 3/3)");
    }
}
