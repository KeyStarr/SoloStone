using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;
using UnityEngine;
using EngineGame = SabberStoneCore.Model.Game;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// Starts a Duels match through SoloStone's normal local-match path (the route the Sandbox mod proved in this client):
    /// the Play screen opens behind the Duels overlay, a SoloStone BUILT-IN starter deck is selected as the match slot
    /// (never one of the player's saved decks unless no starter deck is shown; neither is modified), and Play is pressed
    /// with the pending record flagged as a debug scenario, so SoloStone never settles ladder, rewards, XP, quests or
    /// achievements for Duels. When SoloStone builds the engine game, the GameConfig is rewritten to the Duels setup.
    /// The result is read from the engine; a match that ends without one (left, crashed, exception) is "interrupted".
    /// </summary>
    internal sealed class MatchBridge
    {
        private enum Step { None, OpeningPicker, SwitchingFormat, SelectingDeck, Starting, AwaitingGame, Playing }

        private const float PickerTimeout = 30f, StartTimeout = 30f;
        private static DuelsPlugin plugin;
        private static MatchBridge self;

        private readonly MethodInfo pressBoxButton, selectCustomDeck, isDeckComplete, getDraft, getProfile, navigate;
        private readonly FieldInfo customPages, pageDecks;
        private readonly MethodInfo getOwnedCount;
        private readonly FieldInfo nativeMatch, nativePremiumCards, premiumCardId, premiumCardVersion;
        private readonly Func<bool> pickerCanStart;
        private readonly Action<bool> startPicked;

        private Step step;
        private float stepSince, stepAt, leftGameplayAt;
        private long chosenDeck;
        private MatchSetup setup;
        private bool launching, sawGameplay;
        private EngineGame game;
        /// <summary>0.29.3: the running Duels engine game (null outside a Duels match).</summary>
        internal EngineGame EngineGame { get { return step == Step.Playing ? game : null; } }
        private GameConfig configuredConfig;
        private bool resultRecorded;
        internal bool ShowAfterMatch;

        internal bool Busy { get { return step != Step.None; } }
        internal bool Playing { get { return step == Step.Playing; } }
        /// <summary>True from the moment Play is pressed on the hidden slot until the match result is recorded.</summary>
        internal bool MatchStartingOrActive { get { return step == Step.Starting || step == Step.AwaitingGame || step == Step.Playing; } }
        internal MatchSetup CurrentSetup { get { return setup; } }
        internal EngineGame CurrentGame { get { return game; } }
        internal string SlotDeckKind = "";
        internal string LastDeckCheck = "";
        internal bool LastDeckMatches;
        internal string LastAbort = "";
        internal string Status = "";

        internal MatchBridge(DuelsPlugin owner, Harmony harmony)
        {
            plugin = owner; self = this;
            var solo = owner.SoloStone;
            var probe = solo.GetType("NativeUIProbe", true);
            pickerCanStart = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), DuelsPlugin.Method(probe, "get_PickerCanStart"));
            startPicked = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), DuelsPlugin.Method(probe, "StartPicked", typeof(bool)));
            navigate = DuelsPlugin.Method(probe, "Navigate", typeof(SceneMgr.Mode));
            var profile = solo.GetType("LocalProfile", true);
            isDeckComplete = DuelsPlugin.Method(profile, "IsDeckComplete", typeof(long));
            getDraft = DuelsPlugin.Method(profile, "GetDraft", typeof(long));
            getProfile = DuelsPlugin.Method(solo.GetType("LocalLadder", true), "get_Profile");
            getOwnedCount = AccessTools.Method(profile, "OwnedCount", new[] { typeof(string), typeof(int) });
            pressBoxButton = DuelsPlugin.Method(typeof(Box), "OnButtonPressed", typeof(UIEvent));
            selectCustomDeck = DuelsPlugin.Method(typeof(DeckPickerTrayDisplay), "SelectCustomDeck", typeof(CollectionDeckBoxVisual));
            customPages = DuelsPlugin.Field(typeof(DeckPickerTrayDisplay), "m_customPages");
            pageDecks = DuelsPlugin.Field(typeof(CustomDeckPage), "m_customDecks");

            var record = solo.GetType("LocalMatchRecord", true);
            var begin = DuelsPlugin.Method(profile, "BeginLaunch", typeof(string), typeof(string), typeof(int), solo.GetType("NpcEncounter", true),
                solo.GetType("LocalAchievementPendingContext", true), typeof(string), typeof(Action<>).MakeGenericType(record),
                solo.GetType("LocalPlacementOpponent", true));
            harmony.Patch(begin, prefix: DuelsPlugin.Patch(typeof(MatchBridge), "BeforeLaunch"), finalizer: DuelsPlugin.Patch(typeof(MatchBridge), "AfterLaunch"));
            var bridge = solo.GetType("ClientBridge", true);
            nativeMatch = AccessTools.Field(bridge, "match");
            nativePremiumCards = AccessTools.Field(solo.GetType("NativeMatch", true), "premiumDeckCards");
            var premiumCard = solo.GetType("LocalDeckCard", true);
            premiumCardId = AccessTools.Field(premiumCard, "Id");
            premiumCardVersion = AccessTools.Field(premiumCard, "Premium");
            harmony.Patch(bridge.GetMethods(AccessTools.all).Single(m => m.Name == "StartLocalMatch"), postfix: DuelsPlugin.Patch(typeof(MatchBridge), "Captured"));
            var ctor = AccessTools.Constructor(typeof(EngineGame), new[] { typeof(GameConfig), typeof(bool) });
            harmony.Patch(ctor, prefix: DuelsPlugin.Patch(typeof(MatchBridge), "ConfigureGame"), postfix: DuelsPlugin.Patch(typeof(MatchBridge), "GameCreated"));
            // Passive Treasures land at the engine's Start of Game step (after both mulligans, before the first turn).
            if (!DuelsEngineHooks.Install(harmony)) DuelsPlugin.Warn("engine hook for Outcast/edge plays unavailable: " + DuelsEngineHooks.InstallError);
            else if (!DuelsEngineHooks.MatcherInstalled) DuelsPlugin.Warn("Choose One Hero Power option fix unavailable (Nature's Gifts clicks will be refused): " + DuelsEngineHooks.MatcherError);
            DuelsStability.Log = DuelsPlugin.Warn;
            DuelsRewindGuard.Log = DuelsPlugin.Warn;   // 0.25
            if (DuelsSnapshotContinuations.InstallError != null) DuelsPlugin.Warn("Rewind snapshot bridge unavailable (Rewind cards are skipped beside many treasures): " + DuelsSnapshotContinuations.InstallError);
            if (DuelsRewindGuard.InstallError != null) DuelsPlugin.Warn("Rewind guard unavailable (Rewind cards may fail beside some Passive Treasures): " + DuelsRewindGuard.InstallError);
            if (DuelsStability.InstallError != null) DuelsPlugin.Warn("game-copy guard unavailable (Temporary cards may crash option refresh): " + DuelsStability.InstallError);
            if (DuelsStability.RecoveryError != null) DuelsPlugin.Warn("failed-action recovery unavailable: " + DuelsStability.RecoveryError);
            if (DuelsPassivePowers.InstallError != null) DuelsPlugin.Warn("passive Hero Power lifecycle hook unavailable: " + DuelsPassivePowers.InstallError);
            if (!DuelsUpgradeHooks.Install(harmony)) DuelsPlugin.Warn("engine hook for '(Improves during run)' copies unavailable: " + DuelsUpgradeHooks.InstallError);
            harmony.Patch(AccessTools.Method(typeof(EngineGame), "MainBegin"), prefix: DuelsPlugin.Patch(typeof(MatchBridge), "StartOfDuelsGame"),
                postfix: DuelsPlugin.Patch(typeof(MatchBridge), "AfterStartOfDuelsGame"));
        }

        internal void Navigate(SceneMgr.Mode mode)
        {
            navigate.Invoke(null, new object[] { mode });
        }

        internal void NavigateHome()
        {
            try { navigate.Invoke(null, new object[] { SceneMgr.Mode.HUB }); DuelsPlugin.Log("returning to the main menu for Duels"); }
            catch (Exception error) { DuelsPlugin.Warn("navigate home: " + error.GetBaseException().Message); }
        }

        // ---- start ---------------------------------------------------------------------------------------------------

        /// <summary>Duels matchmaking straight from the Duels lobby (no Play screen, no general queue): SoloStone's
        /// local-match launcher (LocalLadder.StartSelected, Casual, native matchmaking popup) on a hidden built-in
        /// starter slot; the engine game is then rebuilt as the Duels match exactly as before.</summary>
        internal bool StartDirect(MatchSetup prepared)
        {
            if (step != Step.None) return false;
            try
            {
                var solo = plugin.SoloStone;
                var profile = getProfile.Invoke(null, null);
                if (profile == null) { LastAbort = "no SoloStone profile is signed in"; return false; }
                var keys = (IEnumerable)AccessTools.Field(solo.GetType("NativeUIProjection", true), "PlayerLoanerKeys").GetValue(null);
                var hidden = AccessTools.Method(profile.GetType(), "IsLoanerHidden", new[] { typeof(string) });
                Func<string, bool> isHidden = k => (bool)hidden.Invoke(profile, new object[] { k });
                var decksType = solo.GetType("LocalDecks", true);
                var getDeck = AccessTools.Method(decksType, "Get", new[] { typeof(string) });
                Func<string, string> heroOf = k => { try { var d = getDeck.Invoke(null, new object[] { k }); return d == null ? null : (string)AccessTools.Field(d.GetType(), "Hero").GetValue(d); } catch { return null; } };
                // 0.29: the starter slot of the Duels hero's class, so SoloStone's class XP and class rewards go to that class
                string key = DuelsProgression.ClassSlot(keys.Cast<string>(), isHidden, heroOf);
                if (key == null)
                {
                    key = keys.Cast<string>().FirstOrDefault(k => !isHidden(k));
                    if (key != null) DuelsPlugin.Warn("no visible starter slot of the Duels class; slot " + key + " (" + heroOf(key) + ") hosts the match, so its class gets the class XP");
                }
                if (key == null) { LastAbort = "no built-in starter deck is available as the match slot"; return false; }
                var local = AccessTools.Method(solo.GetType("LocalDecks", true), "Get", new[] { typeof(string) }).Invoke(null, new object[] { key });
                var ladder = solo.GetType("LocalLadder", true);
                // 0.29: Duels matches now settle; SoloStone refuses a new match while a settled match's reward presentation is
                // unacknowledged (its rewards are already saved). If Duels took the player away before it was shown, close it here.
                try
                {
                    var data = AccessTools.Field(profile.GetType(), "data").GetValue(profile);
                    var presentation = AccessTools.Field(data.GetType(), "PendingRewardPresentationId").GetValue(data) as string;
                    if (presentation != null)
                    {
                        AccessTools.Method(profile.GetType(), "AcknowledgeRewardPresentation").Invoke(profile, new object[] { presentation });
                        DuelsPlugin.Log("acknowledged SoloStone's reward presentation of match " + presentation + " (its rewards were saved at settlement)");
                    }
                }
                catch (Exception error) { DuelsPlugin.Warn("reward presentation check: " + error.GetBaseException().Message); }
                var startSelected = DuelsPlugin.Method(ladder, "StartSelected", typeof(string), solo.GetType("LocalDeck", true),
                    typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool));
                setup = prepared;
                DuelsNpcBridge.Arm(prepared);   // 0.25: the Duels opponent brain for this match
                resultRecorded = false; sawGameplay = false; game = null; configuredConfig = null; LastAbort = "";
                SlotDeckKind = "built-in starter " + key + " (direct Duels matchmaking)";
                GoTo(Step.Starting, 0);
                Status = "Finding an opponent…";
                DuelsPlugin.Log("match " + setup.MatchNumber + ": Duels matchmaking from the Duels lobby (slot " + key + ", seed " + setup.Seed + ")");
                // Use Casual matchmaking and keep the official Arena launch path available for Arena only.
                startSelected.Invoke(null, new object[] { key, local, false, true, false, true, false, false });
                string screen = (string)AccessTools.Property(ladder, "Screen").GetValue(null, null);
                if (step == Step.Starting && screen != "Starting" && screen != "Playing")
                {
                    var error = AccessTools.Field(ladder, "error");
                    Abort("The Duels match could not start: " + (error == null ? screen : error.GetValue(null)));
                    return false;
                }
                return true;
            }
            catch (Exception error)
            {
                Abort("The Duels match could not start: " + error.GetBaseException().Message);
                return false;
            }
        }

        internal bool Start(MatchSetup prepared)
        {
            if (step != Step.None) return false;
            var box = Box.Get();
            if (getProfile.Invoke(null, null) == null || box == null || box.m_PlayButton == null || !box.IsInStateWithButtons())
            {
                LastAbort = "not at the main menu";
                DuelsPlugin.Notify("Duels", "Return to the main menu with a SoloStone profile signed in, then press Play again.");
                return false;
            }
            setup = prepared;
            DuelsNpcBridge.Arm(prepared);   // 0.25
            resultRecorded = false;
            sawGameplay = false;
            game = null;
            configuredConfig = null;
            SlotDeckKind = "";
            LastAbort = "";
            GoTo(Step.OpeningPicker, 0);
            Status = "Preparing the match…";
            DuelsPlugin.Log("match " + setup.MatchNumber + ": opening a local match slot (seed " + setup.Seed + ")");
            pressBoxButton.Invoke(box, new object[] { new UIEvent(UIEventType.PRESS, box.m_PlayButton) });
            return true;
        }

        internal void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (step == Step.Playing)
            {
                try
                {
                    DuelsProgression.Watch(game);
                    if (game != null && game.State == State.COMPLETE && !resultRecorded) { RecordResult(); return; }
                    var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
                    bool inGameplay = scene != null && scene.GetMode() == SceneMgr.Mode.GAMEPLAY;
                    if (inGameplay) { sawGameplay = true; leftGameplayAt = 0; }
                    else if (sawGameplay && !resultRecorded)
                    {
                        if (leftGameplayAt == 0) leftGameplayAt = now;
                        else if (now - leftGameplayAt > 8f) Interrupt("the match closed without a result");
                    }
                }
                catch (Exception error) { Interrupt("plugin exception: " + error.GetBaseException().Message); }
                return;
            }
            if (step == Step.AwaitingGame)
            {
                // Never pull the player out of a match that is still loading (that looped the loading screen).
                var loading = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
                bool busy = loading != null && (loading.IsTransitioning() || loading.GetMode() == SceneMgr.Mode.GAMEPLAY);
                if (now - stepSince > (busy ? 150f : StartTimeout)) Abort("The Duels match did not start.");
                return;
            }
            if (step == Step.None) return;
            if (step == Step.Starting)
            {
                if (now - stepSince > StartTimeout) Abort("The Duels match did not start.");
                return;
            }
            if (now - stepSince > PickerTimeout) { Abort("The Play screen did not get ready in time."); return; }
            if (now < stepAt) return;
            var sceneMgr = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            var tray = DeckPickerTrayDisplay.Get();
            if (sceneMgr == null || sceneMgr.IsTransitioning() || sceneMgr.GetMode() != SceneMgr.Mode.TOURNAMENT || tray == null || !pickerCanStart()) return;
            switch (step)
            {
                case Step.OpeningPicker:
                    tray.SwitchFormatTypeAndRankedPlayMode(VisualsFormatType.VFT_CASUAL);
                    GoTo(Step.SwitchingFormat, 1.2f);
                    break;
                case Step.SwitchingFormat:
                    var deck = PickSlotDeck(tray);
                    if (deck == null)
                    {
                        Abort("No deck slot is available on the Play screen to host the Duels match.");
                        return;
                    }
                    chosenDeck = deck.GetDeckID();
                    selectCustomDeck.Invoke(tray, new object[] { deck });
                    GoTo(Step.SelectingDeck, 0.6f);
                    break;
                case Step.SelectingDeck:
                    if (tray.GetSelectedDeckID() != chosenDeck) { Abort("The match slot deck could not be selected."); return; }
                    GoTo(Step.Starting, 0);
                    Status = "Starting the match…";
                    startPicked(false);
                    break;
            }
        }

        /// <summary>A SoloStone built-in starter deck first (not part of the player's saves); a complete own deck only
        /// as a fallback. Its cards are never used: the engine game is rebuilt from the Duels setup.</summary>
        private CollectionDeckBoxVisual PickSlotDeck(DeckPickerTrayDisplay tray)
        {
            var profile = getProfile.Invoke(null, null);
            var pages = customPages.GetValue(tray) as IEnumerable;
            if (profile == null || pages == null) return null;
            CollectionDeckBoxVisual own = null;
            foreach (var page in pages.Cast<object>().Where(p => p != null))
            {
                var boxes = pageDecks.GetValue(page) as IEnumerable;
                if (boxes == null) continue;
                foreach (var box in boxes.OfType<CollectionDeckBoxVisual>())
                {
                    if (box == null || !box.IsShown() || box.IsLocked() || box.GetCollectionDeck() == null) continue;
                    long id = box.GetDeckID();
                    if (id <= 0) continue;
                    if (getDraft.Invoke(profile, new object[] { id }) == null) { SlotDeckKind = "built-in starter"; return box; }
                    if (own == null && (bool)isDeckComplete.Invoke(profile, new object[] { id })) own = box;
                }
            }
            if (own != null) SlotDeckKind = "own deck (no built-in deck shown; it is not modified)";
            return own;
        }

        private void GoTo(Step next, float delay)
        {
            step = next;
            stepSince = Time.realtimeSinceStartup;
            stepAt = stepSince + delay;
        }

        private void Abort(string reason)
        {
            DuelsPlugin.Warn("match start aborted: " + reason);
            LastAbort = reason;
            DuelsNpcBridge.Disarm();
            step = Step.None;
            setup = null;
            launching = false;
            configuredConfig = null;
            Status = "";
            if (!plugin.AutoTestMode && !plugin.NativeTestMode) DuelsPlugin.Notify("Duels", reason);
            if (plugin.Native == null || !plugin.Native.Enter("match did not start")) plugin.Screen.ReopenAfterAbort();
        }

        private void Interrupt(string reason)
        {
            DuelsPlugin.Warn("match " + (setup == null ? 0 : setup.MatchNumber) + " interrupted: " + reason);
            try { if (plugin.Runs.Current != null && plugin.Runs.Current.Phase == RunPhase.InMatch) plugin.Runs.MarkInterrupted(reason); }
            catch (Exception error) { DuelsPlugin.Warn("could not mark the interruption: " + error.Message); }
            DuelsNpcBridge.Disarm();
            step = Step.None;
            setup = null;
            game = null;
            ShowAfterMatch = true;
        }

        // ---- patches -------------------------------------------------------------------------------------------------

        private static bool armedByDuels;

        private static void BeforeLaunch(ref bool ___armedDebugScenario, out bool __state)
        {
            // 0.29: a Duels match settles as a SoloStone Casual match (DuelsProgression) unless UnsettledReason says otherwise;
            // then it is launched as a debug scenario, whose record never settles (no rewards, XP, quests or achievements).
            __state = self != null && self.step == Step.Starting;
            if (!__state) return;
            self.launching = true;
            string why = DuelsProgression.UnsettledReason();
            armedByDuels = why != null && !___armedDebugScenario;
            if (armedByDuels) ___armedDebugScenario = true;
            DuelsPlugin.Log("match launch: " + (why == null ? "settles as a SoloStone Casual match" : "unsettled (" + why + ")"));
        }

        private static void AfterLaunch(bool __state, ref bool ___armedDebugScenario)
        {
            if (!__state) return;
            if (armedByDuels) ___armedDebugScenario = false;
            armedByDuels = false;
            self.launching = false;
        }

        private static void Captured()
        {
            if (self == null || !self.launching) return;
            self.GoTo(Step.AwaitingGame, 0);
            if (self.setup != null) DuelsProgression.OnCaptured(self.setup);
            self.ApplyNativePremiums();
            DuelsPlugin.Log("match " + self.setup.MatchNumber + ": local match captured (slot: " + self.SlotDeckKind + "); waiting for the engine game");
        }

        internal int[] ResolvePremiums(DuelsRunState run, IList<string> cards)
        {
            try
            {
                var profile = getProfile.Invoke(null, null);
                if (profile != null && getOwnedCount != null)
                {
                    var owned = (Func<string, int, int>)Delegate.CreateDelegate(typeof(Func<string, int, int>), profile, getOwnedCount);
                    return DeckPremiums.Resolve(run, cards, owned);
                }
            }
            catch (Exception error) { DuelsPlugin.Warn("card versions unavailable: " + error.GetBaseException().Message); }
            return new int[cards.Count];
        }

        private void ApplyNativePremiums()
        {
            try
            {
                var match = nativeMatch.GetValue(null);
                var ids = setup.PlayerDeck;
                var versions = ResolvePremiums(plugin.Runs.Current, ids);
                // The scheduled NativeMatch.Start consumes these after the Duels GameConfig has replaced the slot deck.
                var entries = Array.CreateInstance(premiumCardId.DeclaringType, ids.Count);
                for (int i = 0; i < ids.Count; i++)
                {
                    var entry = Activator.CreateInstance(premiumCardId.DeclaringType, true);
                    premiumCardId.SetValue(entry, ids[i]);
                    premiumCardVersion.SetValue(entry, versions[i]);
                    entries.SetValue(entry, i);
                }
                nativePremiumCards.SetValue(match, entries);
                DuelsPlugin.Log("match " + setup.MatchNumber + ": " + versions.Count(p => p != 0) + " premium Duels cards prepared");
            }
            catch (Exception error) { DuelsPlugin.Warn("match card versions unavailable: " + error.GetBaseException().Message); }
        }

        private static void ConfigureGame(GameConfig __0)
        {
            if (self == null || self.step != Step.AwaitingGame || self.setup == null || __0 == null || __0.Player1Name != "Player") return;
            try
            {
                MatchConfigurator.Apply(__0, self.setup, plugin.Catalog);
            }
            catch (Exception error)
            {
                // Never let a non-Duels game start in its place: fail the start; SoloStone discards the unstarted match.
                self.Abort("The Duels match could not be set up: " + error.GetBaseException().Message);
                throw;
            }
            DuelsPlugin.Log("match " + self.setup.MatchNumber + ": engine configured hero=" + self.setup.PlayerHeroCardId + " power=" + self.setup.PlayerHeroPowerId
                + " health=" + self.setup.PlayerHealth + " deck=" + self.setup.PlayerDeck.Count + " vs " + self.setup.Opponent.HeroCardId + " (" + self.setup.Opponent.Class
                + ") deck=" + self.setup.Opponent.Deck.Count + " health=" + self.setup.Opponent.Health);
            self.configuredConfig = __0;
            try
            {
                var run = plugin.Runs.Current;
                var expected = new List<string>(run.Deck);
                if (!string.IsNullOrEmpty(run.SignatureTreasureId)) expected.Add(run.SignatureTreasureId);
                expected.AddRange(run.ActiveTreasures);
                var engine = new List<string>();
                foreach (var c in __0.Player1Deck) engine.Add(c.Id);
                expected.Sort(StringComparer.Ordinal); engine.Sort(StringComparer.Ordinal);
                self.LastDeckMatches = expected.SequenceEqual(engine);
                self.LastDeckCheck = "run " + expected.Count + " / engine " + engine.Count + (self.LastDeckMatches ? " identical"
                    : " DIFFERENT: run-only [" + string.Join(",", expected.Except(engine).ToArray()) + "] engine-only [" + string.Join(",", engine.Except(expected).ToArray()) + "]");
                DuelsPlugin.Log("match " + self.setup.MatchNumber + ": deck check (card ids) " + self.LastDeckCheck + " [" + string.Join(",", engine.ToArray()) + "]");
            }
            catch (Exception error) { DuelsPlugin.Warn("deck check: " + error.GetBaseException().Message); }
        }

        private static void GameCreated(EngineGame __instance, GameConfig __0)
        {
            if (self == null || self.configuredConfig == null || !ReferenceEquals(__0, self.configuredConfig)) return;
            self.configuredConfig = null;
            self.game = __instance;
            self.GoTo(Step.Playing, 0);
            self.Status = "";
            plugin.Runs.MarkMatchStarted(self.setup);
            plugin.Screen.Hide();
        }

        internal List<string> LastPassivesApplied = new List<string>();
        internal List<string> LastOpponentPassives = new List<string>();
        internal List<int> LastPassiveSourceIds = new List<int>();
        private EngineGame passivesDoneFor;

        /// <summary>
        /// Prefix of the engine's MainBegin (runs before its StartOfGameRules.Resolve): both players' Passive Treasures
        /// become pending Start of Game sources (the passive cards in their owners' SETASIDE zones). The engine resolves
        /// them in the same step as every other Start of Game card - after both mulligans, before the first turn, first
        /// player first - and SoloStone shows each one with the client's Start of Game reveal and a history tile.
        /// Before 0.5 the effects ran in a block sourced by the hero, so nothing was revealed and the AI had no passives.
        /// </summary>
        private static void StartOfDuelsGame(EngineGame __instance)
        {
            if (self == null || self.game == null || !ReferenceEquals(__instance, self.game) || self.setup == null) return;
            if (ReferenceEquals(self.passivesDoneFor, __instance)) return;
            self.passivesDoneFor = __instance;
            try
            {
                // "(Improves during run)" (0.34.0): the level from each run's completed matches - the player's run, and
                // the AI opponent's own simulated run (the legacy generator's opponent is a run at the player's record).
                int opponentMatches = DuelsTreasureUpgradeService.CompletedMatches(self.setup.Opponent, self.setup.PlayerMatches);
                int improved = plugin.Content.ApplyRunUpgrades(__instance, self.setup);
                // 0.35: the AI Reno's Imbue branch from its archetype (read by RenoImbue.MarkSeats inside ActivatePassiveHeroPowers)
                SoloStoneMods.Duels.Content.ContentRegistry.OpponentImbuePreference = self.setup.Opponent == null ? null : self.setup.Opponent.ImbuePreference;
                int passivePowers = plugin.Content.ActivatePassiveHeroPowers(__instance);
                if (SoloStoneMods.Duels.Engine.RenoImbue.IsReno(__instance.Player1) || SoloStoneMods.Duels.Engine.RenoImbue.IsReno(__instance.Player2))
                    DuelsPlugin.Log("match " + self.setup.MatchNumber + ": Reno seat(s) marked; AI Imbue branch " + (self.setup.Opponent == null ? "-" : self.setup.Opponent.ImbuePreference ?? "from the deck"));
                if (passivePowers > 0) DuelsPlugin.Log("match " + self.setup.MatchNumber + ": " + passivePowers + " passive Hero Power(s) switched on");
                DuelsPlugin.Log("match " + self.setup.MatchNumber + ": 'improves during run' after " + self.setup.PlayerMatches + " completed matches (level "
                    + plugin.Content.Upgrades.Level(self.setup.PlayerMatches) + "), opponent " + opponentMatches + " (level "
                    + plugin.Content.Upgrades.Level(opponentMatches) + "); " + improved + " card(s) in deck/hand set; "
                    + plugin.Content.Upgrades.Describe());
                var mine = plugin.Content.AddPassiveSources(__instance.Player1, self.setup.PlayerPassives);
                var theirs = plugin.Content.AddPassiveSources(__instance.Player2,
                    self.setup.Opponent == null ? new List<string>() : self.setup.Opponent.Passives);
                foreach (var line in plugin.Content.Log) DuelsPlugin.Log("content: " + line);
                plugin.Content.Log.Clear();
                self.LastPassivesApplied = mine.Select(p => p.Card.Id).ToList();
                self.LastOpponentPassives = theirs.Select(p => p.Card.Id).ToList();
                self.LastPassiveSourceIds = mine.Concat(theirs).Select(p => p.Id).ToList();
                DuelsPlugin.Log("match " + self.setup.MatchNumber + ": Passive Treasures as Start of Game sources: player "
                    + Describe(mine) + " (run has " + self.setup.PlayerPassives.Count + "), opponent " + Describe(theirs)
                    + "; the engine resolves them before the first turn");
            }
            catch (Exception error) { DuelsPlugin.Warn("Passive Treasures could not be set up: " + error.GetBaseException().Message); }
        }

        private static string Describe(List<SabberStoneCore.Model.Entities.IPlayable> sources)
        {
            return sources.Count == 0 ? "none" : string.Join(", ", sources.Select(p => p.Card.Id + "#" + p.Id).ToArray());
        }

        /// <summary>After MainBegin: what the engine actually resolved (pending flag cleared to -1) and where the cards are.</summary>
        private static void AfterStartOfDuelsGame(EngineGame __instance)
        {
            if (self == null || !ReferenceEquals(__instance, self.passivesDoneFor) || self.LastPassiveSourceIds.Count == 0) return;
            try
            {
                var lines = new List<string>();
                foreach (int id in self.LastPassiveSourceIds)
                {
                    SabberStoneCore.Model.Entities.IPlayable e;
                    if (!__instance.IdEntityDic.TryGetValue(id, out e)) { lines.Add("#" + id + " missing"); continue; }
                    lines.Add(e.Card.Id + "#" + id + " p" + e.Controller.PlayerId + " " + e.Zone + " pending=" + e[SabberStoneCore.Actions.StartOfGameRules.Pending]);
                }
                DuelsPlugin.Log("match " + (self.setup == null ? 0 : self.setup.MatchNumber) + ": Start of Game resolved: " + string.Join(", ", lines.ToArray()));
            }
            catch (Exception error) { DuelsPlugin.Warn("Start of Game check: " + error.GetBaseException().Message); }
        }

        // ---- result --------------------------------------------------------------------------------------------------

        private void RecordResult()
        {
            resultRecorded = true;
            string result = game.Player1.PlayState.ToString();
            DuelsPlugin.Log("match " + setup.MatchNumber + " finished: " + result + " (" + game.Player1.Hero.Health + " vs " + game.Player2.Hero.Health
                + ", turn " + game.Turn + ")");
            try
            {
                plugin.Runs.RecordResult(result);
                foreach (var line in plugin.Runs.Log) DuelsPlugin.Log(line);
                plugin.Runs.Log.Clear();
            }
            catch (Exception error) { DuelsPlugin.Warn("recording the result failed: " + error); }
            DuelsNpcBridge.Disarm();
            step = Step.None;
            setup = null;
            game = null;
            ShowAfterMatch = true;
        }
    }
}
