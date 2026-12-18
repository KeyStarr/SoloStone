using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using SoloStoneMods.Duels.Core;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// In-client verification (Diagnostics.AutoTest = full). Runs the real Duels loop in the running game with its own
    /// save folder (runs-autotest; the player's run is never touched): presses the real Duels menu slot, starts a run with
    /// Turalyon, builds a deck, plays matches (player seat: ClientAutopilot through the client; NPC seat: SoloStone's real
    /// AI), takes a bucket reward, plays the next match. Every step is written to autotest\report.txt and screenshotted to
    /// autotest\*.png. Launch 1 plays two matches; launch 2 (restart with the switch still on) checks that the run resumed,
    /// plays one more match, retires the run and checks history. Turn the switch off afterwards.
    /// </summary>
    internal sealed class AutoTest
    {
        private enum S { Idle, WaitHub, ClickDuels, WaitScreen, Lobby, Hero, Power, Treasure, Deck, Overview, WaitMatch, InMatch, WaitReturn, Reward, Done }

        private readonly DuelsPlugin plugin;
        private readonly ClientAutopilot pilot = new ClientAutopilot();
        private readonly string folder, reportPath, progressPath;
        private S state = S.Idle;
        private float since, nextShot;
        private int shots, matchShots, matchesThisLaunch, launch;
        private readonly int matchesTarget;
        private string resumeRunId;
        private bool finished;

        internal bool Active { get { return plugin.AutoTestMode && !finished; } }
        internal bool PilotActive { get { return Active && state == S.InMatch; } }

        internal AutoTest(DuelsPlugin owner)
        {
            plugin = owner;
            folder = Path.Combine(owner.Folder, "autotest");
            reportPath = Path.Combine(folder, "report.txt");
            progressPath = Path.Combine(folder, "progress.txt");
            if (!owner.AutoTestMode) return;
            Directory.CreateDirectory(folder);
            var progress = File.Exists(progressPath) ? File.ReadAllLines(progressPath) : new string[0];
            resumeRunId = progress.Where(l => l.StartsWith("run=")).Select(l => l.Substring(4)).LastOrDefault();
            launch = progress.Any(l => l == "launch1-done") ? 2 : 1;
            if (progress.Any(l => l == "launch2-done")) { finished = true; Line("auto-test already complete; set Diagnostics.AutoTest = off"); return; }
            matchesTarget = launch == 1 ? 2 : 1;
            Line("==== auto-test launch " + launch + " started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (Duels " + DuelsPlugin.Version + ")");
            Go(S.WaitHub);
        }

        // ---- reporting -----------------------------------------------------------------------------------------------

        private void Line(string text)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + text;
            DuelsPlugin.Log("TEST " + text);
            try { File.AppendAllText(reportPath, line + "\r\n", new UTF8Encoding(false)); } catch (Exception) { }
        }

        private void Pass(string step, string detail) { Line("PASS " + step + (string.IsNullOrEmpty(detail) ? "" : "  " + detail)); }
        private void Fail(string step, string detail) { Line("FAIL " + step + "  " + detail); }

        private void Shot(string name)
        {
            shots++;
            string file = Path.Combine(folder, "L" + launch + "-" + shots.ToString("00") + "-" + name + ".png");
            try { ScreenCapture.CaptureScreenshot(file); Line("shot " + Path.GetFileName(file)); }
            catch (Exception error) { Line("shot failed: " + error.Message); }
        }

        private void Progress(string text)
        {
            try { File.AppendAllText(progressPath, text + "\r\n"); } catch (Exception) { }
        }

        private void Go(S next) { state = next; since = Time.realtimeSinceStartup; }
        private float Elapsed { get { return Time.realtimeSinceStartup - since; } }

        private static bool HubReady()
        {
            var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            var box = Box.Get();
            return scene != null && scene.GetMode() == SceneMgr.Mode.HUB && !scene.IsTransitioning() && box != null && box.IsInStateWithButtons();
        }

        // ---- scenario ----------------------------------------------------------------------------------------------------

        internal void Tick()
        {
            if (!Active) return;
            try { Step(); }
            catch (Exception error)
            {
                Fail("exception in step " + state, error.GetBaseException().GetType().Name + ": " + error.GetBaseException().Message);
                DuelsPlugin.Warn("autotest: " + error);
                Finish("stopped after an exception");
            }
        }

        private void Step()
        {
            var runs = plugin.Runs;
            switch (state)
            {
                case S.WaitHub:
                    if (!HubReady() || Elapsed < 6f) { if (Elapsed > 300f) { Fail("main menu", "never reached the main menu"); Finish("no menu"); } return; }
                    Shot("main-menu");
                    Go(S.ClickDuels);
                    return;

                case S.ClickDuels:
                {
                    var box = Box.Get();
                    var button = box.m_BattleGroundsButton;
                    bool active = (bool)AccessTools.Method(typeof(BoxScrollButton), "IsFeatureActive").Invoke(button, null);
                    // The same path a mouse click takes: PegUIElement press + release on the slot's button.
                    AccessTools.Method(typeof(BoxScrollButton), "TriggerPress").Invoke(button, null);
                    AccessTools.Method(typeof(BoxScrollButton), "TriggerRelease").Invoke(button, null);
                    Line("menu slot: label=" + button.GetText() + " featureActive=" + active + " pressEnabled=" + button.IsEnabled(UIEventType.RELEASE));
                    Go(S.WaitScreen);
                    return;
                }

                case S.WaitScreen:
                    if (plugin.Entry != null && plugin.Entry.IsOpen)
                    {
                        Pass("menu: third-slot Duels button opens the native Duels scene", "");
                        Shot("duels-screen");
                        Go(S.Lobby);
                    }
                    else if (Elapsed > 35f)
                    {
                        Fail("menu: third-slot Duels button opens the native Duels scene", plugin.LoadError ?? "scene did not become ready");
                        Finish("Duels scene failed to open");
                    }
                    return;

                case S.Lobby:
                    if (Elapsed < 2f) return;
                    if (!HubReady())
                    {
                        // This diagnostic drives fallback run screens with a fixed seed, starting from the hub.
                        if (plugin.Entry.IsOpen) plugin.Entry.ReturnToHub();
                        if (Elapsed > 25f) Finish("could not return from the native lobby");
                        return;
                    }
                    if (runs.Current != null && !runs.Current.IsOver)
                    {
                        if (launch == 2 && resumeRunId != null)
                        {
                            if (runs.Current.RunId == resumeRunId)
                                Pass("restart: run resumed after closing the game", "run=" + resumeRunId + " record " + runs.Current.Wins + "-" + runs.Current.Losses
                                    + " deck " + runs.Current.Deck.Count + " phase " + runs.Current.Phase);
                            else Fail("restart: run resumed after closing the game", "expected " + resumeRunId + ", found " + runs.Current.RunId);
                        }
                        plugin.Screen.OpenRunPage();
                        Go(PhaseState(runs.Current.Phase));
                        return;
                    }
                    if (launch == 2) Fail("restart: run resumed after closing the game", "no current run in runs-autotest");
                    runs.ClearFinished();
                    runs.NewRun(4242);
                    plugin.Screen.OpenRunPage();
                    Progress("run=" + runs.Current.RunId);
                    Pass("lobby: New Run", "run=" + runs.Current.RunId + " heroes offered: " + string.Join(", ", runs.Current.HeroOffer.ToArray()));
                    Go(S.Hero);
                    return;

                case S.Hero:
                    if (Elapsed < 2.5f) return;
                    Shot("hero-select");
                    runs.ChooseHero(runs.Current.HeroOffer[0]);   // any offered hero (0.7: no hero is assumed)
                    Pass("hero selected", runs.Current.HeroName);
                    Go(S.Power);
                    return;

                case S.Power:
                    if (Elapsed < 2.5f) return;
                    Shot("hero-power-select");
                    runs.ChoosePower(runs.Current.PowerOffer[0]);
                    Pass("hero power selected", runs.Current.HeroPowerId);
                    Go(S.Treasure);
                    return;

                case S.Treasure:
                    if (Elapsed < 2.5f) return;
                    Shot("treasure-select");
                    runs.ChooseSignatureTreasure(runs.Current.TreasureOffer[0]);
                    Pass("signature treasure selected", runs.Current.SignatureTreasureId);
                    Go(S.Deck);
                    return;

                case S.Deck:
                    if (Elapsed < 2.5f) return;
                    plugin.Screen.AutoSuggestDeck();
                    if (Elapsed < 4.5f) return;
                    Shot("deck-builder");
                    plugin.Screen.AutoConfirmDeck();
                    if (runs.Current.Phase == RunPhase.Ready) Pass("starting deck confirmed", runs.Current.Deck.Count + " cards + treasure");
                    else { Fail("starting deck confirmed", "phase " + runs.Current.Phase); Finish("deck"); return; }
                    Go(S.Overview);
                    return;

                case S.Overview:
                    if (Elapsed < 2.5f) return;
                    if (matchesThisLaunch >= matchesTarget) { CloseLaunch(); return; }
                    Shot("run-overview");
                    if (runs.Current.Phase != RunPhase.Ready) { Go(PhaseState(runs.Current.Phase)); return; }
                    pilot.Reset();
                    if (!plugin.Screen.AutoPlay()) { Fail("match start", "Play was refused: " + plugin.Match.Status); Finish("play refused"); return; }
                    Line("match " + (runs.Current.MatchNumber + 1) + ": Play pressed");
                    Go(S.WaitMatch);
                    return;

                case S.WaitMatch:
                    if (plugin.Match.Playing)
                    {
                        var s = plugin.Match.CurrentSetup;
                        Pass("match initialized", "hero=" + s.PlayerHeroCardId + " power=" + s.PlayerHeroPowerId + " health=" + s.PlayerHealth
                            + " deck=" + s.PlayerDeck.Count + " vs " + s.Opponent.Name + " (" + s.Opponent.Class + ", " + s.Opponent.Deck.Count + " cards)"
                            + " slotDeck=" + plugin.Match.SlotDeckKind);
                        matchShots = 0; nextShot = Time.realtimeSinceStartup + 25f;
                        Go(S.InMatch);
                        return;
                    }
                    if (!plugin.Match.Busy && Elapsed > 3f) { Fail("match initialized", "launcher stopped: " + plugin.Match.LastAbort); Finish("no match"); return; }
                    if (Elapsed > 90f) { Fail("match initialized", "timeout"); Finish("no match"); }
                    return;

                case S.InMatch:
                    pilot.Tick();
                    if (Time.realtimeSinceStartup >= nextShot && matchShots < 4) { matchShots++; Shot("match" + (runs.Current.MatchNumber) + "-play" + matchShots); nextShot = Time.realtimeSinceStartup + 90f; }
                    if (!plugin.Match.Playing)
                    {
                        var last = runs.Current.Matches.LastOrDefault();
                        if (last != null && last.Result != "INTERRUPTED")
                            Pass("match " + last.Number + " completed", "result " + last.Result + " in " + (int)Elapsed + " s; autopilot actions=" + pilot.Actions
                                + " endTurns=" + pilot.EndTurns + " choices=" + pilot.Choices + " errors=" + pilot.Errors);
                        else Fail("match completed", "no result: " + (last == null ? "none" : last.Result + " " + last.Reason));
                        matchesThisLaunch++;
                        Go(S.WaitReturn);
                        return;
                    }
                    if (Elapsed > 1500f) { Fail("match completed", "still running after 25 minutes (possible softlock); autopilot errors=" + pilot.Errors + " " + pilot.LastError); Shot("softlock"); Finish("softlock"); }
                    return;

                case S.WaitReturn:
                    if (Elapsed < 3f) return;
                    ClickThroughEndScreen();
                    if (Elapsed > 6f && Elapsed < 7f) Shot("match-end-screen");
                    if (plugin.Screen.IsOpen && HubReady())
                    {
                        Pass("returned to the Duels screen after the match", "phase " + runs.Current.Phase + " record " + runs.Current.Wins + "-" + runs.Current.Losses + " health " + runs.Current.MaxHealth);
                        Go(PhaseState(runs.Current.Phase));
                        return;
                    }
                    if (HubReady() && Elapsed > 12f && !plugin.Screen.IsOpen)
                    {
                        Fail("returned to the Duels screen after the match", "back at the menu but the run screen did not reopen");
                        plugin.Screen.OpenRunPage();
                        Go(PhaseState(runs.Current.Phase));
                        return;
                    }
                    // The end-of-match flow may need a click to continue; the client's own result screens are left to SoloStone.
                    if (Elapsed > 240f) { Fail("returned to the Duels screen after the match", "not back at the menu after 4 minutes"); Shot("stuck-after-match"); Finish("stuck"); }
                    return;

                case S.Reward:
                    if (Elapsed < 2.5f) return;
                    var offer = runs.CurrentOffer;
                    if (offer == null) { Go(PhaseState(runs.Current.Phase)); return; }
                    Shot("reward-" + offer.Kind.ToLowerInvariant());
                    int before = runs.Current.Deck.Count;
                    runs.ChooseReward(0);
                    if (offer.Kind == "Bucket")
                    {
                        if (runs.Current.Deck.Count == before + 3) Pass("bucket reward taken", offer.Buckets[0].Title + ": " + string.Join(", ", offer.Buckets[0].Cards.ToArray()));
                        else Fail("bucket reward taken", "deck " + before + " -> " + runs.Current.Deck.Count);
                    }
                    else Pass(offer.Kind + " treasure taken", offer.Treasures[0]);
                    Go(PhaseState(runs.Current.Phase));
                    return;

                case S.Done:
                    return;
            }
        }

        private float nextEndClick;

        /// <summary>The end-of-game "click to continue" screen: release its hitbox like a click (auto-test only).</summary>
        private void ClickThroughEndScreen()
        {
            if (Time.realtimeSinceStartup < nextEndClick) return;
            nextEndClick = Time.realtimeSinceStartup + 3f;
            var end = EndGameScreen.Get();
            if (end == null) return;
            var hitbox = AccessTools.Field(typeof(EndGameScreen), "m_hitbox").GetValue(end) as PegUIElement;
            if (hitbox == null || !hitbox.gameObject.activeInHierarchy || !hitbox.IsEnabled()) return;
            AccessTools.Method(typeof(PegUIElement), "TriggerRelease").Invoke(hitbox, null);
            Line("end-of-game screen: continue clicked");
        }

        private S PhaseState(string phase)
        {
            switch (phase)
            {
                case RunPhase.HeroSelect: return S.Hero;
                case RunPhase.PowerSelect: return S.Power;
                case RunPhase.TreasureSelect: return S.Treasure;
                case RunPhase.DeckBuild: return S.Deck;
                case RunPhase.Reward: return S.Reward;
                case RunPhase.Complete:
                case RunPhase.Abandoned: return S.Done;
                default: return S.Overview;
            }
        }

        private void CloseLaunch()
        {
            var runs = plugin.Runs;
            if (launch == 1)
            {
                Progress("launch1-done");
                Line("launch 1 complete. Close the game and launch it again (Diagnostics.AutoTest stays 'full') to test resuming the run.");
                Finish("launch 1 done");
                return;
            }
            string id = runs.Current.RunId;
            runs.Abandon(RetireOrigin.Test);
            bool inHistory = runs.Store.History().Any(h => h.RunId == id && h.Phase == RunPhase.Abandoned);
            if (inHistory) Pass("retire run: moved to history", id); else Fail("retire run: moved to history", id + " not found in history");
            runs.ClearFinished();
            Shot("lobby-after-retire");
            Progress("launch2-done");
            Finish("all steps done");
        }

        private void Finish(string why)
        {
            finished = true;
            state = S.Done;
            Line("==== auto-test finished: " + why + ". Report: " + reportPath);
        }
    }
}
