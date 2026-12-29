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
/// Murder at Castle Nathria "Maw" (MAW) Wild wave proof: admission/metadata for every implemented MAW card, the shared
/// definition closure (tokens and enchantments), and representative mechanics (Infuse in hand, deck reordering, a
/// conditional Armor buff, both-players draw, removal from game, and a targeted destroy).
/// </summary>
internal static class MawCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "MAW_000", "MAW_001", "MAW_002", "MAW_003", "MAW_004", "MAW_005", "MAW_006", "MAW_008",
        "MAW_009", "MAW_010", "MAW_011", "MAW_012", "MAW_013", "MAW_014", "MAW_015", "MAW_016",
        "MAW_017", "MAW_018", "MAW_019", "MAW_020", "MAW_021", "MAW_022", "MAW_023", "MAW_024",
        "MAW_025", "MAW_026", "MAW_027", "MAW_028", "MAW_029", "MAW_030", "MAW_031", "MAW_032",
        "MAW_033", "MAW_034", "MAW_101"
    };

    private static readonly string[] DeferredIds = { };

    private static readonly string[] RelatedIds =
    {
        "MAW_001e2", "MAW_002e", "MAW_003t", "MAW_005t", "MAW_009e", "MAW_009t", "MAW_012t", "MAW_014e2",
        "MAW_015e", "MAW_017e", "MAW_019e2", "MAW_021e", "MAW_023e2", "MAW_024e2", "MAW_025a", "MAW_025b",
        "MAW_025e", "MAW_026e", "MAW_028e2", "MAW_029e2", "MAW_030e2", "MAW_030e3", "MAW_030e4", "MAW_033t",
        "MAW_034e"
    };

    [GroupProof("wild-maw")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        InfuseTransformsInHand();
        OrderInTheCourtReorders();
        MawswornBailiffArmor();
        SightlessMagistrateDraws();
        LifeSentenceRemoves();
        SylvanasDestroys();
        Console.WriteLine("PASS Maw Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Maw: " + message);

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
        Check(CollectibleIds.Length == 35 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 35,
            "35 unique implemented MAW collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented MAW card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented MAW card is admitted");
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
        Check(remaining.Count == 0, "all MAW definitions are present in facts");
    }

    // Infuse: while MAW_033 is in hand, friendly minion deaths advance the counter; at 3 the card becomes its infused
    // printing in hand.
    private static void InfuseTransformsInHand()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var sylvanas = AddToHand(actor, "MAW_033");
        Check(sylvanas.Card.Id == "MAW_033", "base Sylvanas starts in hand");

        for (int i = 0; i < 3; i++)
        {
            var wisp = Summon(actor, "CS2_231");
            wisp.Destroy();
            game.DeathProcessingAndAuraUpdate();
        }
        Check(actor.HandZone.Any(c => c.Card.Id == "MAW_033t"),
            "Sylvanas infuses in hand into its infused printing after three friendly deaths");
    }

    private static void OrderInTheCourtReorders()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        // Distinct costs: Wisp 0, Stonetusk Boar 1, Bloodfen Raptor 2, Chillwind Yeti 4.
        SetDeck(actor, "CS2_182", "CS2_231", "CS2_172", "CS2_171");
        int handBefore = actor.HandZone.Count;
        PlayAny(game, AddToHand(actor, "MAW_016"));
        Check(actor.HandZone.Count == handBefore + 1, "Order in the Court draws a card");
        var costs = actor.DeckZone.Select(p => p.Cost).ToArray();
        Check(costs.SequenceEqual(costs.OrderBy(x => x)), "Order in the Court leaves the deck ascending (highest on top)");
    }

    private static void MawswornBailiffArmor()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        actor.Hero.Armor = 4;
        PlayAny(game, AddToHand(actor, "MAW_028"));
        var bailiff = actor.BoardZone.Single(m => m.Card.Id == "MAW_028");
        Check(bailiff.AttackDamage == 8 && bailiff.Health == 8, "Mawsworn Bailiff gains +4/+4 at 4 Armor");

        var low = NewGame(CardClass.WARRIOR, seed: 29);
        var lowActor = Actor(low, 1);
        PlayAny(low, AddToHand(lowActor, "MAW_028"));
        var plain = lowActor.BoardZone.Single(m => m.Card.Id == "MAW_028");
        Check(plain.AttackDamage == 4 && plain.Health == 4, "Mawsworn Bailiff stays 4/4 below 4 Armor");
    }

    private static void SightlessMagistrateDraws()
    {
        var game = NewGame(CardClass.DEMONHUNTER);
        var actor = Actor(game, 1);
        Check(actor.HandZone.Count == 0 && Opponent(game, 1).HandZone.Count == 0, "hands start empty");
        PlayAny(game, AddToHand(actor, "MAW_008"));
        Check(actor.HandZone.Count == 5 && Opponent(game, 1).HandZone.Count == 5,
            "Sightless Magistrate makes both players draw to five");
    }

    private static void LifeSentenceRemoves()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182");
        Play(game, AddToHand(actor, "MAW_013"), victim);
        Check(victim.Zone == victim.Controller.SetasideZone
            && victim[GameTag.ZONE] == (int)Zone.REMOVEDFROMGAME, "Life Sentence removes the minion from the game");
    }

    private static void SylvanasDestroys()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182");
        Play(game, AddToHand(actor, "MAW_033"), victim);
        Check(victim.IsDead, "non-infused Sylvanas destroys the chosen enemy minion");
    }
}
