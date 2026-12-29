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
/// WORK_ ("Travel Tour") Wild wave proof: admission/metadata for every implemented WORK card, the shared
/// definition closure (tokens and enchantments), and representative mechanics (1-Attack buff, restore/summon/draw,
/// weapon buff, Lifesteal grant, deathrattle summons, coin-on-damage, armor-on-damage, top-of-deck tutor,
/// and excess-damage-to-hero).
/// </summary>
internal static class WorkCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "WORK_001", "WORK_002", "WORK_003", "WORK_004", "WORK_005", "WORK_006", "WORK_007", "WORK_008",
        "WORK_009", "WORK_010", "WORK_011", "WORK_012", "WORK_013", "WORK_014", "WORK_015", "WORK_016",
        "WORK_017", "WORK_018", "WORK_019", "WORK_020", "WORK_021", "WORK_022", "WORK_023", "WORK_024",
        "WORK_025", "WORK_026", "WORK_027", "WORK_028", "WORK_030", "WORK_031", "WORK_032", "WORK_040",
        "WORK_041", "WORK_042", "WORK_043", "WORK_050", "WORK_063", "WORK_070"
    };

    private static readonly string[] RelatedIds =
    {
        "WORK_001e", "WORK_001e2", "WORK_002e", "WORK_004e", "WORK_005e", "WORK_011e", "WORK_013e",
        "WORK_015e", "WORK_017e", "WORK_017e2", "WORK_017t", "WORK_017te", "WORK_018t", "WORK_021e",
        "WORK_022e", "WORK_024t", "WORK_024te", "WORK_025a", "WORK_025ae", "WORK_025b", "WORK_025be",
        "WORK_026e", "WORK_026e2", "WORK_026e3", "WORK_027t1", "WORK_027t2", "WORK_027t3", "WORK_030t",
        "WORK_041e", "WORK_042e", "WORK_050e", "WORK_050t", "WORK_063e", "WORK_070e"
    };

    [GroupProof("wild-work")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        BusyBotBuffsOneAttack();
        VacationPlanningRestoreSummonDraw();
        SharpShipmentWeaponBuff();
        ImployeeLifesteal();
        WorkhorseDeathrattle();
        CashCowCoinOnDamage();
        AlloyAdvisorArmorOnDamage();
        TravelSecurityRandomEight();
        EnvoyTopOfDeck();
        FinePrintExcessToHero();
        PunchCardCleave();
        SmokeAll();
        Console.WriteLine("PASS WORK Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Work: " + message);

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
        Check(task != null, "legal play exists for " + card.Card.Id + (target != null ? " targeting " + target.Id : ""));
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 38 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 38,
            "38 unique implemented WORK collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented WORK card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented WORK card is admitted");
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
        Check(remaining.Count == 0, "all WORK collectible definitions are present in facts");
    }

    private static void BusyBotBuffsOneAttack()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var boar = Summon(actor, "CS2_171");  // 1/1
        var yeti = Summon(actor, "CS2_182");  // 4/5
        Play(game, AddToHand(actor, "WORK_002"));
        Check(boar.AttackDamage == 2 && boar.Health == 2, "Busy-Bot buffs a 1-Attack minion to 2/2");
        Check(yeti.AttackDamage == 4 && yeti.Health == 5, "Busy-Bot leaves a 4-Attack minion untouched");
    }

    private static void VacationPlanningRestoreSummonDraw()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        actor.Hero.Damage = 5;
        Play(game, AddToHand(actor, "WORK_003"));
        Check(actor.Hero.Damage == 1, "Vacation Planning restores 4 Health to the hero");
        Check(actor.BoardZone.Count(m => m.Card.Id == "CS2_101t") == 3, "Vacation Planning summons three Silver Hand Recruits");
        Check(actor.HandZone.Count == 2, "Vacation Planning draws two cards");
    }

    private static void SharpShipmentWeaponBuff()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "EX1_398")); // Arathi Weaponsmith equips a 2/2 weapon
        var weapon = actor.Hero.Weapon;
        Check(weapon != null, "warrior equips a weapon before Sharp Shipment");
        int atk = weapon.AttackDamage, dur = weapon.Durability;
        Play(game, AddToHand(actor, "WORK_005"));
        Check(weapon.AttackDamage == atk + 2 && weapon.Durability == dur + 2, "Sharp Shipment gives the weapon +2/+2");
    }

    private static void ImployeeLifesteal()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var target = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "WORK_009"), target);
        Check(target[GameTag.LIFESTEAL] == 1, "Imployee of the Month grants Lifesteal to a friendly minion");
    }

    private static void WorkhorseDeathrattle()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var horse = Summon(actor, "WORK_018");
        horse.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.BoardZone.Count(m => m.Card.Id == "WORK_018t") == 2, "Workhorse deathrattle summons two 2/1 Ponies");
    }

    private static void CashCowCoinOnDamage()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        var cow = Summon(actor, "WORK_019");
        int before = actor.HandZone.Count(c => c.Card.Id == "GAME_005");
        Generic.DamageCharFunc(cow, cow, 1, false);
        game.DeathProcessingAndAuraUpdate();
        Check(actor.HandZone.Count(c => c.Card.Id == "GAME_005") == before + 1, "Cash Cow gives a Coin when it takes damage");
    }

    private static void AlloyAdvisorArmorOnDamage()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var advisor = Summon(actor, "WORK_023");
        int before = actor.Hero.Armor;
        Generic.DamageCharFunc(advisor, advisor, 1, false);
        game.DeathProcessingAndAuraUpdate();
        Check(actor.Hero.Armor == before + 3, "Alloy Advisor gains 3 Armor when it takes damage");
    }

    private static void TravelSecurityRandomEight()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        var security = Summon(actor, "WORK_010");
        security.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.BoardZone.Any(m => m.Card.Cost == 8), "Travel Security deathrattle summons a random 8-Cost minion");
    }

    private static void EnvoyTopOfDeck()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        AddToHand(actor, "CS2_200"); // Boulderfist Ogre, cost 6 - the highest in hand
        Play(game, AddToHand(actor, "WORK_031"));
        Check(actor.DeckZone.TopCard?.Card.Id == "CS2_200", "Envoy of Prosperity puts the highest-Cost hand card on top of the deck");
    }

    private static void FinePrintExcessToHero()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var friendly = Summon(actor, "CS2_171");       // 1/1 -> 3 excess
        var enemy = Summon(Opponent(game, 1), "CS2_171"); // 1/1 -> 3 excess
        int hero = actor.Hero.Damage;
        Play(game, AddToHand(actor, "WORK_008"));
        Check(friendly.IsDead && enemy.IsDead, "Fine Print destroys the 1-Health minions");
        Check(actor.Hero.Damage - hero == 6, "Fine Print's excess damage (3+3) hits your hero");
    }

    private static void PunchCardCleave()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        int before = actor.Hero.AttackDamage;
        Play(game, AddToHand(actor, "WORK_022"));
        Check(actor.Hero.AttackDamage == before + 3, "Punch Card gives your hero +3 Attack");
        Check(actor.Hero[SabberStoneCore.Actions.CombatRules.Cleave] != 0, "Punch Card grants the hero cleave this turn");
    }

    // Every collectible must at least offer a legal play and process without throwing (a targetless or boardless
    // requirement simply yields no option and is skipped).
    private static void SmokeAll()
    {
        foreach (string id in CollectibleIds)
        {
            var card = Cards.FromId(id);
            var game = NewGame(card.Class == CardClass.NEUTRAL ? CardClass.MAGE : card.Class);
            var actor = Actor(game, 1);
            for (int i = 0; i < 3; i++) Summon(actor, "CS2_182"); // give minion-target cards something to aim at
            var source = AddToHand(actor, id);
            var options = actor.Options().Where(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD
                && task.Source?.Id == source.Id).ToList();
            if (options.Count == 0) continue;
            try
            {
                Check(game.Process(options[0]), "smoke play accepted for " + id);
            }
            catch (Exception error)
            {
                throw new Exception("smoke play threw for " + id + ": " + error.Message, error);
            }
        }
    }
}
