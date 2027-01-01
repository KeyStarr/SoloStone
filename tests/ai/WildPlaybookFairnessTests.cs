using System.Globalization;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class WildPlaybookFairnessTests
{
    private static void Check(bool condition, string message) => DriverTests.Check(condition, message);
    private const string SecretA = "EX1_295"; // Ice Block
    private const string SecretB = "EX1_289"; // Ice Barrier (neither triggers on spells/minion plays)
    private const string Counterspell = "EX1_287"; // Counterspell (for counter/bait tests)

    private static readonly Budget FastGoldenBudget = new Budget(4000, 700, 150, 3, 2, 60, 6);
    private static readonly EmoteProfile QuietEmotes = new EmoteProfile(0, 60);
    private static readonly Personality NeutralPersonality = new Personality(0, 0, 0, 0, QuietEmotes, 0.35, 0, 99);
    private static readonly EvaluatorWeights BaseWeights = new EvaluatorWeights(1.1, 1.0, 2.2, 1.2, 1.8, 4.0, 0, 0, 0, 0, 0, 0);

    private static FairOptions GoldenOptions() => new FairOptions
    {
        TrackOwnDeck = true,
        MaterializeOwnDeckTriggers = true,
        RemoveOpponentSecrets = true
    };

    private static FairOptions UnfairOptions() => new FairOptions
    {
        TrackOwnDeck = true,
        MaterializeOwnDeckTriggers = true,
        RemoveOpponentSecrets = false,
        UnfairFullInfo = true
    };

    private static NpcProfile MakeProfile(string id, string planId, bool unfair = false)
    {
        var profile = new NpcProfile(id, 1, id, planId, "HERO_08", 0, NeutralPersonality, FastGoldenBudget, planId);
        return unfair ? profile.WithUnfairFullInfo(true) : profile;
    }

    private static DeckPlan MakePlan(string id, DeckPlaybook playbook, bool isWild = true) => new DeckPlan(
        id, id,
        Array.Empty<MatchupClasses>(),
        Array.Empty<MulliganRule>(),
        Array.Empty<CardRoleEntry>(),
        Array.Empty<HoldRule>(),
        Array.Empty<RemovalThreshold>(),
        Array.Empty<AggressionPoint>(),
        Array.Empty<PlanHint>(),
        Array.Empty<DiscoverPreference>(),
        Array.Empty<RewindPreference>(),
        BaseWeights,
        playbook,
        isWild: isWild);

    private static Game CreateMatch(CardClass ownClass, int seat, IEnumerable<string> ownDeckSeed, IEnumerable<string> oppDeckSeed = null, int randomSeed = 17)
    {
        var ownCards = PadDeck(ownDeckSeed, "CS2_182");
        var oppCards = PadDeck(oppDeckSeed ?? Array.Empty<string>(), "CS2_200");
        var p1Class = seat == 1 ? ownClass : CardClass.MAGE;
        var p2Class = seat == 2 ? ownClass : CardClass.MAGE;
        var game = new Game(new GameConfig
        {
            Player1HeroClass = p1Class,
            Player2HeroClass = p2Class,
            Player1Deck = (seat == 1 ? ownCards : oppCards).ToList(),
            Player2Deck = (seat == 2 ? ownCards : oppCards).ToList(),
            StartPlayer = 3 - seat, // Opponent acts first so they can play a real Secret on their turn.
            Shuffle = false,
            SkipMulligan = true,
            History = true,
            Logging = false,
            RandomSeed = randomSeed
        });
        game.StartGame();
        foreach (var player in new[] { game.Player1, game.Player2 })
        {
            foreach (var c in player.HandZone.ToArray()) { player.HandZone.Remove(c); player.SetasideZone.Add(c); }
            player.BaseMana = 10;
            player.UsedMana = 0;
        }
        return game;
    }

    private static List<Card> PadDeck(IEnumerable<string> prefix, string filler)
    {
        var list = prefix.Select(id => Cards.FromId(id)).ToList();
        while (list.Count < 30) list.Add(Cards.FromId(filler));
        if (list.Count > 30) list = list.Take(30).ToList();
        return list;
    }

    private static Controller PlayerBySeat(Game game, int seat) => game.Player1.PlayerId == seat ? game.Player1 : game.Player2;

    private static string Authority(Game game) =>
        string.Join("|", game.IdEntityDic.Values.OrderBy(e => e.Id).Select(e =>
            e.Id + ":" + e.Card.Id + ":" + e.Zone?.Type + ":" + e.ZonePosition + ":"
            + string.Join(",", e.NativeTags.OrderBy(t => (int)t.Key).Select(t => (int)t.Key + "=" + t.Value))))
        + "|p1deck:" + string.Join(",", game.Player1.DeckZone.Select(c => c.Id + ":" + c.Card.Id))
        + "|p2deck:" + string.Join(",", game.Player2.DeckZone.Select(c => c.Id + ":" + c.Card.Id))
        + "|p1hand:" + string.Join(",", game.Player1.HandZone.Select(c => c.Id + ":" + c.Card.Id))
        + "|p2hand:" + string.Join(",", game.Player2.HandZone.Select(c => c.Id + ":" + c.Card.Id))
        + "|p1sec:" + string.Join(",", game.Player1.SecretZone.Select(c => c.Id + ":" + c.Card.Id))
        + "|p2sec:" + string.Join(",", game.Player2.SecretZone.Select(c => c.Id + ":" + c.Card.Id))
        + "|turn:" + game.Turn + "|seed:" + game.Seed + "|draws:" + game.RandomDraws + "|clone:" + game.NextCloneIndex;

    // Clones an already-set-up game and mutates opponent hidden hand, opponent unrevealed secret identity,
    // opponent deck cards, deck order (own + opponent), and RNG seed.
    private static Game BuildHiddenTwin(Game source, int seat, string swapSecretTo = SecretB)
    {
        var twin = source.CloneExact(history: true);
        twin.PowerHistory.Full.AddRange(source.PowerHistory.Full);
        var own = PlayerBySeat(twin, seat);
        var opp = own.Opponent;

        string[] altOppHand = { "CS2_032", "EX1_414", "CS2_200", "CS2_029" };
        int idx = 0;
        foreach (var old in opp.HandZone.ToArray())
        {
            string nextId = altOppHand[idx++ % altOppHand.Length];
            if (nextId == old.Card.Id) nextId = "CS2_182";
            opp.HandZone.ChangeEntity(old, Entity.FromCard(opp, Cards.FromId(nextId), id: old.Id));
        }

        foreach (var sec in opp.SecretZone.Where(c => c.IsSecret).ToArray())
        {
            string nextSecret = sec.Card.Id == swapSecretTo ? SecretA : swapSecretTo;
            sec.ActivatedTrigger?.Remove();
            opp.SecretZone.Remove(sec);
            var replaced = Entity.FromCard(opp, Cards.FromId(nextSecret), zone: opp.SecretZone, id: sec.Id);
            replaced.Card.Power?.Trigger?.Activate(replaced);
        }

        foreach (var old in opp.DeckZone.ToArray())
            opp.DeckZone.ChangeEntity(old, Entity.FromCard(opp, Cards.FromId(old.Card.Id == "EX1_414" ? "CS2_182" : "EX1_414"), id: old.Id));

        twin.SetRandomSeed(918273);
        // Deterministic non-identity reversal + shuffle of both unordered decks.
        own.DeckZone.Shuffle();
        opp.DeckZone.Shuffle();
        return twin;
    }

    private static string PlaybookSignature(DeckPlaybook pb) =>
        pb.Kinds + "|"
        + string.Join(",", pb.KeyEngines) + "|"
        + string.Join(",", pb.ComboPieces) + "|"
        + string.Join(",", pb.DiscardPayoffs) + "|"
        + string.Join(",", pb.DiscardEnablers) + "|"
        + string.Join(",", pb.ResurrectPayoffs) + "|"
        + string.Join(",", pb.CubeTargets) + "|"
        + string.Join(",", pb.DisruptionCards);

    private static string DecisionSignature(GoldenDecision d) =>
        d.DriverKind + "|" + d.Stop + "|" + d.Action + "|"
        + d.Value.ToString("R", CultureInfo.InvariantCulture) + "|"
        + string.Join(";", d.Candidates.Select(c => c.Key + "=" + c.Value.ToString("R", CultureInfo.InvariantCulture)));

    private static void AssertFairFieldsIdentical(FairFacts a, FairFacts b, string label)
    {
        Check(a.Own.DeadMinionIds.SequenceEqual(b.Own.DeadMinionIds), label + ": Own.DeadMinionIds diverged");
        Check(a.Opponent.DeadMinionIds.SequenceEqual(b.Opponent.DeadMinionIds), label + ": Opponent.DeadMinionIds diverged");
        Check(a.Own.PlayedCardIds.SequenceEqual(b.Own.PlayedCardIds), label + ": Own.PlayedCardIds diverged");
        Check(a.Opponent.PlayedCardIds.SequenceEqual(b.Opponent.PlayedCardIds), label + ": Opponent.PlayedCardIds diverged");
        Check(a.Own.SpellsPlayedThisTurn == b.Own.SpellsPlayedThisTurn, label + ": Own.SpellsPlayedThisTurn diverged");
        Check(a.Opponent.SpellsPlayedThisTurn == b.Opponent.SpellsPlayedThisTurn, label + ": Opponent.SpellsPlayedThisTurn diverged");
        Check(a.Own.DeckOrderedHighToLow == b.Own.DeckOrderedHighToLow, label + ": Own.DeckOrderedHighToLow diverged");
        Check(a.Opponent.DeckOrderedHighToLow == b.Opponent.DeckOrderedHighToLow, label + ": Opponent.DeckOrderedHighToLow diverged");
        Check(a.OpponentSecretCount == b.OpponentSecretCount, label + ": OpponentSecretCount diverged");
    }

    internal static void Run()
    {
        var failures = new List<string>();
        foreach (Action test in new Action[] {
            FairViewHistoryAndFieldInvariance,
            PlaybookInvarianceAllThirteen,
            DeckOrderedHighToLowPrivacy,
            UnfairFullInfoBoundaryAndNonMutation,
            OrderedDeckSimulationPreservedAcrossReplanSeedAndReply,
            CounteredPolkeltAndOrderInTheCourtSemantics,
            DeadMinionIdsExcludesBurnedAndCounteredMinions,
            IncrementalHistorySummaryCachingAndReplyIsolation,
            ExtraTurnsDetectedAcrossLegacyAndTurnQueuePaths,
            NewFivePlaybooksAndPostureFairViewInvariance,
            TimeWarpExtraTurnLookaheadFairViewInvariance,
            JointMultiSecretSamplingInvariance,
            CarnivorousCubeMeasuredAndLegacyDoubleCopy,
            FairReplierPolicyHiddenHandInvariance,
            FairReplierPolicyNeutralWeightsAndOwnerDrawInvariance,
            FairReplierPolicyOwnerDeckMaskingAndActualScoring,
            CounteredSpellDoesNotIncrementSpellsPlayedThisTurn,
            WildSotaScopeExcludesStandardClassicArenaAndBossDecks
        })
        {
            try { test(); Console.WriteLine("PASS wild playbook fairness: " + test.Method.Name); }
            catch (Exception e) { failures.Add(test.Method.Name + ": " + e); }
        }
        Check(failures.Count == 0, string.Join("\n\n", failures));
        Console.WriteLine("PASS wild playbook fairness: all 4 FairPlayer fields + 18 playbooks fair-view invariant, DeckOrderedHighToLow privacy/reset/ordering, UnfairFullInfo boundary, Okani counter, death filtering, incremental cache, extra-turn queue, joint multi-secret, Cube 2x, fair replier policy, Wild scope");
    }

    // 1a. Real history with deaths on both sides, public plays on both sides, opponent-played unrevealed secrets
    // (different secret played directly in history between twin A and twin B), own spells played this turn, and
    // DeckOrderedHighToLow both false and true.
    private static void FairViewHistoryAndFieldInvariance()
    {
        foreach (int seat in new[] { 1, 2 })
        foreach (bool ordered in new[] { false, true })
        {
            Game BuildWithSecret(string secretId, string[] oppHandIds, string[] oppDeckIds, int rngSeed, bool reverseRemainingOwnDeck)
            {
                // Pad top with identical filler so StartGame + turn-start draws observe the same cards,
                // while distinct remaining cards in the deck get reordered after draws.
                string[] ownDeck = { "CS2_231", "CS2_024", "CS2_182", "CS2_200", "EX1_414", "SCH_428" };
                var g = CreateMatch(CardClass.PALADIN, seat, ownDeck, oppDeckIds, randomSeed: rngSeed);
                var opp = g.CurrentPlayer;
                var own = opp.Opponent;

                // Opponent plays a public minion, plays an unrevealed Secret (different in twin!), and puts a friendly minion on board.
                var oppPublicMinion = Entity.FromCard(opp, Cards.FromId("CS2_231"), zone: opp.HandZone); // Wisp 1/1
                Check(g.Process(PlayCardTask.Minion(opp, oppPublicMinion)), "opp plays public Wisp");
                var oppSecret = Entity.FromCard(opp, Cards.FromId(secretId), zone: opp.HandZone);
                Check(g.Process(PlayCardTask.Spell(opp, oppSecret)), "opp plays secret " + secretId);
                Check(opp.SecretZone.Count(c => c.IsSecret) == 1, "opp secret armed");
                foreach (var hid in oppHandIds) Entity.FromCard(opp, Cards.FromId(hid), zone: opp.HandZone);
                Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn");

                // Clear drawn card into setaside so hand is deterministic across deck orderings.
                foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
                own.BaseMana = 10; own.UsedMana = 0;

                // Play own minion + kill both an enemy minion and a friendly minion so DeadMinionIds is populated on both sides.
                var ownWisp = Entity.FromCard(own, Cards.FromId("CS2_231"), zone: own.HandZone);
                Check(g.Process(PlayCardTask.Minion(own, ownWisp)), "own plays Wisp");
                var pingOwn = Entity.FromCard(own, Cards.FromId("CS2_008"), zone: own.HandZone); // Moonfire
                Check(g.Process(PlayCardTask.Any(own, pingOwn, ownWisp)), "own kills own Wisp");
                var pingOpp = Entity.FromCard(own, Cards.FromId("CS2_008"), zone: own.HandZone); // Moonfire
                Check(g.Process(PlayCardTask.Any(own, pingOpp, oppPublicMinion)), "own kills opp Wisp");

                if (ordered)
                {
                    var polkelt = Entity.FromCard(own, Cards.FromId("SCH_428"), zone: own.HandZone);
                    Check(g.Process(PlayCardTask.Minion(own, polkelt)), "own plays Polkelt");
                }

                // Reorder remaining own deck cards after draws to prove unordered deck invariance.
                if (reverseRemainingOwnDeck)
                    own.DeckZone.Shuffle();

                // Put playable cards in own hand for evaluation & search.
                own.UsedMana = 0;
                Entity.FromCard(own, Cards.FromId("EX1_365"), zone: own.HandZone); // Holy Wrath
                Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.HandZone); // Yeti
                return g;
            }

            var gameA = BuildWithSecret(SecretA, new[] { "CS2_029", "CS2_024", "CS2_182" }, new[] { "CS2_200", "CS2_032" }, rngSeed: 19, reverseRemainingOwnDeck: false);
            var gameB = BuildWithSecret(SecretB, new[] { "CS2_032", "EX1_414", "CS2_200" }, new[] { "EX1_414", "CS2_231" }, rngSeed: 777, reverseRemainingOwnDeck: true);
            // Also mutate gameB's decks directly to prove arbitrary unordered deck order invariance.
            gameB.Player1.DeckZone.Shuffle();
            gameB.Player2.DeckZone.Shuffle();

            string beforeA = Authority(gameA);
            var viewA = FairBotState.Create(gameA, seat, 101, DeckStyle.Combo, GoldenOptions());
            var viewB = FairBotState.Create(gameB, seat, 101, DeckStyle.Combo, GoldenOptions());

            // Verify all 4 new fields are populated and free of secret leaks.
            Check(viewA.Facts.Own.DeadMinionIds.Contains("CS2_231"), "Own.DeadMinionIds missing dead Wisp");
            Check(viewA.Facts.Opponent.DeadMinionIds.Contains("CS2_231"), "Opponent.DeadMinionIds missing dead Wisp");
            Check(viewA.Facts.Own.PlayedCardIds.Contains("CS2_231") && viewA.Facts.Own.PlayedCardIds.Contains("CS2_008"), "Own.PlayedCardIds missing public plays");
            Check(viewA.Facts.Opponent.PlayedCardIds.Contains("CS2_231"), "Opponent.PlayedCardIds missing public Wisp");
            Check(!viewA.Facts.Opponent.PlayedCardIds.Contains(SecretA) && !viewA.Facts.Opponent.PlayedCardIds.Contains(SecretB),
                "Opponent.PlayedCardIds leaked unrevealed secret identity");
            Check(viewA.Facts.Own.SpellsPlayedThisTurn == 2, "Own.SpellsPlayedThisTurn expected 2, got " + viewA.Facts.Own.SpellsPlayedThisTurn);
            Check(viewA.Facts.Own.DeckOrderedHighToLow == ordered,
                $"Own.DeckOrderedHighToLow mismatch (seat={seat}, expected={ordered}, actual={viewA.Facts.Own.DeckOrderedHighToLow}, materialize=true)");
            Check(!viewA.Facts.Opponent.DeckOrderedHighToLow, "Opponent.DeckOrderedHighToLow must be false");

            AssertFairFieldsIdentical(viewA.Facts, viewB.Facts, $"history-fields(seat={seat},ordered={ordered})");
            Check(FairViewTests.FactsFingerprint(viewA) == FairViewTests.FactsFingerprint(viewB),
                $"FairFacts fingerprint diverged on hidden twin (seat={seat}, ordered={ordered})");
            Check(FairViewTests.Fingerprint(viewA) == FairViewTests.Fingerprint(viewB),
                $"Full FairBotState fingerprint diverged on hidden twin (seat={seat}, ordered={ordered})");
            Check(beforeA == Authority(gameA), "FairBotState.Create mutated authoritative game");
        }
    }

    private sealed class PlaybookFixture
    {
        public readonly PlaybookKind Kind;
        public readonly CardClass Class;
        public readonly bool IsAggro, IsCombo;
        public readonly string[] DeckIds;
        public readonly string[] HandIds;
        public readonly string[] BoardIds;
        public readonly string[] PlayedHistoryIds;
        public readonly string[] DeadMinionIds;
        public readonly string WeaponId;

        public PlaybookFixture(PlaybookKind kind, CardClass cls, string[] deckIds, string[] handIds,
            string[] boardIds = null, string[] playedHistoryIds = null, string[] deadMinionIds = null,
            string weaponId = null, bool isAggro = false, bool isCombo = false)
        {
            Kind = kind; Class = cls; DeckIds = deckIds; HandIds = handIds;
            BoardIds = boardIds ?? Array.Empty<string>();
            PlayedHistoryIds = playedHistoryIds ?? Array.Empty<string>();
            DeadMinionIds = deadMinionIds ?? Array.Empty<string>();
            WeaponId = weaponId; IsAggro = isAggro; IsCombo = isCombo;
        }
    }

    // 1b. All 13 DeckPlaybook kinds: infer, evaluate, ActionOrderBonus, BucketKey, and GoldenPilot.Decide invariance.
    private static void PlaybookInvarianceAllThirteen()
    {
        var fixtures = new[]
        {
            new PlaybookFixture(PlaybookKind.KingsbaneWeapon, CardClass.ROGUE,
                deckIds: new[] { "LOOT_542", "LOOT_033", "CS2_074", "ICC_233", "CS2_182" },
                handIds: new[] { "CS2_074", "ICC_233", "CS2_182" },
                weaponId: "LOOT_542"),
            new PlaybookFixture(PlaybookKind.ShudderwockCombo, CardClass.SHAMAN,
                deckIds: new[] { "GIL_820", "LOOT_358", "FP1_030", "DED_509", "SW_115", "CS2_182" },
                handIds: new[] { "GIL_820", "DED_509", "CS2_182" },
                playedHistoryIds: new[] { "FP1_030" }),
            new PlaybookFixture(PlaybookKind.HolyWrathCombo, CardClass.PALADIN,
                deckIds: new[] { "EX1_365", "MAW_016", "SCH_428", "TRL_300", "TRL_302", "GIL_815" },
                handIds: new[] { "EX1_365", "SCH_428", "TRL_302" }),
            new PlaybookFixture(PlaybookKind.WaygateSpellChain, CardClass.MAGE,
                deckIds: new[] { "UNG_028", "EX1_295", "EX1_608", "DAL_603", "SCH_352", "CS2_024", "CS2_027" },
                handIds: new[] { "EX1_608", "CS2_024", "CS2_027" },
                playedHistoryIds: new[] { "CS2_024" }),
            new PlaybookFixture(PlaybookKind.KaelthasSpellChain, CardClass.DRUID,
                deckIds: new[] { "BT_255", "CS2_008", "CS2_029", "CS2_032", "CS2_182" },
                handIds: new[] { "CS2_008", "CS2_032", "CS2_182" },
                boardIds: new[] { "BT_255" },
                playedHistoryIds: new[] { "CS2_008" }),
            new PlaybookFixture(PlaybookKind.ArannaFatigueQuest, CardClass.DEMONHUNTER,
                deckIds: new[] { "VAC_501", "SW_039", "CS2_182", "CS2_200" },
                handIds: new[] { "VAC_501", "CS2_182" }),
            new PlaybookFixture(PlaybookKind.MillFatigue, CardClass.ROGUE,
                deckIds: new[] { "EX1_050", "BRM_007", "NEW1_004", "EX1_144", "LOE_077", "CS2_182" },
                handIds: new[] { "EX1_050", "NEW1_004", "CS2_182" }),
            new PlaybookFixture(PlaybookKind.DemonSeedQuest, CardClass.WARLOCK,
                deckIds: new[] { "SW_091", "EX1_302", "EX1_319", "CS2_062", "CS2_182" },
                handIds: new[] { "EX1_319", "CS2_062", "CS2_182" },
                playedHistoryIds: new[] { "SW_091" }),
            new PlaybookFixture(PlaybookKind.DiscardSynergy, CardClass.WARLOCK,
                deckIds: new[] { "KAR_089", "BT_300", "BT_301", "EX1_308", "KAR_205", "CS2_182" },
                handIds: new[] { "KAR_089", "EX1_308", "KAR_205" }),
            new PlaybookFixture(PlaybookKind.FaceClockAggro, CardClass.MAGE,
                deckIds: new[] { "CFM_637", "CS2_146", "CS2_029", "CS2_024", "CS2_182" },
                handIds: new[] { "CS2_029", "CS2_024", "CS2_146" },
                boardIds: new[] { "CS2_182" },
                isAggro: true),
            new PlaybookFixture(PlaybookKind.ResurrectBigCheat, CardClass.PRIEST,
                deckIds: new[] { "ICC_235", "ICC_213", "LOOT_507", "EX1_414", "FP1_012", "CS2_231" },
                handIds: new[] { "ICC_213", "CS2_231", "CS2_182" },
                deadMinionIds: new[] { "EX1_414" }),
            new PlaybookFixture(PlaybookKind.CubeDeathrattle, CardClass.WARLOCK,
                deckIds: new[] { "LOOT_161", "LOOT_017", "LOOT_368", "LOOT_420", "OG_133", "ICC_831" },
                handIds: new[] { "LOOT_161", "LOOT_017", "OG_133" },
                boardIds: new[] { "LOOT_368" },
                deadMinionIds: new[] { "LOOT_368" }),
            new PlaybookFixture(PlaybookKind.DisruptionControl, CardClass.MAGE,
                deckIds: new[] { "WW_0700", "CFM_790", "WC_030", "FP1_030", "LOOT_516", "CS2_024" },
                handIds: new[] { "CFM_790", "FP1_030", "LOOT_516" },
                boardIds: new[] { "CS2_182" }),
            new PlaybookFixture(PlaybookKind.RazaAnduin, CardClass.PRIEST,
                deckIds: new[] { "CFM_020", "ICC_830", "LOE_011", "CS2_231" },
                handIds: new[] { "CFM_020", "ICC_830", "CS2_231" }),
            new PlaybookFixture(PlaybookKind.MiracleSpellDiscount, CardClass.ROGUE,
                deckIds: new[] { "EX1_095", "EX1_145", "CS2_008", "CS2_182" },
                handIds: new[] { "CS2_008", "CS2_008" },
                boardIds: new[] { "EX1_095" }),
            new PlaybookFixture(PlaybookKind.QuestlineTempoBurn, CardClass.HUNTER,
                deckIds: new[] { "SW_322", "CS2_029", "CS2_182" },
                handIds: new[] { "SW_322", "CS2_029" }),
            new PlaybookFixture(PlaybookKind.RenoValuePile, CardClass.WARLOCK,
                deckIds: new[] { "LOE_011", "ULD_003", "CS2_182" },
                handIds: new[] { "LOE_011", "ULD_003" }),
            new PlaybookFixture(PlaybookKind.TribalSynergyBoard, CardClass.SHAMAN,
                deckIds: new[] { "GIL_692", "REV_921", "OG_028", "CS2_182" },
                handIds: new[] { "REV_921", "OG_028" },
                boardIds: new[] { "CS2_052" })
        };

        // Ensure all 18 non-None PlaybookKind flags are covered.
        PlaybookKind covered = PlaybookKind.None;
        foreach (var f in fixtures) covered |= f.Kind;
        foreach (PlaybookKind k in Enum.GetValues(typeof(PlaybookKind)))
            if (k != PlaybookKind.None) Check((covered & k) != 0, "Missing playbook coverage for " + k);

        foreach (var fx in fixtures)
        {
            var pbA = DeckPlaybook.Infer(fx.DeckIds, fx.IsAggro, fx.IsCombo);
            var pbB = DeckPlaybook.Infer(fx.DeckIds.Reverse(), fx.IsAggro, fx.IsCombo);
            Check(pbA.Has(fx.Kind), "DeckPlaybook.Infer failed to infer " + fx.Kind);
            Check(PlaybookSignature(pbA) == PlaybookSignature(pbB), "DeckPlaybook.Infer order sensitivity on " + fx.Kind);

            const int seat = 1;
            var game = CreateMatch(fx.Class, seat, fx.DeckIds, new[] { "CS2_200", "CS2_029", "CS2_024" }, randomSeed: 31 + (int)fx.Kind);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;

            // Opponent plays an unrevealed secret and holds hidden cards.
            var oppSec = Entity.FromCard(opp, Cards.FromId(SecretA), zone: opp.HandZone);
            Check(game.Process(PlayCardTask.Spell(opp, oppSec)), fx.Kind + ": opp secret play");
            foreach (var h in new[] { "CS2_029", "CS2_024", "CS2_182" }) Entity.FromCard(opp, Cards.FromId(h), zone: opp.HandZone);
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.BoardZone);
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, fx.Kind + ": end opp turn");

            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;

            // Seed real played history so PlayedCardIds and SpellsPlayedThisTurn are exercised.
            foreach (var pid in fx.PlayedHistoryIds)
            {
                var card = Entity.FromCard(own, Cards.FromId(pid), zone: own.HandZone);
                IPlayable target = card.Card.Id == "CS2_024" || card.Card.Id == "CS2_008" ? opp.Hero : null;
                Check(game.Process(PlayCardTask.Any(own, card, target)), fx.Kind + ": seed played history " + pid);
                own.UsedMana = 0;
            }

            // Seed real deaths so DeadMinionIds is populated through normal HistoryFacts.
            foreach (var did in fx.DeadMinionIds)
            {
                var m = (Minion)Entity.FromCard(own, Cards.FromId(did), zone: own.BoardZone);
                m.Damage = m.Health + 10;
                game.DeathProcessingAndAuraUpdate();
            }
            if (fx.DeadMinionIds.Length == 0)
            {
                var fodder = (Minion)Entity.FromCard(own, Cards.FromId("CS2_231"), zone: own.BoardZone);
                fodder.Damage = 5;
                game.DeathProcessingAndAuraUpdate();
            }

            if (fx.WeaponId != null)
            {
                var w = Entity.FromCard(own, Cards.FromId(fx.WeaponId), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Any(own, w)), fx.Kind + ": equip weapon " + fx.WeaponId);
                own.UsedMana = 0;
            }

            foreach (var bid in fx.BoardIds)
            {
                var bm = (Minion)Entity.FromCard(own, Cards.FromId(bid), zone: own.BoardZone);
                bm.IsExhausted = false;
            }
            foreach (var hid in fx.HandIds)
                Entity.FromCard(own, Cards.FromId(hid), zone: own.HandZone);

            own.BaseMana = 10; own.UsedMana = 0;
            if (fx.Kind == PlaybookKind.FaceClockAggro) opp.Hero.Damage = 18;

            var twin = BuildHiddenTwin(game, seat);
            string beforeGame = Authority(game);
            string beforeTwin = Authority(twin);

            var plan = MakePlan("test-" + fx.Kind, pbA);
            var profile = MakeProfile("npc.fair." + fx.Kind, plan.Id, unfair: false);
            Check(!profile.UnfairFullInfo, "Standard profile must have UnfairFullInfo == false");

            var pilotA = new GoldenPilot(profile, plan);
            var pilotB = new GoldenPilot(profile, plan);
            int seed = 700 + (int)fx.Kind;

            var viewA = pilotA.Options.FairViewFactory(game, seat, seed, DeckStyle.Combo);
            var viewB = pilotB.Options.FairViewFactory(twin, seat, seed, DeckStyle.Combo);
            Check(!viewA.IsUnfairFullInfo && !viewB.IsUnfairFullInfo, fx.Kind + ": standard pilot created unfair view");

            AssertFairFieldsIdentical(viewA.Facts, viewB.Facts, fx.Kind.ToString());
            Check(FairViewTests.FactsFingerprint(viewA) == FairViewTests.FactsFingerprint(viewB), fx.Kind + ": FairFacts diverged");
            Check(FairViewTests.Fingerprint(viewA) == FairViewTests.Fingerprint(viewB), fx.Kind + ": FairBotState fingerprint diverged");

            var evalA = DeckPlanEvaluator.ForProfile(plan, profile);
            var evalB = DeckPlanEvaluator.ForProfile(plan, profile);
            evalA.ArchetypePlaybooks = true;
            evalB.ArchetypePlaybooks = true;
            double scoreA = evalA.Evaluate(viewA.Facts);
            double scoreB = evalB.Evaluate(viewB.Facts);
            Check(BitConverter.DoubleToInt64Bits(scoreA) == BitConverter.DoubleToInt64Bits(scoreB),
                $"{fx.Kind}: DeckPlanEvaluator.Evaluate diverged ({scoreA:R} vs {scoreB:R})");
            Check(DeckPlaybook.BucketKey(viewA.Facts, pbA) == DeckPlaybook.BucketKey(viewB.Facts, pbA),
                fx.Kind + ": BucketKey diverged");
            Check(viewA.Actions.Length == viewB.Actions.Length, fx.Kind + ": legal action count diverged");
            for (int i = 0; i < viewA.Actions.Length; i++)
            {
                Check(viewA.Actions[i].Equals(viewB.Actions[i]), fx.Kind + ": legal action mismatch at " + i);
                double bonusA = DeckPlaybook.ActionOrderBonus(viewA.Facts, viewA.Actions[i], pbA);
                double bonusB = DeckPlaybook.ActionOrderBonus(viewB.Facts, viewB.Actions[i], pbA);
                Check(BitConverter.DoubleToInt64Bits(bonusA) == BitConverter.DoubleToInt64Bits(bonusB),
                    fx.Kind + ": ActionOrderBonus diverged on " + viewA.Actions[i]);
            }

            var ctxA = new GoldenContext(game.Turn, 1, seed, profile, pilotA.PublicInputs);
            var ctxB = new GoldenContext(twin.Turn, 1, seed, profile, pilotB.PublicInputs);
            var decA = pilotA.Decide(viewA, ctxA);
            var decB = pilotB.Decide(viewB, ctxB);
            Check(decA.Action.Equals(decB.Action),
                $"{fx.Kind}: GoldenPilot.Decide chose different actions ({decA.Action} vs {decB.Action})");
            Check(DecisionSignature(decA) == DecisionSignature(decB),
                $"{fx.Kind}: GoldenPilot.Decide signature diverged ({DecisionSignature(decA)} vs {DecisionSignature(decB)})");

            Check(beforeGame == Authority(game), fx.Kind + ": standard GoldenPilot mutated authoritative game");
            Check(beforeTwin == Authority(twin), fx.Kind + ": standard GoldenPilot mutated twin game");
        }
    }

    // 2. DeckOrderedHighToLow privacy & reset semantics.
    private static void DeckOrderedHighToLowPrivacy()
    {
        foreach (int seat in new[] { 1, 2 })
        {
            // 2a. Pre-sorted real deck (both high-to-low draw order and reverse) must report DeckOrderedHighToLow == false.
            foreach (bool descendingDrawOrder in new[] { true, false })
            {
                string[] cards = { "CS2_231", "CS2_024", "CS2_182", "CS2_200", "CS2_032", "EX1_414" }; // Costs 0,2,4,6,7,8
                var deckIds = new List<string>();
                for (int i = 0; i < 30; i++) deckIds.Add(cards[i / 5]);
                // Game reverses configured decks when Shuffle=false so index 0 is drawn first (top = DeckZone.Last()).
                // Thus descending cost in deckIds gives high-to-low draw order (ascending cost in DeckZone).
                if (descendingDrawOrder) deckIds.Reverse();

                var game = CreateMatch(CardClass.PALADIN, seat, deckIds, deckIds);
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "advance to own turn");

                // Verify the real engine deck is strictly monotonic in cost in the requested direction.
                var realCosts = own.DeckZone.Select(c => c.Cost).ToArray();
                bool monotonic = descendingDrawOrder
                    ? Enumerable.Range(1, realCosts.Length - 1).All(i => realCosts[i] >= realCosts[i - 1])
                    : Enumerable.Range(1, realCosts.Length - 1).All(i => realCosts[i] <= realCosts[i - 1]);
                Check(monotonic && realCosts.First() != realCosts.Last(),
                    $"Fixture real deck should be sorted monotonically (descDraw={descendingDrawOrder}, costs={string.Join(",", realCosts)})");

                foreach (var opts in new[] { new FairOptions(), GoldenOptions() })
                {
                    var view = FairBotState.Create(game, seat, 201, DeckStyle.Combo, opts);
                    Check(!view.Facts.Own.DeckOrderedHighToLow,
                        $"Naturally sorted deck leaked DeckOrderedHighToLow=true (seat={seat}, descDraw={descendingDrawOrder})");
                    Check(!view.Facts.Opponent.DeckOrderedHighToLow,
                        $"Opponent DeckOrderedHighToLow must be false (seat={seat})");
                }
            }

            // 2b. Opponent plays MAW_016 / SCH_428 -> opponent.DeckOrderedHighToLow MUST stay false from own's view.
            foreach (string orderCardId in new[] { "MAW_016", "SCH_428" })
            {
                var game = CreateMatch(CardClass.PALADIN, seat, new[] { "CS2_231", "CS2_182", "EX1_414" }, new[] { "CS2_231", "CS2_182", "EX1_414" });
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                var oppOrder = Entity.FromCard(opp, Cards.FromId(orderCardId), zone: opp.HandZone);
                Check(game.Process(PlayCardTask.Any(opp, oppOrder)), "opp plays " + orderCardId);
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "advance to own turn after opp " + orderCardId);

                foreach (var opts in new[] { new FairOptions(), GoldenOptions() })
                {
                    var ownView = FairBotState.Create(game, seat, 202, DeckStyle.Combo, opts);
                    Check(!ownView.Facts.Opponent.DeckOrderedHighToLow,
                        $"Opponent.DeckOrderedHighToLow must stay false after opponent played {orderCardId} (seat={seat})");
                    Check(!ownView.Facts.Own.DeckOrderedHighToLow,
                        $"Own.DeckOrderedHighToLow must stay false when only opponent played {orderCardId} (seat={seat})");

                    // From opponent's own perspective, own == true so DeckOrderedHighToLow is true for opponent.
                    var oppView = FairBotState.Create(game, opp.PlayerId, 202, DeckStyle.Combo, opts);
                    Check(oppView.Facts.Own.DeckOrderedHighToLow,
                        $"Player who played {orderCardId} should see own DeckOrderedHighToLow=true (seat={seat}, materialize={opts.MaterializeOwnDeckTriggers})");
                    Check(!oppView.Facts.Opponent.DeckOrderedHighToLow,
                        $"Opponent field should still be false from opponent view");
                }
            }

            // 2c. Own plays MAW_016 or SCH_428 -> becomes true; shuffle/deck-addition (BRM_007 / GIL_815) -> resets to false.
            foreach (var (orderCardId, shuffleCardId) in new[] { ("MAW_016", "BRM_007"), ("SCH_428", "GIL_815") })
            {
                var game = CreateMatch(CardClass.PALADIN, seat, new[] { "CS2_231", "CS2_024", "CS2_182", "EX1_414" });
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn for " + orderCardId);
                foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
                own.BaseMana = 10; own.UsedMana = 0;

                var friendlyMinion = (Minion)Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.BoardZone);
                var orderCard = Entity.FromCard(own, Cards.FromId(orderCardId), zone: own.HandZone);

                var beforeView = FairBotState.Create(game, seat, 203, DeckStyle.Combo, GoldenOptions());
                Check(!beforeView.Facts.Own.DeckOrderedHighToLow, "DeckOrderedHighToLow must be false before " + orderCardId);

                // For SCH_428 (no draw), verify simulated Apply() also flips DeckOrderedHighToLow to true inside search.
                if (orderCardId == "SCH_428")
                {
                    var simPlay = beforeView.Actions.First(a => a.Source == orderCard.Id);
                    var simAfter = beforeView.Apply(simPlay);
                    Check(simAfter.Facts.Own.DeckOrderedHighToLow, "Simulated SCH_428 Apply must set DeckOrderedHighToLow=true");
                }

                Check(game.Process(PlayCardTask.Any(own, orderCard)), "own plays " + orderCardId);
                own.UsedMana = 0;

                foreach (var opts in new[] { new FairOptions(), GoldenOptions() })
                {
                    var afterOrder = FairBotState.Create(game, seat, 204, DeckStyle.Combo, opts);
                    Check(afterOrder.Facts.Own.DeckOrderedHighToLow,
                        $"Own.DeckOrderedHighToLow must be true after playing {orderCardId} (seat={seat}, materialize={opts.MaterializeOwnDeckTriggers})");
                    Check(!afterOrder.Facts.Opponent.DeckOrderedHighToLow,
                        $"Opponent.DeckOrderedHighToLow must stay false after own played {orderCardId}");
                }

                // Opponent shuffling into OPPONENT's own deck must NOT clear own.DeckOrderedHighToLow.
                Check(game.Process(EndTurnTask.Any(own)) && game.CurrentPlayer == opp, "opp turn shuffle check");
                opp.BaseMana = 10; opp.UsedMana = 0;
                var oppTarget = Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.BoardZone);
                var oppBanker = Entity.FromCard(opp, Cards.FromId("GIL_815"), zone: opp.HandZone);
                Check(game.Process(PlayCardTask.Any(opp, oppBanker, oppTarget)), "opp plays Baleful Banker");
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "back to own turn");
                Check(FairBotState.Create(game, seat, 205, DeckStyle.Combo, GoldenOptions()).Facts.Own.DeckOrderedHighToLow,
                    "Opponent shuffling into opponent's deck must not reset own.DeckOrderedHighToLow");

                // Now own shuffles/adds a card into own's deck via BRM_007 (Gang Up) or GIL_815 (Baleful Banker).
                own.BaseMana = 10; own.UsedMana = 0;
                var shuffleCard = Entity.FromCard(own, Cards.FromId(shuffleCardId), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Any(own, shuffleCard, friendlyMinion)), $"own plays {shuffleCardId} on friendly minion");

                foreach (var opts in new[] { new FairOptions(), GoldenOptions() })
                {
                    var afterShuffle = FairBotState.Create(game, seat, 206, DeckStyle.Combo, opts);
                    Check(!afterShuffle.Facts.Own.DeckOrderedHighToLow,
                        $"Own.DeckOrderedHighToLow must reset to false after {shuffleCardId} (seat={seat})");
                }
            }

            // 2d. Countered MAW_016 must NOT set DeckOrderedHighToLow to true.
            {
                var game = CreateMatch(CardClass.PALADIN, seat, new[] { "CS2_231", "CS2_182", "EX1_414" });
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                var cs = Entity.FromCard(opp, Cards.FromId(Counterspell), zone: opp.HandZone); // Counterspell
                Check(game.Process(PlayCardTask.Spell(opp, cs)), "opp arms Counterspell");
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn vs Counterspell");
                own.BaseMana = 10; own.UsedMana = 0;
                var orderSpell = Entity.FromCard(own, Cards.FromId("MAW_016"), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Spell(own, orderSpell)), "own casts MAW_016 into Counterspell");
                Check(!opp.SecretZone.Any(c => c.IsSecret), "Counterspell should have fired");
                var afterCounter = FairBotState.Create(game, seat, 207, DeckStyle.Combo, GoldenOptions());
                Check(!afterCounter.Facts.Own.DeckOrderedHighToLow, "Countered MAW_016 must not set DeckOrderedHighToLow=true");
            }
        }
    }

    // Opt-in UnfairFullInfo = true boundary, non-mutation of authoritative source, ReplyModel exact world,
    // and default UnfairFullInfo == false zero-leak guarantee.
    private static void UnfairFullInfoBoundaryAndNonMutation()
    {
        // Verify default flags are strictly false and WithUnfairFullInfo is immutable.
        Check(!new FairOptions().UnfairFullInfo, "Default FairOptions.UnfairFullInfo must be false");
        foreach (var catalogProfile in NpcCatalog.All)
            Check(!catalogProfile.UnfairFullInfo, "Catalog profile must default to UnfairFullInfo=false: " + catalogProfile.Id);
        var baseProfile = MakeProfile("npc.boundary", "plan.boundary", unfair: false);
        Check(!baseProfile.UnfairFullInfo, "New NpcProfile must default to UnfairFullInfo=false");
        var unfairProf = baseProfile.WithUnfairFullInfo(true);
        Check(!baseProfile.UnfairFullInfo && unfairProf.UnfairFullInfo, "WithUnfairFullInfo(true) must not mutate base profile");
        Check(!unfairProf.WithUnfairFullInfo(false).UnfairFullInfo && unfairProf.UnfairFullInfo, "WithUnfairFullInfo(false) must return fair copy");

        foreach (int seat in new[] { 1, 2 })
        {
            string[] ownOrderedDeck = { "CS2_231", "CS2_024", "CS2_182", "CS2_200", "CS2_032", "EX1_414" };
            string[] oppOrderedDeck = { "EX1_414", "CS2_032", "CS2_200", "CS2_182", "CS2_024", "CS2_231" };
            var game = CreateMatch(CardClass.MAGE, seat, ownOrderedDeck, oppOrderedDeck, randomSeed: 41);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;

            var oppIceBlock = Entity.FromCard(opp, Cards.FromId(SecretA), zone: opp.HandZone);
            Check(game.Process(PlayCardTask.Spell(opp, oppIceBlock)), "opp arms Ice Block");
            string[] realOppHand = { "CS2_029", "CS2_024", "EX1_414" };
            foreach (var hid in realOppHand) Entity.FromCard(opp, Cards.FromId(hid), zone: opp.HandZone);
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "advance to own turn");

            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;
            var fireball = Entity.FromCard(own, Cards.FromId("CS2_029"), zone: own.HandZone);
            Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.HandZone);
            opp.Hero.Damage = 24; // 6 HP left: Fireball triggers Ice Block if secret is live.

            string beforeAuth = Authority(game);
            byte[] beforeSnapshot = game.SaveSnapshot();
            string[] expectedOwnDeckIds = own.DeckZone.Select(c => c.Card.Id).ToArray();
            string[] expectedOppDeckIds = opp.DeckZone.Select(c => c.Card.Id).ToArray();

            var unfairView = FairBotState.Create(game, seat, 301, DeckStyle.Tempo, UnfairOptions());
            Check(unfairView.IsUnfairFullInfo, "Unfair view must report IsUnfairFullInfo == true");
            Check(unfairView.Facts.Opponent.Hand.All(c => !c.Unknown), "Unfair view must reveal opponent hand cards");
            Check(unfairView.Facts.Opponent.Hand.Select(c => c.CardId).SequenceEqual(realOppHand),
                "Unfair view opponent hand must match real authoritative hand order");
            Check(unfairView.Facts.OpponentSecretCount == 1 && unfairView.Facts.Opponent.SecretEntityIds.Count == 1,
                "Unfair view must expose opponent secret count and entity id");

            var unfairCopy = FairViewTests.Copy(unfairView);
            var unfairOwn = PlayerBySeat(unfairCopy, seat);
            var unfairOpp = unfairOwn.Opponent;
            Check(unfairOpp.SecretZone.Count(c => c.IsSecret && c.Card.Id == SecretA && c.ActivatedTrigger != null) == 1,
                "Unfair view must keep real opponent secret live and armed");
            Check(unfairOwn.DeckZone.Select(c => c.Card.Id).SequenceEqual(expectedOwnDeckIds),
                "Unfair view must preserve own deck order");
            Check(unfairOpp.DeckZone.Select(c => c.Card.Id).SequenceEqual(expectedOppDeckIds),
                "Unfair view must preserve opponent deck order");

            var reseeded = unfairView.WithArtificialSeed(7);
            Check(reseeded.IsUnfairFullInfo, "WithArtificialSeed must preserve IsUnfairFullInfo");
            Check(PlayerBySeat(FairViewTests.Copy(reseeded), seat).DeckZone.Select(c => c.Card.Id).SequenceEqual(expectedOwnDeckIds),
                "WithArtificialSeed on unfair view must preserve own deck order");

            var fbAction = unfairView.Actions.First(a => a.Source == fireball.Id && a.Target == opp.Hero.Id);
            var afterFbUnfair = unfairView.Apply(fbAction);
            Check(afterFbUnfair.IsUnfairFullInfo, "Apply must preserve IsUnfairFullInfo");
            Check(afterFbUnfair.Facts.Own.PlayState != PlayState.WON && afterFbUnfair.Facts.Opponent.Hero.Immune,
                "Unfair view must trigger real opponent Ice Block on lethal Fireball");

            var plan = MakePlan("plan.unfair." + seat, DeckPlaybook.Empty);
            var unfairProfile = MakeProfile("npc.unfair." + seat, plan.Id, unfair: true);
            var unfairPilot = new GoldenPilot(unfairProfile, plan);
            var pilotUnfairView = unfairPilot.Options.FairViewFactory(game, seat, 301, DeckStyle.Tempo);
            Check(pilotUnfairView.IsUnfairFullInfo, "GoldenPilot with UnfairFullInfo profile must build unfair view");
            Check(pilotUnfairView.Facts.Opponent.Hand.Select(c => c.CardId).SequenceEqual(realOppHand),
                "GoldenPilot unfair view must reveal real opponent hand");
            var unfairDecision = unfairPilot.Decide(pilotUnfairView, new GoldenContext(game.Turn, 1, 301, unfairProfile, unfairPilot.PublicInputs));
            Check(pilotUnfairView.Actions.Any(a => a.Equals(unfairDecision.Action)), "Unfair GoldenPilot must return a legal action");

            Check(beforeAuth == Authority(game), "UnfairFullInfo view/search mutated authoritative game state");
            Check(beforeSnapshot.SequenceEqual(game.SaveSnapshot()), "UnfairFullInfo view/search mutated authoritative snapshot bytes");

            // Default FairOptions / standard GoldenPilot (UnfairFullInfo == false) must never leak hidden state.
            var stdProfile = MakeProfile("npc.std." + seat, plan.Id, unfair: false);
            var stdPilot = new GoldenPilot(stdProfile, plan);
            var fairView = stdPilot.Options.FairViewFactory(game, seat, 301, DeckStyle.Tempo);
            Check(!fairView.IsUnfairFullInfo, "Standard view must have IsUnfairFullInfo == false");
            Check(fairView.Facts.Opponent.Hand.All(c => c.Unknown && c.CardId == null),
                "Standard view leaked opponent hand identity");
            Check(!FairViewTests.Copy(fairView).IdEntityDic.Values.Any(c => c.Card.Id == SecretA),
                "Standard view leaked opponent secret identity");
            Check(fairView.Facts.OpponentSecretCount == 1, "Standard view must still track public secret count");
            var afterFbFair = fairView.Apply(fairView.Actions.First(a => a.Source == fireball.Id && a.Target == opp.Hero.Id));
            Check(afterFbFair.Facts.Own.PlayState == PlayState.WON, "Standard fair view removes opponent secrets");

            var twin = BuildHiddenTwin(game, seat, swapSecretTo: SecretB);
            var stdPilotTwin = new GoldenPilot(stdProfile, plan);
            var fairTwinView = stdPilotTwin.Options.FairViewFactory(twin, seat, 301, DeckStyle.Tempo);
            Check(FairViewTests.Fingerprint(fairView) == FairViewTests.Fingerprint(fairTwinView),
                "Standard mode leaked hidden hand/secret/deck into fair view");
            var stdDecA = stdPilot.Decide(fairView, new GoldenContext(game.Turn, 1, 301, stdProfile, stdPilot.PublicInputs));
            var stdDecB = stdPilotTwin.Decide(fairTwinView, new GoldenContext(twin.Turn, 1, 301, stdProfile, stdPilotTwin.PublicInputs));
            Check(DecisionSignature(stdDecA) == DecisionSignature(stdDecB), "Standard mode GoldenPilot leaked hidden info");
            Check(beforeAuth == Authority(game), "Standard search mutated authoritative game");
        }

        // ReplyModel on IsUnfairFullInfo == true (1 exact world against actual opponent hand) vs standard sampling.
        {
            var game = CreateMatch(CardClass.MAGE, 1, new[] { "CS2_182", "CS2_200" }, new[] { "CS2_182", "CS2_200" }, randomSeed: 53);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;
            Entity.FromCard(opp, Cards.FromId("CS2_029"), zone: opp.HandZone);
            Entity.FromCard(opp, Cards.FromId("CS2_029"), zone: opp.HandZone);
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn for ReplyModel check");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;
            own.Hero.Damage = 18; // 12 HP remaining -> double Fireball is exact lethal!

            string beforeReply = Authority(game);
            byte[] beforeReplyBytes = game.SaveSnapshot();

            var plan = MakePlan("plan.reply", DeckPlaybook.Empty);
            var unfairProfile = MakeProfile("npc.reply.unfair", plan.Id, unfair: true);
            var fairProfile = MakeProfile("npc.reply.fair", plan.Id, unfair: false);
            var eval = DeckPlanEvaluator.ForProfile(plan, unfairProfile);

            var unfairLeaf = FairBotState.Create(game, 1, 401, DeckStyle.Tempo, UnfairOptions());
            var unfairReply = ReplyModel.Job(unfairLeaf, unfairProfile, 401, eval, replyNodes: 80, samples: 4);
            var unfairSched = new NodeScheduler(ReplyModel.NodeAllowance(1, 80, ownSecrets: false) + 32);
            unfairSched.Enqueue(unfairReply);
            while (!unfairReply.IsDone && !unfairSched.IsBudgetExhausted) unfairSched.Step(500);

            Check(unfairReply.IsDone, "Unfair ReplyModel job did not finish");
            Check(unfairReply.Samples.Count == 1 && unfairReply.Samples[0].Cards.Count == 0 && unfairReply.Samples[0].Weight == 1.0,
                "Unfair ReplyModel must evaluate exactly 1 exact world with empty sample overlay");
            Check(unfairReply.Survival.HasValue && unfairReply.Survival.Value == 0.0,
                "Unfair ReplyModel must detect guaranteed lethal against opponent's real double Fireball, got survival=" + unfairReply.Survival);
            Check(unfairReply.LethalWitnesses.Count == 1, "Unfair ReplyModel must record the verified lethal witness");

            var fairLeaf = FairBotState.Create(game, 1, 401, DeckStyle.Tempo, GoldenOptions());
            var fairReply = ReplyModel.Job(fairLeaf, fairProfile, 401, eval, replyNodes: 80, samples: 4);
            var fairSched = new NodeScheduler(ReplyModel.NodeAllowance(4, 80, ownSecrets: false) + 32);
            fairSched.Enqueue(fairReply);
            while (!fairReply.IsDone && !fairSched.IsBudgetExhausted) fairSched.Step(500);

            Check(fairReply.IsDone && fairReply.Samples.Count == 4, "Standard ReplyModel must sample K=4 worlds");
            Check((fairReply.Survival ?? 1.0) > unfairReply.Survival.Value,
                $"Standard ReplyModel survival ({fairReply.Survival}) should differ from unfair guaranteed lethal ({unfairReply.Survival})");

            var safeTwin = game.CloneExact(history: true);
            foreach (var old in safeTwin.Player2.HandZone.ToArray())
                safeTwin.Player2.HandZone.ChangeEntity(old, Entity.FromCard(safeTwin.Player2, Cards.FromId("CS2_182"), id: old.Id));

            var unfairSafeLeaf = FairBotState.Create(safeTwin, 1, 401, DeckStyle.Tempo, UnfairOptions());
            var unfairSafeReply = ReplyModel.Job(unfairSafeLeaf, unfairProfile, 401, eval, replyNodes: 80, samples: 4);
            var unfairSafeSched = new NodeScheduler(ReplyModel.NodeAllowance(1, 80, ownSecrets: false) + 32);
            unfairSafeSched.Enqueue(unfairSafeReply);
            while (!unfairSafeReply.IsDone && !unfairSafeSched.IsBudgetExhausted) unfairSafeSched.Step(500);
            Check(unfairSafeReply.IsDone && unfairSafeReply.LethalWitnesses.Count == 0 && (unfairSafeReply.Survival ?? 1.0) == 1.0,
                "Unfair ReplyModel must see no lethal when opponent actually holds Yetis");

            var fairSafeLeaf = FairBotState.Create(safeTwin, 1, 401, DeckStyle.Tempo, GoldenOptions());
            var fairSafeReply = ReplyModel.Job(fairSafeLeaf, fairProfile, 401, eval, replyNodes: 80, samples: 4);
            var fairSafeSched = new NodeScheduler(ReplyModel.NodeAllowance(4, 80, ownSecrets: false) + 32);
            fairSafeSched.Enqueue(fairSafeReply);
            while (!fairSafeReply.IsDone && !fairSafeSched.IsBudgetExhausted) fairSafeSched.Step(500);
            Check(BitConverter.DoubleToInt64Bits(fairReply.Value) == BitConverter.DoubleToInt64Bits(fairSafeReply.Value)
                && fairReply.Survival == fairSafeReply.Survival,
                "Standard ReplyModel must be invariant to opponent's actual hidden hand");

            Check(beforeReply == Authority(game) && beforeReplyBytes.SequenceEqual(game.SaveSnapshot()),
                "ReplyModel on UnfairFullInfo mutated authoritative source game");
        }

        // UnfairFullInfo GoldenPilot plays around a real opponent Counterspell to secure lethal,
        // while standard mode cannot see Counterspell and casts Fireball directly.
        {
            var game = CreateMatch(CardClass.MAGE, 1, new[] { "CS2_182" }, new[] { "CS2_182" }, randomSeed: 61);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;
            var cs = Entity.FromCard(opp, Cards.FromId(Counterspell), zone: opp.HandZone);
            Check(game.Process(PlayCardTask.Spell(opp, cs)), "opp plays Counterspell");
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn vs Counterspell");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;
            opp.Hero.Damage = 24; // 6 HP left
            var mirror = Entity.FromCard(own, Cards.FromId("CS2_027"), zone: own.HandZone);
            var fb = Entity.FromCard(own, Cards.FromId("CS2_029"), zone: own.HandZone);

            string beforeSecret = Authority(game);
            var plan = MakePlan("plan.secret-play", DeckPlaybook.Empty);

            var unfairProfile = MakeProfile("npc.secret.unfair", plan.Id, unfair: true);
            var unfairPilot = new GoldenPilot(unfairProfile, plan);
            var unfairView = unfairPilot.Options.FairViewFactory(game, 1, 501, DeckStyle.Tempo);
            var unfairDec = unfairPilot.Decide(unfairView, new GoldenContext(game.Turn, 1, 501, unfairProfile, unfairPilot.PublicInputs));
            Check(unfairDec.Action.Source == mirror.Id,
                "UnfairFullInfo GoldenPilot should bait real Counterspell with Mirror Image before Fireball, got " + unfairDec.Action);

            var fairProfile = MakeProfile("npc.secret.fair", plan.Id, unfair: false);
            var fairPilot = new GoldenPilot(fairProfile, plan);
            var fairView = fairPilot.Options.FairViewFactory(game, 1, 501, DeckStyle.Tempo);
            var fairDec = fairPilot.Decide(fairView, new GoldenContext(game.Turn, 1, 501, fairProfile, fairPilot.PublicInputs));
            Check(fairDec.Action.Source == fb.Id && fairDec.Action.Target == opp.Hero.Id,
                "Standard fair GoldenPilot (removed opponent secret) should Fireball face directly, got " + fairDec.Action);

            Check(beforeSecret == Authority(game), "Secret-baiting UnfairFullInfo search mutated authoritative source");
        }

        // TurnPlannerJob under UnfairFullInfo = true must reserve targetReplyK == 1 (DiagnosticReplyK == 1)
        // even when profile.Budget.ReplyK == 14, and finish without falsely marking Result.Interrupted.
        {
            var game = CreateMatch(CardClass.MAGE, 1, new[] { "CS2_182", "CS2_200" }, new[] { "CS2_182", "CS2_200" }, randomSeed: 67);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;
            Entity.FromCard(opp, Cards.FromId("CS2_029"), zone: opp.HandZone);
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn for TurnPlanner ReplyK check");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 6; own.UsedMana = 0;
            Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.HandZone);
            Entity.FromCard(own, Cards.FromId("CS2_024"), zone: own.HandZone);

            var plan = MakePlan("plan.unfair.replyk", DeckPlaybook.Empty);
            var highKBudget = new Budget(28000, 7000, 500, replyK: 14, replyL: 6, replyR: 160, ownBeamWidth: 16);
            var unfairHighKProfile = new NpcProfile("npc.unfair.replyk", 1, "Unfair HighK", plan.Id, "HERO_08", 0,
                NeutralPersonality, highKBudget, plan.Id).WithUnfairFullInfo(true);
            var unfairView = FairBotState.Create(game, 1, 601, DeckStyle.Tempo, UnfairOptions());
            var job = TurnPlanner.Job(unfairView, unfairHighKProfile, plan, 601, cap: 7000);
            Check(job.DiagnosticReplyK == 1,
                "TurnPlannerJob under UnfairFullInfo must initialize DiagnosticReplyK == 1 even when Budget.ReplyK == 14, got " + job.DiagnosticReplyK);
            Check(job.DiagnosticReplyLimit == 6,
                "TurnPlannerJob under UnfairFullInfo with ReplyK=1 reservation must fit all 6 finalists at cap=7000, got " + job.DiagnosticReplyLimit);
            while (!job.IsDone) job.StepNode();
            Check(job.DiagnosticReplyK == 1,
                "TurnPlannerJob under UnfairFullInfo must keep DiagnosticReplyK == 1 after completion/refit, got " + job.DiagnosticReplyK);
            Check(!job.Result.Interrupted,
                "TurnPlannerJob under UnfairFullInfo must not mark Result.Interrupted simply because replyK (1) < Budget.ReplyK (14)");
        }
    }

    // Helper: opponent plays Blademaster Okani (TSC_032) and secretly chooses minion (TSC_032t) or spell (TSC_032t2) counter.
    private static void PlayOkaniChoice(Game game, Controller opp, string choiceCardId)
    {
        opp.BaseMana = 10; opp.UsedMana = 0;
        var okani = Entity.FromCard(opp, Cards.FromId("TSC_032"), zone: opp.HandZone);
        Check(game.Process(PlayCardTask.Minion(opp, okani)), "opp plays Blademaster Okani");
        var decision = game.GetPendingDecisions().Single(d => d.ControllerId == opp.Id);
        int pickId = opp.Choice.Choices.Single(id => game.IdEntityDic[id].Card.Id == choiceCardId);
        Check(game.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decision.Id, decision.ControllerId, new[] { pickId }), out var err),
            "Okani choice failed: " + err);
    }

    // Finding #1: After MAW_016 or SCH_428, simulated own-deck draws across replans (CreateCore),
    // WithArtificialSeed, and ForReply ALWAYS draw highest Cost first (ties randomized, never cheap above expensive).
    private static void OrderedDeckSimulationPreservedAcrossReplanSeedAndReply()
    {
        foreach (string orderCardId in new[] { "MAW_016", "SCH_428" })
        {
            // Distinct cost tiers + ties at 8 mana (EX1_414 Grommash, EX1_383 Tirion) and 4 mana (CS2_182 Yeti, CS2_179 Sen'jin).
            // Prefix with identical low-cost cards so StartGame/turn-start draws consume predictable filler, leaving all test tiers in deck.
            var ownDeck = new List<string>();
            for (int i = 0; i < 6; i++) ownDeck.Add("CS2_231"); // 0-cost Wisp (start/turn draws)
            ownDeck.AddRange(new[] {
                "CS2_231", "CS2_024", "CS2_182", "CS2_179", "CS2_200", "EX1_414", "EX1_383",
                "CS2_231", "CS2_024", "CS2_182", "CS2_179", "CS2_200", "EX1_414", "EX1_383"
            });
            var game = CreateMatch(CardClass.PALADIN, 1, ownDeck, new[] { "CS2_182", "CS2_200" }, randomSeed: 73);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn for " + orderCardId);
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;

            var orderCard = Entity.FromCard(own, Cards.FromId(orderCardId), zone: own.HandZone);
            Check(game.Process(PlayCardTask.Any(own, orderCard)), "own plays " + orderCardId);
            own.UsedMana = 0;
            // EX1_365 (Holy Wrath) targets a minion (PlayReq.REQ_MINION_TARGET); give opponent a high-HP target minion.
            var targetMinion = (Minion)Entity.FromCard(opp, Cards.FromId("NEW1_030"), zone: opp.BoardZone); // Deathwing 12/12
            var holyWrath = Entity.FromCard(own, Cards.FromId("EX1_365"), zone: own.HandZone);

            // Replan from authoritative game; also construct a twin with reversed/shuffled real own deck to prove fair-view invariance.
            var twin = BuildHiddenTwin(game, 1);
            var root = FairBotState.Create(game, 1, 505, DeckStyle.Combo, GoldenOptions());
            var twinRoot = FairBotState.Create(twin, 1, 505, DeckStyle.Combo, GoldenOptions());
            Check(root.Facts.Own.DeckOrderedHighToLow, orderCardId + ": replan root DeckOrderedHighToLow must be true");
            Check(FairViewTests.Fingerprint(root) == FairViewTests.Fingerprint(twinRoot),
                orderCardId + ": ordered replan view must remain fair-view invariant to real deck order");

            int maxKnownCost = root.Facts.OwnDeckKnowledge.Keys.Max(id => Cards.FromId(id).Cost);
            Check(maxKnownCost == 8, orderCardId + ": expected max known cost 8, got " + maxKnownCost);

            // Verify root AND multiple WithArtificialSeed samples draw strictly non-increasing costs,
            // Holy Wrath always deals maxKnownCost (8), and 8-cost ties (EX1_414 vs EX1_383) vary across seeds.
            var firstDrawnAtTop = new HashSet<string>(StringComparer.Ordinal);
            for (int sample = 0; sample < 24; sample++)
            {
                var candidate = sample == 0 ? root : root.WithArtificialSeed(sample);
                Check(candidate.Facts.Own.DeckOrderedHighToLow, orderCardId + ": WithArtificialSeed lost DeckOrderedHighToLow");

                var copy = FairViewTests.Copy(candidate);
                var simOwn = PlayerBySeat(copy, 1);
                // Top of SabberStone DeckZone is Count - 1 (drawn first): costs from index 0..Count-1 must be non-decreasing.
                int prevCost = -1;
                for (int i = 0; i < simOwn.DeckZone.Count; i++)
                {
                    int cost = simOwn.DeckZone[i].Cost;
                    Check(cost >= prevCost,
                        $"{orderCardId} sample={sample}: cheap card (cost {cost}) placed above expensive card (cost {prevCost}) at deck idx {i}");
                    prevCost = cost;
                }
                Check(simOwn.DeckZone.TopCard.Cost == maxKnownCost,
                    $"{orderCardId} sample={sample}: TopCard cost expected {maxKnownCost}, got {simOwn.DeckZone.TopCard.Cost}");
                firstDrawnAtTop.Add(simOwn.DeckZone.TopCard.Card.Id);

                // Actual simulated Holy Wrath draw must deal maxKnownCost (8) damage to the target minion and draw the top card.
                int targetHpBefore = candidate.Facts.Opponent.Board.Single(m => m.EntityId == targetMinion.Id).Health;
                var hwAction = candidate.Actions.First(a => a.Source == holyWrath.Id && a.Target == targetMinion.Id);
                var afterHw = candidate.Apply(hwAction);
                int targetHpAfter = afterHw.Facts.Opponent.Board.Single(m => m.EntityId == targetMinion.Id).Health;
                int dealt = targetHpBefore - targetHpAfter;
                Check(dealt == maxKnownCost,
                    $"{orderCardId} sample={sample}: Holy Wrath dealt {dealt} instead of highest cost {maxKnownCost}");
            }
            Check(firstDrawnAtTop.Count >= 2,
                orderCardId + ": equal-cost ties at top should randomize across seeds, saw only: " + string.Join(",", firstDrawnAtTop));

            // ForReply (even with keepDeckOrder: false) must preserve the bot's high-to-low deck order.
            var afterEnd = root.ForReplyEndTurn();
            var samples = Enumerable.Repeat("EX1_050", afterEnd.Facts.Opponent.Hand.Count).ToArray(); // Coldlight Oracle
            var reply = afterEnd.Determinize(samples, 909).ForReply(keepDeckOrder: false);
            Check(!reply.Facts.Opponent.DeckOrderedHighToLow, orderCardId + ": reply Opponent.DeckOrderedHighToLow must remain false");
            var replyBotDeck = PlayerBySeat(FairViewTests.Copy(reply), 1).DeckZone;
            Check(replyBotDeck.TopCard.Cost == maxKnownCost,
                $"{orderCardId}: ForReply scrambled bot TopCard cost to {replyBotDeck.TopCard.Cost}, expected {maxKnownCost}");
            for (int i = 1; i < replyBotDeck.Count; i++)
                Check(replyBotDeck[i].Cost >= replyBotDeck[i - 1].Cost,
                    $"{orderCardId}: ForReply broke bot deck ascending cost order at index {i}");
        }
    }

    // Finding #4: Blademaster Okani countering SCH_428 (and Counterspell/Okani countering MAW_016)
    // must NOT set DeckOrderedHighToLow=true and must NOT erase a previous valid ordering.
    private static void CounteredPolkeltAndOrderInTheCourtSemantics()
    {
        foreach (int seat in new[] { 1, 2 })
        {
            // 4a. Okani counters SCH_428 with NO prior ordering -> DeckOrderedHighToLow stays false.
            {
                var game = CreateMatch(CardClass.PALADIN, seat, new[] { "CS2_231", "CS2_182", "EX1_414" });
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                PlayOkaniChoice(game, opp, "TSC_032t"); // Counter next minion
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn vs Okani minion counter");
                own.BaseMana = 10; own.UsedMana = 0;

                var polkelt = Entity.FromCard(own, Cards.FromId("SCH_428"), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Minion(own, polkelt)), "own plays Polkelt into Okani");
                Check(!own.BoardZone.Any(m => m.Card.Id == "SCH_428"), "Okani should have countered Polkelt before board entry");

                var view = FairBotState.Create(game, seat, 601, DeckStyle.Combo, GoldenOptions());
                Check(!view.Facts.Own.DeckOrderedHighToLow,
                    $"Countered SCH_428 (Okani) must not set DeckOrderedHighToLow=true (seat={seat})");
            }

            // 4b. Valid MAW_016 first, then Okani counters SCH_428 -> earlier valid MAW_016 ordering is RETAINED!
            {
                var game = CreateMatch(CardClass.PALADIN, seat, new[] { "CS2_231", "CS2_182", "EX1_414" });
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn 1 for MAW_016");
                own.BaseMana = 10; own.UsedMana = 0;
                var orderSpell = Entity.FromCard(own, Cards.FromId("MAW_016"), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Spell(own, orderSpell)), "own plays valid MAW_016");
                Check(FairBotState.Create(game, seat, 602, DeckStyle.Combo, GoldenOptions()).Facts.Own.DeckOrderedHighToLow,
                    "MAW_016 should set DeckOrderedHighToLow=true");

                Check(game.Process(EndTurnTask.Any(own)) && game.CurrentPlayer == opp, "opp turn for Okani");
                PlayOkaniChoice(game, opp, "TSC_032t"); // Counter next minion
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn 2 vs Okani");
                own.BaseMana = 10; own.UsedMana = 0;
                var polkelt = Entity.FromCard(own, Cards.FromId("SCH_428"), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Minion(own, polkelt)), "own plays Polkelt into Okani");
                Check(!own.BoardZone.Any(m => m.Card.Id == "SCH_428"), "Polkelt must be countered by Okani");

                var view = FairBotState.Create(game, seat, 603, DeckStyle.Combo, GoldenOptions());
                Check(view.Facts.Own.DeckOrderedHighToLow,
                    $"Countered SCH_428 must NOT erase earlier valid MAW_016 ordering (seat={seat})");
            }

            // 4c. Valid SCH_428 first, then Counterspell counters MAW_016 -> earlier valid SCH_428 ordering is RETAINED!
            {
                var game = CreateMatch(CardClass.PALADIN, seat, new[] { "CS2_231", "CS2_182", "EX1_414" });
                var opp = game.CurrentPlayer;
                var own = opp.Opponent;
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn 1 for SCH_428");
                own.BaseMana = 10; own.UsedMana = 0;
                var polkelt = Entity.FromCard(own, Cards.FromId("SCH_428"), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Minion(own, polkelt)), "own plays valid SCH_428");

                Check(game.Process(EndTurnTask.Any(own)) && game.CurrentPlayer == opp, "opp turn for Counterspell");
                opp.BaseMana = 10; opp.UsedMana = 0;
                var cs = Entity.FromCard(opp, Cards.FromId(Counterspell), zone: opp.HandZone);
                Check(game.Process(PlayCardTask.Spell(opp, cs)), "opp plays Counterspell");
                Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn 2 vs Counterspell");
                own.BaseMana = 10; own.UsedMana = 0;
                var orderSpell = Entity.FromCard(own, Cards.FromId("MAW_016"), zone: own.HandZone);
                Check(game.Process(PlayCardTask.Spell(own, orderSpell)), "own casts MAW_016 into Counterspell");

                var view = FairBotState.Create(game, seat, 604, DeckStyle.Combo, GoldenOptions());
                Check(view.Facts.Own.DeckOrderedHighToLow,
                    $"Countered MAW_016 must NOT erase earlier valid SCH_428 ordering (seat={seat})");
            }
        }
    }

    // Finding #5: DeadMinionIds must rely strictly on HistoryFacts MinionDiedFact (never GraveyardZone fallback):
    // burned (overdrawn) and countered (Okani) minions must NOT appear, while genuinely killed board minions DO appear.
    private static void DeadMinionIdsExcludesBurnedAndCounteredMinions()
    {
        var game = CreateMatch(CardClass.PRIEST, 1, new[] { "EX1_414", "EX1_383", "CS2_182" });
        var opp = game.CurrentPlayer;
        var own = opp.Opponent;
        PlayOkaniChoice(game, opp, "TSC_032t"); // Counter next minion
        Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn");
        foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
        own.BaseMana = 10; own.UsedMana = 0;

        // 5a. Countered minion (EX1_383 Tirion) goes straight to GraveyardZone via Okani — NOT a board death!
        var counteredTirion = Entity.FromCard(own, Cards.FromId("EX1_383"), zone: own.HandZone);
        Check(game.Process(PlayCardTask.Minion(own, counteredTirion)), "own plays Tirion into Okani");
        Check(own.GraveyardZone.Any(c => c.Card.Id == "EX1_383"), "countered Tirion expected in GraveyardZone");

        // 5b. Overdrawn/burned minion (EX1_414 Grommash) into full 10-card hand — NOT a board death!
        while (own.HandZone.Count < 10)
            Entity.FromCard(own, Cards.FromId("CS2_231"), zone: own.HandZone);
        var burnTarget = Entity.FromCard(own, Cards.FromId("EX1_414"), zone: own.DeckZone);
        own.DeckZone.PutOnTop(burnTarget);
        SabberStoneCore.Actions.Generic.Draw(own);
        Check(!own.HandZone.Contains(burnTarget) && !own.DeckZone.Contains(burnTarget), "Grommash should be burned on full hand");

        var beforeRealDeath = FairBotState.Create(game, 1, 701, DeckStyle.Control, GoldenOptions());
        Check(beforeRealDeath.Facts.Own.DeadMinionIds.Count == 0,
            "Burned/countered minions must NOT appear in DeadMinionIds, got: " + string.Join(",", beforeRealDeath.Facts.Own.DeadMinionIds));

        // 5c. Now genuinely summon and kill a board minion (CS2_182 Yeti) -> ONLY Yeti appears in DeadMinionIds.
        var realMinion = (Minion)Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.BoardZone);
        realMinion.Damage = realMinion.Health + 5;
        game.DeathProcessingAndAuraUpdate();

        var afterRealDeath = FairBotState.Create(game, 1, 702, DeckStyle.Control, GoldenOptions());
        Check(afterRealDeath.Facts.Own.DeadMinionIds.SequenceEqual(new[] { "CS2_182" }),
            "Only genuinely killed board minion should appear in DeadMinionIds, got: " + string.Join(",", afterRealDeath.Facts.Own.DeadMinionIds));
    }

    // Finding #6: Cached incremental history summary reuses immutable lists on quiet children,
    // stays exact across Apply deltas, and never cross-contaminates across ForReply owner flips.
    private static void IncrementalHistorySummaryCachingAndReplyIsolation()
    {
        var game = CreateMatch(CardClass.PALADIN, 1, new[] { "CS2_231", "CS2_182", "EX1_414", "SCH_428" });
        var opp = game.CurrentPlayer;
        var own = opp.Opponent;
        var oppWisp = Entity.FromCard(opp, Cards.FromId("CS2_231"), zone: opp.HandZone);
        Check(game.Process(PlayCardTask.Minion(opp, oppWisp)), "opp plays Wisp");
        Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn");
        foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
        own.BaseMana = 10; own.UsedMana = 0;

        // Bot arms its own Secret (must NEVER leak into reply.Facts.Opponent.PlayedCardIds after owner flip!).
        var ownSecret = Entity.FromCard(own, Cards.FromId(SecretA), zone: own.HandZone);
        Check(game.Process(PlayCardTask.Spell(own, ownSecret)), "own plays own Secret");
        own.UsedMana = 0;

        var ownYeti = (Minion)Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.BoardZone);
        ownYeti.IsExhausted = false;
        var ping = Entity.FromCard(own, Cards.FromId("CS2_008"), zone: own.HandZone); // Moonfire
        var polkelt = Entity.FromCard(own, Cards.FromId("SCH_428"), zone: own.HandZone);

        var root = FairBotState.Create(game, 1, 801, DeckStyle.Combo, GoldenOptions());
        var rootFacts = root.Facts;
        Check(rootFacts.Own.PlayedCardIds.Contains(SecretA), "bot sees own played Secret in Own.PlayedCardIds");

        // Quiet children (WithArtificialSeed / ForkForSearch) must reuse exact cached immutable lists (O(1), zero list alloc).
        var reseeded = root.WithArtificialSeed(3);
        var forked = root.ForkForSearch(null);
        Check(ReferenceEquals(rootFacts.Own.PlayedCardIds, reseeded.Facts.Own.PlayedCardIds)
            && ReferenceEquals(rootFacts.Own.DeadMinionIds, reseeded.Facts.Own.DeadMinionIds),
            "WithArtificialSeed should reuse cached immutable history lists");
        Check(ReferenceEquals(rootFacts.Own.PlayedCardIds, forked.Facts.Own.PlayedCardIds)
            && ReferenceEquals(rootFacts.Own.DeadMinionIds, forked.Facts.Own.DeadMinionIds),
            "ForkForSearch should reuse cached immutable history lists");

        // Incremental Apply: cast Moonfire killing opp Wisp, then play Polkelt.
        var afterPing = root.Apply(root.Actions.First(a => a.Source == ping.Id && a.Target == oppWisp.Id));
        Check(afterPing.Facts.Own.SpellsPlayedThisTurn == 2, "incremental SpellsPlayedThisTurn expected 2, got " + afterPing.Facts.Own.SpellsPlayedThisTurn);
        Check(afterPing.Facts.Own.PlayedCardIds.Last() == "CS2_008", "incremental PlayedCardIds missing CS2_008");
        Check(afterPing.Facts.Opponent.DeadMinionIds.SequenceEqual(new[] { "CS2_231" }), "incremental Opponent.DeadMinionIds missing opp Wisp");
        // Own had no deaths during ping -> Own.DeadMinionIds reused verbatim!
        Check(ReferenceEquals(rootFacts.Own.DeadMinionIds, afterPing.Facts.Own.DeadMinionIds),
            "Unchanged Own.DeadMinionIds should be reused across Apply");

        var afterPolkelt = afterPing.Apply(afterPing.Actions.First(a => a.Source == polkelt.Id));
        Check(afterPolkelt.Facts.Own.DeckOrderedHighToLow, "incremental Apply(SCH_428) must set DeckOrderedHighToLow=true");
        Check(afterPolkelt.Facts.Own.PlayedCardIds.Last() == "SCH_428", "incremental PlayedCardIds missing SCH_428");

        // Compare incremental child facts against a full fresh BuildHistorySummary scan of the child's game.
        var fullSummary = FairBotState.BuildHistorySummary(FairViewTests.Copy(afterPolkelt));
        var childOwnId = PlayerBySeat(FairViewTests.Copy(afterPolkelt), 1).Id;
        var childOppId = PlayerBySeat(FairViewTests.Copy(afterPolkelt), 2).Id;
        Check(afterPolkelt.Facts.Own.PlayedCardIds.SequenceEqual(fullSummary.For(childOwnId).PlayedCardIds),
            "incremental Own.PlayedCardIds diverged from full scan");
        Check(afterPolkelt.Facts.Opponent.DeadMinionIds.SequenceEqual(fullSummary.For(childOppId).DeadMinionIds),
            "incremental Opponent.DeadMinionIds diverged from full scan");

        // Owner flip via ForReply: own/opponent summaries must swap cleanly and NOT leak bot's unrevealed Secret!
        var leaf = afterPolkelt.ForReplyEndTurn();
        var oppSamples = Enumerable.Repeat("CS2_182", leaf.Facts.Opponent.Hand.Count).ToArray();
        var reply = leaf.Determinize(oppSamples, 802).ForReply();
        Check(reply.Facts.Own.PlayerId == opp.PlayerId && reply.Facts.Opponent.PlayerId == own.PlayerId,
            "ForReply did not flip owner");
        Check(reply.Facts.Own.DeadMinionIds.SequenceEqual(new[] { "CS2_231" }),
            "ForReply Own.DeadMinionIds must reflect replier's dead Wisp");
        Check(reply.Facts.Opponent.DeadMinionIds.Count == 0,
            "ForReply Opponent.DeadMinionIds must reflect bot's 0 deaths");
        Check(reply.Facts.Opponent.PlayedCardIds.Contains("CS2_008") && reply.Facts.Opponent.PlayedCardIds.Contains("SCH_428"),
            "ForReply Opponent.PlayedCardIds missing bot's public plays");
        Check(!reply.Facts.Opponent.PlayedCardIds.Contains(SecretA),
            "ForReply leaked bot's unrevealed Secret into replier's Opponent.PlayedCardIds");
    }

    // Finding #7: Time Warp extra-turn detection and ForReplyEndTurn endpoint protection across BOTH
    // direct NUM_TURNS_LEFT and explicit TurnQueueRules queue paths.
    private static void ExtraTurnsDetectedAcrossLegacyAndTurnQueuePaths()
    {
        foreach (bool useTurnQueue in new[] { false, true })
        {
            var game = CreateMatch(CardClass.MAGE, 1, new[] { "CS2_182", "CS2_200" }, new[] { "CS2_182", "CS2_200" }, randomSeed: 89);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn for extra-turn check");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;

            if (useTurnQueue)
            {
                // Activate explicit TurnQueueRules before casting Time Warp so ExtraTurnEffectTask takes PrependGranted!
                SabberStoneCore.Actions.TurnQueueRules.Prepend(game, opp);
                Check(SabberStoneCore.Actions.TurnQueueRules.Active(game), "TurnQueueRules must be active");
                var beforeTw = FairBotState.Create(game, 1, 901, DeckStyle.Combo, GoldenOptions());
                Check(beforeTw.Facts.Own.ExtraTurnsLeft == 0, "Queued opponent turn alone must not grant own ExtraTurnsLeft");
            }

            var timeWarp = Entity.FromCard(own, Cards.FromId("UNG_028t"), zone: own.HandZone);
            Check(game.Process(PlayCardTask.Spell(own, timeWarp)), $"cast Time Warp (queue={useTurnQueue})");
            if (useTurnQueue)
                Check(own[GameTag.NUM_TURNS_LEFT] == 1 && SabberStoneCore.Actions.TurnQueueRules.Active(game),
                    "TurnQueueRules path must queue Time Warp in turn queue rather than NUM_TURNS_LEFT");
            else
                Check(own[GameTag.NUM_TURNS_LEFT] == 2, "Legacy path must increment NUM_TURNS_LEFT");

            var view = FairBotState.Create(game, 1, 902, DeckStyle.Combo, GoldenOptions());
            Check(view.Facts.Own.ExtraTurnsLeft >= 1,
                $"Time Warp must set Own.ExtraTurnsLeft >= 1 (queue={useTurnQueue}, actual={view.Facts.Own.ExtraTurnsLeft})");

            var endpoint = view.ForReplyEndTurn();
            Check(endpoint.Facts.CurrentPlayerId == own.PlayerId,
                $"ForReplyEndTurn after Time Warp must stay on own's extra turn (queue={useTurnQueue})");
            Check(endpoint.Facts.Own.ExtraTurnsLeft >= 1,
                $"ForReplyEndTurn endpoint must keep ExtraTurnsLeft >= 1 via inExtraTurnEndpoint (queue={useTurnQueue}, actual={endpoint.Facts.Own.ExtraTurnsLeft})");
        }

        // Negative check: [opp, opp, own] queue (opponent gets two turns before own) must report 0 extra turns for own and 1 for opp.
        {
            var game = CreateMatch(CardClass.MAGE, 1, new[] { "CS2_182" }, new[] { "CS2_182" }, randomSeed: 91);
            var opp = game.CurrentPlayer;
            var own = opp.Opponent;
            Check(game.Process(EndTurnTask.Any(opp)) && game.CurrentPlayer == own, "own turn for non-leading queue check");
            SabberStoneCore.Actions.TurnQueueRules.Prepend(game, opp, opp, own);
            var view = FairBotState.Create(game, 1, 903, DeckStyle.Combo, GoldenOptions());
            Check(view.Facts.Own.ExtraTurnsLeft == 0,
                "Non-leading own entry after opponent turns must report Own.ExtraTurnsLeft == 0, got " + view.Facts.Own.ExtraTurnsLeft);
            Check(view.Facts.Opponent.ExtraTurnsLeft == 1,
                "Two consecutive queued opponent turns must report Opponent.ExtraTurnsLeft == 1, got " + view.Facts.Opponent.ExtraTurnsLeft);
        }
    }

    // All 5 new v2 DeckPlaybook kinds + ClassifyOpponentPosture/ResolveBeatdownRole must depend ONLY on fair-view info.
    private static void NewFivePlaybooksAndPostureFairViewInvariance()
    {
        var fixtures = new[]
        {
            new PlaybookFixture(PlaybookKind.RazaAnduin, CardClass.PRIEST,
                deckIds: new[] { "CFM_020", "ICC_830", "LOE_011", "CS2_231" },
                handIds: new[] { "CFM_020", "ICC_830", "CS2_231" }),
            new PlaybookFixture(PlaybookKind.MiracleSpellDiscount, CardClass.ROGUE,
                deckIds: new[] { "EX1_095", "EX1_145", "CS2_008", "CS2_182" },
                handIds: new[] { "CS2_008", "CS2_008" },
                boardIds: new[] { "EX1_095" }),
            new PlaybookFixture(PlaybookKind.QuestlineTempoBurn, CardClass.HUNTER,
                deckIds: new[] { "SW_322", "CS2_029", "CS2_182" },
                handIds: new[] { "SW_322", "CS2_029" }),
            new PlaybookFixture(PlaybookKind.RenoValuePile, CardClass.WARLOCK,
                deckIds: new[] { "LOE_011", "ULD_003", "CS2_182" },
                handIds: new[] { "LOE_011", "ULD_003" }),
            new PlaybookFixture(PlaybookKind.TribalSynergyBoard, CardClass.SHAMAN,
                deckIds: new[] { "GIL_692", "REV_921", "OG_028", "CS2_182" },
                handIds: new[] { "REV_921", "OG_028" },
                boardIds: new[] { "CS2_052" })
        };

        foreach (var fx in fixtures)
        {
            var pb = DeckPlaybook.Infer(fx.DeckIds, fx.IsAggro, fx.IsCombo);
            Check(pb.Has(fx.Kind), fx.Kind + " was not inferred from its deck fixture");
            var plan = MakePlan("fair-v2-" + fx.Kind, pb);

            var gameA = CreateMatch(fx.Class, 1, fx.DeckIds, new[] { "CS2_182", "CS2_200" }, randomSeed: 31);
            var oppA = gameA.CurrentPlayer;
            var ownA = oppA.Opponent;
            // Opponent plays one public card (same in both twins) and keeps hidden hand cards (swapped in twin B).
            var oppPublic = Entity.FromCard(oppA, Cards.FromId("CS2_231"), zone: oppA.HandZone);
            Check(gameA.Process(PlayCardTask.Minion(oppA, oppPublic)), "opp public play");
            var oppSecA = Entity.FromCard(oppA, Cards.FromId(SecretA), zone: oppA.HandZone);
            Check(gameA.Process(PlayCardTask.Spell(oppA, oppSecA)), "opp secret A");
            foreach (var h in new[] { "CS2_200", "EX1_414" }) Entity.FromCard(oppA, Cards.FromId(h), zone: oppA.HandZone);
            Check(gameA.Process(EndTurnTask.Any(oppA)) && gameA.CurrentPlayer == ownA, "advance to own turn");
            foreach (var c in ownA.HandZone.ToArray()) { ownA.HandZone.Remove(c); ownA.SetasideZone.Add(c); }
            ownA.BaseMana = 10; ownA.UsedMana = 0;
            foreach (var hid in fx.HandIds) Entity.FromCard(ownA, Cards.FromId(hid), zone: ownA.HandZone);
            foreach (var bid in fx.BoardIds) Entity.FromCard(ownA, Cards.FromId(bid), zone: ownA.BoardZone);

            var gameB = BuildHiddenTwin(gameA, 1, SecretB);
            var viewA = FairBotState.Create(gameA, 1, 701, DeckStyle.Combo, GoldenOptions());
            var viewB = FairBotState.Create(gameB, 1, 701, DeckStyle.Combo, GoldenOptions());
            var eval = new DeckPlanEvaluator(plan);
            eval.SetOpponentEvidence(viewA.Facts.Opponent.Class, viewA.Facts.Opponent.PlayedCardIds);
            var evalB = new DeckPlanEvaluator(plan);
            evalB.SetOpponentEvidence(viewB.Facts.Opponent.Class, viewB.Facts.Opponent.PlayedCardIds);

            Check(eval.ClassifyOpponentPosture(viewA.Facts.Opponent) == evalB.ClassifyOpponentPosture(viewB.Facts.Opponent),
                fx.Kind + ": ClassifyOpponentPosture leaked hidden state");
            Check(viewA.Evaluate(eval) == viewB.Evaluate(evalB),
                fx.Kind + ": Evaluate diverged on hidden twin");
        }
    }

    // Time Warp 2nd-turn lookahead (ReplyModel extraTurnBeam) must execute within SearchAllowance,
    // distinguish lethal vs non-lethal extra turns, and produce identical scores across hidden twins.
    private static void TimeWarpExtraTurnLookaheadFairViewInvariance()
    {
        var deck = new[] { "UNG_028", "UNG_028t", "CS2_029", "CS2_182" };
        var pb = DeckPlaybook.Infer(deck, isCombo: true);
        var plan = MakePlan("fair-tw-extra", pb);
        var profile = MakeProfile("fair-tw", plan.Id);

        (double valA, double valB, int nodesA) RunCase(int oppHp, int replyNodes, int samples)
        {
            var gameA = CreateMatch(CardClass.MAGE, 1, deck, new[] { "CS2_182", "CS2_200" }, randomSeed: 47);
            var oppA = gameA.CurrentPlayer;
            var ownA = oppA.Opponent;
            Entity.FromCard(oppA, Cards.FromId("CS2_200"), zone: oppA.HandZone);
            Entity.FromCard(oppA, Cards.FromId("EX1_414"), zone: oppA.HandZone);
            Check(gameA.Process(EndTurnTask.Any(oppA)) && gameA.CurrentPlayer == ownA, "advance to own turn");
            foreach (var c in ownA.HandZone.ToArray()) { ownA.HandZone.Remove(c); ownA.SetasideZone.Add(c); }
            ownA.BaseMana = 10; ownA.UsedMana = 0;
            oppA.Hero.Damage = Math.Max(0, 30 - oppHp);
            Entity.FromCard(ownA, Cards.FromId("CS2_182"), zone: ownA.BoardZone);
            var tw = Entity.FromCard(ownA, Cards.FromId("UNG_028t"), zone: ownA.HandZone);
            Entity.FromCard(ownA, Cards.FromId("CS2_029"), zone: ownA.HandZone);
            Check(gameA.Process(PlayCardTask.Spell(ownA, tw)), "cast Time Warp A");

            var gameB = BuildHiddenTwin(gameA, 1, SecretB);
            var viewA = FairBotState.Create(gameA, 1, 888, DeckStyle.Combo, GoldenOptions());
            var viewB = FairBotState.Create(gameB, 1, 888, DeckStyle.Combo, GoldenOptions());
            var eval = new DeckPlanEvaluator(plan);

            var jobA = new ReplyJob(viewA, profile, 99, eval, viewA.Facts.Opponent.PlayedCardIds, replyNodes, samples: samples);
            var jobB = new ReplyJob(viewB, profile, 99, eval, viewB.Facts.Opponent.PlayedCardIds, replyNodes, samples: samples);
            while (!jobA.IsDone) jobA.StepNode();
            while (!jobB.IsDone) jobB.StepNode();
            int allowance = ReplyModel.SearchAllowance(samples, replyNodes);
            Check(jobA.Nodes <= allowance, $"extra-turn ReplyJob exceeded SearchAllowance ({jobA.Nodes} > {allowance})");
            Check(jobA.Value == jobB.Value,
                $"Time Warp extra-turn ReplyJob diverged across hidden twin ({jobA.Value} vs {jobB.Value})");
            return (jobA.Value, jobB.Value, jobA.Nodes);
        }

        // Lethal extra turn (opp at 10 HP vs 4/5 Yeti + 6-dmg Fireball) must actually run extraTurnBeam and credit >= 850.
        var lethal = RunCase(oppHp: 10, replyNodes: 80, samples: 2);
        var nonLethal = RunCase(oppHp: 30, replyNodes: 80, samples: 2);
        Check(lethal.nodesA > 1, "extraTurnBeam must execute (nodes > 1), got " + lethal.nodesA);
        Check(lethal.valA >= 850.0, "lethal extra turn must credit >= 850.0, got " + lethal.valA);
        Check(nonLethal.valA < 850.0, "non-lethal extra turn must stay < 850.0, got " + nonLethal.valA);

        // Small budget and samples=0 must strictly respect SearchAllowance(samples, replyNodes).
        RunCase(oppHp: 10, replyNodes: 8, samples: 1);
        var zeroSamples = RunCase(oppHp: 10, replyNodes: 80, samples: 0);
        Check(zeroSamples.nodesA == 1, "samples=0 must not spawn extraTurnBeam, got nodes=" + zeroSamples.nodesA);

        // Non-Wild decks (e.g. Standard Zarimi Priest) must NEVER enter Wild extra-turn lookahead or its 850 floor.
        {
            var nonWildPlan = MakePlan("fair-std-extra", pb, isWild: false);
            var nonWildEval = DeckPlanEvaluator.ForProfile(nonWildPlan, profile);
            Check(!nonWildEval.ArchetypePlaybooks, "non-Wild ForProfile must have ArchetypePlaybooks=false");
            var g = CreateMatch(CardClass.MAGE, 1, deck, new[] { "CS2_182", "CS2_200" }, randomSeed: 47);
            var opp = g.CurrentPlayer; var own = opp.Opponent;
            Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn (non-Wild)");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;
            opp.Hero.Damage = 20; // 10 HP lethal on extra turn
            Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.BoardZone);
            var tw = Entity.FromCard(own, Cards.FromId("UNG_028t"), zone: own.HandZone);
            Entity.FromCard(own, Cards.FromId("CS2_029"), zone: own.HandZone);
            Check(g.Process(PlayCardTask.Spell(own, tw)), "cast Time Warp (non-Wild)");
            var view = FairBotState.Create(g, 1, 888, DeckStyle.Combo, GoldenOptions());
            var job = new ReplyJob(view, profile, 99, nonWildEval, view.Facts.Opponent.PlayedCardIds, replyNodes: 80, samples: 2);
            while (!job.IsDone) job.StepNode();
            Check(job.Nodes == 1, "non-Wild deck must not run extraTurnBeam (nodes=1), got " + job.Nodes);
            Check(job.Value < 850.0, "non-Wild deck must not receive extra-turn 850 floor, got " + job.Value);
        }
    }

    // Joint multi-secret sampling fix: changing the second real own Secret must NEVER alter the replier policy's
    // sampled Secret belief for any slot.
    private static void JointMultiSecretSamplingInvariance()
    {
        var deck = new[] { "UNG_028", "EX1_295", "EX1_289", "EX1_287", "CS2_029" };
        FairBotState BuildTwoSecretEnd(string sec1, string sec2)
        {
            var g = CreateMatch(CardClass.MAGE, 1, deck, new[] { "CS2_182", "CS2_200" }, randomSeed: 61);
            var opp = g.CurrentPlayer;
            var own = opp.Opponent;
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.HandZone);
            Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;
            var s1 = Entity.FromCard(own, Cards.FromId(sec1), zone: own.HandZone);
            Check(g.Process(PlayCardTask.Spell(own, s1)), "play sec1");
            var s2 = Entity.FromCard(own, Cards.FromId(sec2), zone: own.HandZone);
            Check(g.Process(PlayCardTask.Spell(own, s2)), "play sec2");
            var view = FairBotState.Create(g, 1, 412, DeckStyle.Combo, GoldenOptions());
            return view.ForReplyEndTurn();
        }

        var endA = BuildTwoSecretEnd("EX1_295", "EX1_289"); // Ice Block + Ice Barrier
        var endB = BuildTwoSecretEnd("EX1_295", "EX1_287"); // Ice Block + Counterspell
        int oppUnknown = endA.Facts.Opponent.Hand.Count(c => c.Unknown);
        var sample = new HandSample(Enumerable.Repeat("CS2_182", oppUnknown).ToArray(), 1.0);
        for (int s = 1; s <= 8; s++)
        {
            var polA = ReplyModel.SampleRoots(endA, sample, 900 + s * 37, keepDeckOrder: true, searchPolicy: true).Policy;
            var polB = ReplyModel.SampleRoots(endB, sample, 900 + s * 37, keepDeckOrder: true, searchPolicy: true).Policy;
            Check(polA != null && polB != null, "policy root must exist when owner has Secrets");
            var idsA = polA.FingerprintGame.Player1.SecretZone.Where(c => c.IsSecret).Select(c => c.Card.Id).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var idsB = polB.FingerprintGame.Player1.SecretZone.Where(c => c.IsSecret).Select(c => c.Card.Id).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Check(idsA.SequenceEqual(idsB),
                "Joint multi-secret sampling leaked real second secret into policy belief: " + string.Join(",", idsA) + " vs " + string.Join(",", idsB));
        }
    }

    // Metamorphic M4 proof: changing owner's private hand cards must NOT alter the simulated replier's chosen actions
    // under sota-fair-reply-policy (no omniscient replier peeking at owner's combo hand).
    private static void FairReplierPolicyHiddenHandInvariance()
    {
        var deck = new[] { "GIL_820", "LOOT_358", "LOOT_516", "CFM_668", "FP1_030", "CS2_182", "CS2_200" };
        var pb = DeckPlaybook.Infer(deck, isCombo: true);
        var plan = MakePlan("fair-m4-replier", pb);
        var profile = MakeProfile("fair-m4", plan.Id);

        List<string> CollectReplyLines(string[] ownHandIds)
        {
            var g = CreateMatch(CardClass.SHAMAN, 1, deck, new[] { "CS2_182", "CS2_200" }, randomSeed: 73);
            var opp = g.CurrentPlayer;
            var own = opp.Opponent;
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.HandZone);
            Entity.FromCard(opp, Cards.FromId("CS2_120"), zone: opp.HandZone);
            Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 7; own.UsedMana = 0;
            Entity.FromCard(own, Cards.FromId("CS2_182"), zone: own.BoardZone);
            foreach (var id in ownHandIds) Entity.FromCard(own, Cards.FromId(id), zone: own.HandZone);

            var view = FairBotState.Create(g, 1, 555, DeckStyle.Combo, GoldenOptions());
            var eval = DeckPlanEvaluator.ForProfile(plan, profile);
            var job = new ReplyJob(view, profile, 123, eval, Array.Empty<string>(), replyNodes: 100, samples: 4);
            var lines = new List<string>();
            job.ObserveSample = (_, line, __) => lines.Add(line == null ? "" : string.Join(";", line));
            while (!job.IsDone) job.StepNode();
            return lines;
        }

        var linesComboHand = CollectReplyLines(new[] { "GIL_820", "LOOT_358", "LOOT_516" });
        var linesVanillaHand = CollectReplyLines(new[] { "CS2_182", "CS2_200", "CS2_120" });
        Check(linesComboHand.Count == 4 && linesComboHand.SequenceEqual(linesVanillaHand),
            "M4 fair replier policy must be invariant to owner's hidden hand cards: "
            + string.Join(" | ", linesComboHand) + " vs " + string.Join(" | ", linesVanillaHand));
    }

    // Regression (#3): ReplierPolicyValue must be bit-for-bit invariant across radically different owner DeckPlans
    // (weights, aggression curve, BrainOptions, playbooks) AND across different concrete cards drawn into owner's hand.
    private static void FairReplierPolicyNeutralWeightsAndOwnerDrawInvariance()
    {
        var deck = new[] { "GIL_820", "LOOT_358", "LOOT_516", "CS2_182", "CS2_200" };
        var gA = CreateMatch(CardClass.SHAMAN, 1, deck, new[] { "CS2_182", "CS2_200" }, randomSeed: 501);
        var oppA = gA.CurrentPlayer; var ownA = oppA.Opponent;
        Check(gA.Process(EndTurnTask.Any(oppA)) && gA.CurrentPlayer == ownA, "advance A");
        ownA.BaseMana = 6; ownA.UsedMana = 0;
        var gB = gA.CloneExact();
        var ownB = gB.Player1;
        // Inject radically different concrete card identities into owner's hand (simulating a concrete draw during reply).
        foreach (var c in ownA.HandZone.ToArray()) { ownA.HandZone.Remove(c); ownA.SetasideZone.Add(c); }
        foreach (var c in ownB.HandZone.ToArray()) { ownB.HandZone.Remove(c); ownB.SetasideZone.Add(c); }
        Entity.FromCard(ownA, Cards.FromId("GIL_820"), zone: ownA.HandZone);
        Entity.FromCard(ownA, Cards.FromId("EX1_295"), zone: ownA.HandZone);
        Entity.FromCard(ownB, Cards.FromId("CS2_231"), zone: ownB.HandZone);
        Entity.FromCard(ownB, Cards.FromId("CS2_120"), zone: ownB.HandZone);

        var endA = FairBotState.Create(gA, 1, 111, DeckStyle.Combo, GoldenOptions()).ForReplyEndTurn();
        var endB = FairBotState.Create(gB, 1, 111, DeckStyle.Combo, GoldenOptions()).ForReplyEndTurn();
        var oppHandA = Enumerable.Repeat("CS2_182", endA.Facts.Opponent.Hand.Count(c => c.Unknown)).ToArray();
        var oppHandB = Enumerable.Repeat("CS2_182", endB.Facts.Opponent.Hand.Count(c => c.Unknown)).ToArray();
        var replyA = endA.SampleReplyRoots(oppHandA, 222, keepDeckOrder: true, searchPolicy: false).Actual;
        var replyB = endB.SampleReplyRoots(oppHandB, 222, keepDeckOrder: true, searchPolicy: false).Actual;

        var aggroWeights = new EvaluatorWeights(0.4, 2.5, 3.2, 0.8, 0.9, 1.0, 4, 4, 4, 4, 4, 4);
        var controlWeights = new EvaluatorWeights(2.0, 0.4, 1.8, 2.2, 2.5, 3.0, 0, 0, 0, 0, 0, 0);
        var planAggro = new DeckPlan("p-aggro", "npc-wild-a", Array.Empty<MatchupClasses>(), Array.Empty<MulliganRule>(),
            Array.Empty<CardRoleEntry>(), Array.Empty<HoldRule>(), Array.Empty<RemovalThreshold>(),
            new[] { new AggressionPoint(1, int.MaxValue, int.MaxValue, 2.5) },
            Array.Empty<PlanHint>(), Array.Empty<DiscoverPreference>(), Array.Empty<RewindPreference>(),
            aggroWeights, DeckPlaybook.Infer(deck, isCombo: true), isWild: true);
        var planControl = new DeckPlan("p-ctrl", "npc-wild-b", Array.Empty<MatchupClasses>(), Array.Empty<MulliganRule>(),
            Array.Empty<CardRoleEntry>(), Array.Empty<HoldRule>(), Array.Empty<RemovalThreshold>(),
            new[] { new AggressionPoint(1, int.MaxValue, int.MaxValue, 0.3) },
            Array.Empty<PlanHint>(), Array.Empty<DiscoverPreference>(), Array.Empty<RewindPreference>(),
            controlWeights, DeckPlaybook.Empty, isWild: true);

        var brainA = new BrainOptions(scales: new Dictionary<string, double> { ["ownBoard"] = 2.0, ["enemyLife"] = 2.0 });
        var evalA = new DeckPlanEvaluator(planAggro, brainA) { ArchetypePlaybooks = true, SotaPlaybookV3 = true };
        var evalB = new DeckPlanEvaluator(planControl, brain: null) { ArchetypePlaybooks = false, SotaPlaybookV3 = false };

        double valA = evalA.ReplierPolicyValue(replyA.Facts);
        double valB = evalB.ReplierPolicyValue(replyB.Facts);
        Check(valA == valB, $"ReplierPolicyValue must be invariant to owner weights/brain/hand draws: {valA} vs {valB}");

        // Varying owner BrainOptions (including Prune=true vs Prune=false) must NOT alter replier policy lines under fairReplyPolicy.
        List<string> CollectPruneLines(BrainOptions brain)
        {
            var g = CreateMatch(CardClass.SHAMAN, 1, deck, new[] { "CS2_182", "CS2_200" }, randomSeed: 517);
            var opp = g.CurrentPlayer; var own = opp.Opponent;
            // Duplicate friendly and enemy minions create equivalence classes that TurnBeam pruning would collapse if enabled.
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.BoardZone);
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.BoardZone);
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.HandZone);
            Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.HandZone);
            Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance prune test");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 7; own.UsedMana = 0;
            Entity.FromCard(own, Cards.FromId("CS2_120"), zone: own.BoardZone);
            Entity.FromCard(own, Cards.FromId("CS2_120"), zone: own.BoardZone);

            var prof = MakeProfile("fair-prune", planAggro.Id).WithBudget(FastGoldenBudget.WithBrain(brain));
            var eval = DeckPlanEvaluator.ForProfile(planAggro, prof);
            var view = FairBotState.Create(g, 1, 519, DeckStyle.Combo, GoldenOptions());
            var job = new ReplyJob(view, prof, 131, eval, Array.Empty<string>(), replyNodes: 60, samples: 3);
            var lines = new List<string>();
            job.ObserveSample = (_, line, __) => lines.Add(line == null ? "" : string.Join(";", line));
            while (!job.IsDone) job.StepNode();
            return lines;
        }

        var linesPruneOn = CollectPruneLines(new BrainOptions(scales: new Dictionary<string, double> { ["ownBoard"] = 2.5 }, prune: true));
        var linesPruneOff = CollectPruneLines(new BrainOptions(scales: new Dictionary<string, double> { ["ownBoard"] = 0.5 }, prune: false));
        Check(linesPruneOn.Count == 3 && linesPruneOn.SequenceEqual(linesPruneOff),
            "fairReplyPolicy replier lines must be invariant to owner BrainOptions.Prune: "
            + string.Join(" | ", linesPruneOn) + " vs " + string.Join(" | ", linesPruneOff));
    }

    // Regression (Pass 1 #1): Under fairReplyPolicy, replier Policy must mask owner's materialized deck (identities, triggers, order)
    // so forced-draw plays (e.g. Coldlight Oracle EX1_050) produce identical policy lines across different owner topdecks,
    // while Actual still replays on owner's real materialized deck and scores real outcomes (e.g. Casts-When-Drawn lethal).
    private static void FairReplierPolicyOwnerDeckMaskingAndActualScoring()
    {
        var deckIds = new[] { "GIL_820", "LOOT_358", "LOOT_516", "CS2_182", "CS2_200" };
        var pb = DeckPlaybook.Infer(deckIds, isCombo: true);
        var plan = MakePlan("fair-owner-deck-mask", pb, isWild: true);
        var profile = MakeProfile("fair-owner-deck-mask", plan.Id);

        (FairBotState View, Game Game) BuildState(string topDeckCardId, bool addCompetingYeti, bool orderDeck = false)
        {
            var g = CreateMatch(CardClass.SHAMAN, 1, deckIds, new[] { "CS2_182", "CS2_200" }, randomSeed: 613);
            var opp = g.CurrentPlayer; var own = opp.Opponent;
            // Make EX1_050 (Coldlight Oracle) publicly known in opponent's hand via Youthful Brewmaster bounce so ReplyJob always has it.
            opp.BaseMana = 10; opp.UsedMana = 0;
            var oracle = (Minion)Entity.FromCard(opp, Cards.FromId("EX1_050"), zone: opp.BoardZone);
            var brew1 = Entity.FromCard(opp, Cards.FromId("EX1_049"), zone: opp.HandZone);
            Check(g.Process(PlayCardTask.Any(opp, brew1, oracle)), "opp bounces Coldlight Oracle");
            if (addCompetingYeti)
            {
                var yeti = (Minion)Entity.FromCard(opp, Cards.FromId("CS2_182"), zone: opp.BoardZone);
                var brew2 = Entity.FromCard(opp, Cards.FromId("EX1_049"), zone: opp.HandZone);
                Check(g.Process(PlayCardTask.Any(opp, brew2, yeti)), "opp bounces Yeti");
            }
            // Clear the Brewmasters so board is clean and opponent mana next turn is 4.
            foreach (var m in opp.BoardZone.ToArray()) { m.Damage = m.Health + 5; }
            g.DeathProcessingAndAuraUpdate();
            opp.BaseMana = 3; // Next turn opp draws 1 unknown card (or has 4 mana).
            Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 4; own.UsedMana = 0;
            own.Hero.Damage = 20; // Own at 10 HP: drawing GVG_056t (Burrowing Mine, 10 dmg) is lethal!
            if (orderDeck)
            {
                var polkelt = Entity.FromCard(own, Cards.FromId("SCH_428"), zone: own.HandZone);
                Check(g.Process(PlayCardTask.Minion(own, polkelt)), "own plays Polkelt");
                foreach (var m in own.BoardZone.ToArray()) { m.Damage = m.Health + 5; }
                g.DeathProcessingAndAuraUpdate();
            }
            var view = FairBotState.Create(g, 1, 619, DeckStyle.Combo, GoldenOptions()).WithDeckOf(topDeckCardId);
            return (view, g);
        }

        // Part A: With competing Yeti + Coldlight Oracle, Policy masks owner's deck so Bomb vs Wisp produces IDENTICAL policy lines.
        var (viewBombChoice, _) = BuildState("GVG_056t", addCompetingYeti: true);
        var (viewWispChoice, _) = BuildState("CS2_231", addCompetingYeti: true);

        var endBombChoice = viewBombChoice.ForReplyEndTurn();
        var endWispChoice = viewWispChoice.ForReplyEndTurn();
        int oppUnknownChoice = endBombChoice.Facts.Opponent.Hand.Count(c => c.Unknown);
        var choiceSample = new HandSample(Enumerable.Repeat("CS2_231", oppUnknownChoice).ToArray(), 1.0);
        var rootsBomb = ReplyModel.SampleRoots(endBombChoice, choiceSample, 777, keepDeckOrder: true, searchPolicy: true, maskOwnerDeckInPolicy: true);
        var rootsWisp = ReplyModel.SampleRoots(endWispChoice, choiceSample, 777, keepDeckOrder: true, searchPolicy: true, maskOwnerDeckInPolicy: true);
        Check(rootsBomb.Policy != null && rootsWisp.Policy != null, "maskOwnerDeckInPolicy must fork Policy when own deck is materialized");
        Check(rootsBomb.Policy.FingerprintGame.Player1.DeckZone.All(c => c is SabberStoneCore.Model.Entities.Unknown),
            "Policy root must mask all owner deck cards to Unknown");
        Check(rootsBomb.Actual.FingerprintGame.Player1.DeckZone.Any(c => c.Card.Id == "GVG_056t"),
            "Actual root must preserve owner's real materialized deck");
        Check(rootsBomb.Policy.FingerprintGame.Player1.DeckZone.Select(c => c.Id)
            .SequenceEqual(rootsWisp.Policy.FingerprintGame.Player1.DeckZone.Select(c => c.Id)),
            "Policy root must canonicalize owner deck order identically across topdecks");

        (List<string> Lines, double Value, double? Survival) RunReply(FairBotState view)
        {
            var eval = DeckPlanEvaluator.ForProfile(plan, profile);
            var job = new ReplyJob(view, profile, 313, eval, view.Facts.Opponent.PlayedCardIds, replyNodes: 80, samples: 2);
            var lines = new List<string>();
            job.ObserveSample = (_, line, __) => lines.Add(line == null ? "" : string.Join(";", line));
            while (!job.IsDone) job.StepNode();
            return (lines, job.Value, job.Survival);
        }

        var resBombChoice = RunReply(viewBombChoice);
        var resWispChoice = RunReply(viewWispChoice);
        Check(resBombChoice.Lines.Count == 2 && resBombChoice.Lines.SequenceEqual(resWispChoice.Lines),
            "Replier policy lines must be identical regardless of owner's materialized topdeck (Bomb vs Wisp): "
            + string.Join(" | ", resBombChoice.Lines) + " vs " + string.Join(" | ", resWispChoice.Lines));

        // Part B: With Coldlight Oracle as opponent's only real play, both produce the same policy line (playing Oracle),
        // while Actual still replays on the real owner deck so GVG_056t kills the 10-HP owner and lowers Survival/Value!
        var (viewBombForced, _) = BuildState("GVG_056t", addCompetingYeti: false);
        var (viewWispForced, _) = BuildState("CS2_231", addCompetingYeti: false);
        var resBombForced = RunReply(viewBombForced);
        var resWispForced = RunReply(viewWispForced);
        Check(resBombForced.Lines.Count == 2 && resBombForced.Lines.SequenceEqual(resWispForced.Lines),
            "Forced-draw replier policy lines must match across Bomb vs Wisp decks");
        Check(resBombForced.Survival.HasValue && resBombForced.Survival.Value < 1.0 && !resWispForced.Survival.HasValue,
            $"Actual must score real Bomb death on forced draw while Wisp survives (bombSurvival={resBombForced.Survival}, wispSurvival={resWispForced.Survival})");

        // Part C: Ordered-deck state (SCH_428) with keepDeckOrder=true still masks owner deck order in Policy.
        var (viewOrderedBomb, _) = BuildState("GVG_056t", addCompetingYeti: true, orderDeck: true);
        var (viewOrderedWisp, _) = BuildState("CS2_231", addCompetingYeti: true, orderDeck: true);
        var resOrdBomb = RunReply(viewOrderedBomb);
        var resOrdWisp = RunReply(viewOrderedWisp);
        Check(resOrdBomb.Lines.Count == 2 && resOrdBomb.Lines.SequenceEqual(resOrdWisp.Lines),
            "Ordered owner deck must still be masked in Policy under keepDeckOrder=true");
    }

    // Regression (Pass 1 #5): Countered spell (EX1_287 Counterspell) must NOT increment SpellsPlayedThisTurn,
    // matching HistoryFacts.PlayerCastsThisTurn (CasterKind == Player && Outcome == Completed).
    private static void CounteredSpellDoesNotIncrementSpellsPlayedThisTurn()
    {
        foreach (int seat in new[] { 1, 2 })
        {
            var g = CreateMatch(CardClass.DRUID, seat, new[] { "BT_255", "CS2_008", "CS2_182" });
            var opp = g.CurrentPlayer; var own = opp.Opponent;
            var cs = Entity.FromCard(opp, Cards.FromId(Counterspell), zone: opp.HandZone);
            Check(g.Process(PlayCardTask.Spell(opp, cs)), "opp arms Counterspell");
            Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn");
            foreach (var c in own.HandZone.ToArray()) { own.HandZone.Remove(c); own.SetasideZone.Add(c); }
            own.BaseMana = 10; own.UsedMana = 0;

            var counteredSpell = Entity.FromCard(own, Cards.FromId("CS2_008"), zone: own.HandZone);
            Check(g.Process(PlayCardTask.Any(own, counteredSpell, opp.Hero)), "own casts Moonfire into Counterspell");
            Check(!opp.SecretZone.Any(c => c.IsSecret), "Counterspell should have fired");

            var afterCounterView = FairBotState.Create(g, seat, 721, DeckStyle.Combo, GoldenOptions());
            Check(afterCounterView.Facts.Own.SpellsPlayedThisTurn == 0,
                $"Countered spell must NOT increment Own.SpellsPlayedThisTurn (seat={seat}, got={afterCounterView.Facts.Own.SpellsPlayedThisTurn})");

            // Next completed spell DOES increment SpellsPlayedThisTurn (both via incremental Apply and fresh FairBotState.Create).
            var realSpell = Entity.FromCard(own, Cards.FromId("CS2_008"), zone: own.HandZone);
            var viewBeforeReal = FairBotState.Create(g, seat, 722, DeckStyle.Combo, GoldenOptions());
            var simAfterReal = viewBeforeReal.Apply(viewBeforeReal.Actions.First(a => a.Source == realSpell.Id && a.Target == opp.Hero.Id));
            Check(simAfterReal.Facts.Own.SpellsPlayedThisTurn == 1,
                $"Completed spell via Apply must increment Own.SpellsPlayedThisTurn to 1 (seat={seat}, got={simAfterReal.Facts.Own.SpellsPlayedThisTurn})");

            Check(g.Process(PlayCardTask.Any(own, realSpell, opp.Hero)), "own casts second Moonfire");
            var afterRealView = FairBotState.Create(g, seat, 723, DeckStyle.Combo, GoldenOptions());
            Check(afterRealView.Facts.Own.SpellsPlayedThisTurn == 1,
                $"Completed spell must increment Own.SpellsPlayedThisTurn to 1 (seat={seat}, got={afterRealView.Facts.Own.SpellsPlayedThisTurn})");
        }
    }

    // Regression (#4): Wild SOTA scope must strictly exclude non-Wild plans (Standard/Classic/boss) and Arena profiles
    // even when DeckPlaybook.Infer produces a non-empty playbook (e.g. FaceClockAggro), and only register PR #1's flags.
    private static void WildSotaScopeExcludesStandardClassicArenaAndBossDecks()
    {
        Check(AiFixes.Registered.Contains("archetype-playbooks", StringComparer.Ordinal), "archetype-playbooks must be registered");
        Check(AiFixes.Registered.Contains("sota-playbook-v3", StringComparer.Ordinal), "sota-playbook-v3 must be registered");
        Check(AiFixes.Registered.Contains("sota-fair-reply-policy", StringComparer.Ordinal), "sota-fair-reply-policy must be registered");

        var aggroPb = DeckPlaybook.Infer(new[] { "TSC_086", "CFM_637", "DRG_056", "CS2_146" }, isAggro: true);
        Check(aggroPb.Has(PlaybookKind.FaceClockAggro), "fixture must infer FaceClockAggro");
        var stdPlan = MakePlan("npc-std-pirates", aggroPb, isWild: false);
        var classicPlan = MakePlan("npc-classic-aggro", aggroPb, isWild: false);
        var wildPlan = MakePlan("npc-wild-pirates", aggroPb, isWild: true);
        var emptyWildPlan = MakePlan("npc-wild-vanilla", DeckPlaybook.Empty, isWild: true);
        var prof = MakeProfile("scope-prof", wildPlan.Id);

        Check(!stdPlan.IsWild && !AiFixes.IsWildSotaScope(stdPlan, prof), "Standard deck must NOT enter Wild SOTA scope");
        Check(!classicPlan.IsWild && !AiFixes.IsWildSotaScope(classicPlan, prof), "Classic deck must NOT enter Wild SOTA scope");
        Check(!DeckPlans.DragonWarrior.IsWild && !AiFixes.IsWildSotaScope(DeckPlans.DragonWarrior, prof), "Run-boss DragonWarrior must NOT enter Wild SOTA scope");
        Check(!AiFixes.IsWildSotaScope(emptyWildPlan, prof), "Empty-playbook Wild deck must NOT enter Wild SOTA scope");
        Check(wildPlan.IsWild && AiFixes.IsWildSotaScope(wildPlan, prof), "Wild playbook deck MUST enter Wild SOTA scope");

        var stdEval = DeckPlanEvaluator.ForProfile(stdPlan, prof);
        Check(!stdEval.ArchetypePlaybooks && !stdEval.SotaPlaybookV3,
            "DeckPlanEvaluator.ForProfile must keep playbooks and SOTA off for non-Wild plans");
        var stdFallback = DeckPlanEvaluator.ForFallback(stdPlan, prof);
        Check(stdFallback == null || (!stdFallback.ArchetypePlaybooks && !stdFallback.SotaPlaybookV3),
            "DeckPlanEvaluator.ForFallback must keep playbooks and SOTA off for non-Wild plans");
        var wildEval = DeckPlanEvaluator.ForProfile(wildPlan, prof);
        Check(wildEval.ArchetypePlaybooks && wildEval.SotaPlaybookV3,
            "DeckPlanEvaluator.ForProfile must enable playbooks and SOTA for Wild playbook plans");

        // Arena profile must be excluded identically in IsWildSotaScope, ForProfile, and ForFallback even on a Wild DeckPlan.
        var arenaProf = prof.WithArenaPlay(new ArenaPlay(ArenaStyle.Tempo, Array.Empty<string>()));
        Check(!AiFixes.IsWildSotaScope(wildPlan, arenaProf), "Arena profile must NOT enter Wild SOTA scope");
        var arenaEval = DeckPlanEvaluator.ForProfile(wildPlan, arenaProf);
        Check(!arenaEval.ArchetypePlaybooks && !arenaEval.SotaPlaybookV3,
            "DeckPlanEvaluator.ForProfile must disable playbooks and SOTA for Arena profiles");
        var arenaFallback = DeckPlanEvaluator.ForFallback(wildPlan, arenaProf);
        Check(arenaFallback != null && !arenaFallback.ArchetypePlaybooks && !arenaFallback.SotaPlaybookV3,
            "DeckPlanEvaluator.ForFallback must disable playbooks and SOTA for Arena profiles");
    }

    // Regression (#9): Carnivorous Cube (LOOT_161e) must encode TWO full-health printed copies in both legacy DeathValue and measured Death.
    private static void CarnivorousCubeMeasuredAndLegacyDoubleCopy()
    {
        var g = CreateMatch(CardClass.WARLOCK, 1, new[] { "LOOT_161", "CORE_LOOT_368", "CS2_182" }, new[] { "CS2_182" }, randomSeed: 601);
        var opp = g.CurrentPlayer; var own = opp.Opponent;
        Check(g.Process(EndTurnTask.Any(opp)) && g.CurrentPlayer == own, "advance to own turn");
        own.BaseMana = 10; own.UsedMana = 0;
        var voidlord = Entity.FromCard(own, Cards.FromId("CORE_LOOT_368"), zone: own.BoardZone);
        var cube = Entity.FromCard(own, Cards.FromId("LOOT_161"), zone: own.HandZone);
        var playCube = own.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source?.Id == cube.Id && t.ActionTarget?.Id == voidlord.Id);
        Check(playCube != null && g.Process(playCube), "play Carnivorous Cube targeting Voidlord");

        var facts = FairBotState.Create(g, 1, 611, DeckStyle.Control, GoldenOptions()).Facts;
        var cubeCard = facts.Own.Board.FirstOrDefault(m => m.CardId == "LOOT_161");
        Check(cubeCard != null, "Cube must be on board");
        var printedVoidlord = Cards.FromId("CORE_LOOT_368");
        Check(cubeCard.DeathValue.Bodies == 2 && cubeCard.DeathValue.Health == 2 * printedVoidlord.Health
            && cubeCard.DeathValue.Attack == 2 * printedVoidlord.ATK,
            $"Cube legacy DeathValue must represent 2 full-health copies: bodies={cubeCard.DeathValue.Bodies} atk={cubeCard.DeathValue.Attack} hp={cubeCard.DeathValue.Health}");
        Check(cubeCard.Death != null && cubeCard.Death.Now.Bodies == 2 && cubeCard.Death.Now.Health == 2 * printedVoidlord.Health,
            $"Cube measured Death must represent 2 full-health copies: bodies={cubeCard.Death?.Now.Bodies} hp={cubeCard.Death?.Now.Health}");
        Check(cubeCard.Held != null && cubeCard.Held.Contains("CORE_LOOT_368"), "Cube Held must contain swallowed Voidlord");
    }
}
