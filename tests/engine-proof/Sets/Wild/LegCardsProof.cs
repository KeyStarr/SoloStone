using System;
using System.Collections.Generic;
using System.Linq;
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
/// "LEG_" Wild wave proof: admission/metadata for every implemented LEG card, plus the representative mechanics
/// (Onyxia's end-of-turn Whelps, Shadowed Spirit's Deathrattle, Heart Strike's Corpse, Plagued Grain's Crates,
/// Lord Marrowgar raising Corpses, Bonedigger Geist's Corpse buff, Ymirjar Deathbringer's Deathrattle and Defrost's
/// optional second draw). The 31 printings are the legacy reprints of CS3 / RLK / TTN collectibles.
/// </summary>
internal static class LegCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "LEG_CS3_001", "LEG_CS3_013", "LEG_CS3_015", "LEG_CS3_017", "LEG_CS3_028", "LEG_CS3_031",
        "LEG_CS3_032", "LEG_CS3_033", "LEG_CS3_034", "LEG_CS3_036", "LEG_CS3_037",
        "LEG_RLK_034", "LEG_RLK_039", "LEG_RLK_067", "LEG_RLK_071", "LEG_RLK_077", "LEG_RLK_079",
        "LEG_RLK_082", "LEG_RLK_085", "LEG_RLK_101", "LEG_RLK_115", "LEG_RLK_125", "LEG_RLK_224",
        "LEG_RLK_226", "LEG_RLK_705", "LEG_RLK_710", "LEG_RLK_715", "LEG_RLK_744", "LEG_RLK_752",
        "LEG_RLK_753", "LEG_TTN_908"
    };

    [GroupProof("wild-leg")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        OnyxiaFillsBoard();
        ShadowedSpiritDeathrattle();
        HeartStrikeCorpse();
        PlaguedGrainCrates();
        MarrowgarRaisesCorpses();
        BonediggerGeistCorpseBuff();
        YmirjarDeathrattle();
        DefrostSecondDraw();
        SelectiveBreederDiscover();
        ThriveDiscover();
        AlexstraszaLifeBinder();
        Console.WriteLine("PASS Wild LEG cards (" + CollectibleIds.Length + " implemented and admitted)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "WildLeg: " + message);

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
            EnableCorpses = true,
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
        return game;
    }

    private static Controller Actor(Game game, int seat) => seat == 1 ? game.Player1 : game.Player2;
    private static Controller Opponent(Game game, int seat) => seat == 1 ? game.Player2 : game.Player1;

    private static List<Card> Deck(string filler) =>
        Enumerable.Repeat(filler, 30).Select(Cards.FromId).ToList();

    private static IPlayable AddToHand(Controller owner, string id) =>
        Entity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone);

    private static Minion Summon(Controller owner, string id) =>
        (Minion)Entity.FromCard(owner, Cards.FromId(id), zone: owner.BoardZone);

    private static void SetDeck(Controller owner, params string[] ids)
    {
        foreach (var card in owner.DeckZone.ToArray())
            owner.SetasideZone.Add(owner.DeckZone.Remove(card));
        foreach (string id in ids)
            Entity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone);
    }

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

    private static void AnswerFirstChoice(Game game)
    {
        var controller = game.Player1.Choice != null ? game.Player1 : game.Player2;
        if (controller?.Choice == null) return;
        PlayerDecisionProof.Answer(game, controller.Choice.Choices[0]);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 31 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 31,
            "31 unique implemented LEG collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented LEG card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented LEG card is admitted");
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
    }

    private static void OnyxiaFillsBoard()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        Play(game, AddToHand(actor, "LEG_CS3_032"));
        Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn accepted");
        var whelps = actor.BoardZone.Where(m => m.Card.Id != "LEG_CS3_032").ToArray();
        Check(actor.BoardZone.Count == 7 && whelps.Length == 6 && whelps.All(m => m.AttackDamage == 1 && m.Health == 1),
            "Onyxia the Broodmother fills the board with 1/1 Whelps at end of turn");
    }

    private static void ShadowedSpiritDeathrattle()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        int before = Opponent(game, 1).Hero.Health;
        var spirit = Summon(actor, "LEG_CS3_013");
        spirit.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(Opponent(game, 1).Hero.Health == before - 3, "Shadowed Spirit deals 3 to the enemy hero on death");
    }

    private static void HeartStrikeCorpse()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        var victim = Summon(Opponent(game, 1), "CS2_172"); // 3/2
        Play(game, AddToHand(actor, "LEG_RLK_034"), victim);
        Check(victim.IsDead, "Heart Strike kills a 2-Health minion");
        Check(CorpseRules.Available(actor) == 1, "Heart Strike gains a Corpse when the minion dies");
    }

    private static void PlaguedGrainCrates()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        PlayAny(game, AddToHand(actor, "LEG_RLK_039"));
        Check(CorpseRules.Available(actor) == 4, "Plagued Grain gains 4 Corpses");
        Check(actor.DeckZone.Count(card => card.Card.Id == "RLK_039t") == 4,
            "Plagued Grain shuffles four Grain Crates into the deck");
    }

    private static void MarrowgarRaisesCorpses()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        CorpseRules.Gain(actor, 3);
        PlayAny(game, AddToHand(actor, "LEG_RLK_085"));
        Check(actor.BoardZone.Count(m => m.Card.Id == "RLK_085t") == 3,
            "Lord Marrowgar raises each Corpse as a Risen Golem");
        Check(actor.BoardZone.Where(m => m.Card.Id == "RLK_085t").All(m => m.IsRush),
            "the Risen Golems have Rush");
    }

    private static void BonediggerGeistCorpseBuff()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        CorpseRules.Gain(actor, 1);
        PlayAny(game, AddToHand(actor, "LEG_RLK_753"));
        var geist = actor.BoardZone.Single(m => m.Card.Id == "LEG_RLK_753");
        Check(geist.AttackDamage == 3 && geist.Health == 4, "Bonedigger Geist spends a Corpse for +1/+2");
    }

    private static void YmirjarDeathrattle()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var actor = Actor(game, 1);
        var ymirjar = Summon(actor, "LEG_RLK_226");
        CorpseRules.Gain(actor, 3);
        ymirjar.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(actor.BoardZone.Any(m => m.Card.Id == "RLK_226t"),
            "Ymirjar Deathbringer spends 3 Corpses to summon a Risen Ymirjar");
    }

    private static void DefrostSecondDraw()
    {
        var withCorpses = NewGame(CardClass.DEATHKNIGHT, seed: 31);
        var actor = Actor(withCorpses, 1);
        CorpseRules.Gain(actor, 2);
        PlayAny(withCorpses, AddToHand(actor, "LEG_RLK_101"));
        Check(actor.HandZone.Count == 2, "Defrost spends 2 Corpses to draw a second card");

        var noCorpses = NewGame(CardClass.DEATHKNIGHT, seed: 37);
        var other = Actor(noCorpses, 1);
        PlayAny(noCorpses, AddToHand(other, "LEG_RLK_101"));
        Check(other.HandZone.Count == 1, "Defrost draws only once without Corpses");
    }

    private static void SelectiveBreederDiscover()
    {
        var game = NewGame(CardClass.HUNTER, seed: 41);
        var actor = Actor(game, 1);
        SetDeck(actor, "CS2_125"); // Ironfur Grizzly, a Beast
        PlayAny(game, AddToHand(actor, "LEG_CS3_015"));
        AnswerFirstChoice(game);
        Check(actor.HandZone.Count == 1 && actor.HandZone[0].Card.IsRace(Race.BEAST),
            "Selective Breeder discovers a copy of a Beast from the deck");
    }

    private static void ThriveDiscover()
    {
        var game = NewGame(CardClass.PRIEST, seed: 43);
        var actor = Actor(game, 1);
        SetDeck(actor, "CS2_029"); // Fireball, a spell
        PlayAny(game, AddToHand(actor, "LEG_CS3_028"));
        AnswerFirstChoice(game);
        Check(actor.HandZone.Count == 1 && actor.HandZone[0] is Spell,
            "Thrive in the Shadows discovers a spell from the deck");
    }

    private static void AlexstraszaLifeBinder()
    {
        var friendly = NewGame(CardClass.MAGE, seed: 47);
        var actor = Actor(friendly, 1);
        actor.Hero.Damage = 5;
        Play(friendly, AddToHand(actor, "LEG_CS3_031"), actor.Hero);
        Check(actor.Hero.Damage == 0, "Alexstrasza the Life-Binder restores 8 Health to a friendly hero");

        var enemy = NewGame(CardClass.MAGE, seed: 53);
        var shooter = Actor(enemy, 1);
        Play(enemy, AddToHand(shooter, "LEG_CS3_031"), Opponent(enemy, 1).Hero);
        Check(Opponent(enemy, 1).Hero.Health == 22, "Alexstrasza the Life-Binder deals 8 damage to an enemy hero");
    }
}
