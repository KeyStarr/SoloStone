#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using PegasusShared;
using SabberStoneCore.Adventure;
using SabberStoneCore.Enums;

// Local chapter books, dungeon saves and battles for The Dalaran Heist and Tombs of Terror.
internal static class NativeAdventure
{
    private const string Tag = "ADVENTURE ";
    internal const long HeistServerKey = 55, HeistHeroicServerKey = 344, HeistClientKey = 56, HeistHeroicClientKey = 345, GameModeSceneKey = 532;
    // GameSaveKeyId.ADVENTURE_DATA_SERVER_ULDUM / _HEROIC and ADVENTURE_DATA_CLIENT_ULDUM / _HEROIC.
    internal const long TombsServerKey = 318, TombsHeroicServerKey = 380, TombsClientKey = 90, TombsHeroicClientKey = 379;
    private static readonly long[] ServerKeys = { HeistServerKey, HeistHeroicServerKey, TombsServerKey, TombsHeroicServerKey };
    private static readonly long[] ClientKeys = { HeistClientKey, HeistHeroicClientKey, TombsClientKey, TombsHeroicClientKey };
    private static readonly int[] HeistWings = { 1664, 2213, 2214, 2215, 2216 };
    private const int HeistAdventureId = 438; // AdventureDbId.DALARAN
    private const int TombsAdventureId = 513; // AdventureDbId.ULDUM
    private static readonly int[] TombsScenarios = { 3428, 3429, 3430, 3431, 3432 };
    private static AdventureDbId openedAdventure;
    private static AdventureModeDbId openedMode;
    private static bool chooseDifficultyOnEntry;
    internal static bool ChapterBookOpen => openedAdventure == AdventureDbId.DALARAN || openedAdventure == AdventureDbId.ULDUM;
    internal static void CloseBook() => openedAdventure = default;
    private static int[] tombsWings;

    private static ManualLogSource log;
    private static Func<IRunStore, IAdventureClientData, string, IDungeonRunService> factory;
    private static string profileFile;
    private static AdventureSaveFile save;
    private static IDungeonRunService service;
    private static Action<GameSaveDataManager.SubkeySaveRequest> pushLocal;

    // The match in flight.
    private static NativeMatch battle;
    private static long battleKey;
    private static string battleId;
    private static bool battleSettled;
    private static SubkeyChanges settledChanges;
    private static float retrySettlementAt;
    private static (long Key, int Scenario)? pending;

    internal static bool Available => factory != null;
    internal static bool HomeEntryReady => Available && LocalLadder.Profile != null;
    internal static bool Owns(NativeMatch candidate) => candidate != null && ReferenceEquals(battle, candidate);
    internal static bool BattleActive => battle != null;

    internal static bool IsClientKey(GameSaveKeyId key) => ClientKeys.Contains((long)key);
    internal static bool IsAdventureKey(GameSaveKeyId key) => Available && (ServerKeys.Contains((long)key) || ClientKeys.Contains((long)key));

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        factory = (store, client, data) => new DungeonRunService(store, client, data);
        NativeModesMenu.Add(new NativeModesMenu.Entry("PVPDR", "The Dalaran Heist",
            "Choose a hero and a chapter of the heist. Visit Bob’s Tavern and recruit cards between boss fights.",
            () => HomeEntryReady, () => OpenBook(AdventureDbId.DALARAN)));
        NativeModesMenu.Add(new NativeModesMenu.Entry("MERCENARIES", "Tombs of Terror",
            "Join the League of Explorers, defeat the four Plague Lords and face Tekahn.",
            () => HomeEntryReady, () => OpenBook(AdventureDbId.ULDUM)));
        Patch(harmony, AccessTools.Method(typeof(AdventureConfig), "OnAdventureSceneAwake"), nameof(AdventureSceneAwake), false);
        Patch(harmony, AccessTools.Method(typeof(AdventureProgressMgr), "IsWingEventActive", new[] { typeof(int) }), nameof(WingEventActive), true);
        Patch(harmony, AccessTools.Method(typeof(AdventureUtils), "IsAnomalyModeAvailable"), nameof(AnomalyUnavailable), false);
        Patch(harmony, AccessTools.Method(typeof(AdventureConfig), "ShouldDisplayAdventure"), nameof(ShowOpenedBook), false);
        Patch(harmony, AccessTools.Method(typeof(AdventureProgressMgr), "CanPlayScenario"), nameof(CheckFinaleProgress), false);
        selectedMission = AccessTools.Field(typeof(AdventureConfig), "m_SelectedMission");
        if (selectedMission == null || selectedMission.FieldType != typeof(ScenarioDbId)) log.LogWarning(Tag + "no selected chapter field: the chapter hooks stay off");
        else
        {
            Patch(harmony, AccessTools.Method(typeof(AdventureConfig), "SetSelectedAdventureMode", new[] { typeof(AdventureDbId), typeof(AdventureModeDbId) }),
                nameof(DropOtherAdventuresMission), false);
            Patch(harmony, AccessTools.Method(typeof(AdventureLocationSelectBook), "PlayButtonRelease"), nameof(BookPlayMission), true);
        }
        Patch(harmony, AccessTools.Method(typeof(GameMgr), "FindGameWithHero"), nameof(FindGameWithHero), true);
        Patch(harmony, AccessTools.Method(typeof(EndGameScreen), "ContinueEvents"), nameof(SettledBeforeContinue), true);
        Patch(harmony, AccessTools.Method(typeof(EndGameScreen), "Show"), nameof(EndScreenReady), false);
        Patch(harmony, AccessTools.Method(typeof(EndGameScreen), "ShouldMakeUtilRequests"), nameof(NoUtilRequests), true);
        try
        {
            harmony.Patch(AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased"),
                transpiler: new HarmonyMethod(typeof(NativeAdventure).GetMethod(nameof(PickerLoginCheck), BindingFlags.NonPublic | BindingFlags.Static)));
        }
        catch (Exception error) { log.LogError(Tag + "picker login patch failed: " + error.Message); }
        log.LogInfo(Tag + "adventure service found: Dalaran Heist and Tombs of Terror available");
    }

    private static void Patch(Harmony harmony, MethodInfo original, string hook, bool prefix)
    {
        if (original == null) { log.LogWarning(Tag + "missing target for " + hook); return; }
        var method = new HarmonyMethod(typeof(NativeAdventure).GetMethod(hook, BindingFlags.NonPublic | BindingFlags.Static));
        try { harmony.Patch(original, prefix: prefix ? method : null, postfix: prefix ? null : method); }
        catch (Exception error) { log.LogError(Tag + "patch failed " + original.Name + ": " + error.Message); }
    }

    // ---------------------------------------------------------------- the profile's save and the service

    /// <summary>The service of the current profile (made on first use, again when the profile changes); null when unavailable.</summary>
    private static IDungeonRunService Service()
    {
        if (!Available) return null;
        string file = LocalLadder.Profile?.FilePath;
        if (file == null) return null;
        if (service != null && file == profileFile) return service;
        profileFile = file;
        save = new AdventureSaveFile(AdventureSaveFile.PathFor(file), message => log.LogWarning(Tag + message));
        string data = Path.Combine(Path.GetDirectoryName(typeof(NativeAdventure).Assembly.Location) ?? ".", "adventure");
        try { service = factory(new RunStore(), new ClientData(), data); }
        catch (Exception error) { log.LogError(Tag + "adventure service failed to start: " + (error.InnerException ?? error)); service = null; }
        return service;
    }

    private sealed class RunStore : IRunStore
    {
        public string Load() => save?.ServiceState ?? "";
        public void Save(string state) => save?.SaveServiceState(state);
    }

    /// <summary>The client's deck table, read at run time (never written anywhere): a deck id's cards in the client's order.</summary>
    private sealed class ClientData : IAdventureClientData
    {
        public IReadOnlyList<long> DeckCards(int deckId)
        {
            var rows = GameDbf.DeckCard?.GetRecords(row => row.DeckId == deckId);
            if (rows == null || rows.Count == 0) return null;
            return rows.Select(row => (long)row.CardId).ToList();
        }
    }

    // ---------------------------------------------------------------- save keys

    /// <summary>The client asks for an adventure key: every subkey goes into its own local cache (server keys from the service, client
    /// keys from the profile's file).</summary>
    internal static void Serve(GameSaveKeyId key, Action<GameSaveDataManager.SubkeySaveRequest> saveLocal)
    {
        pushLocal = saveLocal;
        var run = Service();
        if (run == null) return;
        IReadOnlyDictionary<long, long[]> subkeys = ServerKeys.Contains((long)key) ? run.ServerSubkeys((long)key) : save.ClientSubkeys((long)key);
        int served = 0;
        foreach (var row in subkeys)
        {
            saveLocal(new GameSaveDataManager.SubkeySaveRequest(key, (GameSaveKeySubkeyId)row.Key, row.Value ?? new long[0]));
            served++;
        }
        log.LogInfo(Tag + "request key=" + (long)key + " served=" + served);
    }

    /// <summary>The client writes an adventure key: a client key is kept; a server-key write goes to the service, whose changes are pushed
    /// back to the client's cache.</summary>
    internal static void Accept(GameSaveDataManager.SubkeySaveRequest request, Action<GameSaveDataManager.SubkeySaveRequest> saveLocal)
    {
        pushLocal = saveLocal;
        var run = Service();
        if (run == null) throw new InvalidOperationException("No adventure save is loaded.");
        long key = (long)request.Key, subkey = (long)request.Subkey;
        var values = request.Long_Values ?? new long[0];
        if (ClientKeys.Contains(key)) { save.ClientWrote(key, subkey, values); return; }
        Push(run.ClientWrote(key, subkey, values), "write " + key + "/" + subkey);
    }

    /// <summary>The service's changes into the client's cache (the client reads it again when it returns to the map).</summary>
    private static void Push(SubkeyChanges changes, string why)
    {
        if (changes == null || pushLocal == null) return;
        var key = (GameSaveKeyId)changes.AdventureDataKey;
        int pushed = 0;
        foreach (var row in changes.Changed ?? new Dictionary<long, long[]>())
        {
            pushLocal(new GameSaveDataManager.SubkeySaveRequest(key, (GameSaveKeySubkeyId)row.Key, row.Value ?? new long[0]));
            pushed++;
        }
        foreach (long removed in changes.Removed ?? new long[0])
        {
            pushLocal(new GameSaveDataManager.SubkeySaveRequest(key, (GameSaveKeySubkeyId)removed, new long[0]));
            pushed++;
        }
        if (pushed > 0) log.LogInfo(Tag + why + ": pushed " + pushed + " subkeys of key " + changes.AdventureDataKey);
    }

    // ---------------------------------------------------------------- wings, entry

    /// <summary>The wings of the Tombs' five chapters, from the client's Scenario table (empty until it is loaded).</summary>
    private static int[] TombsWings()
    {
        if (tombsWings != null) return tombsWings;
        if (GameDbf.Scenario == null) return new int[0];
        var wings = TombsScenarios.Select(id => GameDbf.Scenario.GetRecord(id)?.WingId ?? 0).Where(wing => wing > 0).Distinct().ToArray();
        if (wings.Length == TombsScenarios.Length) tombsWings = wings;
        return wings;
    }

    private static bool WingEventActive(int __0, ref bool __result)
    {
        if (!Available || Array.IndexOf(HeistWings, __0) < 0 && Array.IndexOf(TombsWings(), __0) < 0) return true;
        __result = __0 != FinalWing || AdventureMissionRules.TombsFinaleUnlocked(Service()?.ServerSubkeys(TombsServerKey));
        return false;
    }

    private static int FinalWing => GameDbf.Scenario?.GetRecord(3432)?.WingId ?? 0;
    // The two finales share one wing in the client, but each has its own campaign prerequisites.
    private static void CheckFinaleProgress(int __0, ref bool __result)
    {
        if (__result && ChapterBookOpen && (__0 == 3432 || __0 == 3437))
            __result = AdventureMissionRules.TombsFinaleUnlocked(Service()?.ServerSubkeys(
                __0 == 3437 ? TombsHeroicServerKey : TombsServerKey));
    }

    // The chapter books use each chapter's fixed twist.
    private static void AnomalyUnavailable(AdventureDbId __0, ref bool __result)
    {
        if (Available && (__0 == AdventureDbId.ULDUM || __0 == AdventureDbId.DALARAN)) __result = false;
    }

    private static void ShowOpenedBook(AdventureDbId __0, ref bool __result)
    {
        if (ChapterBookOpen && __0 != openedAdventure) __result = false;
    }

    // ---------------------------------------------------------------- the selected chapter (AdventureMissionRules)

    // AdventureConfig.m_SelectedMission, bound in Initialize (without it both hooks stay unpatched).
    private static FieldInfo selectedMission;

    /// <summary>Selecting another adventure or mode drops a chapter of the one before (as a fresh client has none), so the Tombs'
    /// book opens on its first chapter instead of on the map page with a Heist chapter left selected.</summary>
    private static void DropOtherAdventuresMission(AdventureConfig __instance, AdventureDbId __0, AdventureModeDbId __1)
    {
        if (ChapterBookOpen && __0 == openedAdventure &&
            (__1 == AdventureModeDbId.DUNGEON_CRAWL || __1 == AdventureModeDbId.DUNGEON_CRAWL_HEROIC)) openedMode = __1;
        try
        {
            var mission = (ScenarioDbId)selectedMission.GetValue(__instance);
            if (!ChapterBookOpen || mission == ScenarioDbId.INVALID) return;
            var record = GameDbf.Scenario?.GetRecord((int)mission);
            int kept = AdventureMissionRules.Kept((int)mission, record?.AdventureId ?? 0, record?.ModeId ?? 0, (int)__0, (int)__1);
            if (kept == (int)mission) return;
            selectedMission.SetValue(__instance, (ScenarioDbId)kept);
            log.LogInfo(Tag + "chapter " + (int)mission + " is not one of " + __0 + "/" + __1 + ": dropped");
        }
        catch (Exception error) { log.LogError(Tag + "selected chapter not checked: " + error.Message); }
    }

    /// <summary>The book's Play on its map page: the client enabled it for AdventureConfig.GetMission() (the first chapter) while
    /// the selected chapter is empty; that chapter becomes the selected one, or the run's final Play refuses the loadout.</summary>
    private static void BookPlayMission()
    {
        try
        {
            var config = AdventureConfig.Get();
            if (!ChapterBookOpen || config == null) return;
            var selected = (ScenarioDbId)selectedMission.GetValue(config);
            int play = AdventureMissionRules.ForPlay((int)selected, (int)config.GetMission());
            if (play == (int)selected) return;
            selectedMission.SetValue(config, (ScenarioDbId)play);
            log.LogInfo(Tag + "book Play with no chapter selected: chapter " + play);
        }
        catch (Exception error) { log.LogError(Tag + "book Play chapter not set: " + error.Message); }
    }

    private static void SeedWings()
    {
        var manager = AdventureProgressMgr.Get();
        var run = Service();
        if (manager == null || run == null || !ChapterBookOpen) return;
        var progress = AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateProgress");
        var flags = AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateWingFlags");
        var ack = AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateWingAck");
        bool tombs = openedAdventure == AdventureDbId.ULDUM;
        var wings = tombs ? TombsWings() : HeistWings;
        var normal = run.ServerSubkeys(tombs ? TombsServerKey : HeistServerKey);
        var heroic = run.ServerSubkeys(tombs ? TombsHeroicServerKey : HeistHeroicServerKey);
        for (int i = 0; i < wings.Length; i++)
        {
            int wing = wings[i];
            if (tombs && wing == FinalWing && !AdventureMissionRules.TombsFinaleUnlocked(normal)) continue;
            try
            {
                progress?.Invoke(manager, new object[] { true, wing, AdventureMissionRules.WingProgress(i + 1, normal, heroic) });
                flags?.Invoke(manager, new object[] { true, wing, 1UL });
                ack?.Invoke(manager, new object[] { wing, 1 });
            }
            catch (Exception error) { log.LogWarning(Tag + "wing " + wing + " not opened: " + (error.InnerException ?? error).Message); }
        }
    }

    private static void OpenBook(AdventureDbId adventure)
    {
        if (!HomeEntryReady) return;
        openedAdventure = adventure;
        openedMode = AdventureModeDbId.DUNGEON_CRAWL;
        var normal = Service()?.ServerSubkeys(adventure == AdventureDbId.ULDUM ? TombsServerKey : HeistServerKey);
        chooseDifficultyOnEntry = Enumerable.Range(1, 5).Any(chapter => AdventureMissionRules.WingProgress(chapter, normal, null) >= 2);
        SeedWings();
        var config = AdventureConfig.Get();
        config.SetSelectedAdventureMode(adventure, openedMode);
        config.AnomalyModeActivated = false;
        NativeUIProbe.Navigate(SceneMgr.Mode.ADVENTURE);
    }

    private static void AdventureSceneAwake(AdventureConfig __instance)
    {
        if (!ChapterBookOpen) return;
        __instance.SetSelectedAdventureMode(openedAdventure, openedMode);
    }

    internal static void SceneLoaded()
    {
        if (!ChapterBookOpen) return;
        SeedWings();
        var config = AdventureConfig.Get();
        config.SetSelectedAdventureMode(openedAdventure, openedMode);
        if (!chooseDifficultyOnEntry && config.CurrentSubScene == Assets.AdventureData.Adventuresubscene.CHOOSER)
            config.ChangeSubSceneToSelectedAdventure();
        chooseDifficultyOnEntry = false;
    }

    // ---------------------------------------------------------------- the match

    /// <summary>The server key of an adventure scenario (the Heist's 55 Normal and 344 Heroic, the Tombs' 318 and 380), from the
    /// client's Scenario table; 0 when it belongs to neither.</summary>
    private static long KeyOfScenario(int scenarioId)
    {
        var record = GameDbf.Scenario?.GetRecord(scenarioId);
        if (record == null) return 0;
        bool heroic = record.ModeId == (int)AdventureModeDbId.DUNGEON_CRAWL_HEROIC;
        if (record.AdventureId == HeistAdventureId) return heroic ? HeistHeroicServerKey : HeistServerKey;
        if (record.AdventureId == TombsAdventureId) return heroic ? TombsHeroicServerKey : TombsServerKey;
        return 0;
    }

    private static bool FindGameWithHero(PegasusShared.GameType gameType, int missionId)
    {
        if (!ChapterBookOpen || gameType != PegasusShared.GameType.GT_VS_AI) return true;
        long key = KeyOfScenario(missionId);
        if (key == 0) return true;
        log.LogInfo(Tag + "start scenario=" + missionId + " key=" + key);
        pending = (key, missionId);
        return false;
    }

    internal static void Update()
    {
        if (!Available) return;
        try
        {
            StartPending();
            ReleaseIfLeft();
        }
        catch (Exception error) { log.LogError(Tag + "update: " + error); }
    }

    private static void StartPending()
    {
        if (pending == null) return;
        var (key, scenario) = pending.Value;
        pending = null;
        var run = Service();
        MatchStart start = run?.PrepareMatch(key, scenario);
        if (start?.Setup == null) { log.LogError(Tag + "no match for scenario " + scenario + " (the service's log says why)"); return; }
        Push(start.Changes, "start");
        int seed = Guid.NewGuid().GetHashCode() & int.MaxValue;
        var setup = start.Setup;
        string bossName = DefLoader.Get()?.GetEntityDef(setup.BossHeroCardId)?.GetName();
        var next = ClientBridge.PrepareRunMatch(AdventureEncounter.For(setup, bossName), seed);
        next.Adventure = setup;
        battle = next; battleKey = key; battleSettled = false; settledChanges = null; retrySettlementAt = 0;
        battleId = "adventure-" + scenario + "-" + DateTime.UtcNow.Ticks + "-" + seed;
        try { ClientBridge.StartRunMatch(next, battleId); }
        catch { battle = null; throw; }
    }

    /// <summary>Every frame of an adventure match: the result is settled once, as soon as the game is over (before the client leaves
    /// the end screen and reads the save again).</summary>
    internal static void Observe(NativeMatch match)
    {
        if (!Owns(match) || battleSettled || match.Game == null || match.Game.State != State.COMPLETE) return;
        if (UnityEngine.Time.realtimeSinceStartup < retrySettlementAt) return;
        try
        {
            if (settledChanges == null)
            {
                var game = match.Game;
                var outcome = game.Player1.PlayState == PlayState.WON ? MatchOutcomeKind.Won
                    : game.Player1.PlayState == PlayState.TIED ? MatchOutcomeKind.Tied : MatchOutcomeKind.Lost;
                var result = new MatchResult { Outcome = outcome, DeckEdits = AdventureScenario.CollectDeckEdits(game),
                    Stats = AdventureScenario.CollectStats(game) };
                settledChanges = (Service() ?? throw new InvalidOperationException("No adventure save is loaded.")).Settle(battleKey, battleId, result);
            }
            Push(settledChanges, "settle");
            if (settledChanges.Changed != null && settledChanges.Changed.Keys.Any(key => key >= 309 && key <= 313)) SeedWings();
            battleSettled = true;
        }
        catch (Exception error)
        {
            retrySettlementAt = UnityEngine.Time.realtimeSinceStartup + 2f;
            log.LogError(Tag + "fight settlement will retry: " + error.Message);
        }
    }

    internal static void LaunchFailed(string reason)
    {
        log.LogError(Tag + "match launch failed: " + reason);
        ClientBridge.ReleaseAdventure(battle);
        battle = null;
    }

    private static void ReleaseIfLeft()
    {
        if (battle == null || !battleSettled || !SceneMgr.IsInitialized() || SceneMgr.Get().GetMode() == SceneMgr.Mode.GAMEPLAY) return;
        ClientBridge.ReleaseAdventure(battle);
        battle = null;
    }

    // ---------------------------------------------------------------- end screen and hero picker

    private static bool SettledBeforeContinue(ref bool __result)
    {
        if (!BattleActive) return true;
        Observe(battle);
        if (battleSettled) return true;
        __result = false;
        return false;
    }

    private static void EndScreenReady(EndGameScreen __instance)
    {
        if (!BattleActive) return;
        foreach (string ready in new[] { "m_netCacheReady", "m_achievesReady", "m_rewardsLoaded" })
            AccessTools.Field(typeof(EndGameScreen), ready)?.SetValue(__instance, true);
        foreach (string off in new[] { "m_shouldShowRankChange", "m_shouldShowRankedCardBackProgress", "m_shouldShowRewardXpGains" })
            AccessTools.Field(typeof(EndGameScreen), off)?.SetValue(__instance, false);
    }

    private static bool NoUtilRequests(ref bool __result)
    {
        if (!BattleActive) return true;
        __result = false;
        return false;
    }

    private static IEnumerable<CodeInstruction> PickerLoginCheck(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.Method(typeof(Network), "IsLoggedIn");
        var replacement = AccessTools.Method(typeof(NativeAdventure), nameof(PickerLoggedIn));
        int replaced = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(original)) { instruction.opcode = System.Reflection.Emit.OpCodes.Call; instruction.operand = replacement; replaced++; }
            yield return instruction;
        }
        if (replaced != 1) log.LogWarning(Tag + "picker login call sites replaced=" + replaced);
    }

    // The hero picker's "Choose" asks Network.IsLoggedIn() and shows "Reconnecting" offline; in the adventure screens it reads as logged in.
    private static bool PickerLoggedIn() => Network.IsLoggedIn()
        || (ChapterBookOpen && SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE);
}
#else
internal static class NativeAdventure
{
    internal static bool ChapterBookOpen => false;
    internal static bool Available => false;
    internal static bool BattleActive => false;
    internal static bool Owns(NativeMatch match) => false;
    internal static void CloseBook() { }
    internal static void SceneLoaded() { }
    internal static bool IsAdventureKey(GameSaveKeyId key) => false;
}
#endif
