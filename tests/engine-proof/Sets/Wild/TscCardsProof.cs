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
/// Voyage to the Sunken City (TSC) Wild wave proof: admission/metadata for every implemented TSC card, the shared
/// definition closure (tokens and enchantments), and representative mechanics (Piranha Swarmers, Spell Damage, Dredge,
/// Battlecry damage, hero attack, Choose One).
/// </summary>
internal static class TscCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "TSC_001", "TSC_002", "TSC_006", "TSC_007", "TSC_013", "TSC_017", "TSC_020", "TSC_023",
        "TSC_032", "TSC_034", "TSC_039", "TSC_052", "TSC_053", "TSC_054", "TSC_055", "TSC_056",
        "TSC_057", "TSC_058", "TSC_060", "TSC_061", "TSC_064", "TSC_065", "TSC_067", "TSC_069",
        "TSC_070", "TSC_071", "TSC_072", "TSC_073", "TSC_074", "TSC_076", "TSC_079", "TSC_083",
        "TSC_085", "TSC_086", "TSC_087", "TSC_209", "TSC_210", "TSC_211", "TSC_212", "TSC_213",
        "TSC_215", "TSC_217", "TSC_218", "TSC_608", "TSC_609", "TSC_610", "TSC_614", "TSC_620",
        "TSC_630", "TSC_631", "TSC_632", "TSC_633", "TSC_635", "TSC_637", "TSC_638", "TSC_640",
        "TSC_641", "TSC_642", "TSC_643", "TSC_644", "TSC_645", "TSC_646", "TSC_647", "TSC_648",
        "TSC_649", "TSC_650", "TSC_651", "TSC_652", "TSC_653", "TSC_654", "TSC_657", "TSC_658",
        "TSC_659", "TSC_702", "TSC_753", "TSC_772", "TSC_775", "TSC_776", "TSC_823", "TSC_826",
        "TSC_827", "TSC_828", "TSC_829", "TSC_909", "TSC_911", "TSC_912", "TSC_913", "TSC_915",
        "TSC_916", "TSC_917", "TSC_919", "TSC_922", "TSC_923", "TSC_924", "TSC_925", "TSC_926",
        "TSC_927", "TSC_928", "TSC_929", "TSC_932", "TSC_933", "TSC_934", "TSC_935", "TSC_936",
        "TSC_938", "TSC_939", "TSC_940", "TSC_941", "TSC_942", "TSC_943", "TSC_944", "TSC_945",
        "TSC_946", "TSC_947", "TSC_948", "TSC_952", "TSC_955", "TSC_956", "TSC_957", "TSC_959",
        "TSC_960", "TSC_963"
    };

    [GroupProof("wild-tsc")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        SchoolingPiranhas();
        ReefwalkerSummonsPiranha();
        BioluminescenceSpellDamage();
        GuardTheCityArmorAndNaga();
        FilletfighterBattlecry();
        MultiStrikeHeroAttack();
        DredgeOpensChoice();
        FlipperFriendsChooseOne();
        Console.WriteLine("PASS Voyage to the Sunken City Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "TscCards: " + message);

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
        Check(CollectibleIds.Length == 122 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 122,
            "122 unique implemented TSC collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented TSC card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented TSC card is admitted");
            Check(WildCatalog.IdsAtVersion(10).Count == 2332, "older wave pin holds");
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
        Check(remaining.Count == 0, "all TSC collectibles are present in facts");
    }

    private static void SchoolingPiranhas()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "TSC_631"));
        Check(actor.HandZone.Count(c => c.Card.Id == "TSC_638t") == 3, "Schooling adds three Piranha Swarmers to hand");
    }

    private static void ReefwalkerSummonsPiranha()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "TSC_640"));
        Check(actor.BoardZone.Any(m => m.Card.Id == "TSC_638t"), "Reefwalker summons a 1/1 Piranha Swarmer");
    }

    private static void BioluminescenceSpellDamage()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        var a = Summon(actor, "CS2_182");
        var b = Summon(actor, "CS2_182");
        PlayAny(game, AddToHand(actor, "TSC_923"));
        Check(a[GameTag.SPELLPOWER] >= 1 && b[GameTag.SPELLPOWER] >= 1,
            "Bioluminescence gives your minions Spell Damage +1");
    }

    private static void GuardTheCityArmorAndNaga()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        int armor = actor.Hero.Armor;
        PlayAny(game, AddToHand(actor, "TSC_941"));
        Check(actor.Hero.Armor - armor == 3, "Guard the City grants 3 Armor");
        Check(actor.BoardZone.Any(m => m.Card.Id == "TSC_941t"), "Guard the City summons a 2/3 Naga");
    }

    private static void FilletfighterBattlecry()
    {
        var game = NewGame(CardClass.ROGUE);
        var actor = Actor(game, 1);
        var enemyHero = Opponent(game, 1).Hero;
        int damage = enemyHero.Damage;
        Play(game, AddToHand(actor, "TSC_963"), enemyHero);
        Check(enemyHero.Damage - damage == 1, "Filletfighter deals 1 damage");
    }

    private static void MultiStrikeHeroAttack()
    {
        var game = NewGame(CardClass.DEMONHUNTER);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "TSC_006"));
        Check(actor.Hero.AttackDamage >= 2, "Multi-Strike gives the hero +2 Attack this turn");
        Check(actor.Hero.ExtraAttacksThisTurn >= 1, "Multi-Strike grants an additional attack");
    }

    private static void DredgeOpensChoice()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var trawler = AddToHand(actor, "TSC_909");
        PlayAny(game, trawler);
        Check(actor.Choice != null && actor.Choice.Choices.Count >= 1, "Tuskarrrr Trawler opens a Dredge choice");
        if (actor.Choice != null)
        {
            int pick = actor.Choice.Choices[0];
            PlayerDecisionProof.Answer(game, pick);
            Check(actor.Choice == null, "the Dredge choice resolves");
        }
    }

    private static void FlipperFriendsChooseOne()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        var card = AddToHand(actor, "TSC_650");
        var option = actor.Options().FirstOrDefault(task =>
            task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source?.Id == card.Id && task.ChooseOne == 1);
        Check(option != null, "Flipper Friends offers its Choose One modes");
        Check(game.Process(option), "Flipper Friends Orca branch is accepted");
        Check(actor.BoardZone.Any(m => m.Card.Id == "TSC_650t"), "Flipper Friends summons a 6/6 Orca");
    }
}
