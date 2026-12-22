using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static FairBotState;

internal static class TombsPhaseFairViewTests
{
    private const int RunKey = 19023; // TombsRules uses this private key for campaign state.

    internal static void Run()
    {
        BossSimulatesPhaseChange();
        HumanCannotSeeFuturePhases();
        ReplyMasksPhaseCountWithSampledDeckBranches();
        ReplyPreservesHandAndOrigins();
        RunStateStaysPrivate();
        Console.WriteLine("PASS Tombs fair phase simulation and payload privacy");
    }

    private static Game Fixture(bool changedPhases = false, int bossesDefeated = 1, bool chooseOneDeck = false)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 10).ToList();
        var bossDeck = chooseOneDeck ? Enumerable.Repeat(Cards.FromId("EX1_160"), 10).ToList() : deck.ToList();
        var game = new Game(new GameConfig
        {
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.SHAMAN,
            Player2HeroCard = Cards.FromId("ULDA_BOSS_39h"), Player2HeroPower = Cards.FromId("ULDA_BOSS_39p1"),
            Player1Deck = deck, Player2Deck = bossDeck, StartPlayer = 2,
            RandomSeed = 7, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
        });
        var boss = game.Player2;
        TombsRules.InstallRun(game, bossesDefeated, tavernUpgraded: bossesDefeated > 1);
        TombsBossPhases.Install(boss, new[]
        {
            new TombsBossPhase
            {
                HealthAtOrBelow = changedPhases ? 199 : 200,
                HeroPowerCardId = changedPhases ? "ULDA_BOSS_39px2" : "ULDA_BOSS_39p2",
                Deck = new[] { changedPhases ? "CS2_172" : "CS2_200" },
                ExtraCards = new[] { changedPhases ? "CS2_029" : "CS2_024" },
            },
            new TombsBossPhase { HealthAtOrBelow = 100, HeroPowerCardId = "ULDA_BOSS_39p3", Deck = new[] { "EX1_506" } },
        });
        AdventureHeroPowers.Activate(boss);
        boss.Hero.BaseHealth = 300;
        boss.Hero.Damage = 97;
        game.StartGame();
        return game;
    }

    private static FairBotState View(Game game, Controller chooser) =>
        FairBotState.Create(game, chooser.PlayerId, 73, DeckStyle.Tempo);

    private static void BossSimulatesPhaseChange()
    {
        var game = Fixture();
        var boss = game.Player2;
        var murloc = (Minion)Entity.FromCard(boss, Cards.FromId("CS2_168"), zone: boss.BoardZone);
        var yeti = Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.BoardZone);
        game.DeathProcessingAndAuraUpdate();
        murloc.IsExhausted = false;
        var before = game.SaveSnapshot();
        var root = View(game, boss);
        var copyBoss = FairViewTests.Copy(root).Player2;
        DriverTests.Check(copyBoss.Hero.Health == 203 && copyBoss.Hero.HeroPower.Card.Id == "ULDA_BOSS_39p1",
            "Vesh fixture must start at 203 Health with Made of Murlocs");
        var headers = PayloadRules.Entries(copyBoss, TombsPhaseKey);
        DriverTests.Check(headers.Select(h => h[PayloadRules.Value]).SequenceEqual(new[] { 200, 100 }),
            "Vesh's fair view lost his phase thresholds");

        var attack = root.Actions.Single(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == murloc.Id && a.Target == yeti.Id);
        var next = root.Apply(attack);
        var nextBoss = FairViewTests.Copy(next).Player2;
        DriverTests.Check(nextBoss.GraveyardZone.Any(c => c.Id == murloc.Id) && nextBoss.Hero.Health == 200
            && nextBoss.Hero.BaseHealth == 200 && nextBoss.Hero.HeroPower.Card.Id == "ULDA_BOSS_39p2",
            "Murloc death must advance Vesh to phase two at 200 Health inside Apply");
        DriverTests.Check(nextBoss.DeckZone.Single().Card.Id == "CS2_200" && nextBoss.HandZone.Any(c => c.Card.Id == "CS2_024"),
            "Phase two must install its deck and draw its extra card");
        DriverTests.Check(FairViewTests.Fingerprint(next) == FairViewTests.Fingerprint(root.Apply(attack)),
            "Phase transition must replay deterministically from the same fair view");
        DriverTests.Check(before.SequenceEqual(game.SaveSnapshot()), "Phase simulation changed authoritative snapshot");
    }

    private static void HumanCannotSeeFuturePhases()
    {
        var game = Fixture();
        var variant = Fixture(changedPhases: true);
        AssertSameMaskedPhases(View(game, game.Player1), View(variant, variant.Player1));

        FairBotState HumanReply(Game source, string sample = "CS2_182")
        {
            var bossView = View(source, source.Player2);
            var ended = bossView.Apply(bossView.Actions.Single(a => a.Type == PlayerTaskType.END_TURN));
            return ended.Determinize(Enumerable.Repeat(sample, ended.Facts.Opponent.Hand.Count).ToArray(), 47).ForReply();
        }
        AssertSameMaskedPhases(HumanReply(game), HumanReply(variant));

        var extra = PayloadRules.StoreCard(variant.Player2, TombsPhaseCardKey, Cards.FromId("NEW1_008"), 0);
        extra[PayloadRules.Generation] = 2;
        AssertSameMaskedPhases(View(game, game.Player1), View(variant, variant.Player1));
        AssertSameMaskedPhases(HumanReply(game), HumanReply(variant));
        var firstChoice = HumanReply(game, "EX1_160");
        var secondChoice = HumanReply(variant, "EX1_160");
        AssertSameMaskedPhases(firstChoice, secondChoice);
        DriverTests.Check(FairViewTests.Copy(firstChoice).CurrentPlayer.HandZone.All(c =>
            c.ChooseOnePlayables?.All(b => b[GameTag.PARENT_CARD] == c.Id) == true),
            "Sampled Choose One branches must be bound to their hand card");

        var misplaced = PayloadRules.Entries(game.Player2, TombsPhaseKey).First();
        misplaced[PayloadRules.Owner] = game.Player1.Id;
        var masked = FairViewTests.Copy(View(game, game.Player2));
        DriverTests.Check(PayloadRules.Entries(masked.Player2, TombsPhaseKey).Length == 1
            && PayloadRules.Entries(masked.Player1, TombsPhaseKey).Length == 0,
            "Controller match alone must not expose a phase payload");
    }

    private static void ReplyMasksPhaseCountWithSampledDeckBranches()
    {
        var game = Fixture(chooseOneDeck: true);
        var variant = Fixture(chooseOneDeck: true);
        var extra = PayloadRules.StoreCard(variant.Player2, TombsPhaseCardKey, Cards.FromId("NEW1_008"), 0);
        extra[PayloadRules.Generation] = 2;

        FairBotState HumanReply(Game source)
        {
            var bossView = FairBotState.Create(source, source.Player2.PlayerId, 73, DeckStyle.Tempo,
                new FairOptions { TrackOwnDeck = true, MaterializeOwnDeckTriggers = true });
            var ended = bossView.ForReplyEndTurn();
            return ended.Determinize(Enumerable.Repeat("EX1_160", ended.Facts.Opponent.Hand.Count(c => c.Unknown)).ToArray(), 47).ForReply();
        }

        var first = HumanReply(game);
        var second = HumanReply(variant);
        AssertSameMaskedPhases(first, second);
        var copy = FairViewTests.Copy(first);
        var boss = copy.Player2;
        DriverTests.Check(boss.DeckZone.Count > 0 && copy.Player1.HandZone.Count > 0, "Reply must keep sampled deck and hand cards");
        foreach (var card in boss.DeckZone.Concat(copy.Player1.HandZone))
            DriverTests.Check(card.Card.Id == "EX1_160" && card.ChooseOnePlayables?.Length == 2
                && card.ChooseOnePlayables.All(b => b[GameTag.PARENT_CARD] == card.Id
                    && copy.HistoryFacts.Query.KnownOrigin(b.Id, card.Controller.Id) == false),
                "Rebuilt Choose One options must stay bound to their parent and count as generated");
    }

    private static void ReplyPreservesHandAndOrigins()
    {
        var game = Fixture();
        var boss = game.Player2;
        var original = boss.HandZone.First();
        var coin = Entity.FromCard(boss, Cards.FromId("GAME_005"), zone: boss.HandZone);
        var generated = Entity.FromCard(boss, Cards.FromId("CS2_029"), zone: boss.HandZone);
        var root = FairBotState.Create(game, boss.PlayerId, 73, DeckStyle.Tempo,
            new FairOptions { TrackOwnDeck = true, MaterializeOwnDeckTriggers = true });
        var ended = root.ForReplyEndTurn();
        var reply = ended.Determinize(Enumerable.Repeat("CS2_182", ended.Facts.Opponent.Hand.Count(c => c.Unknown)).ToArray(), 47).ForReply();
        var copy = FairViewTests.Copy(reply);
        var replyBoss = copy.Player2;
        var slots = replyBoss.HandZone.ToArray();
        var known = ended.Facts.Own.Hand;
        DriverTests.Check(!slots.Select(c => c.Id).SequenceEqual(known.Select(c => c.EntityId)),
            "Fixture must renumber boss hand slots");
        DriverTests.Check(reply.ForReplyHand(root.Facts).Select(c => c.EntityId).SequenceEqual(root.Facts.Own.Hand.Select(c => c.EntityId)),
            "Reply evaluation lost or misjoined known boss cards");
        foreach (var card in new[] { original, coin, generated })
        {
            int position = Array.FindIndex(known.ToArray(), c => c.EntityId == card.Id);
            DriverTests.Check(position >= 0 && copy.HistoryFacts.Query.KnownOrigin(slots[position].Id, replyBoss.Id) == (card == original),
                "Reply changed origin belief for " + card.Card.Id);
        }
        DriverTests.Check(replyBoss.DeckZone.Count > 0 && replyBoss.DeckZone.All(c => c.Card.Id == "CS2_182"
            && copy.HistoryFacts.Query.KnownOrigin(c.Id, replyBoss.Id) == true) && reply.Facts.Opponent.DeckAdded.Count == 0,
            "Reply lost materialized deck cards or their origins");
    }

    private static void AssertSameMaskedPhases(FairBotState first, FairBotState second)
    {
        DriverTests.Check(FairViewTests.Fingerprint(first) == FairViewTests.Fingerprint(second)
            && AiFingerprint.Public(first) == AiFingerprint.Public(second),
            "Hidden phase headers or deck cards changed the human fair view");
        foreach (var view in new[] { first, second })
            DriverTests.Check(FairViewTests.Copy(view).IdEntityDic.Values.All(c =>
                c[PayloadRules.Key] != TombsPhaseKey && c[PayloadRules.Key] != TombsPhaseCardKey),
                "Human fair view retained a boss phase payload");
    }

    private static void RunStateStaysPrivate()
    {
        var game = Fixture();
        var variant = Fixture(bossesDefeated: 4);
        DriverTests.Check(TombsRules.BossesDefeated(game) != TombsRules.BossesDefeated(variant), "Fixture must vary run progress");
        foreach (int seat in new[] { game.Player2.PlayerId, game.Player1.PlayerId })
        {
            var first = FairBotState.Create(game, seat, 73, DeckStyle.Tempo);
            var second = FairBotState.Create(variant, seat, 73, DeckStyle.Tempo);
            DriverTests.Check(FairViewTests.Fingerprint(first) == FairViewTests.Fingerprint(second), "Run progress changed a fair view");
            DriverTests.Check(FairViewTests.Copy(first).IdEntityDic.Values.All(c => c[PayloadRules.Key] != RunKey), "Fair view retained run state");
        }
    }
}
