using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>
/// GIFT_ Wild wave proof: admission/metadata for every implemented GIFT card, the shared definition closure (the GIFT_99e
/// helper enchantment), and the representative mechanics. Each of the eleven Gift spells is a fixed three-card Discover
/// whose pick is delivered to hand as Temporary; Harth Stonebrew replaces the hand with an iconic hand once per game.
/// </summary>
internal static class GiftCardsProof
{
    // The 12 collectible GIFT cards this wave implements.
    private static readonly string[] CollectibleIds =
    {
        "GIFT_01", "GIFT_02", "GIFT_03", "GIFT_04", "GIFT_05", "GIFT_06",
        "GIFT_07", "GIFT_08", "GIFT_09", "GIFT_10", "GIFT_11", "GIFT_12"
    };

    // The set helper enchantment ("Gift Receipt") registered alongside the collectibles.
    private static readonly string[] RelatedIds = { "GIFT_99e" };

    // Harth Stonebrew's representative iconic hand (closest-correct; see GiftCards.cs).
    private static readonly string[] IconicHand =
    {
        "CS2_029", "CS2_032", "EX1_169", "CS2_013", "CS2_012", "EX1_407", "CS2_046", "EX1_259"
    };

    // Gift spell | hero class | the three cards it may offer.
    private static readonly (string Gift, CardClass Class, string[] Offers)[] Gifts =
    {
        ("GIFT_02", CardClass.MAGE, new[] { "CS2_024", "CS2_023", "CS2_029" }),
        ("GIFT_03", CardClass.HUNTER, new[] { "BRM_013", "EX1_617", "EX1_537" }),
        ("GIFT_04", CardClass.DEATHKNIGHT, new[] { "RLK_057", "RLK_015", "RLK_024" }),
        ("GIFT_05", CardClass.PALADIN, new[] { "EX1_619", "CS2_093", "CS2_092" }),
        ("GIFT_06", CardClass.SHAMAN, new[] { "EX1_259", "EX1_246", "CS2_046" }),
        ("GIFT_07", CardClass.WARRIOR, new[] { "CS2_108", "EX1_606", "EX1_407" }),
        ("GIFT_08", CardClass.DEMONHUNTER, new[] { "SW_040", "BT_035", "BT_235" }),
        ("GIFT_09", CardClass.ROGUE, new[] { "CS2_072", "CS2_074", "EX1_129" }),
        ("GIFT_10", CardClass.DRUID, new[] { "OG_047", "CS2_013", "CS2_012" }),
        ("GIFT_11", CardClass.WARLOCK, new[] { "EX1_302", "EX1_309", "EX1_312" }),
        ("GIFT_12", CardClass.PRIEST, new[] { "CS2_004", "CS2_234", "CS1_113" })
    };

    [GroupProof("wild-gift")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        GiftSpellsOfferAndDeliverTemporary();
        GiftTemporaryExpiresAtEndOfTurn();
        HarthReplacesHandOncePerGame();
        Console.WriteLine("PASS GIFT Wild cards (" + CollectibleIds.Length + " implemented; GIFT_01 closest-correct iconic hand)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Gift: " + message);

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

    private static List<Card> Deck(string filler, params string[] topCards) =>
        Enumerable.Repeat(filler, Math.Max(0, 30 - topCards.Length))
            .Concat(topCards)
            .Select(Cards.FromId)
            .ToList();

    private static IPlayable AddToHand(Controller owner, string id) =>
        Entity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone);

    private static void PlayAny(Game game, IPlayable card)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD && candidate.Source?.Id == card.Id);
        Check(task != null, "legal play exists for " + card.Card.Id);
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 12 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 12,
            "12 unique implemented GIFT collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented GIFT card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented GIFT card is admitted");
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
        var remaining = new HashSet<string>(CollectibleIds.Concat(RelatedIds), StringComparer.Ordinal);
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
        Check(remaining.Count == 0, "all GIFT definitions are present in facts");
    }

    private static void GiftSpellsOfferAndDeliverTemporary()
    {
        Check(Gifts.Length == 11, "eleven class Gift spells");

        foreach (var (gift, cls, offers) in Gifts)
        {
            var game = NewGame(cls);
            var actor = Actor(game, 1);
            PlayAny(game, AddToHand(actor, gift));

            Check(actor.Choice != null && actor.Choice.Choices.Count == 3,
                gift + " opens a three-card Discover");
            var offered = actor.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var expected = offers.OrderBy(id => id, StringComparer.Ordinal).ToArray();
            Check(offered.SequenceEqual(expected),
                gift + " offers exactly " + string.Join(", ", expected));

            int pick = actor.Choice.Choices[0];
            string picked = game.IdEntityDic[pick].Card.Id;
            PlayerDecisionProof.Answer(game, pick);

            var delivered = actor.HandZone.FirstOrDefault(c => c.Card.Id == picked);
            Check(delivered != null, gift + " delivers the chosen " + picked + " to hand");
            Check(delivered != null && TemporaryRules.IsTemporary((IPlayable)delivered),
                gift + " delivers the chosen spell as Temporary");
        }
    }

    private static void GiftTemporaryExpiresAtEndOfTurn()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "GIFT_02"));
        int pick = actor.Choice.Choices[0];
        string picked = game.IdEntityDic[pick].Card.Id;
        PlayerDecisionProof.Answer(game, pick);
        Check(actor.HandZone.Any(c => c.Card.Id == picked), "temporary spell is in hand before the turn ends");

        Core2026Proof.End(game);
        Check(actor.HandZone.All(c => c.Card.Id != picked), "temporary spell is discarded at end of turn");
    }

    private static void HarthReplacesHandOncePerGame()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        AddToHand(actor, "CS2_182");
        AddToHand(actor, "CS2_182");
        Check(actor.HandZone.Count == 2, "fixture starts with two cards in hand");

        PlayAny(game, AddToHand(actor, "GIFT_01"));
        var iconic = actor.HandZone.Select(c => c.Card.Id).ToArray();
        Check(iconic.Length == 8, "Harth replaces the hand with eight iconic cards");
        Check(actor.HandZone.All(c => IconicHand.Contains(c.Card.Id)), "the new hand is the iconic set");
        Check(actor.HandZone.All(c => c.Card.Id != "CS2_182"), "the old hand is gone");

        // Once per game: a second Harth leaves the hand untouched.
        actor.UsedMana = 0;
        AddToHand(actor, "CS2_182");
        PlayAny(game, AddToHand(actor, "GIFT_01"));
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_182"),
            "a second Harth does not replace the hand again (once per game)");
    }
}
