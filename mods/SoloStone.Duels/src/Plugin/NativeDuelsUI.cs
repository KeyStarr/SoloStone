using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SoloStoneMods.Duels.Core;
using UnityEngine;
using Subscene = Assets.AdventureData.Adventuresubscene;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// EXPERIMENTAL (config UI.OriginalScreens): runs the client's own Duels screens: the Adventure scene with the Duels
    /// adventure (911, dungeon-crawl mode 5; ADVENTURE_DATA 1390). That means the guest hero picker ("Choose Your Hero"),
    /// the dungeon-crawl play mat with the Hero Power choice, the Signature Treasure satchel, loot buckets, treasure
    /// choices and the run play mat with Play.
    /// Offline those screens have no server, so this class:
    ///  - is the game-save provider for the Duels keys 531 (server) / 530 (client): Request/SaveSubkey(s) for those keys
    ///    are answered locally from the Duels run (DuelsRunState) and never reach SoloStone's preference handler or a server;
    ///  - mirrors the player's choices back into RunManager (hero, Hero Power, Signature Treasure, rewards);
    ///  - shows only heroes / Hero Powers / treasures that are implemented AND tested (ContentRegistry.IsPlayable);
    ///  - answers the Duels wing (2797) as owned and active, and adventure 911 as displayable, only while active;
    ///  - intercepts Play (GameMgr.FindGameWithHero) and runs the match through MatchBridge (SoloStone's local path);
    ///  - sends the deck step (originally the Collection Manager) to the plugin's deck builder.
    /// If the native screens do not come up within the watchdog time, or anything throws, it falls back to the plugin's
    /// own screens at the main menu. Every step is logged with "DUELS native".
    /// </summary>
    internal sealed class NativeDuelsUI
    {
        internal const int AdventureId = 911, ModeId = 5, ScenarioId = 5354, WingId = 2797;
        internal const int ServerKey = 531, ClientKey = 530;
        private const float Watchdog = 25f;

        private static DuelsPlugin plugin;
        private static NativeDuelsUI self;
        private static bool active, populating;

        private readonly MethodInfo saveLocal, ensureKey;
        private readonly List<string> missing = new List<string>();
        private float enteredAt, leaveAt, reloadAt;
        private bool sawNative, pendingPlay, pendingDeck, pendingLobby, deckStep, pendingRunMat, reloadOnlyIfStuck, pendingNewRun;
        private bool returningToEntry;
        private string endShownFor;
        private float endPanelAt;
        // 0.6 retirement guard and end-of-run sequence
        internal readonly RetireGuard Retire = new RetireGuard();
        private static bool retireButtonHooked;
        private static float lastInputAt = -10f;
        private EndSequence sequence;
        internal EndSequence Sequence { get { return sequence; } }
        private Hearthstone.DataModels.PVPDRLobbyDataModel lobbyModel;
        private string stepStarted;
        private float stepTimeout;
        private readonly List<string> animationExits = new List<string>();
        private UnityEngine.Events.UnityAction<string> animationListener;
        private RewardBoxesDisplay chestDisplay;
        private bool chestsDone;
        internal string EndOfRunShown { get { return endShownFor; } }
        internal string EndOfRunShownText = "";
        private float deckRequestedAt, deckReadySince;
        internal string LastFailure = "";
        internal bool Available { get { return missing.Count == 0; } }
        internal static bool Active { get { return active; } }
        internal string Stage = "";

        internal NativeDuelsUI(DuelsPlugin owner, Harmony harmony)
        {
            plugin = owner; self = this;
            saveLocal = AccessTools.Method(typeof(GameSaveDataManager), "SaveSubkeyToLocalCache");
            ensureKey = AccessTools.Method(owner.SoloStone.GetType("NativeUIProbe", true), "EnsurePreference");
            if (saveLocal == null) missing.Add("GameSaveDataManager.SaveSubkeyToLocalCache");
            if (ensureKey == null) missing.Add("NativeUIProbe.EnsurePreference");

            var gsdm = typeof(GameSaveDataManager);
            Try(harmony, gsdm, "Request", new[] { typeof(GameSaveKeyId), typeof(GameSaveDataManager.OnRequestDataResponseDelegate) }, "RequestOne", Priority.First, true);
            Try(harmony, gsdm, "Request", new[] { typeof(List<GameSaveKeyId>), typeof(GameSaveDataManager.OnRequestDataResponseDelegate) }, "RequestMany", Priority.First, true);
            Try(harmony, gsdm, "SaveSubkey", new[] { typeof(GameSaveDataManager.SubkeySaveRequest), typeof(GameSaveDataManager.OnSaveDataResponseDelegate) }, "SaveOne", Priority.First, true);
            Try(harmony, gsdm, "SaveSubkeys", new[] { typeof(List<GameSaveDataManager.SubkeySaveRequest>), typeof(GameSaveDataManager.OnSaveDataResponseDelegate) }, "SaveMany", Priority.First, true);
            Try(harmony, gsdm, "ClearLocalData", new[] { typeof(GameSaveKeyId) }, "Cleared", Priority.Normal, false);
            // SoloStone's own Request/SaveSubkeys prefixes reject unknown keys (HarmonyX runs every prefix): step aside for Duels keys.
            var probe = owner.SoloStone.GetType("NativeUIProbe", true);
            Try(harmony, probe, "Preferences", null, "SoloStoneRequestSkip", Priority.First, true);
            Try(harmony, probe, "SavePreferences", null, "SoloStoneSaveSkip", Priority.First, true);
            Try(harmony, typeof(AdventureConfig), "ShouldDisplayAdventure", new[] { typeof(AdventureDbId) }, "DisplayDuels", Priority.Last, false);
            Try(harmony, typeof(AdventureProgressMgr), "OwnsWing", new[] { typeof(int) }, "OwnsDuelsWing", Priority.Last, false);
            Try(harmony, typeof(AdventureProgressMgr), "IsWingEventActive", new[] { typeof(int) }, "DuelsWingActive", Priority.Last, false);
            Try(harmony, typeof(GuestHeroPickerTrayDisplay), "GetSortedAdventureGuestHeroes", Type.EmptyTypes, "FilterHeroes", Priority.Last, false);
            // Options are NOT removed (the play mat waits for every option slot to be ready before it plays the intros
            // and enables clicks): unimplemented Hero Powers / treasures are shown locked ("Coming Soon"), as the
            // original screens did for unavailable options.
            Try(harmony, typeof(AdventureOptionWidget), "InitWidget", null, "LockUnimplemented", Priority.First, true);
            Try(harmony, typeof(AdventureDungeonCrawlDisplay), "OnTreasureSatchelOptionSelected", null, "TreasureChosen", Priority.First, true);
            Try(harmony, typeof(AdventureDungeonCrawlDisplay), "OnHeroPowerOptionSelected", null, "PowerChosen", Priority.First, true);
            // 0.13.1: SoloStone-custom Hero Powers in an original's slot (Willow: Forbidden Bargain instead of Soulcial Studies).
            // The play mat's list comes from here (AdventureDungeonCrawlDisplay.ShowHeroPowerOptionsWhenReady).
            Try(harmony, typeof(AdventureUtils), "GetHeroPowersForDungeonCrawlHero", null, "ReplacePowers", Priority.Last, false);
            // 0.35.1: the play mat resolves the selected hero from the saved CLASS (first guest hero of the class): with two Mage
            // heroes (Mozaki, Reno) it showed Mozaki for Reno. The run's hero wins whenever its class set holds that class.
            Try(harmony, typeof(AdventureUtils), "GetHeroCardIdFromClassForDungeonCrawl", null, "HeroForClass", Priority.Last, false);
            // ...and the client's loadout check (HasValidLoadoutForSelectedAdventure / ValidLoadoutIsLockedIn) accepts it.
            Try(harmony, typeof(AdventureUtils), "IsHeroPowerValidForHeroAndAdventure", null, "ReplacementPowerValid", Priority.Last, false);
            Try(harmony, typeof(AdventureDungeonCrawlDisplay), "OnNavigateBackFromCurrentLoadoutState", null, "LoadoutBack", Priority.First, true);
            // The generic dungeon-crawl code only moves from the treasure to the Hero Power when the adventure has Hero
            // Power AND deck-template rows; Duels has no deck templates (its deck was built in the Collection Manager).
            Try(harmony, typeof(AdventureUtils), "SelectableHeroPowersAndDecksExistForAdventure", null, "HeroPowersExist", Priority.Last, false);
            // After the Hero Power the generic code would show deck templates: Duels goes to its deck builder instead.
            Try(harmony, typeof(AdventureDungeonCrawlDisplay), "GoToNextLoadoutState", null, "LoadoutNext", Priority.First, true);
            Try(harmony, typeof(GameMgr), "FindGameWithHero", null, "Play", Priority.First, true);
            Try(harmony, typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased", null, "PickerChoose", Priority.First, true);
            // When the Duels match starts, the dungeon-crawl display pops its subscene history, which is empty because the
            // bridge opened the play mat directly: Stack.Peek threw, the client never loaded the match (endless loading).
            Try(harmony, typeof(AdventureConfig), "RemoveSubSceneIfOnTopOfStack", null, "SafeRemoveSubScene", Priority.First, true);
            // Between matches the generic dungeon-crawl play mat runs the Dungeon Run boss introduction
            // (PlayNextBossAnimations: boss deck drop, card flip with crowd reaction, boss Hero Power tooltip, boss VO). The
            // original Duels run screen had its own state (DEPRECATED_PVPDR_ACTIVE, code removed) without it.
            Try(harmony, typeof(AdventureDungeonCrawlPlayMat), "PlayNextBossAnimations", null, "NoBossIntro", Priority.First, true);
            Try(harmony, typeof(AdventureDungeonCrawlDisplay), "SetUpDeckList", null, "SetDeckVersions", Priority.First, true);
            // No Duels mission is selected offline ("invalid scenario ID: INVALID"): answer the Duels scenario.
            Try(harmony, typeof(AdventureConfig), "GetMission", Type.EmptyTypes, "Mission", Priority.Last, false);
            Try(harmony, typeof(AdventureConfig), "GetMissionToPlay", Type.EmptyTypes, "Mission", Priority.Last, false);
            var adapter = AccessTools.TypeByName("Hearthstone.DungeonCrawl.DungeonCrawlDataAdventureAdapter");
            if (adapter != null)
            {
                Try(harmony, adapter, "GetMission", Type.EmptyTypes, "Mission", Priority.Last, false);
                Try(harmony, adapter, "GetMissionToPlay", Type.EmptyTypes, "Mission", Priority.Last, false);
            }
            Try(harmony, typeof(SceneMgr), "SetNextMode", null, "NextMode", Priority.First, true);
            Try(harmony, typeof(AdventureConfig), "SubSceneGoBack", null, "GoBack", Priority.First, true);
            // 0.6: retirement only by a real, confirmed Retire (RetireGuard). The client's popup handler retires on any
            // answer but CANCEL; the Retire button's click handler is a compiler-generated closure (optional hook).
            Try(harmony, typeof(AdventureDungeonCrawlDisplay), "OnRetirePopupResponse", null, "RetirePopup", Priority.First, true);
            try
            {
                var closure = AccessTools.TypeByName("AdventureDungeonCrawlDisplay+<>c__DisplayClass82_0");
                var click = closure == null ? null : AccessTools.Method(closure, "<StartRun>b__4", new[] { typeof(string) });
                if (click != null)
                {
                    var hm = DuelsPlugin.Patch(typeof(NativeDuelsUI), "RetireButtonEvent"); hm.priority = Priority.First;
                    harmony.Patch(click, prefix: hm);
                    retireButtonHooked = true;
                }
                else DuelsPlugin.Warn("native: Retire button click handler not found; a retirement then only needs a confirmed popup answer by real input");
            }
            catch (Exception error) { DuelsPlugin.Warn("native: Retire button hook: " + error.GetBaseException().Message); }
            Try(harmony, typeof(AdventureConfig), "ChangeSubScene", null, "ChangeSubScene", Priority.First, true);
            NativeDuelsDeck.Install(owner, harmony, DeckDone, missing);
            if (missing.Count > 0) DuelsPlugin.Warn("native: original screens unavailable, missing " + string.Join(", ", missing.ToArray()));
        }

        private void Try(Harmony harmony, Type type, string method, Type[] args, string patch, int priority, bool prefix)
        {
            try
            {
                var target = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
                if (target == null) { missing.Add(type.Name + "." + method); return; }
                var hm = DuelsPlugin.Patch(typeof(NativeDuelsUI), patch);
                hm.priority = priority;
                if (prefix) harmony.Patch(target, prefix: hm); else harmony.Patch(target, postfix: hm);
            }
            catch (Exception error) { missing.Add(type.Name + "." + method + " (" + error.GetBaseException().Message + ")"); }
        }

        private static void Log(string line) { DuelsPlugin.Log("native " + line); }

        // ---- enter / leave ---------------------------------------------------------------------------------------------

        /// <summary>Opens the original Duels screens for the current run. False: use the plugin's screens.</summary>
        internal bool Enter(string why)
        {
            if (!(plugin.OriginalScreens.Value || plugin.NativeTestMode) || !Available || !plugin.EnsureLoaded()) return false;
            var run = plugin.Runs.Current;
            if (run == null || run.Phase == RunPhase.DeckBuild || run.Phase == RunPhase.InMatch) return false;
            // A finished run (12 wins, 3 losses, retired) opens its end-of-run view: the run play mat with the final vault
            // and lives, Play disabled, and the end-of-run panel (reference A 101:26: the run overview after the last match).
            if (run.IsOver && (string.IsNullOrEmpty(run.HeroCardId) || run.Deck.Count == 0)) return false;
            try
            {
                ClearDuelsLobby();
                active = true;
                endShownFor = null; endPanelAt = 0;
                StartOrResumeSequence(run);
                sawNative = false; pendingPlay = false; pendingDeck = false; pendingLobby = false;
                enteredAt = Time.realtimeSinceStartup; leaveAt = 0; reloadAt = 0;
                Stage = "entering";
                NativeDuelsDeck.PurgeNavigation();
                Populate();
                var config = AdventureConfig.Get();
                config.SetSelectedAdventureMode((AdventureDbId)AdventureId, (AdventureModeDbId)ModeId);
                TryCall(config, "SetMission", (ScenarioDbId)ScenarioId, false);
                var sub = (Subscene)AccessTools.Method(typeof(AdventureConfig), "GetSubSceneFromMode").Invoke(config, new object[] { (AdventureDbId)AdventureId, (AdventureModeDbId)ModeId });
                if (!string.IsNullOrEmpty(run.HeroCardId) && (run.Phase == RunPhase.PowerSelect || run.Phase == RunPhase.TreasureSelect))
                {
                    // Hero already chosen: straight to the play mat with that hero (not the hero picker again).
                    var heroProp = AccessTools.Property(typeof(AdventureConfig), "SelectedHeroCardDbId");
                    if (heroProp != null && heroProp.CanWrite) heroProp.SetValue(config, Dbf(run.HeroCardId), null);
                    sub = Subscene.DUNGEON_CRAWL;
                }
                config.ResetSubScene(sub);
                Log("enter (" + why + ") run " + run.RunId + " phase " + run.Phase + " -> Adventure scene, subscene " + sub);
                GoToAdventure();
                return true;
            }
            catch (Exception error)
            {
                Fail("could not open the original Duels screens: " + error.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>SoloStone's NativeUIProbe.Navigate only accepts HUB/TOURNAMENT/COLLECTIONMANAGER/PACKOPENING and blocks its
        /// whole native UI for the session on anything else, so the Adventure scene is requested from SceneMgr directly.
        /// SoloStone has no guard against scene changes it did not start; the return to the menu still goes through it.</summary>
        private static void GoToAdventure()
        {
            var scenes = SceneMgr.Get();
            if (scenes == null || scenes.IsTransitioning()) throw new InvalidOperationException("the scene manager is busy");
            scenes.SetNextMode(SceneMgr.Mode.ADVENTURE);
        }

        private static void TryCall(object target, string name, params object[] args)
        {
            try { AccessTools.Method(target.GetType(), name).Invoke(target, args); }
            catch (Exception error) { Log(name + " skipped: " + error.GetBaseException().Message); }
        }

        internal void Fail(string reason)
        {
            DuelsPlugin.Warn("native fallback: " + reason);
            Trace("FALLBACK " + reason);
            LastFailure = reason;
            ClearDuelsLobby();
            active = false;
            Stage = "fallback";
            plugin.Screen.ReopenAfterAbort();
            var scenes = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            if (scenes == null || scenes.GetMode() != SceneMgr.Mode.HUB || scenes.IsTransitioning()) plugin.Match.NavigateHome();
        }

        internal void Tick()
        {
            if (Input.anyKeyDown || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0)) lastInputAt = Time.realtimeSinceStartup;
            if (!active && !returningToEntry) return;
            float now = Time.realtimeSinceStartup;
            var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            if (scene == null) return;
            var mode = scene.GetMode();
            if (returningToEntry && mode != SceneMgr.Mode.ADVENTURE)
            {
                returningToEntry = false;
                ClearDuelsLobby();
            }
            if (!active) return;
            bool transitioning = scene.IsTransitioning();
            if (mode == SceneMgr.Mode.ADVENTURE && !transitioning)
            {
                var display = UnityEngine.Object.FindObjectOfType<AdventureDungeonCrawlDisplay>();
                bool picker = GuestHeroPickerTrayDisplay.Get() != null;
                string stage = display != null ? "play mat" : picker ? "hero picker" : "adventure scene";
                if (stage != Stage) { ClearDuelsLobby(); NativeDuelsDeck.PurgeNavigation(); Trace("screen " + (Stage == "" ? "-" : Stage) + " -> " + stage); Stage = stage; stageSince = now; introTried = false; Log("on screen: " + stage + " (subscene " + AdventureConfig.Get().CurrentSubScene + ")"); }
                if (display != null || picker) sawNative = true;
                if (display != null)
                {
                    WatchPlayMat(now);
                    ShowDuelsLobby(display);
                    LayoutDuelsLobby();
                    DriveEndSequence(now);
                }
            }
            if (deckStep)
            {
                if (mode == SceneMgr.Mode.COLLECTIONMANAGER && !transitioning)
                {
                    if (Stage != "deck builder") { Stage = "deck builder"; stageSince = now; Log("on screen: Collection Manager (Duels deck)"); }
                    if (!NativeDuelsDeck.Opened)
                    {
                        if (!NativeDuelsDeck.CanOpen()) deckReadySince = now;
                        else if (now - deckReadySince > 1f)
                        {
                            try { NativeDuelsDeck.Open(); }
                            catch (Exception error) { DeckFallback("the Duels deck could not open in the Collection Manager: " + error.GetBaseException().Message); }
                        }
                    }
                }
                else if (NativeDuelsDeck.Opened && mode != SceneMgr.Mode.COLLECTIONMANAGER)
                {
                    NativeDuelsDeck.Cleanup();
                    deckStep = false;
                }
                if (deckStep && !NativeDuelsDeck.Opened && now - deckRequestedAt > 40f)
                    DeckFallback("the Collection Manager did not open the Duels deck within 40 s");
            }
            if (Input.GetKeyDown(KeyCode.Escape) && mode == SceneMgr.Mode.ADVENTURE && !transitioning && SequenceBlocksBack())
            {
                Log("Esc ignored: the end-of-run presentation is playing (" + sequence.Step + ")");
            }
            else if (Input.GetKeyDown(KeyCode.Escape) && mode == SceneMgr.Mode.ADVENTURE && !transitioning)
            {
                pendingLobby = true;
            }
            if (pendingLobby && !pendingDeck && !pendingPlay && !pendingNewRun && !pendingRunMat
                && mode == SceneMgr.Mode.ADVENTURE && !scene.IsTransitionNowOrPending())
            {
                pendingLobby = false;
                if (plugin.Entry != null && plugin.Entry.Open())
                {
                    StopListening();
                    FinishPresentedRun();
                    active = false;
                    returningToEntry = true;
                    Stage = "";
                    Log("returning directly to the native Duels entry");
                    return;
                }
                pendingLobby = true;
                plugin.Match.NavigateHome();
                return;
            }
            if (!sawNative && now - enteredAt > 5f && mode != SceneMgr.Mode.ADVENTURE && !transitioning)
            { Fail("the Adventure scene did not start (still in " + mode + ")"); return; }
            if (!sawNative && now - enteredAt > Watchdog) { Fail("the original Duels screens did not open within " + Watchdog + " s"); return; }
            if (reloadAt > 0 && now > reloadAt && !transitioning)
            {
                reloadAt = 0;
                if (reloadOnlyIfStuck)
                {
                    reloadOnlyIfStuck = false;
                    string panel = PlayMatPanel();
                    if (!panel.StartsWith("TRANSITIONING")) { Log("after the reward the play mat moved on by itself (" + panel + "); no reload"); return; }
                    Log("play mat still " + panel + " 12 s after the reward: reloading it (fallback)");
                }
                Log("reloading the play mat for the next choice");
                Populate();
                GoToAdventure();
                enteredAt = now; sawNative = false;
                return;
            }
            if (leaveAt > 0 && now > leaveAt && !transitioning)
            {
                leaveAt = 0;
                plugin.Match.NavigateHome();
                return;
            }
            if (mode == SceneMgr.Mode.HUB && !transitioning && sawNative)
            {
                var box = Box.Get();
                if (box == null || !box.IsInStateWithButtons()) return;
                ClearDuelsLobby();
                active = false;
                Stage = "";
                if (NativeDuelsDeck.Opened) NativeDuelsDeck.Cleanup();
                deckStep = false;
                FinishPresentedRun();
                if (pendingNewRun)
                {
                    pendingNewRun = false;
                    if (!OpenFromMenu()) plugin.Screen.ReopenAfterAbort();
                    return;
                }
                if (pendingRunMat)
                {
                    pendingRunMat = false;
                    if (!Enter("deck confirmed")) plugin.Screen.ReopenAfterAbort();
                    return;
                }
                if (pendingPlay)
                {
                    pendingPlay = false;
                    Log("starting Duels matchmaking from the main menu");
                    bool started = false;
                    try { started = plugin.Match.StartDirect(plugin.Runs.PrepareMatch()); }
                    catch (Exception error) { DuelsPlugin.Warn("native: Duels matchmaking failed: " + error.GetBaseException().Message); }
                    if (!started) DuelsPlugin.Warn("native: Duels matchmaking refused: " + plugin.Match.LastAbort);
                }
                else if (pendingLobby && !pendingDeck)
                {
                    Log("left the original screens to the seasonal Duels lobby");
                    plugin.Screen.OpenFromMenu();
                }
                else if (pendingDeck || plugin.Runs.Current != null) plugin.Screen.ReopenAfterAbort();
                pendingDeck = false; pendingLobby = false;
            }
        }

        private void FinishPresentedRun()
        {
            var finished = plugin.Runs.Current;
            if (finished == null || !finished.IsOver || finished.RunId != endShownFor) return;
            plugin.Runs.ClearFinished();
            Log("end-of-run view closed; the finished run stays in the history only");
        }

        // ---- deck step (Collection Manager) -------------------------------------------------------------------------------

        private void StartDeckStep()
        {
            deckStep = true;
            NativeDuelsDeck.StepActive = true;
            Trace("deck step: opening the Collection Manager");
            deckRequestedAt = Time.realtimeSinceStartup;
            deckReadySince = deckRequestedAt;
            try { CollectionManager.Get().NotifyOfBoxTransitionStart(); } catch (Exception error) { Log("collection transition notice: " + error.GetBaseException().Message); }
            Log("opening the Collection Manager for the Duels deck");
            plugin.Match.Navigate(SceneMgr.Mode.COLLECTIONMANAGER);
        }

        private void DeckFallback(string reason)
        {
            Trace("DECK FALLBACK " + reason);
            DuelsPlugin.Warn("native deck fallback: " + reason);
            NativeDuelsDeck.Cleanup();
            deckStep = false;
            pendingDeck = true;
            plugin.Match.NavigateHome();
        }

        /// <summary>Done on the Duels deck: back to the Duels play mat (through the menu, SoloStone's supported exit).</summary>
        private void DeckDone()
        {
            deckStep = false;
            Trace("Duels deck Done -> run screen");
            // Straight back to the Duels play mat (the original returned to the Duels screen, not the main menu).
            if (!Enter("deck confirmed")) { pendingRunMat = true; plugin.Match.NavigateHome(); }
        }

        /// <summary>Starts or resumes Casual Duels after the lobby action. False: use the plugin screens.</summary>
        internal bool OpenFromMenu()
        {
            if (!(plugin.OriginalScreens.Value || plugin.NativeTestMode) || !Available || !plugin.EnsureLoaded()) return false;
            var runs = plugin.Runs;
            if (runs.Current == null || runs.Current.IsOver)
            {
                if (runs.PlayableHeroes().Count == 0) return false;
                runs.ClearFinished();
                var seed = DateTime.UtcNow.Ticks ^ UnityEngine.Random.Range(1, int.MaxValue);
                runs.NewRun(seed);
                Log("menu: new run " + runs.Current.RunId);
            }
            if (runs.Current.Phase == RunPhase.DeckBuild)
            {
                active = true; sawNative = true; enteredAt = Time.realtimeSinceStartup;
                pendingPlay = false; pendingDeck = false; pendingLobby = false; pendingRunMat = false;
                StartDeckStep();
                return true;
            }
            return Enter("menu");
        }

        // ---- game-save provider ---------------------------------------------------------------------------------------

        private float stageSince, lastWatch, stuckSince, lastSatchelLog;
        private bool introTried, lobbyShown;
        internal const string VaultPrefab = SoloStoneMods.Duels.LocalClientBindings.NativeDuelsUI_VaultPrefab;
        internal const string LivesPrefab = SoloStoneMods.Duels.LocalClientBindings.NativeDuelsUI_LivesPrefab;
        // PvPDungeonRunPlayMat's ANIMATE_FREE state sends this PlayMaker event to the Casual vault.
        private const string VaultEntranceRoot = "PVPDR_Vault_Root_free", VaultEntranceEvent = "fade_in";
        private static readonly int VaultEntranceState = Animator.StringToHash("Base.PVPDR_VaultFree_Fade_In_01");

        /// <summary>The original Duels lobby look on the run play mat (photo: wins vault, Lives hearts, Play): when the
        /// run is between matches the dungeon "next boss" card back is replaced by the client's own Duels vault and lives
        /// widgets (PVPDRVaultDoor, PvPDungeonRun_Lives) bound to a PVPDRLobbyDataModel with the run's wins and losses.</summary>
        private void ShowDuelsLobby(AdventureDungeonCrawlDisplay display)
        {
            var run = plugin.Runs.Current;
            var mat = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat").GetValue(display) as AdventureDungeonCrawlPlayMat;
            if (lobbyShown && (mat != lobbyMat || run == null || run.RunId != lobbyRunId || !(run.Phase == RunPhase.Ready || run.IsOver)))
                ClearDuelsLobby();
            if (lobbyShown || mat == null || run == null || !(run.Phase == RunPhase.Ready || run.IsOver)) return;
            var pane = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_nextBossPane").GetValue(mat) as GameObject;
            if (pane == null || !pane.activeInHierarchy) return;
            lobbyMat = mat;
            lobbyRunId = run.RunId;
            lobbyShown = true;
            try
            {
                var cardBack = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_nextBossCardBack").GetValue(mat) as GameObject;
                var bossActor = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_bossActor").GetValue(mat) as Component;
                // The area the dungeon "next boss" (card back + boss portrait) occupied: the vault takes its place.
                lobbyArea = RendererBounds(new[] { cardBack, bossActor == null ? null : bossActor.gameObject });
                lobbyPane = pane;
                lobbyHeader = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_headerText").GetValue(mat) as Component;
                lobbyPlayButton = mat.PlayButton == null ? null : mat.PlayButton.gameObject;
                lobbyTitle = run.IsOver ? EndTitle(run) : run.HeroName;
                lobbyHidden.Clear();
                if (cardBack != null) lobbyHidden.Add(cardBack);
                if (bossActor != null) lobbyHidden.Add(bossActor.gameObject);
                HideDungeonBoss();
                lobbyLaidOut = false;
                var model = new Hearthstone.DataModels.PVPDRLobbyDataModel();
                model.HasSession = true; model.IsSessionActive = true; model.IsFreeUnlocked = true;
                model.Wins = run.Wins; model.Losses = run.Losses;
                // Casual reveals the current record on entry. Only the Heroic controller has a dial-turn per win.
                if (run.IsOver && sequence != null && sequence.RunId == run.RunId && !sequence.IsDone
                    && sequence.Steps.Contains(EndSequence.Life) && StepNotPassed(EndSequence.Life))
                    model.Losses = Math.Max(0, run.Losses - 1);
                lobbyModel = model;
                int best = 0;
                try
                {
                    string primaryClass = run.HeroClasses.FirstOrDefault();
                    best = plugin.Runs.Store.History()
                        .Where(h => h.HeroCardId == run.HeroCardId || (primaryClass != null && h.HeroClasses.FirstOrDefault() == primaryClass))
                        .Select(h => h.Wins).DefaultIfEmpty(0).Max();
                }
                catch (Exception error) { Log("class record: " + error.GetBaseException().Message); }
                model.HighWatermark = Math.Max(best, run.Wins);
                UpdateRunChrome(display, run, model.HighWatermark);
                int livesLeft = Math.Max(0, plugin.Rules.MaxLosses - model.Losses);
                vaultWidget = Spawn(VaultPrefab, pane, model, null);
                livesWidget = Spawn(LivesPrefab, pane, model, livesLeft + " Lives");
                Log("Duels lobby: vault and lives on the play mat (wins " + run.Wins + ", lives " + livesLeft + ", best " + model.HighWatermark
                    + "), area " + lobbyArea.center + " size " + lobbyArea.size);
            }
            catch (Exception error) { Log("Duels lobby widgets: " + error.GetBaseException().Message); }
        }

        private static void SetNativeText(Component text, string value)
        {
            if (text != null) AccessTools.Property(text.GetType(), "Text").SetValue(text, value, null);
        }

        private static string DuelsLabel(string key, string fallback)
        {
            string localized = GameStrings.Get(key);
            return string.IsNullOrWhiteSpace(localized) || localized.Contains(key) ? fallback : localized;
        }

        private static void UpdateRunChrome(AdventureDungeonCrawlDisplay display, DuelsRunState run, int best)
        {
            try
            {
                var type = typeof(AdventureDungeonCrawlDisplay);
                SetNativeText(AccessTools.Field(type, "m_AdventureTitle").GetValue(display) as Component, "Duels");
                var tray = AccessTools.Field(type, "m_dungeonCrawlDeckTray").GetValue(display) as AdventureDungeonCrawlDeckTray;
                var header = tray == null ? null : AccessTools.Field(typeof(BasePhoneDeckTray), "m_headerLabel").GetValue(tray) as GameObject;
                var textType = AccessTools.TypeByName("UberText");
                if (header != null && textType != null)
                    SetNativeText(header.GetComponentInChildren(textType, true), "Duels Deck");

                var record = AccessTools.Field(type, "m_bossKillCounter").GetValue(display) as DungeonCrawlBossKillCounter;
                if (record == null) return;
                record.SetBossWins(best);
                var caption = AccessTools.Field(typeof(DungeonCrawlBossKillCounter), "m_runNotCompleteBossWinsHeader").GetValue(record) as Component;
                if (caption == null) return;
                string className = GameStrings.GetClassName((TAG_CLASS)ClassTag(run));
                var label = DuelsLabel("GLUE_PVPDR_BEST_WINS_AS_CLASS", "Best Run as {0}");
                SetNativeText(caption, string.Format(label, className));
                caption.gameObject.SetActive(true);
            }
            catch (Exception error) { Log("Duels run labels: " + error.GetBaseException().Message); }
        }

        private readonly List<GameObject> lobbyHidden = new List<GameObject>();
        private AdventureDungeonCrawlPlayMat lobbyMat;
        private GameObject lobbyPane, lobbyPlayButton;
        private Component lobbyHeader;
        private string lobbyTitle, lobbyRunId;
        private Hearthstone.UI.WidgetInstance vaultWidget, livesWidget;
        private Animator vaultEntranceAnimator;
        private Bounds lobbyArea;
        private bool lobbyLaidOut;
        internal bool LobbyLaidOut { get { return lobbyShown && lobbyLaidOut; } }
        internal string LayoutReport = "";

        private void ClearDuelsLobby()
        {
            StopListening();
            foreach (var widget in new[] { vaultWidget, livesWidget })
            {
                if (widget == null) continue;
                widget.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(widget.gameObject);
            }
            vaultWidget = null;
            livesWidget = null;
            vaultEntranceAnimator = null;
            vaultClick = null;
            lobbyModel = null;
            lobbyMat = null;
            lobbyPane = null;
            lobbyPlayButton = null;
            lobbyHeader = null;
            lobbyRunId = null;
            lobbyShown = false;
            lobbyLaidOut = false;
            lobbyHidden.Clear();
        }

        private static Bounds RendererBounds(IEnumerable<GameObject> roots)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var root in roots)
            {
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
            }
            return b;
        }

        /// <summary>
        /// Bounds of what is actually drawn: mesh renderers only, no particle systems, no zero-size renderers. The renderer
        /// dump (2026-11-13) showed why plain bounds are wrong: the Play button has a zero-size particle renderer
        /// (fx_button_moteburst) at the screen centre and the vault a zero-size lever mesh, which dragged the bounds' centre
        /// far away from the visible object.
        /// </summary>
        private static Bounds VisibleBounds(GameObject root)
        {
            bool any = false;
            var b = new Bounds();
            if (root == null) return b;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.GetType().Name.Contains("Particle") || r.GetType().Name.Contains("Trail")) continue;
                if (r.bounds.size.sqrMagnitude < 1e-6f) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>Keeps the dungeon "next boss" pieces hidden (the play mat's own animations re-enable them).</summary>
        private void HideDungeonBoss()
        {
            foreach (var go in lobbyHidden) if (go != null && go.activeSelf) go.SetActive(false);
            if (lobbyPane != null)
                foreach (var r in lobbyPane.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled) continue;
                    if (vaultWidget != null && r.transform.IsChildOf(vaultWidget.transform)) continue;
                    if (livesWidget != null && r.transform.IsChildOf(livesWidget.transform)) continue;
                    r.enabled = false;
                }
            if (lobbyHeader != null && lobbyTitle != null)
                try
                {
                    var text = AccessTools.Property(lobbyHeader.GetType(), "Text");
                    if ((string)text.GetValue(lobbyHeader, null) != lobbyTitle) text.SetValue(lobbyHeader, lobbyTitle, null);
                }
                catch (Exception) { }
        }

        /// <summary>Diagnostics: every enabled renderer under a widget with its type, shader, main colour alpha and
        /// on-screen rect (top-left origin, so it compares with screenshots), to find which ones are actually visible.</summary>
        private static void DumpRenderers(Camera cam, string what, GameObject root)
        {
            try
            {
                var lines = new List<string>();
                foreach (var r in root.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled) continue;
                    Rect sr = ScreenRect(cam, r.bounds);
                    var m = r.sharedMaterial;
                    string shader = m == null || m.shader == null ? "-" : m.shader.name;
                    string alpha = m != null && m.HasProperty("_Color") ? m.color.a.ToString("0.00") : "?";
                    lines.Add(r.name + "<" + r.GetType().Name + "," + shader + ",a" + alpha + (r.isVisible ? "" : ",notVisible") + "> x"
                        + sr.xMin.ToString("0") + ".." + sr.xMax.ToString("0") + " y" + (Screen.height - sr.yMax).ToString("0") + ".." + (Screen.height - sr.yMin).ToString("0"));
                }
                Log("renderers " + what + " (" + lines.Count + "): " + string.Join(" | ", lines.ToArray()));
            }
            catch (Exception error) { Log("renderer dump " + what + ": " + error.GetBaseException().Message); }
        }

        private static float Extent(Bounds b, Vector3 axis)
        {
            return Mathf.Abs(b.extents.x * axis.x) + Mathf.Abs(b.extents.y * axis.y) + Mathf.Abs(b.extents.z * axis.z);
        }

        private static void Shift(Transform t, Vector3 right, float dx, Vector3 up, float dy)
        {
            t.position += right * dx + up * dy;
        }

        private static string Path(Transform t)
        {
            var parts = new List<string>();
            for (int i = 0; t != null && i < 5; i++, t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static Rect ScreenRect(Camera cam, Bounds b)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var p = cam.WorldToScreenPoint(corner);
                x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        /// <summary>Moves 'what' so that the world point 'current' lands on the screen point 'screen' (same depth).</summary>
        private static void MoveTo(Camera cam, Transform what, Vector3 current, Vector2 screen)
        {
            float depth = cam.WorldToScreenPoint(current).z;
            what.position += cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth)) - current;
        }

        private static Camera CameraFor(GameObject go)
        {
            foreach (var cam in Camera.allCameras)
                if (cam != null && cam.enabled && (cam.cullingMask & (1 << go.layer)) != 0) return cam;
            return Camera.main;
        }

        /// <summary>
        /// The camera that really draws the play mat. 0.3/0.4.0 took the first camera whose culling mask contains the
        /// layer; in the client that is a different camera (other position/FOV), so every screen-space placement was off
        /// by a scale-dependent amount (the vault ended top-left, half off screen; AutoTest N-08 2026-11-13). The play mat is
        /// inside the box, drawn by the box camera (PegUI hit tests also report TheBoxCamera). Choose among the cameras that
        /// cull the layer the one that projects the native Play button closest to its reference spot (1130, 825 at 1080p),
        /// preferring the box camera on ties; log every candidate.
        /// </summary>
        private Camera PlayMatCamera(GameObject widget, out string report)
        {
            var parts = new List<string>();
            Camera box = null;
            try { box = Box.Get() == null ? null : Box.Get().GetCamera(); } catch (Exception) { }
            Camera best = null; float bestError = float.MaxValue;
            float k = Screen.height / 1080f;
            var expected = new Vector2((Screen.width - 1920f * k) * 0.5f + 1130f * k, Screen.height - 825f * k);
            var candidates = Camera.allCameras.Where(c => c != null && c.enabled && (c.cullingMask & (1 << widget.layer)) != 0).ToList();
            if (box != null && !candidates.Contains(box)) candidates.Insert(0, box);
            foreach (var cam in candidates)
            {
                float error = float.MaxValue;
                if (lobbyPlayButton != null)
                {
                    Rect play = ScreenRect(cam, VisibleBounds(lobbyPlayButton));
                    if (play.width > 1f) error = (play.center - expected).magnitude;
                }
                if (cam == box) error -= 0.5f;   // tie-break toward the box camera
                parts.Add(cam.name + (cam == box ? " (box)" : "") + " playError " + (error == float.MaxValue ? "n/a" : error.ToString("0")));
                if (error < bestError || best == null) { best = cam; bestError = error; }
            }
            if (best == null) best = box ?? CameraFor(widget);
            report = "camera " + (best == null ? "none" : best.name) + " [" + string.Join("; ", parts.ToArray()) + "]";
            return best;
        }

        /// <summary>Once both lobby widgets are loaded: size the vault to the old card-back + boss area and centre it there,
        /// with the Lives row under it (as in the original lobby). Worked out in screen space.</summary>
        private void LayoutDuelsLobby()
        {
            if (!lobbyShown) return;
            HideDungeonBoss();
            if (lobbyLaidOut || vaultWidget == null || livesWidget == null || !lobbyPane.activeInHierarchy
                || !vaultWidget.IsInitialized || !livesWidget.IsInitialized || GameUtils.IsAnyTransitionActive()
                || !(bool)AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_subsceneTransitionComplete").GetValue(lobbyMat)) return;

            var entrance = vaultWidget.GetComponentsInChildren<PlayMakerFSM>(false).FirstOrDefault(fsm => fsm.name == VaultEntranceRoot);
            var animator = entrance == null ? null : entrance.GetComponent<Animator>();
            if (animator != null && (!entrance.Fsm.Started || !animator.isInitialized)) return;
            try
            {
                string cameraReport;
                var cam = PlayMatCamera(vaultWidget.gameObject, out cameraReport);
                if (cam == null) return;
                Log("Duels lobby layout: " + cameraReport);
                // The play mat camera faces the other way. Apply its correction while both native widgets are hidden.
                vaultWidget.transform.localRotation = Quaternion.identity;
                livesWidget.transform.localRotation = Quaternion.identity;
                vaultWidget.transform.Rotate(cam.transform.forward, 180f, Space.World);
                livesWidget.transform.Rotate(cam.transform.forward, 180f, Space.World);
                // Target layout measured on the original run screen (references\wiki\Duels - Main screen.png and
                // referencesideo-B\B-0026-run-overview-vault-play-retire.png, both 1920x1080): the vault fills the upper
                // panel, outer frame x 440..1140, y 115..575 (top-left origin); "Lives" + three hearts centred at (795, 603),
                // about 75 px tall; Play button centre (1130, 825). Converted to this resolution through the screen height
                // (the play mat camera keeps 16:9 content height-fitted), then shifted by how far the native Play button
                // actually is from its reference position, so the vault stays put relative to the play mat.
                float k = Screen.height / 1080f, xOff = (Screen.width - 1920f * k) * 0.5f;
                Func<float, float, Vector2> At = (x, y) => new Vector2(xOff + x * k, Screen.height - y * k);
                Vector2 delta = Vector2.zero;
                if (lobbyPlayButton != null)
                {
                    Rect play = ScreenRect(cam, VisibleBounds(lobbyPlayButton));
                    Vector2 expected = At(1130f, 825f);
                    Vector2 d = play.center - expected;
                    if (play.width > 1f && d.magnitude < Screen.height * 0.1f) delta = d;
                    Log("Duels lobby layout: Play button " + play + " (reference centre " + expected + ", offset " + d + (delta == d ? " applied" : " ignored") + ")");
                }
                DumpRenderers(cam, "vault", vaultWidget.gameObject);
                DumpRenderers(cam, "lives", livesWidget.gameObject);
                if (lobbyPlayButton != null) DumpRenderers(cam, "play", lobbyPlayButton);
                // The prefab also contains a transparent socket larger than the chest itself.
                var vaultFace = entrance == null ? null : entrance.GetComponent<MeshRenderer>();
                var vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
                Rect vault0 = ScreenRect(cam, vb);
                if (vault0.height <= 1f) { Log("Duels lobby layout: vault has no visible bounds"); return; }
                var lb = VisibleBounds(livesWidget.gameObject);
                Rect lives0 = ScreenRect(cam, lb);
                if (lives0.height <= 1f) { Log("Duels lobby layout: lives have no visible bounds"); return; }
                float scale = 370f * k / vault0.height;
                vaultWidget.transform.localScale *= scale;
                livesWidget.transform.localScale *= 89f * k / lives0.height;
                vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
                MoveTo(cam, vaultWidget.transform, vb.center, At(790f, 366f) + delta);
                lb = VisibleBounds(livesWidget.gameObject);
                MoveTo(cam, livesWidget.transform, lb.center, At(795f, 603f) + delta);
                lb = VisibleBounds(livesWidget.gameObject);
                ShowLivesLabel(cam, lb.center, At(677f, 608f) + delta);
                vaultWidget.Show();
                livesWidget.Show();
                if (animator != null && animator.HasState(0, VaultEntranceState))
                {
                    entrance.SendEvent(VaultEntranceEvent);
                    animator.Update(0f);
                    vaultEntranceAnimator = animator;
                    Log("vault: native entrance started (wins " + lobbyModel.Wins + ")");
                }
                else DuelsPlugin.Warn("native vault: Casual entrance controller or state unavailable");
                lobbyLaidOut = true;
                vb = vaultFace == null ? VisibleBounds(vaultWidget.gameObject) : vaultFace.bounds;
                Rect vr = ScreenRect(cam, vb), lr = ScreenRect(cam, lb);
                // Report in the reference's own frame (top-left origin, 1920x1080) so it compares 1:1 with the references.
                Func<Rect, string> Ref = r => "x " + ((r.xMin - xOff - delta.x) / k).ToString("0") + ".." + ((r.xMax - xOff - delta.x) / k).ToString("0")
                    + " y " + ((Screen.height - r.yMax + delta.y) / k).ToString("0") + ".." + ((Screen.height - r.yMin + delta.y) / k).ToString("0");
                LayoutReport = "vault face " + Ref(vr) + "; lives plaque " + Ref(lr);
                Log("Duels lobby layout at " + Screen.width + "x" + Screen.height + ": scale " + scale.ToString("0.000") + "; " + LayoutReport
                    + "; vault parent " + Path(vaultWidget.transform.parent) + " local " + vaultWidget.transform.localPosition + " scale " + vaultWidget.transform.localScale);
                SetupVaultClick(vb);
            }
            catch (Exception error) { Fail("could not lay out the Duels run screen: " + error.GetBaseException().Message); }
        }

        private void ShowLivesLabel(Camera cam, Vector3 plaqueCenter, Vector2 screen)
        {
            var header = lobbyHeader as UberText;
            if (header == null) return;
            var labelObject = new GameObject("Duels Lives Label");
            try
            {
                // A Component clone also clones the heading's GameObject, including its decorative renderers.
                labelObject.layer = header.gameObject.layer;
                var labelTransform = labelObject.transform;
                labelTransform.localScale = header.transform.lossyScale;
                var depth = cam.WorldToScreenPoint(plaqueCenter).z - 0.5f;
                labelTransform.SetPositionAndRotation(cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth)), header.transform.rotation);
                labelTransform.SetParent(livesWidget.transform, true);
                var label = labelObject.AddComponent<UberText>();
                label.TrueTypeFont = header.TrueTypeFont;
                label.FontSize = header.FontSize;
                label.CharacterSize = header.CharacterSize;
                label.TextColor = new Color(1f, 0.69f, 0f);
                label.Outline = true;
                label.OutlineSize = 3f;
                label.Text = DuelsLabel("GLUE_PVPDR_LABEL_VAULT_LIVES", "Lives");
            }
            catch (Exception error)
            {
                UnityEngine.Object.Destroy(labelObject);
                Log("Duels lives label: " + error.GetBaseException().Message);
            }
        }

        // ---- vault: click surface + run-details view -------------------------------------------------------------------
        // Root cause of the dead vault: the widget shows its FREE vault (PVPDR_Vault_Root_free), which has no click target;
        // its only Clickable (VaultMesh_paid_lever) belongs to the PAID vault and is inactive. So the vault gets a click
        // surface sized to its visible bounds, on the Play button's input layer, using the client's own PegUIElement.

        private PegUIElement vaultClick;
        private Vector3 vaultBaseScale;
        internal PegUIElement VaultClick { get { return vaultClick; } }
        internal string VaultHit = "";
        internal bool VaultHitOk;

        private void SetupVaultClick(Bounds bounds)
        {
            try
            {
                var go = new GameObject("DuelsVaultClick");
                go.transform.SetParent(vaultWidget.transform, true);
                go.transform.position = bounds.center;
                go.transform.rotation = Quaternion.identity;
                go.layer = lobbyPlayButton != null ? lobbyPlayButton.layer : vaultWidget.gameObject.layer;
                var box = go.AddComponent<BoxCollider>();
                var s = go.transform.lossyScale;
                box.size = new Vector3(bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)), Mathf.Max(bounds.size.y, 0.5f) / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
                    bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
                vaultClick = go.AddComponent<PegUIElement>();
                vaultBaseScale = vaultWidget.transform.localScale;
                vaultClick.AddEventListener(UIEventType.RELEASE, new UIEvent.Handler(e => OpenRunDetails("vault click")));
                vaultClick.AddEventListener(UIEventType.ROLLOVER, new UIEvent.Handler(e =>
                {
                    Log("vault: pointer entered");
                }));

                Log("vault: click handler registered on " + go.name + " (layer " + go.layer + ", collider " + box.bounds.size + ")");
                CheckVaultHit(bounds.center, box);
            }
            catch (Exception error) { Log("vault: click setup failed: " + error.GetBaseException().Message); }
        }

        /// <summary>Raycasts like PegUI does (its UI cameras) at the vault centre: the first collider hit is what a click there
        /// reaches. Logs the blocker when it is not the vault.</summary>
        private void CheckVaultHit(Vector3 center, Collider ours)
        {
            try
            {
                var pegUI = AccessTools.Method(typeof(PegUI), "Get").Invoke(null, null);
                var cams = AccessTools.Field(typeof(PegUI), "m_UICams").GetValue(pegUI) as IList;
                var report = new List<string>();
                VaultHitOk = false;
                if (cams != null)
                    foreach (Camera cam in cams)
                    {
                        if (cam == null || !cam.enabled) continue;
                        var ray = cam.ScreenPointToRay(cam.WorldToScreenPoint(center));
                        var hits = Physics.RaycastAll(ray, 100000f, cam.cullingMask).OrderBy(h => h.distance).Take(3).ToList();
                        if (hits.Count == 0) continue;
                        report.Add(cam.name + ": " + string.Join(" > ", hits.Select(h => h.collider.name).ToArray()));
                        if (hits[0].collider == ours) VaultHitOk = true;
                    }
                VaultHit = report.Count == 0 ? "no UI camera hit anything" : string.Join("; ", report.ToArray());
                Log("vault: hit test at its centre " + (VaultHitOk ? "reaches the vault" : "BLOCKED") + " (" + VaultHit + ")");
            }
            catch (Exception error) { Log("vault: hit test failed: " + error.GetBaseException().Message); }
        }

        private string CardName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "-";
            try { var c = plugin.Runs.Pool.Get(id); if (c != null) return c.Name; } catch (Exception) { }
            try { var c = plugin.Catalog.Card(id); if (c != null && !string.IsNullOrEmpty(c.Name)) return c.Name; } catch (Exception) { }
            return id;
        }

        /// <summary>Read-only run details in the client's own AlertPopup. Never starts a match, retires or changes rewards.</summary>
        internal void OpenRunDetails(string trigger)
        {
            var run = plugin.Runs.Current;
            if (run == null) return;
            var dialogs = DialogManager.Get();
            if (dialogs == null) return;
            if (dialogs.ShowingDialog()) { Log("vault: run details already open"); return; }
            if (run.IsOver) { ShowRunSummary(trigger); return; }
            var text = new System.Text.StringBuilder();
            text.Append("Wins: " + run.Wins + " / " + plugin.Rules.MaxWins + "      Lives: " + Math.Max(0, plugin.Rules.MaxLosses - run.Losses) + " / " + plugin.Rules.MaxLosses + "\n");
            text.Append("Hero: " + run.HeroName + "  (health " + run.MaxHealth + ")\n");
            text.Append("Hero Power: " + CardName(run.HeroPowerId) + "\n");
            text.Append("Signature Treasure: " + CardName(run.SignatureTreasureId) + "\n");
            text.Append("Passive Treasures: " + (run.PassiveTreasures.Count == 0 ? "none yet" : string.Join(", ", run.PassiveTreasures.Select(CardName).ToArray())) + "\n");
            if (run.ActiveTreasures.Count > 0) text.Append("Treasures in deck: " + string.Join(", ", run.ActiveTreasures.Select(CardName).ToArray()) + "\n");
            text.Append("Deck: " + (run.Deck.Count + (run.SignatureTreasureId == null ? 0 : 1) + run.ActiveTreasures.Count) + " cards ("
                + run.Deck.Count + " + Signature Treasure" + (run.ActiveTreasures.Count > 0 ? " + " + run.ActiveTreasures.Count + " treasures" : "") + ")\n");
            // 0.29: run status and SoloStone progression (read from the profile, never estimated)
            text.Append("Status: " + (run.Phase == RunPhase.Reward ? "reward to choose" : run.Phase == RunPhase.Ready ? "ready for match " + (run.MatchNumber + 1) : run.Phase)
                + (run.DebugTainted != null ? "  (Debug Mode run: no permanent rewards)" : "") + "\n");
            text.Append(DuelsProgression.Preview(run, plugin.Rules.MaxWins) + "\n");   // 0.29.3 progressive reward preview
            int classXp = DuelsProgression.ClassXp(run.HeroClasses.FirstOrDefault());
            if (classXp >= 0) text.Append("Class XP (" + run.HeroClasses.FirstOrDefault() + "): " + classXp + "\n");
            if (DuelsProgression.LastSummary.Length > 0) text.Append(DuelsProgression.LastSummary + "\n");
            if (run.NextOpponent != null)
                text.Append("Next opponent: " + (run.NextOpponent.Name ?? CardName(run.NextOpponent.HeroCardId)) + " (" + run.NextOpponent.Class + ", health " + run.NextOpponent.Health
                    + (run.NextOpponent.VirtualPlayerId != null ? ", " + (run.NextOpponent.HeroName ?? CardName(run.NextOpponent.HeroCardId)) + ", virtual run " + run.NextOpponent.SimWins + "-" + run.NextOpponent.SimLosses : "") + ")");
            var info = new AlertPopup.PopupInfo();
            info.m_headerText = "Duels Run";
            info.m_text = text.ToString();
            info.m_responseDisplay = AlertPopup.ResponseDisplay.OK;
            info.m_showAlertIcon = false;
            info.m_responseCallback = (response, data) => Log("vault: run details closed");
            dialogs.ShowPopup(info);
            Log("vault: run details opened (" + trigger + ")");
        }

        // ---- end of run ------------------------------------------------------------------------------------------------

        /// <summary>Title plate of the end-of-run view.</summary>
        internal static string EndTitle(DuelsRunState run) { return RunSummary.Title(run, plugin.Rules.MaxWins); }

        /// <summary>The original end-of-run text (client strings, see RunSummary).</summary>
        internal static void EndOfRunText(DuelsRunState run, int maxWins, int maxLosses, out string header, out string body)
        {
            RunSummary.EndOfRunText(run, maxWins, maxLosses, key => GameStrings.Get(key), out header, out body);
        }

        private void MaybeShowEndOfRun(float now)
        {
            var run = plugin.Runs.Current;
            if (run == null || !run.IsOver || endShownFor == run.RunId || !lobbyShown || !lobbyLaidOut) return;
            if (endPanelAt == 0) { endPanelAt = now + 0.8f; return; }
            if (now < endPanelAt) return;
            var dialogs = DialogManager.Get();
            if (dialogs == null || dialogs.ShowingDialog()) return;
            endShownFor = run.RunId;
            string header, body;
            EndOfRunText(run, plugin.Rules.MaxWins, plugin.Rules.MaxLosses, out header, out body);
            body += "\n" + run.HeroName + "  |  " + CardName(run.HeroPowerId) + "  |  " + CardName(run.SignatureTreasureId)
                + "\nClick the vault for the full run summary.";
            if (sequence != null && sequence.RunId == run.RunId && sequence.Rewards.Count > 0)
                body += "\n(The chest rewards were a simulated offline presentation: nothing was added to your collection.)";
            EndOfRunShownText = header + " / " + body.Replace("\n", " / ");
            var info = new AlertPopup.PopupInfo();
            info.m_headerText = header;
            info.m_text = body;
            info.m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL;
            info.m_confirmText = "New Run";
            info.m_cancelText = "Back to Duels";
            info.m_showAlertIcon = false;
            info.m_keyboardEscIsCancel = true;
            info.m_responseCallback = (response, data) => OnEndOfRunResponse(response);
            dialogs.ShowPopup(info);
            Log("end-of-run panel shown: " + EndOfRunShownText);
            Trace("end-of-run panel (" + run.EndKind + " " + run.Wins + "-" + run.Losses + ")");
        }

        private void OnEndOfRunResponse(AlertPopup.Response response)
        {
            var run = plugin.Runs.Current;
            if (run == null || !run.IsOver) return;
            if (sequence != null && sequence.RunId == run.RunId && sequence.Complete(EndSequence.Results)) SaveSequence("results answered");
            if (response == AlertPopup.Response.CONFIRM)
            {
                Log("end-of-run: New Run");
                pendingNewRun = true;
                plugin.Match.NavigateHome();
            }
            else
            {
                Log("end-of-run: Back to Duels");
                pendingLobby = true;
            }
        }

        // ---- 0.6 end-of-run sequence -----------------------------------------------------------------------------------

        private void StartOrResumeSequence(DuelsRunState run)
        {
            if (run == null || !run.IsOver) { sequence = null; return; }
            var saved = plugin.Runs.Store.LoadSequence();
            if (saved != null && saved.RunId == run.RunId) sequence = saved;
            else { sequence = EndSequence.For(run, plugin.Rules.MaxWins); SaveSequence("started"); }
            stepStarted = null; chestDisplay = null; chestsDone = false; animationExits.Clear();
            Log("end-of-run sequence " + (saved != null && saved.RunId == run.RunId ? "resumed" : "started") + " for " + run.RunId + ": "
                + string.Join(" > ", sequence.Steps.ToArray()) + " (now " + sequence.Step + "; simulated chests "
                + string.Join(", ", sequence.Rewards.Select(r => r.Kind + " " + r.Amount).ToArray()) + ")");
        }

        private bool StepNotPassed(string step)
        {
            return sequence != null && sequence.Steps.IndexOf(sequence.Step) <= sequence.Steps.IndexOf(step);
        }

        internal bool SequenceBlocksBack()
        {
            var run = plugin.Runs.Current;
            return sequence != null && run != null && run.IsOver && sequence.RunId == run.RunId && !sequence.IsDone && sequence.Step != EndSequence.Results;
        }

        private void SaveSequence(string why)
        {
            try { plugin.Runs.Store.SaveSequence(sequence); } catch (Exception error) { Log("end-of-run sequence not saved: " + error.GetBaseException().Message); }
            Trace("end-of-run sequence: " + why + " -> " + sequence.Step);
        }

        private void Advance(string step, string skippedBecause)
        {
            bool moved = skippedBecause == null ? sequence.Complete(step) : sequence.Skip(step, skippedBecause);
            if (!moved) return;
            if (step == EndSequence.Life && lobbyModel != null) lobbyModel.RecentLoss = false;
            stepStarted = null;
            Log("end-of-run: " + step + (skippedBecause == null ? " done" : " skipped (" + skippedBecause + ")") + " -> " + sequence.Step);
            SaveSequence(step + (skippedBecause == null ? " done" : " skipped"));
        }

        private void ListenForAnimations()
        {
            if (animationListener != null) return;
            try
            {
                animationListener = name => { if (name != null) { animationExits.Add(name); Log("animation finished: " + name); } };
                GameUtils.OnAnimationExitEvent.AddListener(animationListener);
            }
            catch (Exception error) { Log("animation listener: " + error.GetBaseException().Message); }
        }

        private void StopListening()
        {
            if (animationListener == null) return;
            try { GameUtils.OnAnimationExitEvent.RemoveListener(animationListener); } catch (Exception) { }
            animationListener = null;
        }

        private void DriveEndSequence(float now)
        {
            var run = plugin.Runs.Current;
            if (run == null || !run.IsOver) return;
            if (sequence == null || sequence.RunId != run.RunId) StartOrResumeSequence(run);
            if (sequence.IsDone || sequence.Step == EndSequence.Results) { StopListening(); MaybeShowEndOfRun(now); return; }
            if (!lobbyShown || !lobbyLaidOut) return;
            string step = sequence.Step;
            if (stepStarted != step)
            {
                stepStarted = step;
                stepTimeout = now;
                animationExits.Clear();
                try { BeginStep(step, run, now); }
                catch (Exception error) { Advance(step, "could not start: " + error.GetBaseException().Message); }
                return;
            }
            switch (step)
            {
                case EndSequence.Overview:
                    if (now >= stepTimeout) Advance(step, null);
                    break;
                case EndSequence.Vault:
                    if (vaultEntranceAnimator == null) Advance(step, "the Casual vault entrance was unavailable");
                    else
                    {
                        var state = vaultEntranceAnimator.GetCurrentAnimatorStateInfo(0);
                        if (state.fullPathHash == VaultEntranceState && state.normalizedTime >= 1f) Advance(step, null);
                        else if (now >= stepTimeout) Advance(step, "the Casual vault entrance did not complete");
                    }
                    break;
                case EndSequence.Life:
                    if (animationExits.Any(a => a.IndexOf("heart", StringComparison.OrdinalIgnoreCase) >= 0 || a.IndexOf("life", StringComparison.OrdinalIgnoreCase) >= 0
                        || a.IndexOf("break", StringComparison.OrdinalIgnoreCase) >= 0)) Advance(step, null);
                    else if (now >= stepTimeout) Advance(step, null);      // heart break has no known completion event: fixed hold
                    break;
                case EndSequence.Chests:
                    if (chestsDone) Advance(step, null);
                    else if (chestDisplay == null && now >= stepTimeout) Advance(step, "the reward chests did not load within 20 s");
                    else if (chestDisplay != null && !chestDisplay) Advance(step, "the reward chests closed without their Done callback");
                    break;
            }
        }

        private void BeginStep(string step, DuelsRunState run, float now)
        {
            Log("end-of-run: " + step + " starts");
            switch (step)
            {
                case EndSequence.Overview:
                    stepTimeout = now + 1.5f;                     // the run overview first, as in the reference
                    break;
                case EndSequence.Vault:
                    // The same entrance already playing on this view reveals the final count.
                    stepTimeout = now + 9f;                       // watchdog for a missing completion
                    break;
                case EndSequence.Life:
                    ListenForAnimations();
                    lobbyModel.RecentLoss = true;
                    lobbyModel.Losses = run.Losses;
                    livesWidget.TriggerEvent("heart_break", default(Hearthstone.UI.TriggerEventParameters));
                    stepTimeout = now + 4f;
                    break;
                case EndSequence.Chests:
                    stepTimeout = now + 20f;
                    ShowChests();
                    break;
            }
        }

        private const string RewardBoxesPrefab = SoloStoneMods.Duels.LocalClientBindings.NativeDuelsUI_RewardBoxesPrefab;

        /// <summary>The client's own reward chests (RewardBoxes prefab: drop-in, opening, effects and sounds), loaded through
        /// SoloStone's asset helper. The contents are SIMULATED (EndSequence.Rewards): this instance is not SoloStone's, so
        /// its reward settlement never sees it, and nothing is granted.</summary>
        private void ShowChests()
        {
            var rewards = ChestRewards();
            if (rewards.Count == 0) { Advance(EndSequence.Chests, "no displayable chest contents"); return; }
            var load = plugin.SoloStone.GetType("NativeRewardUI", true).GetMethod("LoadRaw", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (load == null) { Advance(EndSequence.Chests, "SoloStone asset helper NativeRewardUI.LoadRaw not found"); return; }
            string runId = sequence.RunId;
            Action<GameObject> loaded = raw =>
            {
                try
                {
                    if (sequence == null || sequence.RunId != runId || sequence.Step != EndSequence.Chests) return;
                    if (raw == null) { Advance(EndSequence.Chests, "chest prefab did not load"); return; }
                    var instance = UnityEngine.Object.Instantiate(raw);
                    var boxes = instance == null ? null : instance.GetComponent<RewardBoxesDisplay>();
                    if (boxes == null) { if (instance != null) UnityEngine.Object.Destroy(instance); Advance(EndSequence.Chests, "chest prefab has no RewardBoxesDisplay"); return; }
                    boxes.SetRewards(rewards, null);
                    try
                    {
                        var setLayer = boxes.GetType().GetMethod("SetLayer");
                        setLayer.Invoke(boxes, new[] { Enum.ToObject(setLayer.GetParameters()[0].ParameterType, 19) });
                    }
                    catch (Exception error) { Log("chests: layer: " + error.GetBaseException().Message); }
                    boxes.UseDarkeningClickCatcher(true);
                    boxes.RegisterDoneCallback(() => { chestsDone = true; Log("chests: Done pressed"); });
                    chestDisplay = boxes;
                    boxes.AnimateRewards();
                    Log("chests: " + rewards.Count + " chests dropping in (simulated offline rewards)");
                }
                catch (Exception error) { Advance(EndSequence.Chests, "chests failed: " + error.GetBaseException().Message); }
            };
            load.Invoke(null, new object[] { RewardBoxesPrefab, loaded });
        }

        private List<RewardData> ChestRewards()
        {
            var list = new List<RewardData>();
            int pack = NewestBooster();
            const string note = "Simulated offline reward";
            foreach (var r in sequence.Rewards)
            {
                if (r.Kind == "Gold") list.Add(new GoldRewardData(r.Amount, null, null, note));
                else if (r.Kind == "Dust") list.Add(new ArcaneDustRewardData(r.Amount, null, note));
                else if (r.Kind == "Pack" && pack > 0) list.Add(new BoosterPackRewardData(pack, r.Amount, null, note));
                else list.Add(new GoldRewardData(50, null, null, note));
            }
            return list;
        }

        /// <summary>A booster that has a chest (Arena) actor: the newest such record, as a stand-in pack picture.</summary>
        private static int NewestBooster()
        {
            try
            {
                return GameDbf.Booster.GetRecords().Where(b => b != null && !string.IsNullOrEmpty(b.ArenaPrefab)).Select(b => b.ID).DefaultIfEmpty(0).Max();
            }
            catch (Exception) { return 0; }
        }

        /// <summary>The secondary panel: everything about the finished run (opened from the vault on the end-of-run view).</summary>
        private void ShowRunSummary(string trigger)
        {
            var run = plugin.Runs.Current;
            var text = new System.Text.StringBuilder();
            string kind = run.EndKindOrDerived(plugin.Rules.MaxWins);
            text.Append("Result: " + (kind == RunEndKind.Retired ? "retired" : kind == RunEndKind.MaxWins ? plugin.Rules.MaxWins + " wins" : plugin.Rules.MaxLosses + " losses")
                + "      Record: " + run.Wins + "-" + run.Losses + "\n");
            text.Append("Hero: " + run.HeroName + "      Hero Power: " + CardName(run.HeroPowerId) + "\n");
            text.Append("Signature Treasure: " + CardName(run.SignatureTreasureId) + "\n");
            text.Append("Passive Treasures: " + (run.PassiveTreasures.Count == 0 ? "none" : string.Join(", ", run.PassiveTreasures.Select(CardName).ToArray())) + "\n");
            if (run.ActiveTreasures.Count > 0) text.Append("Active Treasures: " + string.Join(", ", run.ActiveTreasures.Select(CardName).ToArray()) + "\n");
            var deck = run.Deck.Select(CardName).GroupBy(n => n).Select(g => g.Count() > 1 ? g.Key + " x" + g.Count() : g.Key).ToArray();
            text.Append("Final deck (" + (run.Deck.Count + 1 + run.ActiveTreasures.Count) + "): " + string.Join(", ", deck));
            var rewardLine = DuelsProgression.RewardLine(run);   // 0.29: the chest's real transaction
            if (rewardLine != null) text.Append("\n" + rewardLine);
            var info = new AlertPopup.PopupInfo();
            info.m_headerText = "Duels Run Summary";
            info.m_text = text.ToString();
            info.m_responseDisplay = AlertPopup.ResponseDisplay.OK;
            info.m_showAlertIcon = false;
            info.m_responseCallback = (response, data) => { Log("run summary closed"); endShownFor = null; endPanelAt = 0; };
            dialogs().ShowPopup(info);
            Log("run summary opened (" + trigger + ")");
        }

        private static DialogManager dialogs() { return DialogManager.Get(); }

        private static readonly HashSet<string> dumped = new HashSet<string>();

        /// <summary>Investigation: is this original Duels widget interactive? Lists its clickable parts (Clickable,
        /// PegUIElement, colliders) and visual-state controllers with their state names, once per widget per session.</summary>
        private static void DumpInteraction(string name, GameObject root)
        {
            if (!dumped.Add(name)) return;
            try
            {
                var lines = new List<string>();
                foreach (var c in root.GetComponentsInChildren<Component>(true))
                {
                    if (c == null) continue;
                    string type = c.GetType().Name;
                    if (!(type.Contains("Clickable") || type.Contains("PegUI") || type.Contains("Collider") || type.Contains("VisualController")
                        || type.Contains("Button") || type.Contains("PlayMaker"))) continue;
                    string extra = "";
                    if (type.Contains("VisualController"))
                    {
                        var states = new List<string>();
                        foreach (var f in c.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                        {
                            var list = f.GetValue(c) as IEnumerable;
                            if (list == null || f.FieldType == typeof(string)) continue;
                            foreach (var item in list)
                            {
                                if (item == null) continue;
                                var nameField = item.GetType().GetField("Name") ?? item.GetType().GetField("m_Name");
                                var nameProp = item.GetType().GetProperty("Name");
                                object n = nameField != null ? nameField.GetValue(item) : nameProp != null ? nameProp.GetValue(item, null) : null;
                                if (n is string) states.Add((string)n);
                            }
                        }
                        extra = " states [" + string.Join(", ", states.Distinct().Take(40).ToArray()) + "]";
                    }
                    lines.Add(type + " on " + c.gameObject.name + (c.gameObject.activeInHierarchy ? "" : " (inactive)") + extra);
                }
                Log("interaction dump " + name + ": " + (lines.Count == 0 ? "no clickable or stateful parts" : string.Join(" ; ", lines.ToArray())));
            }
            catch (Exception error) { Log("interaction dump " + name + ": " + error.GetBaseException().Message); }
        }

        private static Hearthstone.UI.WidgetInstance Spawn(string prefab, GameObject parent, Hearthstone.DataModels.PVPDRLobbyDataModel model, string stateEvent)
        {
            var widget = Hearthstone.UI.WidgetInstance.Create(prefab, true, default(Hearthstone.UI.WidgetInstance.LoadingPolicy));
            widget.transform.SetParent(parent.transform, false);
            widget.Hide();
            widget.BindDataModel(model, true);
            widget.RegisterReadyListenerDoOnce(_ =>
            {
                try
                {
                    if (stateEvent != null) widget.TriggerEvent(stateEvent, default(Hearthstone.UI.TriggerEventParameters));
                    Log("lobby widget " + prefab.Split('.')[0] + " ready (" + widget.GetComponentsInChildren<Renderer>(true).Length + " renderers)");
                    DumpInteraction(prefab.Split('.')[0], widget.gameObject);
                }
                catch (Exception error) { Log("lobby widget bind: " + error.GetBaseException().Message); }
            }, null, true);
            widget.gameObject.SetActive(true);
            return widget;
        }
        private int lastLoading = -1;

        /// <summary>The play mat shows its choices only after the shared AssetLoadingHelper reaches zero and the subscene
        /// transition completes; until then the Adventure scene blocks input. Logs both, and completes a counter that has
        /// not moved for 12 s (an asset the offline client never delivers) so the screen does not stay frozen.</summary>
        private void WatchPlayMat(float now)
        {
            if (now - lastWatch < 2f) return;
            lastWatch = now;
            try
            {
                var display = UnityEngine.Object.FindObjectOfType<AdventureDungeonCrawlDisplay>();
                var helper = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_assetLoadingHelper").GetValue(display);
                int loading = helper == null ? -1 : (int)AccessTools.Field(helper.GetType(), "m_AssetsLoading").GetValue(helper);
                bool displayDone = (bool)AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_subsceneTransitionComplete").GetValue(display);
                var mat = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat").GetValue(display);
                bool matDone = mat != null && (bool)AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_subsceneTransitionComplete").GetValue(mat);
                if (loading != lastLoading || !displayDone || !matDone)
                    Log("play mat: assets loading " + loading + ", transition done display=" + displayDone + " mat=" + matDone
                        + ", mission " + (int)AdventureConfig.Get().GetMission());
                if (mat != null && now - stageSince > 6f && now - lastSatchelLog > 10f)
                {
                    lastSatchelLog = now;
                    var widget = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_treasureSatchelWidget").GetValue(mat) as Hearthstone.UI.Widget;
                    var options = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_treasureSatchelOptions").GetValue(mat) as IList;
                    var parts = new List<string>();
                    var readyOptions = new List<Component>();
                    int noCardVisuals = 0;
                    if (options != null)
                        foreach (var o in options)
                        {
                            var c = o as Component;
                            var ready = c == null ? null : AccessTools.Property(c.GetType(), "IsReady");
                            bool isReady = ready != null && (bool)ready.GetValue(c, null);
                            string extra = "";
                            if (c != null && isReady)
                            {
                                var actor = AccessTools.Field(c.GetType(), "m_cardActor").GetValue(c) as Component;
                                var model = AccessTools.Field(typeof(AdventureOptionWidget), "m_dataModel").GetValue(c);
                                long dbid = (long)AccessTools.Field(typeof(AdventureOptionWidget), "m_databaseId").GetValue(c);
                                int shown = actor == null ? 0 : actor.GetComponentsInChildren<Renderer>(false).Count(r => r.enabled);
                                extra = " card=" + dbid + " actor=" + (actor == null ? "none" : actor.name + " renderers=" + shown)
                                    + " locked=" + (model == null ? "?" : AccessTools.Property(model.GetType(), "Locked").GetValue(model, null));
                                if (actor == null || shown == 0) noCardVisuals++;
                            }
                            parts.Add(c == null ? "null" : c.name + (c.gameObject.activeInHierarchy ? " on" : " off")
                                + (ready == null ? "" : " ready=" + isReady) + extra);
                            if (isReady && !introTried && now - stageSince > 20f) readyOptions.Add(c);
                        }
                    Log("satchel: widget " + (widget == null ? "null" : "ready=" + widget.IsReady + " changing=" + widget.IsChangingStates
                        + " active=" + widget.gameObject.activeInHierarchy) + ", options " + (options == null ? "null" : options.Count + " [" + string.Join(", ", parts.ToArray()) + "]")
                        + ", state " + AccessTools.Method(typeof(AdventureDungeonCrawlPlayMat), "GetPlayMatState").Invoke(mat, null));
                    if (readyOptions.Count > 0 && noCardVisuals > 0 && !introTried)
                    {
                        introTried = true;
                        Log("satchel: " + noCardVisuals + " ready option(s) show no card; playing their intro once");
                        foreach (var o in readyOptions)
                            try { AccessTools.Method(o.GetType(), "PlayIntro").Invoke(o, null); }
                            catch (Exception error) { Log("intro failed: " + error.GetBaseException().Message); }
                    }
                }
                if (loading != lastLoading) { lastLoading = loading; stuckSince = now; }
                if (loading > 0 && now - stuckSince > 12f && now - stageSince > 12f)
                {
                    Log("play mat: " + loading + " asset load(s) never finished offline; completing them so the screen can continue");
                    var done = AccessTools.Method(helper.GetType(), "AssetLoadCompleted");
                    for (int i = 0; i < loading; i++) done.Invoke(helper, null);
                    stuckSince = now;
                }
            }
            catch (Exception error) { Log("play mat watch: " + error.GetBaseException().Message); }
        }

        private static bool IsDuelsKey(GameSaveKeyId key) { return (int)key == ServerKey || (int)key == ClientKey; }

        /// <summary>0.29 reroll: the card's dbf id (as the game-save data holds it).</summary>
        internal static long DbfOf(string cardId) { return Dbf(cardId); }

        /// <summary>0.29 reroll: refill the cached game-save data from the run (the new treasure choices).</summary>
        internal void RefreshSaveData() { Populate(); }

        /// <summary>0.29 reroll fallback: reload the play mat from the saved run on the next tick.</summary>
        internal void ReloadPlayMat() { reloadAt = Time.realtimeSinceStartup; reloadOnlyIfStuck = false; }

        private static long Dbf(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return 0;
            try { return GameUtils.TranslateCardIdToDbId(cardId, false); } catch { return 0; }
        }

        private static string CardFromDbf(long dbId)
        {
            try { return GameUtils.TranslateDbIdToCardId((int)dbId, false); } catch { return null; }
        }

        private static void SetDeckVersions(ref List<CardWithPremiumStatus> __0)
        {
            if (!active || __0 == null || __0.Count == 0 || plugin.Runs == null) return;
            var run = plugin.Runs.Current;
            if (run == null) return;
            var ids = __0.Select(card => CardFromDbf(card.cardId)).ToList();
            var versions = plugin.Match.ResolvePremiums(run, ids);
            __0 = __0.Select((card, i) => versions[i] == 0 ? card
                : new CardWithPremiumStatus(card.cardId, (TAG_PREMIUM)versions[i], 0)).ToList();
        }

        private static long ClassTag(DuelsRunState run)
        {
            if (run.HeroClasses == null || run.HeroClasses.Count == 0) return 0;
            try { return (long)(int)Enum.Parse(typeof(TAG_CLASS), run.HeroClasses[0], true); } catch { return 0; }
        }

        /// <summary>Rebuilds both Duels keys in the client's local game-save cache from the current run.</summary>
        internal void Populate()
        {
            if (populating) return;
            populating = true;
            try
            {
                var manager = GameSaveDataManager.Get();
                foreach (var key in new[] { (GameSaveKeyId)ServerKey, (GameSaveKeyId)ClientKey })
                {
                    manager.ClearLocalData(key);
                    ensureKey.Invoke(null, new object[] { key });
                }
                // 0.25: the next opponent may still be simulated in the background; the play mat needs it (hero portrait)
                if (plugin.Runs.OpponentPending) { plugin.Runs.WaitForOpponent(); foreach (var line in plugin.Runs.Log) DuelsPlugin.Log(line); plugin.Runs.Log.Clear(); }
                var run = plugin.Runs.Current;
                var values = Values(run);
                foreach (var pair in values)
                    foreach (var key in new[] { (GameSaveKeyId)ServerKey, (GameSaveKeyId)ClientKey })
                        saveLocal.Invoke(manager, new object[] { new GameSaveDataManager.SubkeySaveRequest(key, (GameSaveKeySubkeyId)pair.Key, pair.Value) });
                Log("save data: " + string.Join(" ", values.Select(p => p.Key + "=" + (p.Value.Length == 1 ? p.Value[0].ToString() : "[" + p.Value.Length + "]")).ToArray()));
            }
            finally { populating = false; }
        }

        internal static SortedDictionary<int, long[]> Values(DuelsRunState run)
        {
            var v = new SortedDictionary<int, long[]>();
            bool deckLocked = run != null && (run.Phase == RunPhase.Ready || run.Phase == RunPhase.InMatch || run.Phase == RunPhase.Reward || run.IsOver);
            v[81] = new[] { deckLocked ? 1L : 0L };     // run active
            v[662] = new[] { 0L };                       // retired
            if (run == null) return v;
            if (!string.IsNullOrEmpty(run.HeroCardId))
            {
                long hero = Dbf(run.HeroCardId), cls = ClassTag(run);
                v[817] = new[] { hero }; v[818] = new[] { hero };
                v[239] = new[] { cls }; v[15] = new[] { cls };
            }
            if (!string.IsNullOrEmpty(run.HeroPowerId)) { long p = Dbf(run.HeroPowerId); v[236] = new[] { p }; v[376] = new[] { p }; }
            if (!string.IsNullOrEmpty(run.SignatureTreasureId)) v[443] = new[] { Dbf(run.SignatureTreasureId) };
            if (!deckLocked && run.Phase != RunPhase.Complete) return v;
            var deck = new List<long>(run.Deck.Select(Dbf));
            if (!string.IsNullOrEmpty(run.SignatureTreasureId)) deck.Add(Dbf(run.SignatureTreasureId));
            deck.AddRange(run.ActiveTreasures.Select(Dbf));
            // The original Duels deck tray listed the Passive Treasures at the top of the deck list (reference frames
            // A-10126, A-0706: "Invigorating Light", "Mummy Magic" above the cards; card count includes them).
            deck.InsertRange(0, run.PassiveTreasures.Select(Dbf));
            v[14] = deck.Where(d => d > 0).ToArray();
            v[13] = run.Matches.Where(m => m.Result == "WON").Select(m => Dbf(m.OpponentHero)).ToArray();
            v[130] = new[] { (long)run.MaxHealth };
            if (run.NextOpponent != null)
            {
                v[19] = new[] { Dbf(run.NextOpponent.HeroCardId) };
                v[123] = new[] { (long)run.NextOpponent.Health };
            }
            var lost = run.Matches.LastOrDefault(m => m.Result == "LOST" || m.Result == "TIED" || m.Result == "CONCEDED");
            v[100] = new[] { lost == null ? 0L : Dbf(lost.OpponentHero) };
            if (run.Phase == RunPhase.Reward && run.PendingOffers.Count > 0)
            {
                var offer = run.PendingOffers[0];
                if (offer.Kind == "Bucket")
                {
                    // The loot screen reads option[0] as the bucket-name card (AdventureDungeonCrawlRewardOption.SetRewardData:
                    // index 0 = title, 0 = no title) and adds options[1..] to the deck tray: label first, then the 3 cards.
                    for (int i = 0; i < 3; i++)
                    {
                        if (i >= offer.Buckets.Count) { v[23 + i] = new long[0]; continue; }
                        var bucket = offer.Buckets[i];
                        var list = new List<long> { string.IsNullOrEmpty(bucket.LabelCardId) ? 0L : Dbf(bucket.LabelCardId) };
                        list.AddRange(bucket.Cards.Select(Dbf));
                        v[23 + i] = list.ToArray();
                    }
                    v[101] = new[] { 0L };
                }
                else
                {
                    v[26] = offer.Treasures.Select(Dbf).ToArray();
                    v[102] = new[] { 0L };
                }
            }
            return v;
        }

        /// <summary>Applies the screen's saves for Duels keys locally and mirrors the choices into the run.</summary>
        private void Apply(List<GameSaveDataManager.SubkeySaveRequest> requests)
        {
            var manager = GameSaveDataManager.Get();
            foreach (var r in requests)
            {
                ensureKey.Invoke(null, new object[] { r.Key });
                saveLocal.Invoke(manager, new object[] { r });
            }
            var bySubkey = requests.Where(r => r.Long_Values != null && r.Long_Values.Length > 0)
                .GroupBy(r => (int)r.Subkey).ToDictionary(g => g.Key, g => g.Last().Long_Values[0]);
            Log("saved by screen: " + string.Join(" ", bySubkey.Select(p => p.Key + "=" + p.Value).ToArray()));
            var run = plugin.Runs.Current;
            if (run == null) return;
            try
            {
                if (run.Phase == RunPhase.HeroSelect && (bySubkey.ContainsKey(239) || bySubkey.ContainsKey(818)))
                {
                    long heroDbf = bySubkey.ContainsKey(818) ? bySubkey[818] : SelectedHeroDbf();
                    var hero = plugin.Runs.PlayableHeroes().FirstOrDefault(h => Dbf(h.HeroCardId) == heroDbf);
                    if (hero == null) { Log("hero dbf " + heroDbf + " is not a playable Duels hero; ignored"); }
                    else { plugin.Runs.ChooseHero(hero.HeroCardId); Log("hero chosen: " + hero.Name); }
                }
                run = plugin.Runs.Current;
                if (run.Phase == RunPhase.PowerSelect && bySubkey.ContainsKey(236))
                {
                    string power = CardFromDbf(bySubkey[236]);
                    if (power != null && run.PowerOffer.Contains(power)) { plugin.Runs.ChoosePower(power); Log("Hero Power chosen: " + power); }
                }
                run = plugin.Runs.Current;
                if (run.Phase == RunPhase.TreasureSelect && bySubkey.ContainsKey(443))
                {
                    string treasure = CardFromDbf(bySubkey[443]);
                    if (treasure != null && run.TreasureOffer.Contains(treasure))
                    {
                        plugin.Runs.ChooseSignatureTreasure(treasure);
                        Log("Signature Treasure chosen: " + treasure + "; deck building next");
                        pendingDeck = true;
                        leaveAt = Time.realtimeSinceStartup + 1.5f;
                    }
                }
                run = plugin.Runs.Current;
                if (bySubkey.ContainsKey(662) && bySubkey[662] != 0)
                {
                    string origin = run.IsOver ? null : Retire.ConsumeRetiredSave(run.RunId);
                    if (origin == null)
                    {
                        // Back, a scene change, an idle screen or a programmatic popup answer: NOT a retirement.
                        Log("\"retired\" save from the play mat ignored (" + Retire.LastDecision + "); run " + run.RunId + " kept at " + run.Wins + "-" + run.Losses);
                        Trace("retired save ignored");
                        Populate();      // the local cache must not keep 662=1 either
                        return;
                    }
                    plugin.Runs.Abandon(origin);
                    Log("run retired on the play mat by the player (" + origin + ")");
                    foreach (var line in plugin.Runs.Log) DuelsPlugin.Log(line);
                    plugin.Runs.Log.Clear();
                    return;
                }
                var pendingOffer = run.Phase == RunPhase.Reward ? plugin.Runs.CurrentOffer : null;
                // 0.29: only the subkey of the offer on screen counts (101 loot, 102 treasure): a duplicate or late save never
                // picks from the next offer, and nothing is taken while a reroll replaces the choices.
                int choiceKey = pendingOffer != null && pendingOffer.Kind == "Bucket" ? 101 : 102;
                if (pendingOffer != null && (bySubkey.ContainsKey(101) || bySubkey.ContainsKey(102)) && !bySubkey.ContainsKey(choiceKey))
                    Log("reward save ignored: subkey " + (choiceKey == 101 ? 102 : 101) + " does not belong to the pending " + pendingOffer.Kind + " offer (duplicate or stale click)");
                else if (pendingOffer != null && bySubkey.ContainsKey(choiceKey) && bySubkey[choiceKey] > 0 && DuelsTreasureReroll.Busy)
                {
                    Log("reward choice ignored: the treasures are being rerolled");
                    Populate();
                }
                else if (pendingOffer != null && bySubkey.ContainsKey(choiceKey))
                {
                    long index = bySubkey[choiceKey];
                    string stale = null;
                    if (index > 0 && !plugin.Runs.ChooseReward((int)index - 1, pendingOffer.Kind, pendingOffer.Round, out stale)) Log("reward choice ignored: " + stale);
                    else if (index > 0)
                    {
                        foreach (var line in plugin.Runs.Log) DuelsPlugin.Log(line);
                        plugin.Runs.Log.Clear();
                        // Right after this save the client itself re-reads the cached game-save data
                        // (OnRewardOptionSelected -> PlayRewardOptionSelected + SetPlayMatStateFromGameSaveDataWhenReady) and
                        // shows the next offer or the run screen. So the cache must hold the NEXT state now. 0.3 refilled it
                        // 3 s later with a scene reload; the client had already read "treasure chosen, no loot" and the
                        // play mat stayed in TRANSITIONING_FROM_PREV_STATE (AutoTest 2026-11-13 13:40).
                        Populate();
                        var next = plugin.Runs.CurrentOffer;
                        Trace("reward taken -> " + (next == null ? "run screen" : next.Kind + " offer") + " (client continues from the refreshed save data)");
                        // Fallback only: if the play mat is still between states after 12 s, reload it.
                        reloadAt = Time.realtimeSinceStartup + 12f;
                        reloadOnlyIfStuck = true;
                    }
                }
            }
            catch (Exception error) { DuelsPlugin.Warn("native: mirroring a choice failed: " + error.GetBaseException().Message); }
        }

        private static long SelectedHeroDbf()
        {
            try
            {
                var p = AccessTools.Property(typeof(AdventureConfig), "SelectedHeroCardDbId");
                return p == null ? 0 : Convert.ToInt64(p.GetValue(AdventureConfig.Get(), null));
            }
            catch { return 0; }
        }

        // ---- patches: game save ----------------------------------------------------------------------------------------

        private static bool RequestOne(GameSaveKeyId __0, GameSaveDataManager.OnRequestDataResponseDelegate __1)
        {
            if (!active || !IsDuelsKey(__0)) return true;
            self.Populate();
            Log("request " + (int)__0 + " answered locally");
            if (__1 != null) __1(true);
            return false;
        }

        private static bool RequestMany(List<GameSaveKeyId> __0, GameSaveDataManager.OnRequestDataResponseDelegate __1)
        {
            if (!active || __0 == null || __0.Count == 0 || !__0.All(IsDuelsKey)) return true;
            self.Populate();
            Log("request " + string.Join(",", __0.Select(k => ((int)k).ToString()).ToArray()) + " answered locally");
            if (__1 != null) __1(true);
            return false;
        }

        private static bool SaveOne(GameSaveDataManager.SubkeySaveRequest __0, GameSaveDataManager.OnSaveDataResponseDelegate __1, ref bool __result)
        {
            if (!active || __0 == null || !IsDuelsKey(__0.Key)) return true;
            self.Apply(new List<GameSaveDataManager.SubkeySaveRequest> { __0 });
            __result = true;
            if (__1 != null) __1(true);
            return false;
        }

        private static bool SaveMany(List<GameSaveDataManager.SubkeySaveRequest> __0, GameSaveDataManager.OnSaveDataResponseDelegate __1, ref bool __result)
        {
            if (!active || __0 == null || __0.Count == 0 || !__0.All(r => r != null && IsDuelsKey(r.Key))) return true;
            self.Apply(__0);
            __result = true;
            if (__1 != null) __1(true);
            return false;
        }

        private static void Cleared(GameSaveKeyId __0)
        {
            if (active && !populating && IsDuelsKey(__0)) self.Populate();
        }

        // Prefixes on SoloStone's prefixes: "true" lets the chain continue; the Duels prefix above already skips the original.
        private static bool SoloStoneRequestSkip(List<GameSaveKeyId> __0, ref bool __result)
        {
            if (!active || __0 == null || __0.Count == 0 || !__0.All(IsDuelsKey)) return true;
            __result = true;
            return false;
        }

        private static bool SoloStoneSaveSkip(List<GameSaveDataManager.SubkeySaveRequest> __0, ref bool __result)
        {
            if (!active || __0 == null || __0.Count == 0 || !__0.All(r => r != null && IsDuelsKey(r.Key))) return true;
            __result = true;
            return false;
        }

        // ---- patches: availability and content filters ------------------------------------------------------------------

        private static void DisplayDuels(AdventureDbId __0, ref bool __result)
        {
            if (active && (int)__0 == AdventureId) __result = true;
        }

        private static void OwnsDuelsWing(int __0, ref bool __result)
        {
            if (active && __0 == WingId) __result = true;
        }

        private static void DuelsWingActive(int __0, ref bool __result)
        {
            if (active && __0 == WingId) __result = true;
        }

        /// <summary>0.15: every playable hero (the run's roster; no random subset), as guest hero ids.</summary>
        private static HashSet<int> PlayableGuestHeroes()
        {
            var roster = new HashSet<string>(plugin.Runs.HeroRoster(), StringComparer.Ordinal);
            return new HashSet<int>(plugin.Runs.PlayableHeroes().Where(h => roster.Contains(h.HeroCardId)).Select(h => h.GuestHeroId));
        }

        // ---- 0.15: hero picker pages ------------------------------------------------------------------------------------
        // The tray makes one button per hero and needs a prefab layout for exactly that count (HeroPager). With a layout for
        // the whole roster there is one page; otherwise equal pages and a Previous/Next bar (DrawHeroPager).
        private static object pagerTray;
        internal static int HeroPage, HeroPageSize, HeroPageCount, HeroRosterCount;

        private static Func<int, bool> LayoutSupport(object tray)
        {
            try
            {
                if (tray == null) return null;
                var bones = AccessTools.Field(typeof(AbsDeckPickerTrayDisplay), "m_heroPickerButtonBonesByHeroCount").GetValue(tray) as IList;
                if (bones == null || bones.Count == 0) return null;
                return c => c >= 0 && c < bones.Count && bones[c] as UnityEngine.Object != null;
            }
            catch (Exception) { return null; }
        }

        private static void FilterHeroes(object __result)
        {
            var list = __result as IList;
            if (!active || list == null) return;
            try
            {
                var keep = PlayableGuestHeroes();
                int before = list.Count;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var record = list[i];
                    int id = (int)AccessTools.Property(record.GetType(), "GuestHeroId").GetValue(record, null);
                    if (!keep.Contains(id)) list.RemoveAt(i);
                }
                // pages: decided once per picker (tray instance), so the button count never changes while it is open
                var tray = GuestHeroPickerTrayDisplay.Get();
                if (tray != null && !ReferenceEquals(tray, pagerTray))
                {
                    pagerTray = tray;
                    HeroPage = 0;
                    var support = LayoutSupport(tray);
                    HeroPageSize = HeroPager.PageSize(list.Count, support);
                    Log("hero picker: " + list.Count + " playable heroes; layout for that count " + (support == null ? "unknown" : support(list.Count) ? "present" : "missing")
                        + " -> " + HeroPageSize + " per page");
                }
                if (HeroPageSize <= 0 || HeroPageSize > list.Count) HeroPageSize = list.Count;
                HeroRosterCount = list.Count;
                HeroPageCount = HeroPager.PageCount(list.Count, HeroPageSize);
                if (HeroPageCount > 1)
                {
                    var page = HeroPager.Page(list.Cast<object>().ToList(), HeroPageSize, HeroPage);
                    list.Clear();
                    foreach (var r in page) list.Add(r);
                }
                Log("hero picker: " + list.Count + " shown of " + HeroRosterCount + " playable (" + before + " Duels heroes in the client)"
                    + (HeroPageCount > 1 ? ", page " + (HeroPage + 1) + "/" + HeroPageCount : ""));
            }
            catch (Exception error) { DuelsPlugin.Warn("native hero filter: " + error.GetBaseException().Message); }
        }

        /// <summary>Shows another page in the open picker: the client refills its own buttons (InitHeroPickerButtons reads the
        /// filtered list again) and selects the first hero of the page with its own SelectHero (highlight, name, Hero Power,
        /// Play target).</summary>
        internal static void ShowHeroPage(int page)
        {
            var tray = GuestHeroPickerTrayDisplay.Get();
            if (tray == null || HeroPageCount <= 1) return;
            HeroPage = ((page % HeroPageCount) + HeroPageCount) % HeroPageCount;
            try
            {
                AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "DeselectLastSelectedHero").Invoke(tray, null);
                AccessTools.Method(typeof(GuestHeroPickerTrayDisplay), "InitHeroPickerButtons").Invoke(tray, null);
                var buttons = AccessTools.Field(typeof(AbsDeckPickerTrayDisplay), "m_heroButtons").GetValue(tray) as IList;
                var first = buttons != null && buttons.Count > 0 ? buttons[0] as HeroPickerButton : null;
                if (first != null) AccessTools.Method(typeof(GuestHeroPickerTrayDisplay), "SelectHero", new[] { typeof(HeroPickerButton), typeof(bool) }).Invoke(tray, new object[] { first, false });
                Log("hero picker: page " + (HeroPage + 1) + "/" + HeroPageCount);
            }
            catch (Exception error) { DuelsPlugin.Warn("hero picker page: " + error.GetBaseException().Message); }
        }

        private static GUIStyle pagerButton, pagerLabel;

        /// <summary>The Previous/Next bar of the hero picker (OnGUI), only when the roster needs more than one page.</summary>
        internal static void DrawHeroPager()
        {
            try
            {
                if (!active || HeroPageCount <= 1 || plugin == null || plugin.Runs == null) return;
                var run = plugin.Runs.Current;
                var tray = GuestHeroPickerTrayDisplay.Get();
                if (run == null || run.Phase != RunPhase.HeroSelect || tray == null || !tray.gameObject.activeInHierarchy) return;
                float s = Screen.height / 1080f;
                if (pagerButton == null || pagerButton.fontSize != (int)(22 * s))
                {
                    pagerButton = new GUIStyle(GUI.skin.button) { fontSize = (int)(22 * s), fontStyle = FontStyle.Bold };
                    pagerLabel = new GUIStyle(GUI.skin.box) { fontSize = (int)(20 * s), alignment = TextAnchor.MiddleCenter };
                }
                float bw = 190 * s, lw = 320 * s, h = 46 * s, gap = 10 * s;
                float x = (Screen.width - (bw * 2 + lw + gap * 2)) / 2f, y = 12 * s;
                int from = Math.Min(HeroPage * HeroPageSize, Math.Max(0, HeroRosterCount - HeroPageSize)) + 1;
                if (GUI.Button(new Rect(x, y, bw, h), new GUIContent("< Previous"), pagerButton)) ShowHeroPage(HeroPage - 1);
                GUI.Label(new Rect(x + bw + gap, y, lw, h), new GUIContent("Heroes " + from + "-" + (from + HeroPageSize - 1) + " of " + HeroRosterCount
                    + "  (page " + (HeroPage + 1) + "/" + HeroPageCount + ")"), pagerLabel);
                if (GUI.Button(new Rect(x + bw + lw + gap * 2, y, bw, h), new GUIContent("Next >"), pagerButton)) ShowHeroPage(HeroPage + 1);
            }
            catch (Exception) { }
        }

        private static void FilterCards(IList list, IEnumerable<string> allowed, string what)
        {
            if (list == null) return;
            var keep = new HashSet<long>(allowed.Where(plugin.Content.IsPlayable).Select(Dbf));
            int before = list.Count;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var record = list[i];
                long id = Convert.ToInt64(AccessTools.Property(record.GetType(), "CardId").GetValue(record, null));
                if (!keep.Contains(id)) list.RemoveAt(i);
            }
            Log(what + ": " + list.Count + " of " + before + " shown (implemented and tested only)");
            // An empty choice leaves the play mat waiting for options that never load (no input): fall back instead.
            if (list.Count == 0 && before > 0) self.Fail("no implemented " + what + " for this hero on the play mat");
        }

        /// <summary>The run's hero (the play mat may ask for treasures before the Hero Power, i.e. before the run has
        /// built its treasure offer; offers are always the hero's catalog entries that are implemented and tested).</summary>
        private static CatalogHero CurrentHero()
        {
            var run = plugin.Runs.Current;
            if (run == null || string.IsNullOrEmpty(run.HeroCardId)) return null;
            return plugin.Catalog.Hero(run.HeroCardId);
        }

        private static void FilterPowers(object[] __args)
        {
            if (!active || __args == null || __args.Length == 0) return;
            try { var hero = CurrentHero(); if (hero != null) { InsertReplacementPowers(__args[0] as IList, hero); FilterCards(__args[0] as IList, hero.Powers, "Hero Powers"); } }
            catch (Exception error) { DuelsPlugin.Warn("native power filter: " + error.GetBaseException().Message); }
        }

        /// <summary>
        /// 0.13: a SoloStone-custom Hero Power that takes an original one's slot (Willow: Forbidden Bargain on the client card
        /// EVIL Grasp instead of Soulcial Studies). The play mat only shows the client's own AdventureHeroPowerDbfRecords of
        /// the hero, so a COPY of the original's record (MemberwiseClone; the client's cached record is never changed) gets
        /// the custom card's dbId and goes in the original's place; the filter below then drops the original. The client
        /// saves the clicked option's card id (subkey 236), which maps back to the custom power.
        /// </summary>
        private static void ReplacePowers(object __result, int __1)
        {
            if (!active) return;
            try
            {
                var hero = CurrentHero();
                var list = __result as IList;
                InsertReplacementPowers(list, hero);
                if (list == null || hero == null) return;
                var shown = new List<string>();
                foreach (var r in list) shown.Add(CardFromDbf(Convert.ToInt64(RecordValue(r, "CardId") ?? 0)));
                // 0.35.1 diagnostics + safety net: the list must be the run hero's own Hero Powers
                Log("Hero Power list for hero dbf " + __1 + " (" + CardFromDbf(__1) + "), run hero " + hero.HeroCardId + ": [" + string.Join(", ", shown.ToArray()) + "]");
                if (HeroSelection.WrongHeroPowers(shown, hero.Powers))
                {
                    var own = OwnPowerRecords(hero);
                    DuelsPlugin.Warn("native: the client offered another hero's Hero Powers [" + string.Join(", ", shown.ToArray()) + "] for " + hero.HeroCardId
                        + "; replaced by its own " + own.Count + " record(s)");
                    if (own.Count > 0) { list.Clear(); foreach (var r in own) list.Add(r); }
                }
            }
            catch (Exception error) { DuelsPlugin.Warn("native power replacement: " + error.GetBaseException().Message); }
        }

        /// <summary>0.35.1: the client's own AdventureHeroPowerDbfRecords of this hero in the Duels adventure (by guest hero), sorted.</summary>
        private static List<object> OwnPowerRecords(CatalogHero hero)
        {
            var result = new List<object>();
            var adventure = (int)AdventureConfig.Get().GetSelectedAdventure();
            var dbfs = new HashSet<long>(hero.Powers.Select(Dbf));
            foreach (var r in GameDbf.AdventureHeroPower.GetRecords())
            {
                if (r == null || r.AdventureId != adventure || !dbfs.Contains(r.CardId)) continue;
                if (result.Any(x => ((AdventureHeroPowerDbfRecord)x).CardId == r.CardId)) continue;
                result.Add(r);
            }
            return result.OrderBy(x => hero.Powers.IndexOf(CardFromDbf(((AdventureHeroPowerDbfRecord)x).CardId))).ToList();
        }

        /// <summary>0.35.1: the client's class -> hero lookup answers with the run's hero when its classes include that class (Reno for
        /// Mage while a Reno run is on screen; Mozaki for Mage in a Mozaki run). Single-class heroes get exactly the client's answer.</summary>
        private static void HeroForClass(TAG_CLASS __1, ref string __result)
        {
            if (!active) return;
            try
            {
                var run = plugin.Runs == null ? null : plugin.Runs.Current;
                if (run == null) return;
                string hero = HeroSelection.HeroForClass(run.HeroCardId, run.HeroClasses, __1.ToString());
                if (hero == null || hero == __result) return;
                Log("hero for class " + __1 + ": the run's " + hero + " instead of the client's first " + (__result ?? "-") + " (two heroes of one class)");
                __result = hero;
            }
            catch (Exception error) { DuelsPlugin.Warn("native hero-for-class: " + error.GetBaseException().Message); }
        }

        private static readonly HashSet<long> replacementDbfs = new HashSet<long>();

        /// <summary>The saved Hero Power (subkey 236) is the custom power's card, which has no client record of its own:
        /// valid for the hero whose original it replaces (Duels screens only).</summary>
        private static void ReplacementPowerValid(int __2, ref bool __result)
        {
            if (__result || !active) return;
            try
            {
                var hero = CurrentHero();
                string id = CardFromDbf(__2);
                if (hero != null && id != null && hero.Powers.Contains(id) && SoloStoneMods.Duels.Content.ContentRegistry.PowerReplacements.ContainsValue(id)
                    && plugin.Content.IsPlayable(id)) __result = true;
            }
            catch (Exception) { }
        }

        private static object RecordValue(object record, string property)
        {
            var p = AccessTools.Property(record.GetType(), property);
            return p == null ? null : p.GetValue(record, null);
        }

        private static void InsertReplacementPowers(IList list, CatalogHero hero)
        {
            if (list == null || hero == null) return;
            var clone = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var kv in SoloStoneMods.Duels.Content.ContentRegistry.PowerReplacements)
            {
                if (!hero.Powers.Contains(kv.Value) || !plugin.Content.IsPlayable(kv.Value)) continue;
                long from = Dbf(kv.Key), to = Dbf(kv.Value);
                if (from == 0 || to == 0) continue;
                bool present = false;
                int at = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    long id = Convert.ToInt64(AccessTools.Property(list[i].GetType(), "CardId").GetValue(list[i], null));
                    if (id == to) present = true;
                    if (id == from && at < 0) at = i;
                }
                if (present || at < 0) continue;
                // the copy comes from a record with no unlock requirement (the original's own may say "locked"); it keeps the
                // original's id and sort order, so it sits in that slot
                object template = list[at];
                for (int i = 0; i < list.Count; i++)
                    if (Convert.ToInt64(RecordValue(list[i], "UnlockValue") ?? 0) == 0 && Convert.ToInt64(RecordValue(list[i], "UnlockAchievement") ?? 0) == 0
                        && Convert.ToInt64(RecordValue(list[i], "UnlockGameSaveSubkey") ?? 0) == 0) { template = list[i]; break; }
                var copy = clone.Invoke(template, null);
                var field = AccessTools.Field(copy.GetType(), "m_cardId");
                if (field == null) { DuelsPlugin.Warn("native power replacement: no m_cardId on " + copy.GetType().Name); continue; }
                field.SetValue(copy, (int)to);
                foreach (var name in new[] { "m_sortOrder", "m_ID" })
                {
                    var f = AccessTools.Field(copy.GetType(), name);
                    if (f != null) f.SetValue(copy, f.GetValue(list[at]));
                }
                list[at] = copy;
                replacementDbfs.Add(to);
                Log("Hero Powers: " + kv.Value + " shown in the place of " + kv.Key + " (SoloStone custom)");
            }
        }

        private static void FilterTreasures(object[] __args)
        {
            if (!active || __args == null || __args.Length == 0) return;
            try { var hero = CurrentHero(); if (hero != null) FilterCards(__args[0] as IList, hero.Treasures, "Signature Treasures"); }
            catch (Exception error) { DuelsPlugin.Warn("native treasure filter: " + error.GetBaseException().Message); }
        }

        // ---- patches: play, deck, back --------------------------------------------------------------------------------

        private static bool Play()
        {
            if (!active) return true;
            var run = plugin.Runs.Current;
            if (run == null || run.Phase != RunPhase.Ready)
            {
                Log("Play pressed in phase " + (run == null ? "none" : run.Phase) + "; ignored");
                return false;
            }
            Log("Play pressed in the Duels lobby: Duels matchmaking");
            self.Trace("Play pressed");
            active = false;     // the bridge's save-data answers belong to the Duels screens, not to the match
            self.Stage = "";
            bool started = false;
            try { started = plugin.Match.StartDirect(plugin.Runs.PrepareMatch()); }
            catch (Exception error) { DuelsPlugin.Warn("native: Duels matchmaking failed: " + error.GetBaseException().Message); }
            if (!started) DuelsPlugin.Warn("native: Duels matchmaking refused: " + plugin.Match.LastAbort);
            return false;
        }

        /// <summary>The guest hero picker's Choose button first checks Network.IsLoggedIn() (always false offline) and shows
        /// "You are currently offline / Reconnect". For the Duels picker only, the button does what it does online:
        /// disable the buttons and run PlayGame (which saves the hero and opens the play mat).</summary>
        private static bool PickerChoose(AbsDeckPickerTrayDisplay __instance)
        {
            if (!active || !(__instance is GuestHeroPickerTrayDisplay)) return true;
            try
            {
                AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetPlayButtonEnabled").Invoke(__instance, new object[] { false });
                AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetHeroButtonsEnabled").Invoke(__instance, new object[] { false });
                Log("hero picker Choose pressed (offline login check skipped for Duels)");
                AccessTools.Method(__instance.GetType(), "PlayGame").Invoke(__instance, null);
            }
            catch (Exception error) { self.Fail("hero picker Choose failed: " + error.GetBaseException().Message); }
            return false;
        }

        private static bool NoBossIntro(AdventureDungeonCrawlPlayMat __instance, ref IEnumerator __result)
        {
            var run = plugin.Runs == null ? null : plugin.Runs.Current;
            if (!active || run == null || !(run.Phase == RunPhase.Ready || run.IsOver)) return true;
            if (run.IsOver)
            {
                __result = DuelsRunOver(__instance);
                self.Trace("boss introduction replaced by the Duels end-of-run view (" + run.EndKind + ", Play disabled)");
                return false;
            }
            __result = DuelsRunReady(__instance);
            self.Trace("boss introduction replaced by the Duels run screen (Play enabled, no boss deck/flip/VO)");
            return false;
        }

        private static IEnumerator DuelsRunOver(AdventureDungeonCrawlPlayMat mat)
        {
            yield return null;
            try { AccessTools.Method(typeof(AdventureDungeonCrawlPlayMat), "EnablePlayButton", new[] { typeof(bool) }).Invoke(mat, new object[] { false }); }
            catch (Exception error) { Log("Play button: " + error.GetBaseException().Message); }
            try
            {
                var display = AdventureDungeonCrawlDisplay.Get();
                var retire = display == null ? null : AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_retireButton").GetValue(display) as GameObject;
                if (retire != null) retire.SetActive(false);
            }
            catch (Exception error) { Log("Retire button: " + error.GetBaseException().Message); }
        }

        // ---- 0.6 retirement guard ------------------------------------------------------------------------------------------

        private static bool RealInput()
        {
            return Input.GetMouseButtonUp(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButton(0) || Input.anyKeyDown
                || Time.realtimeSinceStartup - lastInputAt < 0.75f;
        }

        private static string Caller()
        {
            var frames = new System.Diagnostics.StackTrace(2, false).GetFrames();
            if (frames == null) return "-";
            return string.Join(" < ", frames.Take(6).Select(f => f.GetMethod() == null ? "?" : f.GetMethod().DeclaringType.Name + "." + f.GetMethod().Name).ToArray());
        }

        /// <summary>The play mat's Retire button ("Button_Framed_Clicked"). Without real player input (or on a finished run)
        /// the confirmation popup is not even opened.</summary>
        private static bool RetireButtonEvent(string __0)
        {
            if (!active || __0 != "Button_Framed_Clicked") return true;
            var run = plugin.Runs.Current;
            bool input = RealInput();
            bool ok = self.Retire.ButtonPressed(run == null ? null : run.RunId, run == null || run.IsOver, input, Time.realtimeSinceStartup);
            Log("Retire button: " + self.Retire.LastDecision + " (input " + input + "; called from " + Caller() + ")");
            return ok;
        }

        /// <summary>The Retire confirmation popup. Only CONFIRM by real input after a real Retire click lets the client
        /// save "retired"; OK, programmatic answers and anything on a finished run are refused (run kept).</summary>
        private static bool RetirePopup(AdventureDungeonCrawlDisplay __instance, AlertPopup.Response __0)
        {
            if (!active) return true;
            var run = plugin.Runs.Current;
            bool input = RealInput();
            float now = Time.realtimeSinceStartup;
            if (__0 == AlertPopup.Response.CANCEL)
            {
                self.Retire.PopupAnswered(run == null ? null : run.RunId, true, false, input, now);
                Log("Retire popup: cancelled by the player; run kept");
                return true;
            }
            if (!retireButtonHooked && run != null && !run.IsOver) self.Retire.ButtonPressed(run.RunId, false, input, now);
            bool ok = self.Retire.PopupAnswered(run == null ? null : run.RunId, run == null || run.IsOver, __0 == AlertPopup.Response.CONFIRM, input, now);
            Log("Retire popup answered " + __0 + ": " + self.Retire.LastDecision + " (input " + input + "; called from " + Caller() + ")");
            self.Trace("retire popup " + __0 + (ok ? " accepted" : " refused"));
            if (ok) return true;
            try
            {
                var retire = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_retireButton").GetValue(__instance) as GameObject;
                if (retire != null && run != null && !run.IsOver) retire.SetActive(true);
            }
            catch (Exception) { }
            return false;
        }

        private static IEnumerator DuelsRunReady(AdventureDungeonCrawlPlayMat mat)
        {
            yield return null;
            try { AccessTools.Method(typeof(AdventureDungeonCrawlPlayMat), "EnablePlayButton", new[] { typeof(bool) }).Invoke(mat, new object[] { true }); }
            catch (Exception error) { Log("Play button: " + error.GetBaseException().Message); }
        }

        private static int traceId;

        private static string PlayMatPanel()
        {
            try
            {
                var display = UnityEngine.Object.FindObjectOfType<AdventureDungeonCrawlDisplay>();
                var mat = display == null ? null : AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat").GetValue(display) as AdventureDungeonCrawlPlayMat;
                if (mat == null) return "-";
                return AccessTools.Method(typeof(AdventureDungeonCrawlPlayMat), "GetPlayMatState").Invoke(mat, null) + "/"
                    + AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_currentLoadoutState").GetValue(display);
            }
            catch (Exception) { return "?"; }
        }

        /// <summary>One line per Duels screen transition / key action: correlation id, screen, run state, deck, Back stack.</summary>
        internal void Trace(string trigger)
        {
            traceId++;
            var run = plugin.Runs == null ? null : plugin.Runs.Current;
            var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            Log("T" + traceId + " " + trigger + " | scene " + (scene == null ? "-" : scene.GetMode() + (scene.IsTransitioning() ? " (transitioning)" : ""))
                + ", screen " + (Stage == "" ? "-" : Stage) + ", run " + (run == null ? "-" : run.Phase + " " + run.Wins + "-" + run.Losses
                + " deck " + run.Deck.Count + "+" + (run.SignatureTreasureId == null ? 0 : 1) + ", id " + run.RunId + ", hero " + (run.HeroCardId ?? "-")
                + ", power " + (run.HeroPowerId ?? "-") + ", treasure " + (run.SignatureTreasureId ?? "-")
                + (run.Phase == RunPhase.TreasureSelect ? ", treasures offered [" + string.Join(",", run.TreasureOffer.ToArray()) + "]" : ""))
                + ", state " + State + ", panel " + PlayMatPanel() + ", deck step " + deckStep
                + ", Back stack: " + NativeDuelsDeck.NavigationStack());
        }

        private static void RemoveStaticBack(Type owner, string method)
        {
            try
            {
                var handler = (Navigation.NavigateBackHandler)Delegate.CreateDelegate(typeof(Navigation.NavigateBackHandler), AccessTools.Method(owner, method));
                bool removed = Navigation.RemoveHandler(handler);
                Log("navigation: " + owner.Name + "." + method + (removed ? " removed" : " not on the stack"));
            }
            catch (Exception error) { Log("navigation " + method + ": " + error.GetBaseException().Message); }
        }

        private static bool SafeRemoveSubScene(AdventureConfig __instance)
        {
            var stack = AccessTools.Field(typeof(AdventureConfig), "m_SubSceneBackStack").GetValue(__instance) as ICollection;
            return stack == null || stack.Count > 0;
        }

        private static void Mission(ref ScenarioDbId __result)
        {
            if (active && (int)__result == 0) __result = (ScenarioDbId)ScenarioId;
        }

        private static bool Playable(long dbId)
        {
            string card = CardFromDbf(dbId);
            return card != null && plugin.Content.IsPlayable(card);
        }

        private static readonly HashSet<long> lockLogged = new HashSet<long>();

        private static void LockUnimplemented(AdventureOptionWidget __instance, ref bool __1, ref string __2)
        {
            if (!active || !(__instance is AdventureDungeonCrawlTreasureOption || __instance is AdventureDungeonCrawlHeroPowerOption)) return;
            try
            {
                long dbId = (long)AccessTools.Field(typeof(AdventureOptionWidget), "m_databaseId").GetValue(__instance);
                if (dbId != 0 && replacementDbfs.Contains(dbId) && Playable(dbId)) { __1 = false; return; }   // 0.13.1
                if (dbId == 0 || Playable(dbId)) return;
                __1 = true;
                __2 = "Coming Soon";
                if (lockLogged.Add(dbId)) Log("option " + CardFromDbf(dbId) + " shown locked (not implemented yet)");
            }
            catch (Exception error) { Log("lock option: " + error.GetBaseException().Message); }
        }

        // ---- Duels UI state machine -------------------------------------------------------------------------------------
        // The generic dungeon-crawl loadout runs treasure -> Hero Power -> deck templates (GoToNextLoadoutState). Duels was
        // Hero -> Hero Power -> Signature Treasure -> deck (Collection Manager) -> run overview. The run's phase is the state:
        // every selection is checked against it, saved once when made, and the play mat's next step is chosen from it.

        internal enum UiState { Lobby, HeroSelection, HeroPowerSelection, SignatureTreasureSelection, DeckBuilding, RunOverview,
            MatchLaunching, MatchInProgress, PassiveTreasureSelection, ActiveTreasureSelection, PostMatchRewards, RunComplete }

        internal UiState State
        {
            get
            {
                var run = plugin.Runs == null ? null : plugin.Runs.Current;
                if (run == null) return UiState.Lobby;
                if (plugin.Match.MatchStartingOrActive) return plugin.Match.Playing ? UiState.MatchInProgress : UiState.MatchLaunching;
                switch (run.Phase)
                {
                    case RunPhase.HeroSelect: return UiState.HeroSelection;
                    case RunPhase.PowerSelect: return UiState.HeroPowerSelection;
                    case RunPhase.TreasureSelect: return UiState.SignatureTreasureSelection;
                    case RunPhase.DeckBuild: return UiState.DeckBuilding;
                    case RunPhase.Ready: return UiState.RunOverview;
                    case RunPhase.InMatch: return UiState.MatchInProgress;
                    case RunPhase.Reward:
                        var offer = run.PendingOffers.Count > 0 ? run.PendingOffers[0] : null;
                        return offer == null ? UiState.PostMatchRewards : offer.Kind == "Passive" ? UiState.PassiveTreasureSelection
                            : offer.Kind == "Active" ? UiState.ActiveTreasureSelection : UiState.PostMatchRewards;
                    default: return UiState.RunComplete;
                }
            }
        }

        private static bool Reject(string what, UiState expected)
        {
            Log("transition rejected: " + what + " in state " + self.State + " (expected " + expected + ")");
            return false;
        }

        private static bool PowerChosen(long __0, bool __1)
        {
            if (!active) return true;
            if (__1 || !Playable(__0)) { Log("locked Hero Power " + CardFromDbf(__0) + " clicked; ignored"); return false; }
            if (self.State != UiState.HeroPowerSelection) return Reject("Hero Power " + CardFromDbf(__0) + " selected", UiState.HeroPowerSelection);
            string power = CardFromDbf(__0);
            var run = plugin.Runs.Current;
            if (!run.PowerOffer.Contains(power))
            {
                DuelsPlugin.Warn("native: Hero Power " + power + " clicked but the run (" + run.HeroCardId + ") offers [" + string.Join(", ", run.PowerOffer.ToArray()) + "]");
                return Reject("Hero Power " + power + " not offered", UiState.HeroPowerSelection);
            }
            plugin.Runs.ChoosePower(power);
            self.Trace("Hero Power chosen: " + power + " -> Signature Treasure");
            return true;   // the client plays its own outro and calls GoToNextLoadoutState, routed below
        }

        private static bool TreasureChosen(long __0)
        {
            if (!active) return true;
            if (!Playable(__0)) { Log("locked treasure " + CardFromDbf(__0) + " clicked; ignored"); return false; }
            if (self.State != UiState.SignatureTreasureSelection) return Reject("Signature Treasure " + CardFromDbf(__0) + " selected", UiState.SignatureTreasureSelection);
            string treasure = CardFromDbf(__0);
            if (!plugin.Runs.Current.TreasureOffer.Contains(treasure)) return Reject("Signature Treasure " + treasure + " not offered", UiState.SignatureTreasureSelection);
            plugin.Runs.ChooseSignatureTreasure(treasure);
            self.Trace("Signature Treasure chosen: " + treasure + " -> Duels deck");
            return true;
        }

        /// <summary>Back during the loadout: exactly one selection back, in place on the play mat with the client's own steps
        /// (no scene reload, which could overlap with clicks and leave an empty play mat):
        /// Signature Treasure -> Hero Power: GoBackFromTreasureLoadoutSelection (hide satchel) + GoBackToHeroPower;
        /// Hero Power -> hero: GoBackFromHeroPower (hide options) + subscene ADVENTURER_PICKER.</summary>
        private static float backBusyUntil;

        private static bool LoadoutBack(ref bool __result)
        {
            if (!active) return true;
            var state = self.State;
            if (state != UiState.HeroPowerSelection && state != UiState.SignatureTreasureSelection) return true;
            __result = true;
            if (Time.realtimeSinceStartup < backBusyUntil) { Log("Back ignored: the previous Back is still in progress"); return false; }
            backBusyUntil = Time.realtimeSinceStartup + 1.5f;
            var display = AdventureDungeonCrawlDisplay.Get();
            if (display == null) return true;
            try
            {
                plugin.Runs.Back();
                if (state == UiState.SignatureTreasureSelection)
                {
                    AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "GoBackFromTreasureLoadoutSelection").Invoke(display, null);
                    AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "GoBackToHeroPower").Invoke(display, null);
                }
                else
                {
                    AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "GoBackFromHeroPower").Invoke(display, null);
                    AdventureConfig.Get().ChangeSubScene(Subscene.ADVENTURER_PICKER, false);
                }
                self.Trace("Back: " + state + " -> " + self.State + " (in place)");
            }
            catch (Exception error) { self.Fail("Back in the loadout failed: " + error.GetBaseException().Message); }
            return false;
        }

        private static void HeroPowersExist(AdventureDbId __0, ref bool __result)
        {
            if (active && (int)__0 == AdventureId) __result = true;
        }

        private static bool LoadoutNext(AdventureDungeonCrawlDisplay __instance)
        {
            if (!active) return true;
            var state = self.State;
            string routine = state == UiState.HeroPowerSelection ? "ShowHeroPowerOptionsWhenReady"
                : state == UiState.SignatureTreasureSelection ? "ShowTreasureSatchelWhenReady" : null;
            if (routine != null)
            {
                self.Trace("loadout step: " + state + " (" + routine + ")");
                __instance.StartCoroutine((IEnumerator)AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), routine).Invoke(__instance, null));
                return false;
            }
            if (state != UiState.DeckBuilding) { Log("loadout step ignored in state " + state); return false; }
            try
            {
                var run = plugin.Runs.Current;
                Log("loadout locked in: Hero Power " + run.HeroPowerId + ", Signature Treasure " + run.SignatureTreasureId + " -> Duels deck builder");
                // LockInDuelsLoadoutSelections (bypassed here) removes these two Back steps; leaving them broke Back later.
                RemoveStaticBack(typeof(AdventureDungeonCrawlDisplay), "OnNavigateBackFromCurrentLoadoutState");
                RemoveStaticBack(typeof(GuestHeroPickerTrayDisplay), "OnNavigateBack");
                self.StartDeckStep();
            }
            catch (Exception error) { self.Fail("loadout could not be saved: " + error.GetBaseException().Message); }
            return false;
        }

        private static bool NextMode(ref SceneMgr.Mode __0)
        {
            if (!active) return true;
            if (__0 == BlackEmpireLobby.Mode && plugin.Entry != null && plugin.Entry.Requested) return true;
            if ((__0 == SceneMgr.Mode.COLLECTIONMANAGER && !self.deckStep) || __0 == SceneMgr.Mode.PVP_DUNGEON_RUN)
            {
                Log("screen asked for " + __0 + "; the Duels deck builder opens from the main menu instead");
                self.pendingDeck = true;
                __0 = SceneMgr.Mode.HUB;
            }
            else if (__0 == SceneMgr.Mode.HUB) self.pendingLobby = true;
            return true;
        }

        private static bool GoBack(AdventureConfig __instance)
        {
            if (!active) return true;
            var stack = AccessTools.Field(typeof(AdventureConfig), "m_SubSceneBackStack").GetValue(__instance) as ICollection;
            if (stack != null && stack.Count > 0) return true;
            if (self.SequenceBlocksBack()) { Log("Back ignored: the end-of-run presentation is playing (" + self.sequence.Step + ")"); return false; }
            Log("Back on the first Duels screen: returning to the Duels lobby (navigation only; the run is not changed)");
            self.pendingLobby = true;
            return false;
        }

        private static bool ChangeSubScene(Subscene __0)
        {
            if (!active || __0 != Subscene.CHOOSER) return true;
            Log("adventure chooser requested: returning to the Duels lobby");
            self.pendingLobby = true;
            return false;
        }
    }
}
