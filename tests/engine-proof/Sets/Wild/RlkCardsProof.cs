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
/// RLK_ (March of the Lich King) Wild wave proof: admission/metadata for every implemented RLK collectible, the shared
/// token/enchantment closure, and representative mechanics (Street Sweeper AoE, Obliterate destroy + self damage,
/// Sunfury Clergy Manathirst heal, Arcane Bolt Manathirst damage, Concoctor Concoction, Beetlemancy Choose One).
/// </summary>
internal static class RlkCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "RLK_029", "RLK_070", "RLK_079", "RLK_082", "RLK_085", "RLK_101", "RLK_104", "RLK_113", "RLK_115",
        "RLK_116", "RLK_117", "RLK_119", "RLK_120", "RLK_121", "RLK_123", "RLK_125", "RLK_206", "RLK_207",
        "RLK_208", "RLK_209", "RLK_210", "RLK_211", "RLK_212", "RLK_213", "RLK_214", "RLK_215", "RLK_216",
        "RLK_217", "RLK_218", "RLK_219", "RLK_220", "RLK_221", "RLK_224", "RLK_225", "RLK_226", "RLK_506",
        "RLK_518", "RLK_527", "RLK_529", "RLK_531", "RLK_532", "RLK_533", "RLK_534", "RLK_535", "RLK_536",
        "RLK_537", "RLK_538", "RLK_539", "RLK_540", "RLK_541", "RLK_542", "RLK_543", "RLK_544", "RLK_545",
        "RLK_546", "RLK_547", "RLK_548", "RLK_550", "RLK_551", "RLK_552", "RLK_553", "RLK_554", "RLK_567",
        "RLK_568", "RLK_569", "RLK_570", "RLK_571", "RLK_572", "RLK_573", "RLK_590", "RLK_591", "RLK_592",
        "RLK_593", "RLK_600", "RLK_601", "RLK_602", "RLK_603", "RLK_604", "RLK_605", "RLK_607", "RLK_608",
        "RLK_609", "RLK_650", "RLK_651", "RLK_652", "RLK_653", "RLK_654", "RLK_655", "RLK_656", "RLK_657",
        "RLK_658", "RLK_659", "RLK_677", "RLK_706", "RLK_710", "RLK_715", "RLK_744", "RLK_753", "RLK_803",
        "RLK_804", "RLK_812", "RLK_813", "RLK_814", "RLK_815", "RLK_816", "RLK_817", "RLK_818", "RLK_819",
        "RLK_820", "RLK_821", "RLK_822", "RLK_823", "RLK_824", "RLK_825", "RLK_826", "RLK_827", "RLK_828",
        "RLK_829", "RLK_830", "RLK_831", "RLK_832", "RLK_833", "RLK_834", "RLK_843", "RLK_845", "RLK_867",
        "RLK_900", "RLK_909", "RLK_910", "RLK_911", "RLK_912", "RLK_913", "RLK_914", "RLK_915", "RLK_916",
        "RLK_917", "RLK_918", "RLK_919", "RLK_921", "RLK_922", "RLK_923", "RLK_924", "RLK_926", "RLK_927",
        "RLK_950", "RLK_951", "RLK_952", "RLK_955", "RLK_956", "RLK_957", "RLK_960", "RLK_970"
    };

    private static readonly string[] DeferredIds = { };

    private static readonly string[] RelatedIds =
    {
        "RLK_225e", "RLK_518e", "RLK_527e2", "RLK_592e", "RLK_593e", "RLK_601e", "RLK_216e", "RLK_600e",
        "RLK_600t", "RLK_824e", "RLK_826e", "RLK_828e", "RLK_834e", "RLK_867e", "RLK_916e", "RLK_922e",
        "RLK_923e1", "RLK_923e3", "RLK_955e", "RLK_960e", "RLK_970e", "RLK_550e", "RLK_550e2", "RLK_909e",
        "RLK_910e", "RLK_655e", "RLK_655e2", "RLK_658e", "RLK_650t", "RLK_650t2", "RLK_654t", "RLK_654a",
        "RLK_654b", "RLK_570t1", "RLK_570t2", "RLK_570t3", "RLK_570t4", "RLK_570t5", "RLK_918e", "RLK_918e2"
    };

    [GroupProof("wild-rlk")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        StreetSweeperAoE();
        ObliterateDestroy();
        SunfuryClergyHeal();
        ArcaneBoltDamage();
        ConcoctorAddsConcoction();
        BeetlemancyChooseOne();
        Console.WriteLine("PASS RLK_ Wild cards (" + CollectibleIds.Length + " implemented; " + DeferredIds.Length + " deferred)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "RlkCards: " + message);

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
        Check(CollectibleIds.Length == 152 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 152,
            "152 unique implemented RLK collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented RLK card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented RLK card is admitted");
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
        Check(remaining.Count == 0, "all RLK definitions are present in facts");
    }

    private static void StreetSweeperAoE()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var enemy = Summon(Opponent(game, 1), "CS2_172"); // 3/2 Bloodfen Raptor
        Play(game, AddToHand(actor, "RLK_104"));           // Street Sweeper: deal 2 to all other minions
        Check(enemy.IsDead, "Street Sweeper kills a 2-Health enemy minion");
        Check(actor.BoardZone.Any(m => m.Card.Id == "RLK_104" && !m.IsDead), "Street Sweeper survives its own battlecry");
    }

    private static void ObliterateDestroy()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182"); // 4/5 Chillwind Yeti
        Play(game, AddToHand(actor, "RLK_125"), victim);    // Obliterate: destroy a minion, deal 3 to your hero
        Check(victim.IsDead, "Obliterate destroys the targeted minion");
        Check(actor.Hero.Damage == 3, "Obliterate deals 3 damage to your hero");
    }

    private static void SunfuryClergyHeal()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        actor.Hero.Damage = 5;
        PlayAny(game, AddToHand(actor, "RLK_219")); // Manathirst (6) active at 10 mana: restore 6 to all friendly
        Check(actor.Hero.Damage == 0, "Sunfury Clergy's Manathirst restores the hero");
    }

    private static void ArcaneBoltDamage()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182"); // 4/5
        Play(game, AddToHand(actor, "RLK_843"), victim);   // Manathirst (8) active: deal 3
        Check(victim.Health == 2, "Arcane Bolt's Manathirst deals 3 damage");
    }

    private static void ConcoctorAddsConcoction()
    {
        var game = NewGame(CardClass.ROGUE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "RLK_568")); // Concoctor: add a random Concoction to your hand
        Check(actor.HandZone.Any(c => c.Card.Id.StartsWith("RLK_570t", StringComparison.Ordinal)),
            "Concoctor adds a Concoction to hand");
    }

    private static void BeetlemancyChooseOne()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        var beetlemancy = AddToHand(actor, "RLK_654");
        var option = actor.Options().FirstOrDefault(task =>
            task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source?.Id == beetlemancy.Id && task.ChooseOne == 1);
        Check(option != null, "Beetlemancy offers its Choose One modes");
        Check(game.Process(option), "Beetlemancy choose-one branch is accepted");
        Check(actor.Hero.Armor >= 12 || actor.BoardZone.Count(m => m.Card.Id == "RLK_654t") == 2,
            "Beetlemancy either gains 12 Armor or summons two 3/3 Beetles");
    }
}
