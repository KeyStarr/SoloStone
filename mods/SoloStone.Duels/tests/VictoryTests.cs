using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>
/// 0.29.1 victory softlock: every kind of game end on the real engine, the Duels result (exactly once, saved), and
/// SoloStone's REAL match-end flow (LocalLadder.Observe -> Settle) on a temporary profile, for a normal match, the 0.29.0
/// mid-match suppression (reproduces the softlock) and the 0.29.1 fix.
/// </summary>
public static partial class DuelsTests
{
    static void RunVictoryTests()
    {
        foreach (var kind in new[] { "attack", "spell", "hero power", "deathrattle", "fatigue", "treasure" })
        {
            var k = kind;
            Run("victory 0.29.1: " + k + " lethal ends the game as a win and Duels records it once (saved)", () => LethalWin(k), null);
        }
        Run("victory 0.29.1: a defeat (fatigue) and a concession record one loss each; a tie counts as a loss", Defeats, null);
        Run("victory 0.29.1: SoloStone match end, normal Duels match: settled, result screen with a reward presentation", () => LadderFlow("normal"), null);
        Run("victory 0.29.1: SoloStone match end, 0.29.0 suppression at Settle reproduces the softlock (result screen, nothing to present)", () => LadderFlow("old"), null);
        Run("victory 0.29.1: SoloStone match end, the Observe-time suppression ends it like a 0.28 match (menu, nothing settled)", () => LadderFlow("fixed"), null);
    }

    // ---- engine game ends -----------------------------------------------------------------------------------------------

    static Game Lethal(string kind)
    {
        var g = TreasureGame();
        var me = g.Player1; var foe = g.Player2;
        Func<int, int> leave = hp => { foe.Hero.Armor = 0; foe.Hero.Damage = foe.Hero.BaseHealth - hp; return hp; };
        switch (kind)
        {
            case "attack":
                leave(3);
                var wolf = ToBoard(me, "CS2_124");             // Wolfrider, 3/1 Charge
                Process(g, MinionAttackTask.Any(me, wolf, foe.Hero));
                break;
            case "spell":
                leave(6);
                Play(g, me, "CS2_029", foe.Hero);              // Fireball
                break;
            case "hero power":
                leave(1);
                var fireblast = (HeroPower)Create(me, "CS2_034", null);
                me.Hero.HeroPower = fireblast;
                Mana(me, 10);
                var hp = me.Options().OfType<HeroPowerTask>().FirstOrDefault(o => o.Target == foe.Hero);
                Check(hp != null, "no Fireblast option on the enemy hero");
                Process(g, hp);
                break;
            case "deathrattle":
                leave(2);
                var gnome = ToBoard(me, "EX1_029");            // Leper Gnome: Deathrattle, 2 damage to the enemy hero
                Play(g, me, "CS2_029", gnome);                 // Fireball the gnome
                break;
            case "fatigue":
                leave(1);
                foreach (var c in foe.DeckZone.ToList()) foe.SetasideZone.Add(foe.DeckZone.Remove(c));
                EndTurn(g);                                     // the opponent draws from an empty deck
                break;
            case "treasure":
                leave(8);
                Play(g, me, "PVPDR_SCH_Active61", null);       // Pure Cold: deal 8 damage to the enemy hero
                break;
        }
        return g;
    }

    static RunManager InMatch(string folder, long seed)
    {
        var m = ReadyRun(folder, seed);
        m.MarkMatchStarted(m.PrepareMatch());
        return m;
    }

    static void LethalWin(string kind)
    {
        var g = Lethal(kind);
        Check(g.State == State.COMPLETE, kind + ": the game did not end (state " + g.State + ", enemy health " + g.Player2.Hero.Health + ")");
        Check(g.Player1.PlayState == PlayState.WON && g.Player2.PlayState == PlayState.LOST, kind + ": " + g.Player1.PlayState + "/" + g.Player2.PlayState);
        string folder = Work("victory-" + kind.Replace(' ', '-'));
        var m = InMatch(folder, 721);
        m.RecordResult(g.Player1.PlayState.ToString());        // exactly what MatchBridge.RecordResult passes
        Check(m.Current.Wins == 1 && m.Current.Losses == 0 && m.Current.Matches.Count(x => x.Result == "WON") == 1, kind + ": run " + m.Current.Wins + "-" + m.Current.Losses);
        Check(m.Current.Phase == RunPhase.Reward && m.CurrentOffer != null, kind + ": no reward after the win (" + m.Current.Phase + ")");
        bool second = false;
        try { m.RecordResult("WON"); second = true; } catch (InvalidOperationException) { }
        Check(!second && m.Current.Wins == 1, kind + ": a second result callback was counted");
        var again = Reopen(folder); again.LoadCurrent();
        Check(again.Current.Wins == 1 && again.Current.Phase == RunPhase.Reward && again.CurrentOffer != null, kind + ": after reloading " + again.Current.Wins + " wins, " + again.Current.Phase);
    }

    static void Defeats()
    {
        var g = TreasureGame();
        var me = g.Player1;
        me.Hero.Damage = me.Hero.BaseHealth - 1;
        foreach (var c in me.DeckZone.ToList()) me.SetasideZone.Add(me.DeckZone.Remove(c));
        EndTurn(g); EndTurn(g);                                  // my next draw is fatigue
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.LOST, "fatigue defeat: " + g.State + " " + g.Player1.PlayState);
        var m = InMatch(Work("defeat-1"), 731);
        m.RecordResult(g.Player1.PlayState.ToString());
        Check(m.Current.Losses == 1 && m.Current.Wins == 0, "defeat recorded as " + m.Current.Wins + "-" + m.Current.Losses);
        var c2 = InMatch(Work("defeat-2"), 732);
        c2.RecordResult("CONCEDED");
        Check(c2.Current.Losses == 1 && c2.Current.Matches.Last().Result == "CONCEDED", "concession: " + c2.Current.Losses);
        var t = InMatch(Work("defeat-3"), 733);
        t.RecordResult("TIED");
        Check(t.Current.Losses == 1, "tie: " + t.Current.Losses + " losses");
    }

    // ---- SoloStone's own match end -------------------------------------------------------------------------------------

    static void SetLadder(string field, object value) { SoloStoneProfileSink.SoloType("LocalLadder").GetField(field, AllFlags).SetValue(null, value); }
    static object GetLadder(string field) { return SoloStoneProfileSink.SoloType("LocalLadder").GetField(field, AllFlags).GetValue(null); }
    static void NoSend<T>(int id, T packet) { }
    static bool SkipUnityLog() { return false; }

    static void LadderFlow(string mode)
    {
        string path = TempProfilePath("ladder-" + mode);
        var profile = OpenProfile(path);
        var saved = new[] { "profile", "active", "result", "screen", "terminalFacts", "terminalOutcome", "terminalPetXp", "terminalAchievementEvidence", "error", "nativeFinished", "terminalTurns", "conceded", "scenarioDoneAt" }
            .ToDictionary(f => f, f => GetLadder(f));
        try
        {
            string hero; string slot = AnySlot(out hero);
            var t = SoloStoneProfileSink.ProfileType;
            var recordType = SoloStoneProfileSink.SoloType("LocalMatchRecord");
            var begin = t.GetMethods(AllFlags).First(m => m.Name == "BeginLaunch" && m.GetParameters().Length == 4);
            var noop = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(recordType), typeof(DuelsTests).GetMethod("IgnoreRecord", AllFlags).MakeGenericMethod(recordType));
            var record = begin.Invoke(profile, new object[] { slot, "Duels opponent", 7, noop });
            string id = (string)SoloStoneProfileSink.F(record, "Id");
            t.GetMethod("MarkStarted", AllFlags).Invoke(profile, new object[] { id, null });
            // LocalLadder as SoloStone sets it up for a running match: its own copy of the pending record
            SetLadder("profile", profile);
            SetLadder("active", t.GetProperty("Pending").GetValue(profile, null));
            SetLadder("screen", "Playing"); SetLadder("result", null); SetLadder("terminalFacts", null); SetLadder("terminalOutcome", null);
            SetLadder("error", null); SetLadder("nativeFinished", true); SetLadder("scenarioDoneAt", 0f);
            var sink = new SoloStoneProfileSink(profile);
            int before = ((IList)SoloStoneProfileSink.F(sink.Data, "Matches")).Count;
            if (mode == "old") SoloStoneProfileSink.SetF(SoloStoneProfileSink.F(sink.Data, "Pending"), "DebugScenario", true);   // what 0.29.0 did at Settle
            if (mode == "fixed") Check(SoloStoneLadder.Suppress(id) != null, "Suppress did nothing");
            // a finished engine game in a NativeMatch
            var nativeType = SoloStoneProfileSink.SoloType("NativeMatch");
            var ctor = nativeType.GetConstructors(AllFlags).First(c => c.GetParameters().Length == 1);
            var sendType = ctor.GetParameters()[0].ParameterType;
            var send = Delegate.CreateDelegate(sendType, typeof(DuelsTests).GetMethod("NoSend", AllFlags).MakeGenericMethod(sendType.GetGenericArguments()[1]));
            var match = ctor.Invoke(new object[] { send });
            var game = Lethal("spell");
            nativeType.GetProperty("Game", AllFlags).GetSetMethod(true).Invoke(match, new object[] { game });
            var observe = SoloStoneProfileSink.SoloType("LocalLadder").GetMethods(AllFlags).First(m => m.Name == "Observe");
            var logs = new List<string>();
            Action<string> diag = s => logs.Add(s);
            var args = observe.GetParameters().Length == 2 ? new object[] { match, diag } : new object[] { match };
            // Headless only: SoloStone's debug-scenario ending logs through UnityEngine.Debug, which needs the native engine.
            // Its logger (nothing else) is replaced by a no-op for this test; every SoloStone decision runs as in the client.
            var harmony = new HarmonyLib.Harmony("duels.tests.unity-log");
            var debugType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Debug", false)).FirstOrDefault(x => x != null);
            if (debugType != null)
                foreach (var name in new[] { "Log", "LogWarning", "LogError" })
                {
                    var mi = debugType.GetMethod(name, new[] { typeof(object) });
                    if (mi != null) harmony.Patch(mi, prefix: new HarmonyLib.HarmonyMethod(typeof(DuelsTests).GetMethod("SkipUnityLog", AllFlags)));
                }
            try
            {
                for (int frame = 0; frame < 3; frame++)
                {
                    try { observe.Invoke(null, args); }
                    catch (TargetInvocationException e) { throw new Exception("Observe frame " + frame + ": " + e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message); }
                }
            }
            finally { harmony.UnpatchSelf(); }
            int after = ((IList)SoloStoneProfileSink.F(sink.Data, "Matches")).Count;
            var pending = SoloStoneProfileSink.F(sink.Data, "Pending");
            var presentation = SoloStoneProfileSink.F(sink.Data, "PendingRewardPresentationId") as string;
            string screen = (string)GetLadder("screen");
            var result = GetLadder("result");
            string state = "screen " + screen + ", result " + (result == null ? "none" : "set") + ", matches " + before + "->" + after + ", pending " + (pending == null ? "none" : "kept") + ", presentation " + (presentation ?? "none");
            if (mode == "normal")
                Check(screen == "Result" && result != null && after == before + 1 && pending == null && presentation == id, "normal: " + state);
            else if (mode == "old")
                Check(screen == "Result" && result != null && after == before && pending == null && presentation == null, "0.29.0 path did not reproduce the softlock state: " + state);
            else
                Check(screen == "Menu" && GetLadder("active") == null && after == before && pending == null && presentation == null, "fixed: " + state);
            rewardReport.AppendLine("- SoloStone match end (" + mode + "): " + state + (mode == "old" ? "  <- the softlock: a result screen for a record that was never settled" : ""));
        }
        finally
        {
            foreach (var kv in saved) SetLadder(kv.Key, kv.Value);
            Close(profile);
        }
    }
}
