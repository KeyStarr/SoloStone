using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

// DebugToolkit 0.4.0 "Auto Win" as seen by Duels (no Duels code changed for it). Auto Win makes the OPPONENT concede through
// the engine's own ConcedeTask (SoloStone's ClientBridge.ConcedeNpcForTest, or the toolkit's engine fallback, process exactly
// this task). Duels then records the result the way MatchBridge.Tick does: once the engine game is COMPLETE and no result was
// recorded yet, RecordResult(game.Player1.PlayState.ToString()). These tests run that chain against real engine games built
// from real run setups, in a temporary save folder (never the real Duels runs folder).
public static partial class DuelsTests
{
    static void RunAutoWinTests()
    {
        Run("auto win: the opponent's engine concession is a Duels WIN, counted once (repeated ticks/clicks), no loss", AwOnce, null);
        Run("auto win: rewards after the win - Passive Treasure, Hybrid Buckets, Active Treasure at their rounds; nothing preserved is lost", AwRewards, null);
        Run("auto win: run saved and resumed between auto wins; 12 auto wins complete the run (archived, no further match)", AwTwelve, null);
        Run("auto win: no currency or account rewards exist in a Duels run", AwNoCurrency, null);
    }

    /// <summary>MatchBridge's recording rule (Plugin\MatchBridge.cs Tick/RecordResult), for a headless game.</summary>
    sealed class BridgeSim
    {
        internal bool Recorded;
        internal int Records;
        internal void Tick(RunManager m, Game g)
        {
            if (g != null && g.State == State.COMPLETE && !Recorded) { Recorded = true; Records++; m.RecordResult(g.Player1.PlayState.ToString()); }
        }
    }

    /// <summary>One match won with Auto Win: setup -> engine game -> the opponent concedes -> bridge ticks (several times).</summary>
    static Game AutoWin(RunManager m, BridgeSim bridge)
    {
        var setup = m.PrepareMatch();
        var g = GameFor(setup);
        m.MarkMatchStarted(setup);
        Check(g.State == State.RUNNING, "match not running");
        Check(g.Process(ConcedeTask.Any(g.Player2)), "the engine refused the opponent's concession");
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "auto win did not end the game as a win: " + g.State + " " + g.Player1.PlayState);
        for (int i = 0; i < 3; i++) bridge.Tick(m, g);   // the bridge ticks every frame; it must record once
        return g;
    }

    static void AwOnce()
    {
        var m = ReadyRun(Work("autowin-once"), 4242);
        var bridge = new BridgeSim();
        AutoWin(m, bridge);
        Check(bridge.Records == 1, "recorded " + bridge.Records + " times");
        Check(m.Current.Wins == 1 && m.Current.Losses == 0, "record " + m.Current.Wins + "-" + m.Current.Losses);
        Check(m.Current.Matches.Count == 1 && m.Current.Matches[0].Result == "WON", "match record " + (m.Current.Matches.Count == 0 ? "none" : m.Current.Matches[0].Result));
        // a second record for the same match is impossible (the run left InMatch): no duplicate victory
        bool refused = false;
        try { m.RecordResult("WON"); } catch (InvalidOperationException) { refused = true; }
        Check(refused && m.Current.Wins == 1, "a second result was accepted");
        // pending reward: no match can start before the reward is chosen (no skipped reward)
        Check(m.Current.Phase == RunPhase.Reward, "phase " + m.Current.Phase);
        bool blocked = false;
        try { m.PrepareMatch(); } catch (InvalidOperationException) { blocked = true; }
        Check(blocked, "a match could start with a reward pending");
        report_line("     auto win: 1 engine concession -> 1 WIN recorded (3 ticks), second result refused, reward pending");
    }

    static void AwRewards()
    {
        string folder = Work("autowin-rewards");
        var m = ReadyRun(folder, 4343);
        string hero = m.Current.HeroCardId, power = m.Current.HeroPowerId, sig = m.Current.SignatureTreasureId;
        var start = m.Current.Deck.ToList();
        var bridge = new BridgeSim();
        var seen = new List<string>();
        for (int round = 1; round <= 2; round++)
        {
            bridge = new BridgeSim();
            AutoWin(m, bridge);
            while (m.Current.Phase == RunPhase.Reward)
            {
                var offer = m.CurrentOffer;
                seen.Add(round + ":" + offer.Kind);
                if (offer.Kind == "Bucket")
                {
                    Check(offer.Buckets.Count == 3 && offer.Buckets.All(b => b.Cards.Count == 3), "bucket offer shape");
                    Check(offer.Buckets.All(b => !string.IsNullOrEmpty(b.Category)), "not a Hybrid Buckets offer (no category)");
                    Check(offer.Buckets.Select(b => b.Cards.Count).Sum() == 9 && offer.Buckets.SelectMany(b => b.Cards).Distinct().Count() == 9, "duplicate cards in the offer");
                }
                int deckBefore = m.Current.Deck.Count, passives = m.Current.PassiveTreasures.Count, actives = m.Current.ActiveTreasures.Count;
                m.ChooseReward(0);
                if (offer.Kind == "Bucket") Check(m.Current.Deck.Count == deckBefore + 3, "bucket not added");
                if (offer.Kind == "Passive") Check(m.Current.PassiveTreasures.Count == passives + 1, "passive not added");
                if (offer.Kind == "Active") Check(m.Current.ActiveTreasures.Count + m.Current.Deck.Count >= actives + deckBefore + 1, "active not added");
            }
            Check(m.Current.Phase == RunPhase.Ready, "after rewards: " + m.Current.Phase);
        }
        Check(seen.SequenceEqual(new[] { "1:Passive", "1:Bucket", "2:Active", "2:Bucket" }), "reward schedule " + string.Join(",", seen.ToArray()));
        Check(m.Current.HeroCardId == hero && m.Current.HeroPowerId == power && m.Current.SignatureTreasureId == sig, "hero / Hero Power / Signature changed");
        Check(start.All(m.Current.Deck.Contains), "starting deck cards lost");
        Check(m.Current.Wins == 2 && m.Current.Losses == 0 && m.Current.PassiveTreasures.Count == 1, "progress " + m.Current.Wins + "-" + m.Current.Losses);
        // the next match carries the run (deck + treasures, health 30)
        var next = m.PrepareMatch();
        Check(next.MatchNumber == 3 && next.PlayerHealth == m.Current.MaxHealth && next.PlayerDeck.Contains(sig), "next match setup");
        report_line("     auto win rewards: " + string.Join(", ", seen.ToArray()) + "; deck " + m.Current.Deck.Count + " cards, health " + m.Current.MaxHealth);
    }

    static void AwTwelve()
    {
        string folder = Work("autowin-twelve");
        var m = ReadyRun(folder, 4444);
        string runId = m.Current.RunId;
        int wins = 0;
        while (!m.Current.IsOver)
        {
            if (m.Current.Phase == RunPhase.Reward) { m.ChooseReward(0); continue; }
            AutoWin(m, new BridgeSim());
            wins++;
            Check(m.Current.Wins == wins && m.Current.Losses == 0, "after auto win " + wins + ": " + m.Current.Wins + "-" + m.Current.Losses);
            if (!m.Current.IsOver)
            {
                // quit and resume between matches: nothing lost, no reward rerolled
                var pending = m.Current.PendingOffers.Select(o => o.Kind + ":" + string.Join("|", (o.Treasures ?? new List<string>()).Concat((o.Buckets ?? new List<Bucket>()).SelectMany(b => b.Cards)).ToArray())).ToList();
                m = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
                var loaded = m.LoadCurrent();
                Check(loaded != null && loaded.RunId == runId && loaded.Wins == wins, "resume lost the run");
                var again = m.Current.PendingOffers.Select(o => o.Kind + ":" + string.Join("|", (o.Treasures ?? new List<string>()).Concat((o.Buckets ?? new List<Bucket>()).SelectMany(b => b.Cards)).ToArray())).ToList();
                Check(pending.SequenceEqual(again), "a saved reward was rerolled on load");
            }
            Check(wins <= 12, "run did not end at 12 wins");
        }
        Check(wins == 12 && m.Current.Wins == 12 && m.Current.Losses == 0, "12 wins: " + m.Current.Wins + "-" + m.Current.Losses);
        Check(m.Current.Phase == RunPhase.Complete && m.Current.EndKind == RunEndKind.MaxWins, "run not complete: " + m.Current.Phase + " " + m.Current.EndKind);
        Check(m.Current.Matches.Count(x => x.Result == "WON") == 12 && !m.Current.Matches.Any(x => x.Result != "WON"), "a non-win was recorded");
        Check(new SaveStore(folder).IsArchived(runId), "completed run not archived");
        bool blocked = false;
        try { m.PrepareMatch(); } catch (InvalidOperationException) { blocked = true; }
        Check(blocked, "a 13th match could start");
        report_line("     auto win x12: run " + runId + " complete 12-0, archived; saved offers identical after every reload");
    }

    static void AwNoCurrency()
    {
        var names = typeof(DuelsRunState).GetFields().Select(f => f.Name.ToLowerInvariant()).ToList();
        var money = names.Where(n => n.Contains("gold") || n.Contains("currency") || n.Contains("dust") || n.Contains("pack") || n.Contains("coin") || n.Contains("gem")).ToList();
        Check(money.Count == 0, "currency-like run fields: " + string.Join(",", money.ToArray()));
        var store = typeof(RunManager).GetMethods().Select(x => x.Name.ToLowerInvariant()).Where(n => n.Contains("gold") || n.Contains("currency") || n.Contains("grant")).ToList();
        Check(store.Count == 0, "currency-like run manager methods: " + string.Join(",", store.ToArray()));
    }
}
