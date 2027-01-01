using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.DataModels;
using SabberStoneCore.Enums;
using EngineCard = SabberStoneCore.Model.Card;
using EngineCards = SabberStoneCore.Model.Cards;

// Offline Wizard Duels (Season 1: Madness at the Darkmoon Faire) wired into SoloStone's native Modes menu ("PVPDR"), the client's own Adventure 642
// Dungeon Crawl screens (Guest Hero Picker, Hero Power / Signature Treasure loadouts, loot buckets, treasures, run mat),
// native CollectionManager PVPDR deckbuilder (NativeDuelsDeck), and local virtual-opponent matches (DuelsMatchmaker ->
// ClientBridge -> NativeMatch).
internal static class NativeDuelsMode
{
    internal const string DefinitionResource = "SoloStone.Duels.duels-s1-v1.json";
    internal const string OpponentsResource = "SoloStone.Duels.duels-s1-opponents-v1.json";

    private static ManualLogSource log;
    private static string reportsDirectory;
    private static RunDefinition definition;
    private static DuelsOpponentCatalog opponentCatalog;
    private static RunEngine engine;
    private static DuelsMatchmaker matchmaker;
    private static bool loaded;

    // In-progress new-run loadout draft before the 15-card starting deck is confirmed.
    private static bool openingDuels;
    private static float openingDuelsAt;

    internal static bool IsOpening => openingDuels;
    internal static void ClearOpening() { openingDuels = false; }
    private static string draftClass;
    private static string draftHero;
    private static string draftHeroPower;
    private static string draftSignature;
    private const string ResumeDraftPopupId = "SoloStone.Duels.ResumeDraft";
    private const string ConfirmDiscardPopupId = "SoloStone.Duels.ConfirmDiscardDraft";
    private static bool resumeGoBackPatched;
    private static bool draftHeroic;
    private static bool lobbyPending;
    private static bool resumeDraftPopupPending;
    private static bool resumeDraftPopupOpen;
    private static int resumeDraftGeneration;
    private static AlertPopup resumeDraftDialog;
    private static bool rewardPopupOpen;
    private static bool chestActive;
    private static float chestStartedAt;
    private static float chestOpenedAt;
    private static bool chestBoxesSeen;
    private static float chestBoxesGoneAt;
    private static int rewardPresentationGen;
    private static UnityEngine.Transform activeChestBone;
    private static ChestRewardDisplay activeChestDisplay;
    private static UnityEngine.GameObject activeChestObject;
    private static Action<int> activeChestFallback;

    internal static bool ShowingDuelsChest => chestActive && activeChestBone != null;

    private static void ClearChestObjects()
    {
        var chest = activeChestDisplay;
        var obj = activeChestObject;
        activeChestDisplay = null;
        activeChestObject = null;
        chestOpenedAt = 0f;
        chestBoxesSeen = false;
        chestBoxesGoneAt = 0f;
        activeChestBone = null;
        chestActive = false;
        chestStartedAt = 0f;
        if (chest != null)
        {
            try
            {
                var handle = AccessTools.Field(typeof(ChestRewardDisplay), "m_screenEffectsHandle")?.GetValue(chest);
                if (handle != null)
                    AccessTools.Method(handle.GetType(), "StopEffect", new[] { typeof(Action) })?.Invoke(handle, new object[] { null });
            }
            catch { }
        }
        if (obj != null)
        {
            try { UnityEngine.Object.Destroy(obj); } catch { }
        }
    }

    private static void ResetRewardPresentation()
    {
        rewardPresentationGen++;
        activeChestFallback = null;
        chestWaitStartedAt = 0f;
        chestWaitReceiptId = null;
        ClearChestObjects();
        rewardPopupOpen = false;
    }

    private static void TriggerChestFallback(string reason)
    {
        Action<int> fallback = activeChestFallback;
        activeChestFallback = null;
        log?.LogWarning("DUELS chest fallback: " + reason);
        rewardPresentationGen++;
        ClearChestObjects();
        if (fallback == null)
        {
            rewardPopupOpen = false;
            return;
        }
        rewardPopupOpen = true;
        fallback(rewardPresentationGen);
    }

    // Active Duels fight staged into ClientBridge / NativeMatch.
    private static string activeFightId;
    private static NativeMatch activeFightMatch;
    private static bool fightSettled;
    private static int continuedFrame = -1;
    private static int endScreenSaveAttempts;
    private static string failedFightId;
    private static (string FightId, RunFightResult Result, bool Conceded, bool DebugFight, LocalDuelsFightFacts Facts)? pendingSettlement;
    private static float nextSettlementRetryAt;
    private static (RunWriteKind Kind, int Index)? committedRewardWrite;
    private static bool pendingQuelDelarRefresh;
    private static RunState pendingQuelDelarRun;

    internal static bool Enabled
    {
        get
        {
#if !ENGINE_SOURCE
            return false;
#else
            EnsureLoaded();
            return definition != null && engine != null && matchmaker != null;
#endif
        }
    }

    internal static bool OwnsMatch => activeFightId != null;

    internal static bool IsDuelsAdventureActive
    {
        get
        {
            if (!Enabled || !SceneMgr.IsInitialized() || SceneMgr.Get().GetMode() != SceneMgr.Mode.ADVENTURE) return false;
            return AdventureConfig.Get() != null && (int)AdventureConfig.Get().GetSelectedAdventure() == definition.Client.Adventure;
        }
    }

    internal static void Install(Harmony harmony, ManualLogSource logger, string reportsDir = null)
    {
        log = logger;
        reportsDirectory = reportsDir;
        NativeDuelsDeck.Install(harmony, logger);
        NativeDuelsVaultUI.Initialize(logger);
        NativeDuelsLobbyUI.Initialize(harmony, logger);
        NativeDuelsEntryUI.Initialize(logger);

        NativeModesMenu.Add(new NativeModesMenu.Entry("PVPDR",
            () => "Duels",
            () => "Build a 15-card deck, pick a Hero Power and Signature Treasure, and battle to 12 wins.",
            () => Enabled, () => Open(showLobby: true)));

        LocalProfile.DuelsEngineResolver = id => { EnsureLoaded(); return id == definition?.Id ? engine : null; };
        TryPatch(harmony, typeof(AdventureConfig), "OnAdventureSceneAwake", postfix: nameof(AdventureSceneAwake));
        TryPatch(harmony, typeof(AdventureConfig), "GetMission", postfix: nameof(GetDuelsMission));
        TryPatch(harmony, typeof(AdventureConfig), "GetMissionToPlay", postfix: nameof(GetDuelsMission));
        TryPatch(harmony, typeof(AdventureConfig), "ShouldDisplayAdventure", prefix: nameof(ShouldDisplayAdventure));
        TryPatch(harmony, typeof(AdventureConfig), "CanPlayMode", prefix: nameof(CanPlayMode));
        TryPatch(harmony, typeof(AdventureConfig), "RemoveSubSceneIfOnTopOfStack", prefix: nameof(SafeRemoveSubScene));
        TryPatch(harmony, typeof(AdventureConfig), "SubSceneGoBack", prefix: nameof(DuelsSubSceneGoBack));
        TryPatch(harmony, typeof(GuestHeroPickerTrayDisplay), "OnNavigateBack", prefix: nameof(GuestHeroPickerBack));
        TryPatch(harmony, typeof(GuestHeroPickerTrayDisplay), "Awake", postfix: nameof(SyncGuestPickerVisibility));
        TryPatch(harmony, typeof(AdventureProgressMgr), "OwnsWing", prefix: nameof(OwnsWing));
        TryPatch(harmony, typeof(AdventureProgressMgr), "IsWingEventActive", prefix: nameof(WingEventActive));
        TryPatch(harmony, typeof(AdventureProgressMgr), "CanPlayScenario", prefix: nameof(CanPlayScenario));
        TryPatch(harmony, typeof(GuestHeroPickerTrayDisplay), "GetSortedAdventureGuestHeroes", postfix: nameof(FilterGuestHeroes));
        TryPatch(harmony, typeof(AdventureUtils), "SelectableHeroPowersAndDecksExistForAdventure", postfix: nameof(HeroPowersExist));
        TryPatch(harmony, typeof(AdventureUtils), "GetHeroCardIdFromClassForDungeonCrawl", postfix: nameof(HeroCardIdForDuels));
        TryPatch(harmony, typeof(AdventureOptionWidget), "InitWidget", prefix: nameof(FilterLoadoutOption));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnHeroPowerOptionSelected", prefix: nameof(HeroPowerSelected));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnTreasureSatchelOptionSelected", prefix: nameof(SignatureSelected));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "GoToNextLoadoutState", prefix: nameof(GoToNextLoadout));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnBackButtonPress", prefix: nameof(DisplayBack));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnNavigateBack", prefix: nameof(NavigateBack));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnNavigateBackFromCurrentLoadoutState", prefix: nameof(LoadoutNavigateBack));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnDeckTrayBigCardShown", postfix: nameof(PreviewScalingTreasure));
        harmony.Patch(AccessTools.PropertyGetter(typeof(AdventureDataDbfRecord), nameof(AdventureDataDbfRecord.DungeonCrawlIsRetireSupported)),
            postfix: new HarmonyMethod(typeof(NativeDuelsMode), nameof(RetireSupported)));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnRetirePopupResponse", prefix: nameof(RetireAnswered));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "OnRewardOptionSelected", prefix: nameof(BeforeRewardSelected), postfix: nameof(AfterRewardSelected));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "SetUpDeckList", prefix: nameof(ApplyDuelsDeckPremiums));
        TryPatch(harmony, typeof(AdventureDungeonCrawlDisplay), "ShowMobileDeckTray", postfix: nameof(AfterMobileDeckTrayShown));
        TryPatch(harmony, typeof(ChestRewardDisplay), "ShowRewardBags", postfix: nameof(OnChestBagsOpening));
        TryPatch(harmony, typeof(AdventureDungeonCrawlPlayMat), "PlayNextBossAnimations", prefix: nameof(SuppressBossIntro));
        TryPatch(harmony, typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased", prefix: nameof(HeroPickerConfirmed));
        TryPatch(harmony, typeof(GameMgr), "FindGameWithHero", prefix: nameof(FindGameWithHero));
        TryPatch(harmony, typeof(EndGameScreen), "Show", prefix: nameof(EndScreenShowing), postfix: nameof(EndScreenShown));
        TryPatch(harmony, typeof(EndGameTwoScoop), "Show", prefix: nameof(BannerWithoutXp));
        TryPatch(harmony, typeof(GameState), nameof(GameState.HasPetEndgame), prefix: nameof(NoPetEndgame));
        TryPatch(harmony, typeof(EndGameScreen), "ContinueEvents", prefix: nameof(EndScreenContinue));
        foreach (string handler in new[] { "ContinueButtonPress_PrevMode", "ContinueButtonPress_Common" })
            TryPatch(harmony, typeof(EndGameScreen), handler, prefix: nameof(EndScreenContinue));
        TryPatch(harmony, typeof(NameBanner), "UpdatePvpDRInfo", prefix: nameof(OverridePvpDRBannerInfo));
        TryPatch(harmony, typeof(NameBanner), "UpdateHeroNameBanner", postfix: nameof(RefreshPvpDRBanner));
        TryPatch(harmony, typeof(NameBanner), "UpdateName", postfix: nameof(RefreshPvpDRBanner));
        TryPatch(harmony, typeof(NameBanner), "Show", postfix: nameof(RefreshPvpDRBanner));
        TryPatch(harmony, typeof(GameModeIcon), "SetText", prefix: nameof(OverrideGameModeIconText));
        TryPatch(harmony, typeof(GameModeIcon), "ShowXMarks", prefix: nameof(OverrideGameModeIconXMarks));
        TryPatch(harmony, typeof(BnetBar), "HandleEscapeKey", prefix: nameof(BeforeEscape));
        resumeGoBackPatched = TryPatch(harmony, typeof(AlertPopup), "GoBack", prefix: nameof(ResumePopupGoBack));
    }

    private static void RepublishServerKey(string context)
    {
        if (!Enabled || GameSaveDataManager.Get() == null) return;
        try
        {
            Serve((GameSaveKeyId)definition.Client.ServerKey, GameSaveDataManager.Get().ApplyGameSaveDataUpdate);
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS serve (" + context + ") skipped: " + error.Message);
        }
    }

    private static void ShowIncompatibleSavePopup()
    {
        var dm = DialogManager.Get();
        if (dm == null)
        {
            UIStatus.Get()?.AddError("Your saved Duels run requires a newer version of SoloStone.");
            NativeModesMenu.Open();
            return;
        }
        dm.ShowUniquePopup(new AlertPopup.PopupInfo {
            m_id = "SoloStone.Duels.IncompatibleSave",
            m_headerText = "Duels Update Required",
            m_text = "Your saved Duels run was created by a newer version of SoloStone. Update SoloStone to continue it without losing your progress.",
            m_responseDisplay = AlertPopup.ResponseDisplay.OK,
            m_okText = "Back to Modes",
            m_responseCallback = (_, __) => NativeModesMenu.Open(),
        });
    }

    internal static void Open(bool showLobby = true)
    {
        if (!Enabled) return;
        FlushFailedStart();
        NativeRunModes.ClearOpenTarget();
        NativeDuelsEntryUI.Dismiss();
        NativeDuelsLobbyUI.Dismiss();
        NativeDuelsVaultUI.Clear();
        ResetRewardPresentation();
        LocalProfile profile = LocalLadder.Profile;
        if (profile != null && profile.HasProtectedRun(definition))
        {
            log?.LogWarning("DUELS open refused: incompatible saved run protected");
            ShowIncompatibleSavePopup();
            return;
        }
        openingDuels = true;
        openingDuelsAt = UnityEngine.Time.realtimeSinceStartup;
        resumeDraftGeneration++;
        resumeDraftPopupPending = false;
        resumeDraftPopupOpen = false;
        resumeDraftDialog = null;
        RunState run = profile?.RunOf(definition);
        bool needsRunEnd = run != null && run.Status != RunStatus.Active && !run.RunEndSeen;
        if ((run != null && run.Status == RunStatus.Active) || needsRunEnd || profile?.UnshownRunRewards(definition).Count > 0)
        {
            lobbyPending = false;
        }
        else if (showLobby && profile != null && profile.HasPendingDuelsDraft(definition))
        {
            lobbyPending = false;
            resumeDraftPopupPending = true;
        }
        else if (profile != null && profile.HasPendingHeroicDuels(definition))
        {
            draftHeroic = true;
            lobbyPending = false;
        }
        else if (showLobby)
        {
            draftHeroic = false;
            lobbyPending = true;
        }
        AdventureConfig config = AdventureConfig.Get();
        if (config != null)
            config.SetSelectedAdventureMode((AdventureDbId)definition.Client.Adventure, (AdventureModeDbId)definition.Client.Mode);
        RepublishServerKey("open");
        log?.LogInfo("DUELS open: adventure=" + definition.Client.Adventure + " mode=" + definition.Client.Mode + " lobby=" + lobbyPending);
        if (SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE)
            SceneMgr.Get().ReloadMode();
        else
            NativeUIProbe.Navigate(SceneMgr.Mode.ADVENTURE);
    }

    internal static void Update()
    {
        if (openingDuels && SceneMgr.IsInitialized() && !SceneMgr.Get().IsTransitioning()
            && SceneMgr.Get().GetMode() != SceneMgr.Mode.ADVENTURE && SceneMgr.Get().GetMode() != SceneMgr.Mode.GAMEPLAY
            && UnityEngine.Time.realtimeSinceStartup - openingDuelsAt > 5f)
            openingDuels = false;
        NativeDuelsDeck.Update();
        NativeDuelsLobbyUI.Update();
        NativeDuelsEntryUI.Update();
        if (Enabled && LocalLadder.Profile != null)
        {
            if ((chestActive || rewardPopupOpen) && !IsDuelsAdventureActive && !openingDuels
                && (!SceneMgr.IsInitialized() || !SceneMgr.Get().IsTransitionNowOrPending()))
            {
                ResetRewardPresentation();
            }
            else if (chestActive)
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                bool boxesNow = RewardBoxesDisplay.Get() != null;
                if (boxesNow)
                {
                    chestBoxesSeen = true;
                    chestBoxesGoneAt = 0f;
                }
                if (activeChestBone == null)
                    TriggerChestFallback("chest bone destroyed");
                else if (activeChestDisplay == null && !boxesNow && !chestBoxesSeen && now - chestStartedAt > 12f)
                    TriggerChestFallback("chest prefab load timed out");
                else if (chestOpenedAt > 0f && !chestBoxesSeen && !boxesNow && now - chestOpenedAt > 8f)
                    TriggerChestFallback("reward boxes failed to load");
                else if (chestBoxesSeen && !boxesNow)
                {
                    if (chestBoxesGoneAt == 0f) chestBoxesGoneAt = now;
                    else if (now - chestBoxesGoneAt > 10f) TriggerChestFallback("chest exit animation timed out");
                }
            }
            if (pendingSettlement != null && UnityEngine.Time.realtimeSinceStartup >= nextSettlementRetryAt
                && (!SceneMgr.IsInitialized() || !SceneMgr.Get().IsTransitioning()))
            {
                nextSettlementRetryAt = UnityEngine.Time.realtimeSinceStartup + 2f;
                TryFlushPendingSettlement();
            }
            RunState run = LocalLadder.Profile.RunOf(definition);
            NativeDuelsVaultUI.Update(run);
            SyncInMatchBanner(run);
            PollDuelsPopups(LocalLadder.Profile, run);
            SyncGuestPickerVisibility();
        }
#if !SOLOSTONE_RELEASE
        PollTestTrigger();
#endif
    }

    internal static bool IsStarting(NativeMatch match) =>
        activeFightId != null && match != null && ReferenceEquals(match, activeFightMatch) && !fightSettled;

    internal static void RecoverStartFailure(NativeMatch match, Exception error)
    {
        if (!IsStarting(match)) return;
        ReportFightStartFailure(error, reopenIfOutsideAdventure: true);
    }

    private static void FailActiveFight(string failId = null)
    {
        string id = failId ?? activeFightId;
        if (id != null) failedFightId = id;
        activeFightId = null;
        activeFightMatch = null;
        fightSettled = false;
        FlushFailedStart();
    }

    private static void ReportFightStartFailure(Exception error, bool reopenIfOutsideAdventure)
    {
        log?.LogError("DUELS fight start failed: " + error?.Message);
        FailActiveFight();
        UIStatus.Get()?.AddError("Could not start Duels match. Select Play to try again.");
        AdventureDungeonCrawlDisplay.Get()?.EnablePlayButton();
        if (reopenIfOutsideAdventure && SceneMgr.IsInitialized()
            && (SceneMgr.Get().GetMode() != SceneMgr.Mode.ADVENTURE || SceneMgr.Get().IsTransitionNowOrPending()))
            Open(showLobby: false);
    }

    internal static bool InterruptFight(NativeMatch match, bool leftGameplay, bool disconnected)
    {
        if ((!leftGameplay && !disconnected) || activeFightId == null || match == null || !ReferenceEquals(match, activeFightMatch))
            return false;
        if (fightSettled)
        {
            if (!leftGameplay) return false;
            activeFightId = null;
            activeFightMatch = null;
            fightSettled = false;
            return true;
        }
        if (match.Game?.State == SabberStoneCore.Enums.State.COMPLETE) return false;
        log?.LogWarning("DUELS fight interrupted id=" + activeFightId + " leftGameplay=" + leftGameplay + " disconnected=" + disconnected);
        FailActiveFight();
        return true;
    }

    internal static bool OwnsKey(GameSaveKeyId key)
    {
        if (!Enabled) return false;
        int id = (int)key;
        return id == definition.Client.ServerKey || id == definition.Client.ClientKey;
    }

    internal static void Serve(GameSaveKeyId key, Action<PegasusShared.GameSaveDataUpdate> apply)
    {
        if (!OwnsKey(key)) return;
        LocalProfile profile = LocalLadder.Profile;
        if (profile == null) return;

        IEnumerable<KeyValuePair<int, long[]>> values;
        if ((int)key == definition.Client.ServerKey)
        {
            RunState run = profile.RunOf(definition);
            bool showRun = run != null && (run.Status == RunStatus.Active || !run.RunEndSeen);
            RunState activeRun = null;
            if (showRun)
            {
                if (run.Status != RunStatus.Active)
                {
                    // Project unseen ended/retired runs as active so AdventureDungeonCrawlDisplay mounts the Vault pane
                    // instead of resetting to loadout selection before the run-end summary and chest appear.
                    activeRun = run.Clone();
                    activeRun.Status = RunStatus.Active;
                    activeRun.Offer = null;
                }
                else
                {
                    activeRun = run;
                }
            }
            int health = activeRun == null ? definition.BaseHealth : engine.FightStartHealth(run);
            var wins = profile.RunWins(definition).Select(w => new RunClassWinCount { Class = w.Class, Bosses = w.Bosses, Runs = w.Runs });
            var projected = RunSaveData.Project(definition, activeRun, wins, health, Dbf, ClassId, HeroHealth)
                .ToDictionary(kv => kv.Key, kv => kv.Value);
            if (activeRun != null && !string.IsNullOrEmpty(activeRun.HeroPower))
            {
                int powerDbf = FindCard(activeRun.HeroPower)?.AssetId ?? 0;
                if (powerDbf > 0)
                    projected[RunSaveData.CurrentHeroPower] = projected[RunSaveData.HeroPowerId] = new long[] { powerDbf };
            }
            if (activeRun == null && !string.IsNullOrEmpty(draftClass) && !string.IsNullOrEmpty(draftHero))
            {
                projected[RunSaveData.DeckClass] = new long[] { ClassId(draftClass) };
                projected[RunSaveData.HeroCardDbId] = new long[] { Dbf(draftHero) };
                projected[RunSaveData.HeroHealth] = new long[] { definition.BaseHealth };
                projected[RunSaveData.ScenarioId] = new long[] { definition.Client.Scenario };
            }
            values = projected;
            log?.LogInfo("DUELS serve key=" + key + " run=" + (activeRun == null ? "draft:" + (draftClass ?? "none") : activeRun.Status + " " + activeRun.BossesDefeated + "-" + activeRun.Losses
                + " offer=" + (activeRun.Offer?.Kind.ToString() ?? "-")));
        }
        else
        {
            values = profile.RunClientFlags(definition).Select(f => new KeyValuePair<int, long[]>(f.Subkey, f.Values.ToArray()));
        }

        apply(new PegasusShared.GameSaveDataUpdate { Tuple = new List<PegasusShared.GameSaveKey> { new PegasusShared.GameSaveKey { Id = (long)key } } });
        foreach (var value in values)
            apply(new PegasusShared.GameSaveDataUpdate {
                Tuple = new List<PegasusShared.GameSaveKey> { new PegasusShared.GameSaveKey { Id = (long)key }, new PegasusShared.GameSaveKey { Id = value.Key } },
                Value = new PegasusShared.GameSaveDataValue { IntValue = value.Value.ToList() },
            });
    }

    internal static bool TryWrite(GameSaveDataManager.SubkeySaveRequest request)
    {
        if (!OwnsKey(request.Key)) return false;
        LocalProfile profile = LocalLadder.Profile;
        if (profile == null) return false;
        try
        {
            long[] values = request.Long_Values ?? new long[0];
            if ((int)request.Key == definition.Client.ClientKey)
            {
                profile.SetRunClientFlag(definition, (int)request.Subkey, values);
                return true;
            }
            FlushFailedStart();
            RunWrite write = RunSaveData.Interpret((int)request.Subkey, values);
            RunState run = profile.RunOf(definition);
            switch (write.Kind)
            {
                case RunWriteKind.ChooseLoot:
                case RunWriteKind.ChooseTreasure:
                    if (committedRewardWrite is { } committed && committed.Kind == write.Kind && committed.Index == write.Index)
                    {
                        committedRewardWrite = null;
                        return true;
                    }
                    bool loot = write.Kind == RunWriteKind.ChooseLoot;
                    if (run?.Offer != null && (run.Offer.Kind == RunRewardKind.Loot) == loot && write.Index >= 0 && write.Index < run.Offer.Options.Count)
                        profile.ChooseRunReward(engine, write.Index);
                    break;
                case RunWriteKind.RunEndSeen:
                    if (run != null && run.Status != RunStatus.Active && !run.RunEndSeen
                        && profile.UnshownRunRewards(definition).Count == 0)
                        profile.MarkRunEndSeen(engine);
                    break;
                case RunWriteKind.Retire:
                    if (run != null && run.Status == RunStatus.Active)
                    {
                        profile.RetireRun(engine);
                        RepublishServerKey("retire");
                    }
                    break;
            }
            return true;
        }
        catch (Exception error)
        {
            log?.LogError("DUELS write failed: " + error.Message);
            return false;
        }
    }

    internal static void Observe(NativeMatch match, bool forceRetry = false)
    {
        if (activeFightId == null || fightSettled || match == null || !ReferenceEquals(match, activeFightMatch)) return;
        if (match.Game?.State != State.COMPLETE) return;
        bool firstAttempt = false;
        if (pendingSettlement == null || pendingSettlement.Value.FightId != activeFightId)
        {
            var outcome = MatchOutcome.From(match.Game, match.HumanConceded);
            RunFightResult result = outcome.Result == "Won" ? RunFightResult.Won
                : outcome.Result == "Lost" ? RunFightResult.Lost
                : RunFightResult.Tied;
            bool debugFight = match.DebugScenario != null || match.NpcConcededForTest || match.HumanDefeatedForTest;
            LocalDuelsFightFacts facts = result == RunFightResult.Won
                ? ExtractFightFacts(match, LocalLadder.Profile?.RunOf(definition))
                : null;
            pendingSettlement = (activeFightId, result, match.HumanConceded, debugFight, facts);
            firstAttempt = true;
        }
        if (!firstAttempt && !forceRetry) return;
        if (!TryFlushPendingSettlement(refreshOnDeferred: false))
            nextSettlementRetryAt = UnityEngine.Time.realtimeSinceStartup + 2f;
    }

    private static LocalDuelsFightFacts ExtractFightFacts(NativeMatch match, RunState currentRun)
    {
#if ENGINE_SOURCE
        if (match?.Game?.HistoryFacts == null || currentRun == null || definition == null) return null;
        return DuelsAchievements.ExtractFightFacts(match.Game.HistoryFacts, match.Game.Player1.Id,
            currentRun.SignatureTreasure, definition.ActiveTreasuresFor(currentRun.Class));
#else
        return null;
#endif
    }

    private static bool TryFlushPendingSettlement(bool refreshOnDeferred = true)
    {
        if (!(pendingSettlement is { } pending)) return true;
        LocalProfile profile = LocalLadder.Profile;
        if (profile == null) return false;
        try
        {
            int featsBefore = profile.DuelsFeatCount;
            RunState updated = profile.ResolveRunFight(engine, pending.FightId, pending.Result, out _,
                conceded: pending.Conceded, debugFight: pending.DebugFight, duelsFacts: pending.Facts);
            pendingSettlement = null;
            bool matchedActiveFight = activeFightId == pending.FightId;
            if (matchedActiveFight)
                fightSettled = true;
            var featRewards = profile.DuelsFeatRewardsSince(featsBefore);
            if ((updated != null && updated.Status != RunStatus.Active) || featRewards.Dust)
                NativeCrafting.RefreshProfileDust(profile);
            if (featRewards.HeroSkin && CollectionManager.Get() != null)
            {
                try { NativeUIProbe.RefreshHeroSkins(); }
                catch (Exception error) { log?.LogWarning("DUELS hero skins refresh: " + error.Message); }
            }
            if (featRewards.CardBack)
            {
                try { NativeUIProbe.RefreshCardBacks(); }
                catch (Exception error) { log?.LogWarning("DUELS card backs refresh: " + error.Message); }
            }
            log?.LogInfo("DUELS fight settled id=" + pending.FightId + " result=" + pending.Result
                + " record=" + updated?.BossesDefeated + "-" + updated?.Losses + " status=" + updated?.Status);
            RepublishServerKey("settle");
            LocalLadder.RewardPresentationComplete();
            if (refreshOnDeferred && !matchedActiveFight && activeFightId == null && IsDuelsAdventureActive
                && SceneMgr.IsInitialized() && !SceneMgr.Get().IsTransitionNowOrPending())
                Open(showLobby: false);
            return true;
        }
        catch (Exception error)
        {
            log?.LogError("DUELS settle failed (will retry): " + error);
            return false;
        }
    }

    internal static bool FlushFailedStart()
    {
        if (failedFightId == null) return true;
        LocalProfile profile = LocalLadder.Profile;
        if (profile == null) return false;
        try
        {
            profile.CancelRunFight(definition, failedFightId);
            failedFightId = null;
            return true;
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS failed start flush deferred: " + error.Message);
            return false;
        }
    }

    // Starts a Duels run programmatically (used by NativeDuelsDeck confirmation and test-control helpers).
    internal static RunState StartRunWithDeck(string cls, string heroPower, string signatureTreasure, IReadOnlyList<string> deck,
        long? seed = null, bool? heroic = null, IReadOnlyList<int> cardPremiums = null)
    {
        EnsureLoaded();
        LocalProfile profile = LocalLadder.Profile ?? throw new InvalidOperationException("No save is loaded.");
        bool isHeroic = heroic ?? draftHeroic;
        long runSeed = seed ?? (DateTime.UtcNow.Ticks ^ Environment.TickCount);
        RunState state = profile.StartDuelsRun(engine, cls, heroPower, signatureTreasure, deck, runSeed, CardSetOf, isHeroic, cardPremiums);
        draftClass = null;
        draftHero = null;
        draftHeroPower = null;
        draftSignature = null;
        lobbyPending = false;
        RepublishServerKey("start");
        log?.LogInfo("DUELS run started heroic=" + state.Heroic + " class=" + cls + " hp=" + heroPower + " sig=" + signatureTreasure + " seed=" + state.Seed);
        return state;
    }

    internal static void StartNextFight()
    {
        EnsureLoaded();
        LocalProfile profile = LocalLadder.Profile ?? throw new InvalidOperationException("No save is loaded.");
        if (OwnsMatch) throw new InvalidOperationException("A Duels fight is already staged.");
        bool hadPendingSettlement = pendingSettlement != null;
        if (!TryFlushPendingSettlement(refreshOnDeferred: false))
            throw new InvalidOperationException("The last Duels match result has not finished saving yet.");
        if (hadPendingSettlement)
        {
            RunState settledRun = profile.RunOf(definition);
            if (settledRun == null || settledRun.Status != RunStatus.Active || settledRun.Offer != null)
            {
                Open(showLobby: false);
                return;
            }
        }
        if (!FlushFailedStart()) throw new InvalidOperationException("The last Duels fight is still marked on the save.");

        LocalDuelsFight fight = profile.BeginDuelsFight(engine, matchmaker);
        try
        {
            if (fight.Spec.NpcCardBack <= 0 && !string.IsNullOrEmpty(fight.Opponent?.PersonaId))
            {
                try
                {
                    fight.Spec.NpcCardBack = DuelsNpcCosmetics.CardBack(
                        fight.Opponent.PersonaId,
                        DuelsNpcCosmetics.StarIndex(fight.Opponent.Wins, definition.MaxWins),
                        NpcWorldRuntime.World?.Catalogs?.Cosmetics?.CardBacks,
                        ClientBridge.NativeCardBackKnown);
                }
                catch (Exception error)
                {
                    fight.Spec.NpcCardBack = 0;
                    log?.LogWarning("DUELS NPC card back unavailable: " + error.Message);
                }
            }
            NativeMatch prepared = ClientBridge.PrepareRunMatch(fight.Spec, Environment.TickCount & 0x7fffffff);
            string petCardId = null;
            if (!string.IsNullOrEmpty(fight.Opponent?.PersonaId))
            {
                try
                {
                    NpcPet pet = DuelsNpcCosmetics.Pet(
                        fight.Opponent.PersonaId,
                        fight.Opponent.ArchetypeId,
                        fight.Opponent.Wins,
                        definition.MaxWins,
                        NpcPetSeats.Families(LocalShop.Default));
                    petCardId = pet?.CardId;
                }
                catch (Exception error)
                {
                    log?.LogWarning("DUELS NPC pet unavailable: " + error.Message);
                }
                try
                {
                    prepared.OpponentPremiumSeat = DuelsNpcCosmetics.PremiumSeat(
                        fight.Opponent.PersonaId,
                        fight.Opponent.ArchetypeId,
                        fight.Opponent.PersonalityId,
                        fight.Opponent.Wins,
                        definition.MaxWins);
                }
                catch (Exception error)
                {
                    log?.LogWarning("DUELS NPC premium seat unavailable: " + error.Message);
                }
            }
            prepared.OpponentPetCard = NativeOpponentPetsOption.Gate(petCardId);
            log?.LogInfo("DUELS fight " + fight.Id + " opp=" + fight.Opponent.Name + " (" + fight.Opponent.Class + " "
                + fight.Opponent.Wins + "-" + fight.Opponent.Losses + ") hp=" + fight.Spec.PlayerStartingHealth + "/" + fight.Spec.NpcStartingHealth
                + " deck=" + fight.Spec.PlayerDeck.Count + "/" + fight.Spec.NpcDeck.Count
                + " cardBack=" + fight.Spec.NpcCardBack + " pet=" + (prepared.OpponentPetCard ?? "-"));
            DebugScenario scenario = null;
#if !SOLOSTONE_RELEASE
            scenario = DebugScenario.Read(null, message => log?.LogWarning(message), ClientBridge.ClientKnowsCard, DebugScenario.RunId, NativeTestControl.DiagnosticsEnabled);
#endif
            activeFightId = fight.Id;
            activeFightMatch = prepared;
            fightSettled = false;
            endScreenSaveAttempts = 0;
            ClientBridge.StartRunMatch(prepared, "duels:" + fight.Id, scenario);
        }
        catch
        {
            FailActiveFight(fight.Id);
            throw;
        }
    }

    internal static Dictionary<string, object> TestView()
    {
        var view = new Dictionary<string, object>();
        view["enabled"] = Enabled;
        if (!Enabled) return view;
        LocalProfile profile = LocalLadder.Profile;
        RunState run = profile?.RunOf(definition);
        view["active"] = run != null && run.Status == RunStatus.Active;
        view["ownsMatch"] = OwnsMatch;
        view["activeFightId"] = activeFightId;
        view["fightSettled"] = fightSettled;
        view["lobbyOpen"] = NativeDuelsLobbyUI.IsOpen;
        view["entryOpen"] = NativeDuelsEntryUI.IsOpen;
        view["heroicFee"] = DraftRules.For(ArenaMode.Underground).EntryGold;
        view["pendingHeroic"] = profile != null && profile.HasPendingHeroicDuels(definition);
        view["pendingHeroicHeroes"] = profile == null ? new List<string>() : profile.PendingHeroicDuelsHeroes(definition).ToList();
        LocalDuelsDraft savedDraft = profile?.PendingDuelsDraftOf(definition);
        view["hasPendingDraft"] = savedDraft != null;
        view["pendingDraftCount"] = savedDraft?.Cards?.Count ?? 0;
        view["casualRating"] = profile?.DuelsCasualRating(definition) ?? 0;
        view["paidRating"] = profile?.DuelsPaidRating(definition) ?? 0;
        view["bestRunWins"] = profile?.DuelsBestRunWins(definition) ?? 0;
        view["deckStep"] = NativeDuelsDeck.StepActive;
        view["deckCount"] = NativeDuelsDeck.CurrentCardCount;
        view["requiredDeckSize"] = NativeDuelsDeck.RequiredDeckSize;
        view["lentCount"] = NativeDuelsDeck.LentCount;
        view["vaultVisible"] = IsDuelsAdventureActive && AdventureDungeonCrawlDisplay.Get() != null
            && AdventureDungeonCrawlDisplay.Get().gameObject.activeInHierarchy;
        if (activeFightMatch?.Encounter != null)
        {
            view["playerScriptDataNum1"] = activeFightMatch.Encounter.PlayerScriptDataNum1;
            view["npcScriptDataNum1"] = activeFightMatch.Encounter.NpcScriptDataNum1;
        }
        if (run != null)
        {
            view["status"] = run.Status.ToString();
            view["class"] = run.Class;
            view["hero"] = run.Hero;
            view["heroPower"] = run.HeroPower;
            view["signatureTreasure"] = run.SignatureTreasure;
            view["wins"] = run.BossesDefeated;
            view["losses"] = run.Losses;
            view["heroic"] = run.Heroic;
            view["health"] = engine.FightStartHealth(run);
            view["deckCount"] = NativeDuelsDeck.StepActive ? NativeDuelsDeck.CurrentCardCount : run.Deck.Count;
            view["passives"] = run.Passives.ToList();
            view["offer"] = run.Offer?.Kind.ToString();
        }
        return view;
    }

    // ---- Harmony patches --------------------------------------------------------------------------------------------

    private static void AdventureSceneAwake(AdventureConfig __instance)
    {
        if (!openingDuels || !Enabled) return;
        openingDuels = false;
        __instance.SetSelectedAdventureMode((AdventureDbId)definition.Client.Adventure, (AdventureModeDbId)definition.Client.Mode);
        RunState activeRun = LocalLadder.Profile?.RunOf(definition);
        bool hasActive = activeRun != null && (activeRun.Status == RunStatus.Active || !activeRun.RunEndSeen);
        var sub = hasActive || LocalLadder.Profile?.UnshownRunRewards(definition).Count > 0
            ? Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL
            : Assets.AdventureData.Adventuresubscene.ADVENTURER_PICKER;
        __instance.ResetSubScene(sub);
        RepublishServerKey("sceneAwake");
        log?.LogInfo("DUELS scene awake: jumped to adventure=" + definition.Client.Adventure + " subscene=" + sub);
    }

    private static void GetDuelsMission(ref ScenarioDbId __result)
    {
        if (IsDuelsAdventureActive && __result == ScenarioDbId.INVALID)
            __result = (ScenarioDbId)definition.Client.Scenario;
    }

    private static bool ShouldDisplayAdventure(AdventureDbId adventureId, ref bool __result)
    {
        if (!Enabled || (int)adventureId != definition.Client.Adventure) return true;
        var config = AdventureConfig.Get();
        if (config != null && config.CurrentSubScene == Assets.AdventureData.Adventuresubscene.CHOOSER)
        {
            __result = false;
            return false;
        }
        __result = openingDuels || IsDuelsAdventureActive;
        return false;
    }

    private static bool CanPlayMode(AdventureDbId adventureId, AdventureModeDbId modeId, ref bool __result)
    {
        if (!Enabled || (int)adventureId != definition.Client.Adventure) return true;
        __result = (int)modeId == definition.Client.Mode;
        return false;
    }

    private static bool OwnsWing(int wing, ref bool __result)
    {
        if (!Enabled || !definition.Client.AllWings().Contains(wing)) return true;
        __result = true;
        return false;
    }

    private static bool WingEventActive(int wing, ref bool __result)
    {
        if (!Enabled || !definition.Client.AllWings().Contains(wing)) return true;
        __result = true;
        return false;
    }

    private static bool CanPlayScenario(int scenarioID, ref bool __result)
    {
        if (!Enabled || scenarioID != definition.Client.Scenario) return true;
        __result = true;
        return false;
    }

    private static void HeroPowersExist(AdventureDbId adventure, ref bool __result)
    {
        if (Enabled && (int)adventure == definition.Client.Adventure) __result = true;
    }

    private static void FilterGuestHeroes(ref List<AdventureGuestHeroesDbfRecord> __result)
    {
        if (!IsDuelsAdventureActive || __result == null) return;
        LocalProfile profile = LocalLadder.Profile;
        bool useHeroicPool = profile != null && profile.HasPendingHeroicDuels(definition);
        var allowed = useHeroicPool
            ? new HashSet<int>(profile.PendingHeroicDuelsHeroes(definition).Select(Dbf))
            : new HashSet<int>(definition.Classes.Where(c => c.Hero != null).Select(c => Dbf(c.Hero)));
        int before = __result.Count;
        __result = __result.Where(row => {
            if (row == null) return false;
            GuestHeroDbfRecord guest = GameDbf.GuestHero?.GetRecord(row.GuestHeroId);
            int cardId = guest != null ? guest.CardId : row.GuestHeroId;
            return allowed.Contains(cardId);
        }).ToList();
        log?.LogInfo("DUELS guest heroes filtered (" + (useHeroicPool ? "heroic-4" : "casual-all") + "): " + before + " -> " + __result.Count);
    }

    private static void FilterLoadoutOption(AdventureOptionWidget __instance, ref bool __1, ref string __2)
    {
        if (!IsDuelsAdventureActive) return;
        if (!(__instance is AdventureDungeonCrawlTreasureOption || __instance is AdventureDungeonCrawlHeroPowerOption)) return;
        try
        {
            long dbId = (long)AccessTools.Field(typeof(AdventureOptionWidget), "m_databaseId").GetValue(__instance);
            if (dbId == 0) return;
            string cardId = CardIdFromDbf((int)dbId);
            bool admitted = !string.IsNullOrEmpty(cardId) && definition.Classes.Any(c =>
                c.HeroPowers.Contains(cardId) || c.SignatureTreasures.Contains(cardId));
            if (admitted)
            {
                __1 = false;
                __2 = string.Empty;
            }
            else
            {
                __1 = true;
                __2 = "Season 1";
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS option lock check failed: " + error.Message);
        }
    }

    private static void HeroCardIdForDuels(ref string __result)
    {
        if (!IsDuelsAdventureActive) return;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        string hero = run != null && (run.Status == RunStatus.Active || !run.RunEndSeen) ? run.Hero : draftHero;
        if (!string.IsNullOrEmpty(hero)) __result = hero;
    }

    private static bool HeroPickerConfirmed(AbsDeckPickerTrayDisplay __instance)
    {
        if (!IsDuelsAdventureActive) return true;
        var guestPicker = __instance as GuestHeroPickerTrayDisplay;
        if (guestPicker == null) return true;
        var selected = Traverse.Create(guestPicker).Field("m_selectedHeroButton").GetValue() as HeroPickerButton;
        string heroId = selected == null ? null
            : Traverse.Create(selected).Field("m_fullDef").Property("EntityDef").Method("GetCardId").GetValue<string>();
        if (string.IsNullOrEmpty(heroId)) return false;
        RunClassStart cls = definition.Classes.FirstOrDefault(c => c.Hero == heroId);
        if (cls == null) return false;
        draftClass = cls.Class;
        draftHero = cls.Hero;
        draftHeroPower = null;
        draftSignature = null;
        log?.LogInfo("DUELS hero picked class=" + draftClass + " hero=" + draftHero + " -> PlayGame()");
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetPlayButtonEnabled")?.Invoke(__instance, new object[] { false });
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetHeroButtonsEnabled")?.Invoke(__instance, new object[] { false });
        AccessTools.Method(__instance.GetType(), "PlayGame")?.Invoke(__instance, null);
        return false;
    }

    private static bool HeroPowerSelected(long heroPowerDbId)
    {
        if (!IsDuelsAdventureActive) return true;
        string cardId = CardIdFromDbf((int)heroPowerDbId);
        if (!string.IsNullOrEmpty(cardId))
        {
            draftHeroPower = cardId;
            log?.LogInfo("DUELS hero power picked " + draftHeroPower);
        }
        return true;
    }

    private static bool SignatureSelected(long treasureLoadoutDbId)
    {
        if (!IsDuelsAdventureActive) return true;
        string cardId = CardIdFromDbf((int)treasureLoadoutDbId);
        if (!string.IsNullOrEmpty(cardId))
        {
            draftSignature = cardId;
            log?.LogInfo("DUELS signature treasure picked " + draftSignature);
        }
        return true;
    }

    private static bool GoToNextLoadout(AdventureDungeonCrawlDisplay __instance)
    {
        if (!IsDuelsAdventureActive) return true;
        RunState activeRun = LocalLadder.Profile?.RunOf(definition);
        if (activeRun != null && activeRun.Status == RunStatus.Active) return true;
        if (string.IsNullOrEmpty(draftClass) || string.IsNullOrEmpty(draftHeroPower) || string.IsNullOrEmpty(draftSignature))
            return true;

        OpenDuelsDeckbuilder();
        return false;
    }

    private static void OpenDuelsDeckbuilder(IEnumerable<string> initialCards = null, IEnumerable<int> initialPremiums = null)
    {
        LocalProfile currentProfile = LocalLadder.Profile;
        if (currentProfile != null && currentProfile.HasProtectedRun(definition))
        {
            log?.LogWarning("DUELS deckbuilder refused: incompatible saved run protected");
            ShowIncompatibleSavePopup();
            return;
        }
        if (!Enum.TryParse(draftClass, out CardClass heroClass))
            throw new InvalidOperationException("Unsupported Duels class: " + draftClass);
        var legalSets = new HashSet<int>(definition.LegalSets);
        var legalCards = EngineCards.All
            .Where(c => c.Collectible && c.Implemented && c.Type != CardType.HERO
                && LocalDecks.IsAllowedInDeck(c, heroClass)
                && legalSets.Contains((int)c.Set)
                && !definition.Denylist.Contains(c.Id))
            .Select(c => c.Id)
            .ToList();

        NativeDuelsDeck.Open(draftHero, draftClass, draftHeroPower, draftSignature, definition.StartingDeckSize, legalCards, definition.LegalSets,
            (cards, premiums) => {
                try
                {
                    StartRunWithDeck(draftClass, draftHeroPower, draftSignature, cards, heroic: draftHeroic, cardPremiums: premiums);
                    return true;
                }
                catch (Exception error)
                {
                    log?.LogError("DUELS start run failed: " + error);
                    UIStatus.Get()?.AddError("Could not start Duels run: " + error.Message);
                    return false;
                }
            },
            (cards, premiums) => {
                try
                {
                    LocalProfile profile = LocalLadder.Profile;
                    if (profile == null)
                    {
                        UIStatus.Get()?.AddError("Could not save Duels deck draft: no save is loaded.");
                        return false;
                    }
                    if (profile.HasProtectedRun(definition))
                    {
                        log?.LogWarning("DUELS draft save skipped: incompatible saved run protected");
                        UIStatus.Get()?.AddError("Your saved Duels run is from a newer version and was kept untouched.");
                        return true;
                    }
                    profile.SavePendingDuelsDraft(engine, draftHeroic, draftClass, draftHero, draftHeroPower, draftSignature, cards, premiums);
                    UIStatus.Get()?.AddInfo("Duels deck saved (" + cards.Count + "/" + definition.StartingDeckSize + "). Return to Duels to finish.");
                    log?.LogInfo("DUELS draft saved class=" + draftClass + " cards=" + cards.Count + "/" + definition.StartingDeckSize);
                    return true;
                }
                catch (Exception error)
                {
                    log?.LogError("DUELS draft save failed: " + error.Message);
                    UIStatus.Get()?.AddError("Could not save Duels deck draft: " + error.Message);
                    return false;
                }
            },
            initialCards,
            initialPremiums,
            afterConfirm: () => Open(showLobby: false),
            afterPause: () => NativeModesMenu.Open(),
            aborted: () => NativeModesMenu.Open());
    }

    private static bool SuppressBossIntro(AdventureDungeonCrawlPlayMat __instance, ref IEnumerator __result)
    {
        if (!IsDuelsAdventureActive) return true;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        bool canPlay = run != null && run.Status == RunStatus.Active && run.Offer == null;
        bool isTerminal = run != null && run.Status != RunStatus.Active;
        __result = DuelsRunReady(__instance, canPlay, isTerminal);
        return false;
    }

    private static IEnumerator DuelsRunReady(AdventureDungeonCrawlPlayMat mat, bool canPlay, bool isTerminal)
    {
        yield return null;
        try
        {
            var playBtn = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_playButton")?.GetValue(mat) as PlayButton;
            if (playBtn != null)
            {
                if (canPlay) playBtn.gameObject.SetActive(true);
                else if (isTerminal) playBtn.gameObject.SetActive(false);
            }
            if (isTerminal)
            {
                var display = AdventureDungeonCrawlDisplay.Get();
                var retireBtn = display == null ? null
                    : AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_retireButton")?.GetValue(display) as UnityEngine.GameObject;
                if (retireBtn != null) retireBtn.SetActive(false);
            }
            AccessTools.Method(typeof(AdventureDungeonCrawlPlayMat), "EnablePlayButton", new[] { typeof(bool) })
                ?.Invoke(mat, new object[] { canPlay });
            log?.LogInfo("DUELS play mat ready: playEnabled=" + canPlay + " terminal=" + isTerminal);
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS play button setup failed: " + error.Message);
        }
    }

    private static readonly List<UnityEngine.Renderer> hiddenPickerRenderers = new List<UnityEngine.Renderer>();

    private static void SyncGuestPickerVisibility()
    {
        if (!IsDuelsAdventureActive)
        {
            hiddenPickerRenderers.Clear();
            return;
        }
        var picker = GuestHeroPickerTrayDisplay.Get();
        if (picker == null)
        {
            hiddenPickerRenderers.Clear();
            return;
        }
        bool shouldHide = lobbyPending || resumeDraftPopupPending || resumeDraftPopupOpen
            || NativeDuelsLobbyUI.IsOpen || NativeDuelsEntryUI.IsOpen;
        if (shouldHide)
        {
            foreach (var r in picker.GetComponentsInChildren<UnityEngine.Renderer>(true))
            {
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    hiddenPickerRenderers.Add(r);
                }
            }
        }
        else if (hiddenPickerRenderers.Count > 0)
        {
            foreach (var r in hiddenPickerRenderers)
                if (r != null) r.enabled = true;
            hiddenPickerRenderers.Clear();
        }
    }

    private static void DismissResumePopupWithoutClearing()
    {
        resumeDraftGeneration++;
        AlertPopup popup = resumeDraftDialog;
        resumeDraftPopupOpen = false;
        resumeDraftDialog = null;
        try { if (popup != null) popup.Hide(); } catch { }
        NativeModesMenu.Open();
    }

    private static bool ResumePopupGoBack(AlertPopup __instance)
    {
        if (!resumeDraftPopupOpen || __instance == null || !ReferenceEquals(__instance, resumeDraftDialog)) return true;
        DismissResumePopupWithoutClearing();
        return false;
    }

    [HarmonyPriority(Priority.Last)]
    private static bool BeforeEscape(ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal) return false;
        if (NativeDuelsDeck.StepActive)
        {
            if (DialogManager.Get()?.ShowingDialog() == true
                || GameMenu.Get()?.GameMenuIsShown() == true
                || OptionsMenu.Get()?.IsShown() == true
                || SoundOptionsMenu.Get()?.IsShown() == true
                || UniversalInputManager.Get()?.IsTextInputActive() == true
                || (CraftingManager.IsInitialized && CraftingManager.Get() != null && CraftingManager.GetIsInCraftingMode()))
                return true;
            if (NativeDuelsDeck.HandleEscape())
            {
                __result = true;
                return false;
            }
            return true;
        }
        if (!IsDuelsAdventureActive) return true;
        if (resumeDraftPopupOpen)
        {
            DismissResumePopupWithoutClearing();
            __result = true;
            return false;
        }
        if (ShowingDuelsChest)
        {
            __result = true;
            return false;
        }
        if (DialogManager.Get()?.ShowingDialog() == true
            || GameMenu.Get()?.GameMenuIsShown() == true
            || OptionsMenu.Get()?.IsShown() == true
            || SoundOptionsMenu.Get()?.IsShown() == true
            || UniversalInputManager.Get()?.IsTextInputActive() == true)
            return true;
        if (NativeDuelsEntryUI.IsOpen)
        {
            NativeDuelsEntryUI.Dismiss();
            __result = true;
            return false;
        }
        if (NativeDuelsLobbyUI.IsOpen)
        {
            NativeDuelsLobbyUI.Dismiss();
            NativeModesMenu.Open();
            __result = true;
            return false;
        }
        if (NativeDuelsVaultUI.CloseDeckTrayIfOpen())
        {
            __result = true;
            return false;
        }
        if (Navigation.GoBack())
        {
            __result = true;
            return false;
        }
        return true;
    }

    private static bool GuestHeroPickerBack(ref bool __result)
    {
        if (!IsDuelsAdventureActive) return true;
        if (NativeDuelsEntryUI.IsOpen)
        {
            NativeDuelsEntryUI.Dismiss();
            Navigation.Push(GuestHeroPickerTrayDisplay.OnNavigateBack);
            __result = true;
            return false;
        }
        if (NativeDuelsLobbyUI.IsOpen)
        {
            NativeDuelsLobbyUI.Dismiss();
            NativeModesMenu.Open();
            __result = true;
            return false;
        }
        if (LocalLadder.Profile?.HasPendingHeroicDuels(definition) == true)
            NativeModesMenu.Open();
        else
        {
            draftHeroic = false;
            lobbyPending = true;
            Navigation.Push(GuestHeroPickerTrayDisplay.OnNavigateBack);
        }
        __result = true;
        return false;
    }

    private static bool DuelsSubSceneGoBack(AdventureConfig __instance)
    {
        if (!IsDuelsAdventureActive) return true;
        var stack = Traverse.Create(__instance).Field("m_SubSceneBackStack").GetValue() as Stack<Assets.AdventureData.Adventuresubscene>;
        if (stack != null && stack.Count > 0) return true;
        if (LocalLadder.Profile?.HasPendingHeroicDuels(definition) == true)
            NativeModesMenu.Open();
        else
        {
            draftHeroic = false;
            lobbyPending = true;
        }
        return false;
    }

    private static bool SafeRemoveSubScene(AdventureConfig __instance)
    {
        if (!IsDuelsAdventureActive) return true;
        var stack = Traverse.Create(__instance).Field("m_SubSceneBackStack").GetValue() as Stack<Assets.AdventureData.Adventuresubscene>;
        return stack != null && stack.Count > 0;
    }

    private static void RetireSupported(AdventureDataDbfRecord __instance, ref bool __result)
    {
        if (__result || !Enabled || __instance == null) return;
        if (__instance.AdventureId == definition.Client.Adventure && __instance.ModeId == definition.Client.Mode)
            __result = true;
    }

    internal static void RequestRetire()
    {
        if (!IsDuelsAdventureActive) return;
        var display = AdventureDungeonCrawlDisplay.Get();
        if (display == null || DialogManager.Get()?.ShowingDialog() == true) return;
        LocalProfile profile = LocalLadder.Profile;
        RunState run = profile?.RunOf(definition);
        if (run == null || run.Status != RunStatus.Active) return;
        bool queued = DialogManager.Get().ShowUniquePopup(new AlertPopup.PopupInfo {
            m_id = "SoloStone.Duels.Retire",
            m_headerText = NativeStrings.Get("GLUE_ADVENTURE_DUNGEON_CRAWL_RETIRE_CONFIRMATION_HEADER", "Retire Run?"),
            m_text = NativeStrings.Get("GLUE_ADVENTURE_DUNGEON_CRAWL_RETIRE_CONFIRMATION_BODY", "Are you sure you want to retire this run?"),
            m_showAlertIcon = true,
            m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
            m_responseCallback = (response, _) => HandleExternalRetirePopupResponse(display, response),
        });
        if (queued)
            NativeDuelsVaultUI.SetRetireButtonVisible(false);
    }

    private static void HandleExternalRetirePopupResponse(AdventureDungeonCrawlDisplay display, AlertPopup.Response response)
    {
        if (response == AlertPopup.Response.CANCEL)
        {
            NativeDuelsVaultUI.SetRetireButtonVisible(true);
            return;
        }
        if (response == AlertPopup.Response.CONFIRM)
            ConfirmRetire(display);
    }

    private static bool RetireAnswered(AdventureDungeonCrawlDisplay __instance, AlertPopup.Response response)
    {
        if (!IsDuelsAdventureActive) return true;
        if (response == AlertPopup.Response.CANCEL)
        {
            NativeDuelsVaultUI.SetRetireButtonVisible(true);
            return true;
        }
        if (response == AlertPopup.Response.CONFIRM)
            ConfirmRetire(__instance);
        return false;
    }

    private static void ConfirmRetire(AdventureDungeonCrawlDisplay display)
    {
        try
        {
            draftClass = null;
            draftHero = null;
            draftHeroPower = null;
            draftSignature = null;
            LocalProfile profile = LocalLadder.Profile;
            RunState run = profile?.RunOf(definition);
            if (run != null && run.Status == RunStatus.Active)
            {
                profile.RetireRun(engine);
                RepublishServerKey("retire");
                NativeCrafting.RefreshProfileDust(profile);
                log?.LogInfo("DUELS run retired");
            }
            Open(showLobby: true);
        }
        catch (Exception error)
        {
            log?.LogError("DUELS retire failed: " + error.Message);
            UIStatus.Get()?.AddError("Could not retire Duels run: " + error.Message);
            NativeDuelsVaultUI.SetRetireButtonVisible(true);
            try
            {
                var nativeBtn = display == null ? null
                    : AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_retireButton")?.GetValue(display) as UnityEngine.GameObject;
                if (nativeBtn != null) nativeBtn.SetActive(true);
            }
            catch { }
        }
    }

    private static string CurrentLoadoutStateName(AdventureDungeonCrawlDisplay display)
    {
        if (display == null) return null;
        return AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_currentLoadoutState")?.GetValue(display)?.ToString();
    }

    private static void ClearSelectedLoadoutTreasure(AdventureDungeonCrawlDisplay display)
    {
        draftHeroPower = null;
        draftSignature = null;
        if (display == null) return;
        try
        {
            var data = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_dungeonCrawlData")?.GetValue(display);
            if (data != null)
                AccessTools.Property(data.GetType(), "SelectedLoadoutTreasureDbId")?.SetValue(data, 0L, null);
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS clear loadout treasure failed: " + error.Message);
        }
    }

    private static bool HandleLoadoutStepBack(AdventureDungeonCrawlDisplay display)
    {
        if (display == null) return false;
        string state = CurrentLoadoutStateName(display);
        if (state == "HEROPOWER")
        {
            ClearSelectedLoadoutTreasure(display);
            display.EnableBackButton(true);
            return false; // Let native step back to TREASURE.
        }
        if (state == "TREASURE")
        {
            draftSignature = null;
            draftHeroPower = null;
            draftHero = null;
            draftClass = null;
            AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "GoToHeroSelectSubscene")?.Invoke(display, null);
            display.EnableBackButton(true);
            return true;
        }
        return false;
    }

    private static bool LoadoutNavigateBack()
    {
        if (!IsDuelsAdventureActive) return true;
        var display = AdventureDungeonCrawlDisplay.Get();
        string state = CurrentLoadoutStateName(display);
        if (state == "HEROPOWER")
        {
            ClearSelectedLoadoutTreasure(display);
            return true;
        }
        if (state == "TREASURE")
            return !HandleLoadoutStepBack(display);
        return true;
    }

    private static bool DisplayBack()
    {
        if (!IsDuelsAdventureActive) return true;
        var display = AdventureDungeonCrawlDisplay.Get();
        string state = CurrentLoadoutStateName(display);
        if (state == "HEROPOWER")
        {
            ClearSelectedLoadoutTreasure(display);
            return true;
        }
        if (state == "TREASURE")
        {
            HandleLoadoutStepBack(display);
            return false;
        }
        NativeModesMenu.Open();
        return false;
    }

    private static bool NavigateBack(ref bool __result)
    {
        if (!IsDuelsAdventureActive) return true;
        var display = AdventureDungeonCrawlDisplay.Get();
        string state = CurrentLoadoutStateName(display);
        if (state == "HEROPOWER")
        {
            ClearSelectedLoadoutTreasure(display);
            return true;
        }
        if (state == "TREASURE")
        {
            HandleLoadoutStepBack(display);
            __result = true;
            return false;
        }
        NativeModesMenu.Open();
        __result = true;
        return false;
    }

    private static void PreviewScalingTreasure(Actor shownActor, EntityDef entityDef)
    {
        if (!IsDuelsAdventureActive || shownActor == null || entityDef == null) return;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        if (run == null) return;
        var adj = DuelsOpponent.PreviewAdjustments(
            entityDef.GetCardId(), run.BossesDefeated, run.CompletedMatches,
            entityDef.GetCost(), entityDef.GetATK(), entityDef.GetHealth());
        if (!adj.HasValue) return;
        try
        {
            EntityDef preview = entityDef.Clone();
            preview.SetTag(GAME_TAG.TAG_SCRIPT_DATA_NUM_1, adj.Value.ScriptDataNum1);
            if (adj.Value.Cost != entityDef.GetCost()) preview.SetTag(GAME_TAG.COST, adj.Value.Cost);
            if (adj.Value.Atk != entityDef.GetATK()) preview.SetTag(GAME_TAG.ATK, adj.Value.Atk);
            if (adj.Value.Health != entityDef.GetHealth()) preview.SetTag(GAME_TAG.HEALTH, adj.Value.Health);
            shownActor.SetEntityDef(preview);
            shownActor.UpdateAllComponents();
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS scaling preview failed for " + entityDef.GetCardId() + ": " + error.Message);
        }
    }

    private static bool FindGameWithHero(int missionId)
    {
        if (!Enabled || missionId != definition.Client.Scenario) return true;
        try
        {
            StartNextFight();
            return false;
        }
        catch (Exception error)
        {
            ReportFightStartFailure(error, reopenIfOutsideAdventure: false);
            return false;
        }
    }

    private static void EndScreenShowing(EndGameScreen __instance)
    {
        if (!OwnsMatch || __instance == null) return;
        foreach (string ready in new[] { "m_netCacheReady", "m_achievesReady", "m_rewardsLoaded" })
            AccessTools.Field(typeof(EndGameScreen), ready)?.SetValue(__instance, true);
        foreach (string none in new[] { "m_shouldShowRankChange", "m_shouldShowRankedCardBackProgress", "m_shouldShowRewardXpGains" })
            AccessTools.Field(typeof(EndGameScreen), none)?.SetValue(__instance, false);
    }

    private static void EndScreenShown(EndGameScreen __instance)
    {
        if (!OwnsMatch || __instance?.m_hitbox == null) return;
        if (UniversalInputManager.UsePhoneUI)
        {
            var continueComp = AccessTools.Field(typeof(EndGameScreen), "m_continueText")?.GetValue(__instance) as UnityEngine.Component;
            if (continueComp != null) continueComp.gameObject.SetActive(true);
        }
        string shownFight = activeFightId;
        __instance.m_hitbox.AddEventListener(UIEventType.RELEASE, _ => {
            if (activeFightId == shownFight) EndScreenContinue();
        });
    }

    private static void BannerWithoutXp(EndGameTwoScoop __instance, ref bool showXPBar)
    {
        if (OwnsMatch && __instance == EndGameScreen.Get()?.m_twoScoop) showXPBar = false;
    }

    private static bool NoPetEndgame(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return false;
    }

    private static string bannerSyncedFight;
    private static float chestWaitStartedAt;
    private static string chestWaitReceiptId;
    private static readonly System.Reflection.FieldInfo PlayMatField = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat");
    private static readonly System.Reflection.FieldInfo SubsceneCompleteField = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_subsceneTransitionComplete");

    private static void PollDuelsPopups(LocalProfile profile, RunState run)
    {
        if (!IsDuelsAdventureActive || openingDuels || SceneMgr.Get().IsTransitionNowOrPending() || GameUtils.IsAnyTransitionActive()) return;
        var dm = DialogManager.Get();
        if (dm == null || dm.ShowingDialog()) return;

        if (!rewardPopupOpen && !ShowingDuelsChest)
        {
            var receipts = profile.UnshownRunRewards(definition);
            bool needsRunEnd = run != null && run.Status != RunStatus.Active && !run.RunEndSeen;
            if (receipts.Count > 0 || needsRunEnd)
            {
                var primary = receipts.Count > 0 ? receipts[0] : null;
                if (primary != null)
                {
                    AdventureDungeonCrawlDisplay display = AdventureDungeonCrawlDisplay.Get();
                    var mat = display == null ? null : PlayMatField?.GetValue(display) as AdventureDungeonCrawlPlayMat;
                    bool playMatReady = display != null && mat != null
                        && SubsceneCompleteField?.GetValue(mat) is bool done && done;
                    bool popupsReady = PopupDisplayManager.Get()?.RewardPopups != null;
                    if (!playMatReady || !popupsReady)
                    {
                        float now = UnityEngine.Time.realtimeSinceStartup;
                        if (chestWaitStartedAt <= 0f || !string.Equals(chestWaitReceiptId, primary.Id, StringComparison.Ordinal))
                        {
                            chestWaitStartedAt = now;
                            chestWaitReceiptId = primary.Id;
                            return;
                        }
                        if (now - chestWaitStartedAt < 5f)
                            return;
                    }
                    chestWaitStartedAt = 0f;
                    chestWaitReceiptId = null;
                }
                else
                {
                    chestWaitStartedAt = 0f;
                    chestWaitReceiptId = null;
                }
                rewardPopupOpen = true;
                var shownReceipts = primary != null ? new[] { primary } : Array.Empty<LocalRunRewardReceipt>();
                var ids = primary != null ? new List<string> { primary.Id } : new List<string>();
                bool markRunEnd = needsRunEnd && receipts.Count <= 1;
                bool matchesRun = primary != null && run != null && run.Status != RunStatus.Active
                    && receipts.Count == 1
                    && string.Equals(primary.Class, run.Class, StringComparison.Ordinal)
                    && string.Equals(primary.Status, run.Status.ToString(), StringComparison.Ordinal)
                    && primary.BossesDefeated == run.BossesDefeated;
                bool hasKnownMode = primary == null || primary.Heroic || matchesRun;
                bool heroic = primary != null ? (primary.Heroic || (matchesRun && run.Heroic)) : (run != null && run.Heroic);
                int wins = primary != null ? primary.BossesDefeated : (run?.BossesDefeated ?? 0);
                bool hasKnownLosses = primary == null || primary.Losses > 0 || matchesRun;
                int losses = primary != null ? (primary.Losses > 0 ? primary.Losses : (matchesRun ? run.Losses : 0)) : (run?.Losses ?? 0);
                string status = primary != null ? primary.Status : (run?.Status.ToString() ?? "Lost");
                string modeName = hasKnownMode ? (heroic ? "Heroic Duel" : "Casual Duel") : "Duels";
                string header = modeName + (status == "Retired" ? " Retired" : " Complete!");
                string recordText = hasKnownLosses
                    ? wins + (wins == 1 ? " Win" : " Wins") + " – " + losses + (losses == 1 ? " Loss" : " Losses")
                    : wins + (wins == 1 ? " Win" : " Wins");
                string shortRecord = hasKnownLosses ? wins + "-" + losses : wins + (wins == 1 ? " Win" : " Wins");
                NativeCrafting.RefreshProfileDust(profile);
                int gen = rewardPresentationGen;
                if (primary != null)
                {
                    OpenDuelsRewardChest(profile, run, shownReceipts, ids, markRunEnd, header, shortRecord, gen);
                    return;
                }
                string ratingLine = hasKnownMode
                    ? "\n" + (heroic ? "Heroic Rating: " : "Casual Rating: ")
                        + (heroic ? profile.DuelsPaidRating(definition) : profile.DuelsCasualRating(definition))
                    : "";
                string noReceiptMsg = wins <= 0 && !heroic
                    ? "0 wins — no rewards earned this run."
                    : "Rewards for this run have already been claimed.";
                string body = recordText + ratingLine + "\n\n" + noReceiptMsg;
                bool queued = dm.ShowUniquePopup(new AlertPopup.PopupInfo {
                    m_id = "SoloStone.Duels.RunEnd",
                    m_headerText = header,
                    m_text = body,
                    m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                    m_okText = NativeStrings.Get("GLOBAL_CONTINUE", "Continue"),
                    m_responseCallback = (_, __) => {
                        if (gen != rewardPresentationGen) return;
                        FinishDuelsRunEnd(profile, run, ids, markRunEnd, gen);
                    },
                });
                if (!queued) rewardPopupOpen = false;
                return;
            }
        }

        if (resumeDraftPopupPending && !resumeDraftPopupOpen && (run == null || run.Status != RunStatus.Active))
        {
            LocalDuelsDraft draft = profile.PendingDuelsDraftOf(definition);
            if (draft != null && (!LocalProfile.IsDraftCompatible(definition, draft) || !Enum.TryParse(draft.Class, out CardClass _)))
            {
                log?.LogWarning("DUELS ignoring stale/incompatible saved draft class=" + draft.Class + " hero=" + draft.Hero);
                try
                {
                    profile.ClearPendingDuelsDraft(definition);
                }
                catch (Exception error)
                {
                    log?.LogError("DUELS clear stale draft failed: " + error.Message);
                    UIStatus.Get()?.AddError("Could not clear incompatible Duels deck draft: " + error.Message);
                    resumeDraftPopupPending = true;
                    NativeModesMenu.Open();
                    return;
                }
                draft = null;
            }
            if (draft == null)
            {
                resumeDraftPopupPending = false;
                if (profile.HasPendingHeroicDuels(definition)) draftHeroic = true;
                else lobbyPending = true;
            }
            else
            {
                int gen = ++resumeDraftGeneration;
                resumeDraftPopupOpen = true;
                resumeDraftDialog = null;
                string classLabel = FormatClassName(draft.Class);
                var info = new AlertPopup.PopupInfo {
                    m_id = ResumeDraftPopupId,
                    m_headerText = "Resume Duels Deck",
                    m_text = "Continue building your " + classLabel + " deck (" + draft.Cards.Count + "/" + definition.StartingDeckSize + " cards)?",
                    m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
                    m_keyboardEscIsCancel = false,
                    m_confirmText = "Resume",
                    m_cancelText = draft.Heroic ? "Change Hero" : "New Draft",
                    m_responseCallback = (response, __) => {
                        if (gen != resumeDraftGeneration) return;
                        resumeDraftPopupOpen = false;
                        try
                        {
                            if (response == AlertPopup.Response.CONFIRM)
                            {
                                draftHeroic = draft.Heroic;
                                draftClass = draft.Class;
                                draftHero = draft.Hero;
                                draftHeroPower = draft.HeroPower;
                                draftSignature = draft.SignatureTreasure;
                                OpenDuelsDeckbuilder(draft.Cards, draft.CardPremiums);
                            }
                            else if (resumeGoBackPatched)
                            {
                                ClearDraftAndResetToEntry(profile, draft);
                            }
                            else
                            {
                                var confirmInfo = new AlertPopup.PopupInfo {
                                    m_id = ConfirmDiscardPopupId,
                                    m_headerText = "Discard Saved Deck?",
                                    m_text = "Discard your saved " + classLabel + " deck (" + draft.Cards.Count + "/" + definition.StartingDeckSize + " cards)?",
                                    m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
                                    m_keyboardEscIsCancel = true,
                                    m_confirmText = "Discard",
                                    m_cancelText = "Keep",
                                    m_responseCallback = (confirmResponse, ___) => {
                                        if (confirmResponse == AlertPopup.Response.CONFIRM)
                                            ClearDraftAndResetToEntry(profile, draft);
                                        else
                                            NativeModesMenu.Open();
                                    },
                                };
                                if (!dm.ShowUniquePopup(confirmInfo))
                                {
                                    resumeDraftPopupPending = true;
                                    NativeModesMenu.Open();
                                }
                            }
                        }
                        catch (Exception error)
                        {
                            log?.LogError("DUELS resume draft callback failed: " + error);
                            UIStatus.Get()?.AddError("Could not resume Duels deck: " + error.Message);
                            NativeModesMenu.Open();
                        }
                        finally
                        {
                            if (gen == resumeDraftGeneration)
                                resumeDraftDialog = null;
                        }
                    },
                };
                bool queued = dm.ShowUniquePopup(info, (dialog, _) => {
                    if (gen != resumeDraftGeneration || !resumeDraftPopupOpen) return false;
                    resumeDraftDialog = dialog as AlertPopup;
                    return true;
                });
                if (queued)
                {
                    resumeDraftPopupPending = false;
                }
                else
                {
                    resumeDraftPopupOpen = false;
                    resumeDraftDialog = null;
                }
                return;
            }
        }

        if (lobbyPending && !NativeDuelsLobbyUI.IsOpen && !NativeDuelsEntryUI.IsOpen && (run == null || run.Status != RunStatus.Active))
        {
            lobbyPending = false;
            int bestWins = profile.DuelsBestRunWins(definition);
            int casualRating = profile.DuelsCasualRating(definition);
            int paidRating = profile.DuelsPaidRating(definition);
            NativeDuelsLobbyUI.Show(bestWins, casualRating, paidRating,
                playCallback: () => {
                    int fee = DraftRules.For(ArenaMode.Underground).EntryGold;
                    NativeDuelsEntryUI.Show(fee, profile.Gold, profile.InfiniteGold, heroic => {
                        if (heroic)
                        {
                            try
                            {
                                var offered = profile.BeginHeroicDuelsDraft(engine, DateTime.UtcNow.Ticks ^ Environment.TickCount);
                                draftHeroic = true;
                                log?.LogInfo("DUELS heroic entry committed (" + fee + "g), 4 heroes: " + string.Join(", ", offered));
                                NativeDuelsLobbyUI.Dismiss();
                                Open(showLobby: false);
                            }
                            catch (Exception error)
                            {
                                log?.LogWarning("DUELS heroic entry failed: " + error.Message);
                            }
                        }
                        else
                        {
                            draftHeroic = false;
                            log?.LogInfo("DUELS casual entry selected (Free)");
                            NativeDuelsLobbyUI.Dismiss();
                        }
                    });
                },
                backCallback: () => NativeModesMenu.Open());
        }
    }

    private static PVPDRLobbyDataModel ActiveLobbyDataModel()
    {
        RunState run = Enabled ? LocalLadder.Profile?.RunOf(definition) : null;
        if (run == null) return null;
        return new PVPDRLobbyDataModel {
            HasSession = true,
            IsSessionActive = true,
            IsPaidEntry = run.Heroic,
            IsPaidUnlocked = run.Heroic,
            IsFreeUnlocked = !run.Heroic,
            Wins = run.BossesDefeated,
            Losses = run.Losses,
        };
    }

    private static bool IsFriendlyPvpDRIcon(GameModeIcon icon)
    {
        if (!OwnsMatch || icon == null) return false;
        var banner = Gameplay.Get()?.GetNameBannerForSide(Player.Side.FRIENDLY);
        if (banner == null) return false;
        return ReferenceEquals(AccessTools.Field(typeof(NameBanner), "m_pvpdrGameModeIcon")?.GetValue(banner), icon);
    }

    private static void OverrideGameModeIconText(GameModeIcon __instance, ref string __0)
    {
        if (!IsFriendlyPvpDRIcon(__instance)) return;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        if (run != null) __0 = run.BossesDefeated.ToString();
    }

    private static void OverrideGameModeIconXMarks(GameModeIcon __instance, ref uint __0)
    {
        if (!IsFriendlyPvpDRIcon(__instance)) return;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        if (run != null) __0 = (uint)Math.Max(0, run.Losses);
    }

    private static void OverridePvpDRBannerInfo(ref PVPDRLobbyDataModel __0)
    {
        if (!OwnsMatch) return;
        var model = ActiveLobbyDataModel();
        if (model != null) __0 = model;
    }

    private static void RefreshPvpDRBanner(NameBanner __instance)
    {
        if (!OwnsMatch || __instance == null) return;
        ApplyPvpDRBanner(__instance, LocalLadder.Profile?.RunOf(definition));
    }

    private static void SyncInMatchBanner(RunState run)
    {
        if (!OwnsMatch || run == null || activeFightId == null || bannerSyncedFight == activeFightId) return;
        if (!SceneMgr.IsInitialized() || SceneMgr.Get().GetMode() != SceneMgr.Mode.GAMEPLAY) return;
        var gameplay = Gameplay.Get();
        var banner = gameplay?.GetNameBannerForSide(Player.Side.FRIENDLY);
        if (banner == null) return;
        if (ApplyPvpDRBanner(banner, run))
            bannerSyncedFight = activeFightId;
    }

    private static bool updatingPvpDRBanner;

    private static bool ApplyPvpDRBanner(NameBanner banner, RunState run)
    {
        if (banner == null || run == null || updatingPvpDRBanner) return false;
        try
        {
            var sideObj = AccessTools.Field(typeof(NameBanner), "m_playerSide")?.GetValue(banner);
            if (sideObj is Player.Side side && side != Player.Side.FRIENDLY) return false;
            var icon = AccessTools.Field(typeof(NameBanner), "m_pvpdrGameModeIcon")?.GetValue(banner) as GameModeIcon;
            if (icon == null) return false;
            updatingPvpDRBanner = true;
            try
            {
                var model = ActiveLobbyDataModel();
                if (model != null)
                {
                    AccessTools.Method(typeof(NameBanner), "UpdatePvpDRInfo")?.Invoke(banner, new object[] { model });
                    foreach (var w in banner.GetComponentsInChildren<Hearthstone.UI.Widget>(true))
                        w.BindDataModel(model, true);
                }
                string winsText = run.BossesDefeated.ToString();
                icon.Show(true);
                icon.SetText(winsText);
                icon.ShowXMarks((uint)Math.Max(0, run.Losses));
                var uberType = GameTypes.ByName("UberText");
                if (uberType != null)
                {
                    foreach (var ut in icon.GetComponentsInChildren(uberType, true))
                    {
                        AccessTools.Property(uberType, "Text")?.SetValue(ut, winsText, null);
                        AccessTools.Method(uberType, "UpdateNow", new[] { typeof(bool) })?.Invoke(ut, new object[] { false });
                    }
                }
            }
            finally { updatingPvpDRBanner = false; }
            return true;
        }
        catch { return false; }
    }

    private static void OnChestBagsOpening(ChestRewardDisplay __instance)
    {
        if (__instance != null && ReferenceEquals(__instance, activeChestDisplay))
            chestOpenedAt = UnityEngine.Time.realtimeSinceStartup;
    }

    private static void FinishDuelsRunEnd(LocalProfile profile, RunState run, List<string> receiptIds, bool markRunEnd, int gen)
    {
        if (gen != rewardPresentationGen) return;
        ResetRewardPresentation();
        try
        {
            profile.MarkRunRewardsShownAndEndSeen(engine, receiptIds, markRunEnd);
        }
        catch (Exception error) { log?.LogWarning("DUELS mark rewards/run end failed: " + error.Message); }
        try { NativeCrafting.RefreshProfileDust(profile); } catch { }
        Open(showLobby: true);
    }

    private static void OpenDuelsRewardChest(LocalProfile profile, RunState run, IReadOnlyList<LocalRunRewardReceipt> receipts,
        List<string> receiptIds, bool markRunEnd, string title, string record, int gen)
    {
        if (gen != rewardPresentationGen) return;
        int gold = receipts.Sum(r => r.Gold);
        int dust = receipts.Sum(r => r.Dust);
        int packs = receipts.Sum(r => r.PackTypes.Count);
        void Fallback(int fallbackGen)
        {
            if (fallbackGen != rewardPresentationGen) return;
            var parts = new List<string>();
            if (packs > 0) parts.Add(packs + (packs == 1 ? " Card Pack" : " Card Packs"));
            if (gold > 0) parts.Add(gold + " Gold");
            if (dust > 0) parts.Add(dust + " Arcane Dust");
            string body = "Final record: " + record + "\n\nRewards earned:\n" + string.Join("  •  ", parts);
            bool queued = DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = "SoloStone.Duels.RunEndFallback",
                m_headerText = title,
                m_text = body,
                m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                m_okText = "Claim",
                m_responseCallback = (_, __) => FinishDuelsRunEnd(profile, run, receiptIds, markRunEnd, fallbackGen),
            }) == true;
            if (!queued) ResetRewardPresentation();
        }
        activeChestFallback = Fallback;
        try
        {
            var items = new List<RewardData>();
            if (gold > 0) items.Add(new GoldRewardData(gold));
            if (dust > 0) items.Add(new ArcaneDustRewardData(dust));
            foreach (var group in receipts.SelectMany(r => r.PackTypes).GroupBy(type => type, StringComparer.Ordinal))
            {
                int booster = FairPackRules.NativeBoosterId(group.Key);
                if (!NativeRewardUI.BoosterActorAvailable(booster))
                    throw new InvalidOperationException("Native booster reward actor unavailable for " + group.Key);
                items.Add(new BoosterPackRewardData(booster, group.Count()));
            }
            var popups = PopupDisplayManager.Get();
            var bones = popups?.RewardPopups == null ? null
                : AccessTools.Property(typeof(RewardPopups), "ChestBones")?.GetValue(popups.RewardPopups) as PopupDisplayManagerBones;
            var bone = bones == null ? null
                : (bones.m_rewardChestBone_DungeonCrawl ?? bones.m_rewardChestBone_Box ?? bones.m_rewardChestBone_PlayMode);
            if (items.Count == 0 || bone == null || RewardBoxesDisplay.Get() != null)
            {
                TriggerChestFallback("chest unavailable (items=" + items.Count + " bone=" + (bone != null) + ")");
                return;
            }
            object loader = typeof(AssetLoader).GetMethod("Get", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
            if (loader == null)
            {
                TriggerChestFallback("AssetLoader unavailable");
                return;
            }
            var instantiate = loader.GetType().GetMethods().Single(m => m.Name == "InstantiatePrefab"
                && m.GetParameters().Length == 4
                && m.GetParameters()[2].ParameterType == typeof(object));
            var parameters = instantiate.GetParameters();
            object assetRef = NativeRewardUI.AssetReference(parameters[0].ParameterType, ChestRewardDisplay.DEFAULT_PREFAB);
            var cbInvoke = parameters[1].ParameterType.GetMethod("Invoke");
            var cbParams = cbInvoke.GetParameters().Select(p => System.Linq.Expressions.Expression.Parameter(p.ParameterType)).ToArray();
            var bridge = typeof(NativeDuelsMode).GetMethod(nameof(OnChestPrefabLoaded),
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var cbBody = System.Linq.Expressions.Expression.Call(bridge,
                System.Linq.Expressions.Expression.Convert(cbParams[1], typeof(UnityEngine.GameObject)),
                System.Linq.Expressions.Expression.Convert(cbParams[2], typeof(object)));
            Delegate callback = System.Linq.Expressions.Expression.Lambda(parameters[1].ParameterType, cbBody, cbParams).Compile();
            object options = Enum.ToObject(parameters[3].ParameterType, 0);

            chestActive = true;
            chestStartedAt = UnityEngine.Time.realtimeSinceStartup;
            chestOpenedAt = 0f;
            chestBoxesSeen = false;
            chestBoxesGoneAt = 0f;
            activeChestBone = bone;
            var request = new ChestLoadRequest {
                Profile = profile, Run = run, ReceiptIds = receiptIds, MarkRunEnd = markRunEnd,
                Title = title, Record = record, Items = items, Gen = gen
            };
            bool accepted = (bool)instantiate.Invoke(loader, new[] { assetRef, callback, request, options });
            if (!accepted)
                TriggerChestFallback("chest prefab request rejected");
        }
        catch (Exception error)
        {
            TriggerChestFallback(error.Message);
        }
    }

    private sealed class ChestLoadRequest
    {
        internal LocalProfile Profile;
        internal RunState Run;
        internal List<string> ReceiptIds;
        internal bool MarkRunEnd;
        internal string Title;
        internal string Record;
        internal List<RewardData> Items;
        internal int Gen;
    }

    private static void OnChestPrefabLoaded(UnityEngine.GameObject go, object callbackData)
    {
        var request = callbackData as ChestLoadRequest;
        if (request == null || request.Gen != rewardPresentationGen || activeChestBone == null)
        {
            if (go != null) UnityEngine.Object.Destroy(go);
            return;
        }
        var display = go == null ? null : go.GetComponentInChildren<ChestRewardDisplay>();
        if (display == null)
        {
            if (go != null) UnityEngine.Object.Destroy(go);
            TriggerChestFallback("chest prefab failed to load");
            return;
        }
        try
        {
            activeChestObject = go;
            activeChestDisplay = display;
            display.RegisterDoneCallback(() => FinishDuelsRunEnd(request.Profile, request.Run, request.ReceiptIds, request.MarkRunEnd, request.Gen));
            GameUtils.SetParent(display.m_parent.transform, activeChestBone);
            if (!display.ShowRewards_Quest(request.Items, activeChestBone, request.Title, "Final record: " + request.Record, false, -1))
                TriggerChestFallback("ShowRewards_Quest rejected rewards");
        }
        catch (Exception error)
        {
            if (request.Gen == rewardPresentationGen)
                TriggerChestFallback("chest init failed: " + error.Message);
            else if (go != null)
                UnityEngine.Object.Destroy(go);
        }
    }

    private static bool BeforeRewardSelected(AdventureDungeonCrawlDisplay __instance, AdventureDungeonCrawlRewardOption.OptionData optionData)
    {
        committedRewardWrite = null;
        pendingQuelDelarRefresh = false;
        pendingQuelDelarRun = null;
        if (!IsDuelsAdventureActive || __instance == null) return true;
        if (optionData.optionType == AdventureDungeonCrawlPlayMat.OptionType.TREASURE_SATCHEL
            || optionData.optionType == AdventureDungeonCrawlPlayMat.OptionType.SHRINE_TREASURE) return true;
        var playMat = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat")?.GetValue(__instance) as AdventureDungeonCrawlPlayMat;
        if (playMat == null || playMat.GetPlayMatState() != AdventureDungeonCrawlPlayMat.PlayMatState.SHOWING_OPTIONS) return true;
        if (!GameSaveDataManager.Get().IsDataReady((GameSaveKeyId)definition.Client.ServerKey)) return true;
        bool isLoot = optionData.optionType == AdventureDungeonCrawlPlayMat.OptionType.LOOT;
        if (!isLoot && optionData.optionType != AdventureDungeonCrawlPlayMat.OptionType.TREASURE) return true;
        LocalProfile profile = LocalLadder.Profile;
        RunState run = profile?.RunOf(definition);
        if (profile == null || run?.Offer == null || (run.Offer.Kind == RunRewardKind.Loot) != isLoot
            || optionData.index < 0 || optionData.index >= run.Offer.Options.Count) return true;
        bool hadQuelDelar = HasQuelDelar(run);
        try
        {
            RunState updated = profile.ChooseRunReward(engine, optionData.index);
            committedRewardWrite = (isLoot ? RunWriteKind.ChooseLoot : RunWriteKind.ChooseTreasure, optionData.index);
            if (!hadQuelDelar && HasQuelDelar(updated))
            {
                pendingQuelDelarRefresh = true;
                pendingQuelDelarRun = updated;
            }
            return true;
        }
        catch (Exception error)
        {
            log?.LogError("DUELS reward choice failed: " + error.Message);
            UIStatus.Get()?.AddError("Could not save reward choice; please try again.");
            return false;
        }
    }

    private static void ApplyDuelsDeckPremiums(List<CardWithPremiumStatus> deckCardList)
    {
        if (!IsDuelsAdventureActive || deckCardList == null || deckCardList.Count == 0) return;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        if (run == null || (run.Status != RunStatus.Active && run.RunEndSeen)) return;
        var byDbf = new Dictionary<long, Queue<TAG_PREMIUM>>();
        foreach (RunDeckSlot slot in run.VisibleSlots)
        {
            int dbf = FindCard(slot.CardId)?.AssetId ?? 0;
            if (dbf <= 0) continue;
            if (!byDbf.TryGetValue(dbf, out var queue))
                byDbf[dbf] = queue = new Queue<TAG_PREMIUM>();
            queue.Enqueue((TAG_PREMIUM)Math.Max(0, Math.Min(3, slot.Premium)));
        }
        foreach (var item in deckCardList)
        {
            if (item != null && byDbf.TryGetValue(NativeClientApi.CardWithPremiumId(item), out var queue) && queue.Count > 0)
                item.premium = queue.Dequeue();
        }
    }

    private static readonly System.Reflection.FieldInfo DuelsTrayDeck = AccessTools.Field(typeof(AdventureDungeonCrawlDeckTray), "m_deck");
    private static readonly System.Reflection.MethodInfo DuelsTrayCountUpdated = AccessTools.Method(typeof(BasePhoneDeckTray), "OnCardCountUpdated");

    private static void RefreshDuelsDeckTrayCount(AdventureDungeonCrawlDisplay display, RunState run)
    {
        if (display == null || run == null) return;
        try
        {
            var tray = display.m_dungeonCrawlDeckTray;
            if (tray == null) return;
            int count = run.DeckSlots.Count;
            var deck = DuelsTrayDeck?.GetValue(tray) as CollectionDeck;
            DuelsTrayCountUpdated?.Invoke(tray, new object[] { count, deck?.GetMaxCardCount() ?? count });
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS deck tray count update failed: " + error.Message);
        }
    }

    private static void AfterMobileDeckTrayShown(AdventureDungeonCrawlDisplay __instance)
    {
        if (!IsDuelsAdventureActive || __instance == null) return;
        RunState run = LocalLadder.Profile?.RunOf(definition);
        if (run != null && (run.Status == RunStatus.Active || !run.RunEndSeen))
            RefreshDuelsDeckTrayCount(__instance, run);
    }

    private static void AfterRewardSelected(AdventureDungeonCrawlDisplay __instance)
    {
        if (!IsDuelsAdventureActive || __instance == null) return;
        RunState current = pendingQuelDelarRun ?? LocalLadder.Profile?.RunOf(definition);
        if (pendingQuelDelarRefresh)
        {
            pendingQuelDelarRefresh = false;
            pendingQuelDelarRun = null;
            if (current != null)
            {
                RebuildDuelsDeckTray(__instance, current);
                UIStatus.Get()?.AddInfo("Quel'Delar forged and added to your deck!");
                try { BnetBar.Get()?.RefreshCurrency(); } catch { }
            }
        }
        if (current != null && (current.Status == RunStatus.Active || !current.RunEndSeen))
            RefreshDuelsDeckTrayCount(__instance, current);
    }

    private static bool HasQuelDelar(RunState run) =>
        run?.Deck != null && (run.Deck.Contains("PVPDR_SCH_Active25") || run.Deck.Contains("LOOTA_842"));

    private static void RebuildDuelsDeckTray(AdventureDungeonCrawlDisplay display, RunState run)
    {
        try
        {
            var setUp = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetUpDeckList");
            if (setUp == null) return;
            var converted = new List<CardWithPremiumStatus>();
            foreach (RunDeckSlot slot in run.VisibleSlots)
            {
                int dbf = FindCard(slot.CardId)?.AssetId ?? 0;
                if (dbf > 0)
                    converted.Add(NativeClientApi.CardWithPremium(dbf, (TAG_PREMIUM)Math.Max(0, Math.Min(3, slot.Premium))));
            }
            setUp.Invoke(display, new object[] { converted, true, true, null, null, null, null });
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS deck tray rebuild failed: " + error.Message);
        }
    }

    private static bool EndScreenContinue()
    {
        if (continuedFrame == UnityEngine.Time.frameCount) return false;
        if (!OwnsMatch) return true;
        continuedFrame = UnityEngine.Time.frameCount;
        if (!fightSettled && activeFightMatch != null)
        {
            endScreenSaveAttempts++;
            Observe(activeFightMatch, forceRetry: true);
            if (!fightSettled && endScreenSaveAttempts < 3)
            {
                UIStatus.Get()?.AddError("Saving Duels match result failed; please try again.");
                return false;
            }
            if (!fightSettled)
            {
                log?.LogError("DUELS end screen settlement failed after " + endScreenSaveAttempts + " attempts; keeping pending result for retry.");
                UIStatus.Get()?.AddError("Could not save Duels result yet; will retry automatically before your next match.");
                nextSettlementRetryAt = UnityEngine.Time.realtimeSinceStartup + 2f;
            }
        }
        LocalLadder.RewardPresentationComplete();
        activeFightId = null;
        activeFightMatch = null;
        fightSettled = false;
        Open();
        return false;
    }

#if !SOLOSTONE_RELEASE
    private static void PollTestTrigger()
    {
        if (!Enabled || LocalLadder.Profile == null || !SceneMgr.IsInitialized()) return;
        if (string.IsNullOrEmpty(reportsDirectory)) return;
        string path = Path.Combine(reportsDirectory, "duels-test-trigger.txt");
        if (!File.Exists(path)) return;
        string cmd;
        try { cmd = File.ReadAllText(path).Trim(); File.Delete(path); }
        catch { return; }
        try
        {
            if (cmd == "start-mage")
            {
                var arch = opponentCatalog.Archetypes.First(a => a.Class == "MAGE");
                StartRunWithDeck("MAGE", arch.HeroPower, arch.SignatureTreasure, arch.Deck, 20261220L);
                Open();
            }
            else if (cmd == "fight")
            {
                StartNextFight();
            }
            else if (cmd == "open-deck")
            {
                var arch = opponentCatalog.Archetypes.First(a => a.Class == "MAGE");
                draftClass = "MAGE";
                draftHero = "PVPDR_Hero_Mozaki";
                draftHeroPower = arch.HeroPower;
                draftSignature = arch.SignatureTreasure;
                var legalSets = new HashSet<int>(definition.LegalSets);
                var denylist = new HashSet<string>(definition.Denylist ?? new string[0], StringComparer.Ordinal);
                var legalCards = EngineCards.All
                    .Where(c => c.Collectible && c.Implemented && c.Type != CardType.HERO
                        && (c.Class == CardClass.MAGE || c.Class == CardClass.NEUTRAL)
                        && legalSets.Contains((int)c.Set)
                        && !denylist.Contains(c.Id))
                    .Select(c => c.Id).ToList();
                NativeDuelsDeck.Open(draftHero, draftClass, draftHeroPower, draftSignature, definition.StartingDeckSize, legalCards, definition.LegalSets,
                    (cards, premiums) => { StartRunWithDeck(draftClass, draftHeroPower, draftSignature, cards, cardPremiums: premiums); return true; },
                    (_, _) => true,
                    afterConfirm: () => Open(),
                    afterPause: () => NativeModesMenu.Open(),
                    aborted: () => NativeModesMenu.Open());
            }
        }
        catch (Exception error)
        {
            log?.LogError("DUELS test trigger '" + cmd + "' failed: " + error);
        }
    }
#endif

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
#if ENGINE_SOURCE
        try
        {
            NpcWorldJson.Parser = EmbeddedJson.Parse;
            string defJson = ReadEmbedded(DefinitionResource);
            string oppJson = ReadEmbedded(OpponentsResource);
            if (defJson == null || oppJson == null) return;
            definition = RunDefinition.Parse(defJson);
            LocalProfile.DuelsEngineResolver = id => id == definition?.Id ? engine : null;
            opponentCatalog = DuelsOpponentCatalog.Parse(oppJson);
            var legalSets = new HashSet<int>(definition.LegalSets);
            var denylist = new HashSet<string>(definition.Denylist ?? new string[0], StringComparer.Ordinal);
            Func<string, IEnumerable<string>> seasonClassCards = cls =>
            {
                CardClass hc = (CardClass)Enum.Parse(typeof(CardClass), cls);
                return EngineCards.All
                    .Where(c => c.Collectible && c.Implemented && c.Type != CardType.HERO
                        && c.Class != CardClass.NEUTRAL && LocalDecks.IsAllowedInDeck(c, hc)
                        && legalSets.Contains((int)c.Set)
                        && !denylist.Contains(c.Id))
                    .Select(c => c.Id);
            };
            RunAdmission admission = RunAdmission.Evaluate(definition, Playable, Labelled, seasonClassCards);
#if SOLOSTONE_RELEASE
            const bool allowIncomplete = false;
#else
            const bool allowIncomplete = true;
#endif
            engine = new RunEngine(admission, allowIncomplete: allowIncomplete, report: msg => log?.LogWarning(msg),
                classPoolPicker: PickSmartBucket, bucketWeighter: WeightDuelsBucket);
            matchmaker = new DuelsMatchmaker(engine, opponentCatalog, CardSetOf);
            log?.LogInfo("DUELS loaded: " + definition.Id + " ready=" + admission.IsReady
                + " archetypes=" + matchmaker.AdmittedArchetypes.Count);
        }
        catch (Exception error)
        {
            log?.LogError("DUELS init failed: " + error);
            definition = null;
            engine = null;
            matchmaker = null;
        }
#endif
    }

    private static string ReadEmbedded(string resourceName)
    {
        using (Stream stream = typeof(NativeDuelsMode).Assembly.GetManifestResourceStream(resourceName))
        {
            if (stream == null) return null;
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }
    }

    private static readonly string[] SmartBucketKeywords =
        DraftRules.EmergentKeywords.Concat(new[] { "Secret", "Overload" }).Distinct(StringComparer.Ordinal).ToArray();

    private sealed class DuelsDeckProfile
    {
        internal HashSet<Race> ActiveRaces = new HashSet<Race>();
        internal HashSet<string> ActiveKeywords = new HashSet<string>(StringComparer.Ordinal);
        internal HashSet<int> ActiveSpellSchools = new HashSet<int>();
        internal Dictionary<string, int> CopyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        internal bool FavorSpells;
        internal bool FavorWeapons;
    }

    private static DuelsDeckProfile AnalyzeDeck(RunState state)
    {
        var profile = new DuelsDeckProfile();
        var raceCounts = new Dictionary<Race, int>();
        var keywordCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var schoolCounts = new Dictionary<int, int>();
        int spells = 0, weapons = 0, deckCards = 0;

        void CountCard(string id, bool inDeck)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (inDeck)
            {
                profile.CopyCounts[id] = profile.CopyCounts.TryGetValue(id, out int c) ? c + 1 : 1;
                deckCards++;
            }
            EngineCard card = FindCard(id);
            if (card == null) return;
            if (inDeck)
            {
                if (card.Type == CardType.SPELL) spells++;
                else if (card.Type == CardType.WEAPON) weapons++;
            }
            foreach (Race race in DraftRules.CardRaces(card))
                raceCounts[race] = raceCounts.TryGetValue(race, out int r) ? r + 1 : 1;
            int school = card[(GameTag)1635]; // SPELL_SCHOOL
            if (school > 0)
                schoolCounts[school] = schoolCounts.TryGetValue(school, out int s) ? s + 1 : 1;
            string text = card.Text ?? "";
            foreach (string kw in SmartBucketKeywords)
                if (DraftRules.HasKeyword(card, text, kw))
                    keywordCounts[kw] = keywordCounts.TryGetValue(kw, out int k) ? k + 1 : 1;
        }

        foreach (string id in state.Deck) CountCard(id, inDeck: true);
        CountCard(state.HeroPower, inDeck: false);
        foreach (string id in state.Passives) CountCard(id, inDeck: false);

        const int threshold = 2;
        foreach (var p in raceCounts) if (p.Value >= threshold) profile.ActiveRaces.Add(p.Key);
        foreach (var p in keywordCounts) if (p.Value >= threshold) profile.ActiveKeywords.Add(p.Key);
        foreach (var p in schoolCounts) if (p.Value >= threshold) profile.ActiveSpellSchools.Add(p.Key);
        profile.FavorSpells = deckCards > 0 && spells * 2 >= deckCards;
        profile.FavorWeapons = weapons >= 3;
        return profile;
    }

    private static int CardSynergyScore(EngineCard card, DuelsDeckProfile profile)
    {
        if (card == null) return 0;
        int score = 0;
        foreach (Race race in DraftRules.CardRaces(card))
            if (profile.ActiveRaces.Contains(race)) score += 120;
        string text = card.Text ?? "";
        foreach (string kw in profile.ActiveKeywords)
            if (DraftRules.HasKeyword(card, text, kw)) score += 85;
        int school = card[(GameTag)1635]; // SPELL_SCHOOL
        if (school > 0 && profile.ActiveSpellSchools.Contains(school)) score += 70;
        if (profile.FavorSpells && card.Type == CardType.SPELL) score += 35;
        if (profile.FavorWeapons && card.Type == CardType.WEAPON) score += 35;
        return score;
    }

    // Deck-weighted bucket selection: scores each themed bucket against the player's current deck profile
    // (tribes, keywords, spell schools, card overlap, and previously chosen themes) so synergistic buckets
    // appear more often while keeping a base weight for variety/pivots.
    private static int WeightDuelsBucket(RunState state, RunBucket bucket)
    {
        if (state == null || bucket == null) return 25;
        if (bucket.ClassPool) return 55; // Group Learning stays a steady flexible option
        if (bucket.Cards == null || bucket.Cards.Count == 0) return 25;

        DuelsDeckProfile profile = AnalyzeDeck(state);
        int totalScore = 0;
        foreach (string id in bucket.Cards)
        {
            totalScore += CardSynergyScore(FindCard(id), profile);
            if (profile.CopyCounts.ContainsKey(id)) totalScore += 40;
        }
        int avg = totalScore / bucket.Cards.Count;
        int weight = 25 + avg;
        if (state.ChosenBuckets != null && state.ChosenBuckets.Contains(bucket.Id))
            weight += 30;
        return Math.Max(1, weight);
    }

    // Arena-style emergent synergy picker for Duels "Group Learning": detects races, build-around keywords,
    // spell schools, and spell/weapon skew from the current run deck (+ Hero Power / Passives), scores Season 1
    // class candidates with copy-count decay, and samples deterministically without replacement.
    private static IReadOnlyList<string> PickSmartBucket(RunState state, IReadOnlyList<string> pool, int count, Random rng)
    {
        if (state == null || pool == null || pool.Count < count || count <= 0) return null;

        DuelsDeckProfile profile = AnalyzeDeck(state);
        var candidates = new List<(string Id, int Weight)>(pool.Count);
        foreach (string id in pool)
        {
            int weight = 20 + CardSynergyScore(FindCard(id), profile);
            profile.CopyCounts.TryGetValue(id, out int copies);
            for (int k = 0; k < copies; k++) weight = Math.Max(1, weight / 2);
            candidates.Add((id, weight));
        }

        var chosen = new List<string>(count);
        for (int pick = 0; pick < count && candidates.Count > 0; pick++)
        {
            int total = 0;
            for (int i = 0; i < candidates.Count; i++) total += candidates[i].Weight;
            int roll = rng.Next(total);
            int idx = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                roll -= candidates[i].Weight;
                if (roll < 0) { idx = i; break; }
            }
            chosen.Add(candidates[idx].Id);
            candidates.RemoveAt(idx);
        }
        return chosen;
    }

    private static string FormatClassName(string cls)
    {
        if (string.IsNullOrEmpty(cls)) return "Duels";
        return string.Join(" ", cls.ToLowerInvariant().Split('_')
            .Where(p => p.Length > 0)
            .Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));
    }

    private static EngineCard FindCard(string id)
    {
        try { return EngineCards.FromId(id); }
        catch (KeyNotFoundException) { return null; }
    }

    private static bool Playable(string id) { EngineCard c = FindCard(id); return c != null && c.Implemented; }
    private static bool Labelled(string id) => FindCard(id) != null;
    private static int Dbf(string id) => EngineCards.FromId(id).AssetId;
    private static int ClassId(string cls) => (int)Enum.Parse(typeof(CardClass), cls);
    private static int HeroHealth(string id) => EngineCards.FromId(id)[GameTag.HEALTH];
    private static int CardSetOf(string id) => (int)EngineCards.FromId(id).Set;
    private static string CardIdFromDbf(int dbfId) => EngineCards.FromAssetId(dbfId)?.Id;

    private static void ClearDraftAndResetToEntry(LocalProfile profile, LocalDuelsDraft draft)
    {
        try
        {
            profile.ClearPendingDuelsDraft(definition);
        }
        catch (Exception error)
        {
            log?.LogError("DUELS clear draft failed: " + error.Message);
            UIStatus.Get()?.AddError("Could not discard saved Duels deck: " + error.Message);
            resumeDraftPopupPending = true;
            return;
        }
        draftClass = null;
        draftHero = null;
        draftHeroPower = null;
        draftSignature = null;
        if (draft.Heroic || profile.HasPendingHeroicDuels(definition))
        {
            draftHeroic = true;
            lobbyPending = false;
        }
        else
        {
            draftHeroic = false;
            lobbyPending = true;
        }
    }

    private static bool TryPatch(Harmony harmony, System.Type type, string method, string prefix = null, string postfix = null)
    {
        try
        {
            var target = AccessTools.Method(type, method);
            if (target == null) { log?.LogWarning("DUELS: missing " + type.Name + "." + method); return false; }
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(NativeDuelsMode), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(NativeDuelsMode), postfix));
            return true;
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS: patch " + type.Name + "." + method + " skipped: " + error.Message);
            return false;
        }
    }
}
