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
/// MIS_ Wild wave proof: admission/metadata for every implemented MIS_ card, the shared definition closure (tokens and
/// enchantments), and representative mechanics (Gigantify, Miniaturize, Temporary packs, Overload, deathrattle summon,
/// hand-buff debuff, split damage, a Location activation and a forced-attack copy).
/// </summary>
internal static class MisCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "MIS_006", "MIS_025", "MIS_026", "MIS_027", "MIS_100", "MIS_101", "MIS_102", "MIS_104",
        "MIS_105", "MIS_107", "MIS_300", "MIS_301", "MIS_302", "MIS_303", "MIS_305", "MIS_306",
        "MIS_307", "MIS_308", "MIS_314", "MIS_700", "MIS_701", "MIS_703", "MIS_705", "MIS_706",
        "MIS_707", "MIS_708", "MIS_709", "MIS_710", "MIS_711", "MIS_712", "MIS_714", "MIS_902",
        "MIS_903", "MIS_911", "MIS_914", "MIS_916", "MIS_918", "MIS_919"
    };

    private static readonly string[] RelatedIds =
    {
        "MIS_006t", "MIS_025t", "MIS_025t1", "MIS_300t", "MIS_301t", "MIS_307t", "MIS_307t1",
        "MIS_918t", "MIS_916a", "MIS_916b", "MIS_916c",
        "MIS_006e1", "MIS_026e", "MIS_100e", "MIS_100e1", "MIS_101e", "MIS_104e", "MIS_305e",
        "MIS_305e2", "MIS_308e", "MIS_700e", "MIS_703e", "MIS_709e1", "MIS_712e", "MIS_902e",
        "MIS_911e", "MIS_916e", "MIS_918e", "MIS_919e"
    };

    [GroupProof("wild-mis")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        SnuggleTeddyGigantify();
        ReplicatorMiniaturizeAndGigantify();
        MassProduction();
        InfernalSetsHealth();
        BuildingBlockGolemDeathrattle();
        WildernessPackTemporaryBeasts();
        OvergrownBeanstalk();
        RocketHopperOverload();
        HelmOfHumiliation();
        DominoEffectSingleTarget();
        MalfunctionSplit();
        ToyrantusManaBuff();
        PuppetTheatreLocation();
        FunhouseMirrorCopyAttack();
        Console.WriteLine("PASS MIS_ Wild cards (" + CollectibleIds.Length + " implemented)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "MisCards: " + message);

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

    private static void PlayAny(Game game, IPlayable card)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD && candidate.Source?.Id == card.Id);
        Check(task != null, "legal play exists for " + card.Card.Id);
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 38 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 38,
            "38 unique implemented MIS collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented MIS card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented MIS card is admitted");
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
                Check((int)card.Type == tags.GetValueOrDefault(GameTag.CARDTYPE)
                    && (int)card.Class == tags.GetValueOrDefault(GameTag.CLASS)
                    && card.Collectible == (tags.GetValueOrDefault(GameTag.COLLECTIBLE) != 0),
                    id + " fact type, class, collectibility");
            }
        }
        Check(remaining.Count == 0, "all MIS definitions are present in facts");
    }

    private static void SnuggleTeddyGigantify()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_300"));
        var gigantic = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "MIS_300t");
        Check(gigantic != null, "Snuggle Teddy summons its Gigantic form");
        Check(gigantic.AttackDamage == 8 && gigantic.Health == 8, "the Gigantic form is 8/8");
        Check(gigantic.HasTaunt && gigantic[GameTag.LIFESTEAL] == 1 && gigantic.CantBeTargetedBySpells,
            "the Gigantic form keeps Taunt, Lifesteal and Elusive");
    }

    private static void ReplicatorMiniaturizeAndGigantify()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_025"));
        Check(actor.HandZone.Any(c => c.Card.Id == "MIS_025t"), "Replicator-inator adds a mini copy to hand");
        Check(actor.HandZone.Where(c => c.Card.Id == "MIS_025t")
                .All(c => c.Cost == 1 && c is Minion mm && mm.AttackDamage == 1 && mm.Health == 1),
            "the mini copy is 1/1 that costs (1)");
        Check(actor.BoardZone.Any(m => m.Card.Id == "MIS_025t1"), "Replicator-inator summons its Gigantic form");
    }

    private static void MassProduction()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_707"));
        Check(actor.Hero.Damage == 3, "Mass Production deals 3 damage to your hero");
        Check(actor.HandZone.Count == 2, "Mass Production draws two cards");
        Check(actor.DeckZone.Count(c => c.Card.Id == "MIS_707") == 2, "Mass Production shuffles two copies into the deck");
    }

    private static void InfernalSetsHealth()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        actor.Hero.Health = 8;
        PlayAny(game, AddToHand(actor, "MIS_703"));
        Check(actor.Hero.Health == 15, "INFERNAL! sets your hero's remaining Health to 15");
        var infernal = actor.BoardZone.Single(m => m.Card.Id == "MIS_703");
        Check(infernal.HasTaunt && infernal.AttackDamage == 6 && infernal.Health == 6, "INFERNAL! is a 6/6 with Taunt");
    }

    private static void BuildingBlockGolemDeathrattle()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_314"));
        var golem = actor.BoardZone.Single(m => m.Card.Id == "MIS_314");
        Check(golem.IsRush, "Building-Block Golem has Rush");
        golem.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        Check(actor.BoardZone.Count() == 3, "its Deathrattle summons three minions");
        Check(actor.BoardZone.All(m => m.Card.Cost == 1), "the summoned minions are all 1-Cost");
    }

    private static void WildernessPackTemporaryBeasts()
    {
        var game = NewGame(CardClass.HUNTER);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_104"));
        Check(actor.HandZone.Count == 5, "Wilderness Pack adds five cards");
        Check(actor.HandZone.All(c => c.Card.IsRace(Race.BEAST)), "the added cards are Beasts");
        Check(actor.HandZone.All(TemporaryRules.IsTemporary), "the added Beasts are Temporary");
    }

    private static void OvergrownBeanstalk()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_301"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "MIS_301t") == 1, "Overgrown Beanstalk summons a Treant");
        Check(actor.HandZone.Count == 1, "it draws a card for the Treant it controls");
    }

    private static void RocketHopperOverload()
    {
        var game = NewGame(CardClass.SHAMAN);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_306"));
        var hopper = actor.BoardZone.Single(m => m.Card.Id == "MIS_306");
        Check(hopper.IsRush, "Rocket Hopper has Rush");
        Check(hopper.AttackDamage == 10 && hopper.Health == 10, "Rocket Hopper is a 10/10");
        Check(actor.OverloadOwed == 4, "Rocket Hopper overloads for 4");
    }

    private static void HelmOfHumiliation()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        var victim = Summon(actor, "CS2_182");
        var handMinion = (Minion)AddToHand(actor, "CS2_182");
        Play(game, AddToHand(actor, "MIS_100"), victim);
        Check(victim.IsDead, "Helm of Humiliation's -5/-5 kills the minion");
        Check(handMinion.AttackDamage == 9 && handMinion.Health == 10,
            "Helm of Humiliation gives a random hand minion +5/+5");
    }

    private static void DominoEffectSingleTarget()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182");
        Play(game, AddToHand(actor, "MIS_027"), victim);
        Check(victim.Damage == 2, "Domino Effect deals $2 to the first target");
    }

    private static void MalfunctionSplit()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var opponent = Opponent(game, 1);
        Summon(opponent, "CS2_182");
        Summon(opponent, "CS2_182");
        PlayAny(game, AddToHand(actor, "MIS_107"));
        Check(opponent.BoardZone.Sum(m => m.Damage) == 3, "Malfunction deals $3 split among enemy minions");
    }

    private static void ToyrantusManaBuff()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "MIS_712"));
        var toy = actor.BoardZone.Single(m => m.Card.Id == "MIS_712");
        Check(toy.AttackDamage == 14 && toy.Health == 14, "Toyrantus gains +7/+7 at 10 Mana Crystals");
        Check(toy.HasTaunt && toy.CantBeTargetedBySpells, "Toyrantus keeps Taunt and Elusive");
    }

    private static void PuppetTheatreLocation()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182");
        var location = SummonLocation(actor, "MIS_919");
        Check(game.Process(new ActivateLocationTask(actor, location, victim)), "Puppet Theatre activation succeeds");
        var copy = actor.HandZone.OfType<Minion>().SingleOrDefault(m => m.Card.Id == "CS2_182");
        Check(copy != null, "Puppet Theatre gives a copy of the enemy minion");
        Check(copy.AttackDamage == 1 && copy.Health == 1 && copy.Cost == 1, "the copy is 1/1 that costs (1)");
    }

    private static void FunhouseMirrorCopyAttack()
    {
        var game = NewGame(CardClass.DEMONHUNTER);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_182");
        Play(game, AddToHand(actor, "MIS_714"), victim);
        var copy = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "CS2_182");
        Check(copy != null, "Funhouse Mirror summons a copy of the enemy minion");
        Check(victim.Damage == 4 && copy.Damage == 4, "the copy attacks the original, trading 4 damage each way");
    }
}
